using System.Runtime.InteropServices;
using System.Text.Json;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args is ["--update-worker"]) { UpdateInstaller.RunWorker(); return; }
#if CI_UPDATE_TEST
        if (args is ["--upgrade-fixture",var package,var version])
        {
            Checks.UpgradeFixture(package,Version.Parse(version));
            return;
        }
#endif
        if (args is ["--tray","--updated",var worker]) _=UpdateInstaller.CleanupWorker(worker);
        if (args is ["--test", ..]) { Checks.Run(args); return; }
        using var mutex = new Mutex(true, @"Local\TellMeFast.Tray", out bool first);
        bool quiet = args.Contains("--tray");
        if (!first) { if (!quiet) MessageBox.Show("TellMeFast уже запущен. Откройте настройки через значок в трее.", "TellMeFast"); return; }
        ApplicationConfiguration.Initialize();
        using var app = new Tray(quiet);
        Application.Run(app);
    }
}

sealed class Hotkeys : NativeWindow, IDisposable
{
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, int key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    readonly Dictionary<Keys,int> ids = [];
    int next;
    public event Action<Keys>? Pressed;
    readonly MouseShortcuts mouse;
    readonly SpecialKeys special;
    readonly DoubleTap taps=new();
    HashSet<Keys> doubles=[];
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetMessageTime();
    public Func<bool>? Capturing { set => special.Capturing = mouse.Capturing = value; }
    public Hotkeys()
    {
        CreateHandle(new CreateParams { Parent = new IntPtr(-3) });
        mouse = new MouseShortcuts(Handle);
        special = new SpecialKeys(Handle);
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x312)
        {
            int id = m.WParam.ToInt32();
            var key = ids.FirstOrDefault(p => p.Value == id).Key;
            if (key != Keys.None) Dispatch(key);
        }
        else if (m.Msg == MouseShortcuts.MessageId)
        {
            var key = (Keys)m.WParam.ToInt32();
            if (mouse.Bindings.Contains(key)) Dispatch(key);
        }
        else if (m.Msg == SpecialKeys.MessageId)
        {
            var key=(Keys)m.WParam.ToInt32();
            if (special.Bindings.Contains(key) && m.LParam==GetForegroundWindow())
            {
                if(key==Keys.Oemtilde) { taps.Reset(); Pressed?.Invoke(key); }
                else Dispatch(key);
            }
        }
        else base.WndProc(ref m);
    }
    void Dispatch(Keys key)
    {
        if (mouse.Capturing?.Invoke()!=true && doubles.Contains(key) &&
            !taps.Tap(key,GetMessageTime(),GetForegroundWindow())) return;
        taps.Reset();
        Pressed?.Invoke(key);
    }
    void Remove(Keys key)
    {
        if (ids.Remove(key, out int id)) UnregisterHotKey(Handle, id);
    }
    public void Apply(Options o, Action commit, bool startup = false)
    {
        var bindings=o.Shortcuts();
        var modes=o.Doubles();
        var twice=bindings.Where((k,i)=>k!=Keys.None && modes[i]).ToHashSet();
        var desired = bindings.Where(k => k != Keys.None).ToArray();
        if (desired.Distinct().Count() != desired.Length) throw new Exception("Для каждой команды выберите своё сочетание.");
        foreach(var key in desired)
            if(!Shortcuts.Allowed(key,twice.Contains(key)))
                throw new Exception($"Для {Settings.KeyText(key)} включите 2× или выберите другое сочетание.");
        if(!o.HotkeysEnabled) { desired=[]; twice.Clear(); }
        var previousSpecial=special.Bindings;
        var nextSpecial=desired.Where(k=>k==Keys.Oemtilde || (k & Keys.KeyCode)==Keys.CapsLock).ToHashSet();
        desired=desired.Except(nextSpecial).ToArray();
        var added = new List<Keys>();
        var conflicts = new List<string>();
        var previousMouse = mouse.Bindings;
        var nextMouse = desired.Where(Shortcuts.Mouse).ToHashSet();
        try
        {
            foreach (var key in desired.Except(nextMouse).Except(ids.Keys).ToArray())
            {
                uint mods = 0x4000;
                if (key.HasFlag(Keys.Alt)) mods |= 1;
                if (key.HasFlag(Keys.Control)) mods |= 2;
                if (key.HasFlag(Keys.Shift)) mods |= 4;
                next = next % 0xBFFF + 1;
                if (!RegisterHotKey(Handle, next, mods, (int)(key & Keys.KeyCode)))
                    conflicts.Add(Settings.KeyText(key) + $" ({Marshal.GetLastWin32Error()})");
                else { ids[key] = next; added.Add(key); }
            }
            if (!startup && conflicts.Count != 0) throw Conflict();
            if (nextMouse.Count > 0) mouse.Configure(nextMouse);
            if(nextSpecial.Count>0) special.Configure(nextSpecial);
            commit();
            if(nextSpecial.Count==0) special.Configure(nextSpecial);
            doubles=twice;
            taps.Reset();
            if (nextMouse.Count == 0) mouse.Configure(nextMouse);
        }
        catch
        {
            mouse.Configure(previousMouse);
            special.Configure(previousSpecial);
            if (!startup) foreach (var k in added) Remove(k);
            throw;
        }
        foreach (var key in ids.Keys.Except(desired).ToArray()) Remove(key);
        if (conflicts.Count != 0) throw Conflict();
        Exception Conflict() => new Exception("Не удалось зарегистрировать " + string.Join(", ", conflicts) + ". Выберите другое сочетание.");
    }
    public void Dispose()
    {
        special.Dispose();
        mouse.Dispose();
        foreach (var key in ids.Keys.ToArray()) Remove(key);
        DestroyHandle();
    }
}

sealed partial class Tray : ApplicationContext
{
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TellMeFast");
    static readonly string FileName = Path.Combine(Folder, "settings.json");
    readonly NotifyIcon icon = new() { Text = "TellMeFast", Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath), Visible = true };
    readonly ContextMenuStrip menu = new();
    readonly Hotkeys keys = new();
    Options options = new();
    readonly RecentHistory history = new(Path.Combine(Folder,"history.dat"));
    Settings? window;
    Player? player;
    Playback? playback;
    CancellationTokenSource? active;
    bool exiting;

    public Tray(bool quiet)
    {
        icon.ContextMenuStrip = menu;
        icon.DoubleClick += (_, _) => OpenSettings();
        keys.Capturing = () => window?.Capturing == true;
        keys.Pressed += key => {
            if (window?.Capturing == true) { window.CaptureKey(key); return; }
            if (key == options.Stop) Cancel();
            else if (key == options.Read || key == options.Selection) Speak(options, key == options.Selection);
        };
        void Report(string error)
        {
            if (quiet) icon.ShowBalloonTip(5000, "TellMeFast", error, ToolTipIcon.Warning);
            else MessageBox.Show(error, "TellMeFast");
        }
        bool show = !File.Exists(FileName);
        try
        {
            if (!show) options = JsonSerializer.Deserialize<Options>(File.ReadAllText(FileName)) ?? new();
            Validate(options);
        }
        catch (Exception e) { options = new(); show = true; Report(e.Message); }
        try { keys.Apply(options, () => {}, true); }
        catch (Exception e) { show = true; Report(e.Message); }
        UpdateMenu();
        StartUpdateChecks();
        if (show && !quiet) OpenSettings();
    }
    static void Validate(Options o)
    {
        if (o.Rate is < -50 or > 100 || o.Pitch is < -50 or > 50 || o.Volume is < 0 or > 100 ||
            string.IsNullOrWhiteSpace(o.Voice) || o.Rules == null || o.Read == Keys.None)
            throw new Exception("Проверьте параметры голоса и клавиши чтения.");
        o.Prepare("");
    }
    void SaveOptions(Options o,bool? startup)
    {
        Validate(o);
        keys.Apply(o, () => {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FileName + ".tmp", JsonSerializer.Serialize(o));
            Startup.Commit(startup, () => File.Move(FileName + ".tmp", FileName, true));
            options = o;
        });
        UpdateMenu();
    }
    void ToggleHotkeys()
    {
        try { SaveOptions(options with { HotkeysEnabled=!options.HotkeysEnabled },null); }
        catch(Exception ex) { MessageBox.Show(ex.Message,"TellMeFast"); }
    }
    void UpdateMenu()
    {
        menu.Items.Clear();
        string Label(Keys key,bool twice) => !options.HotkeysEnabled || key==Keys.None ? "" :
            (twice ? "2× " : "")+Settings.KeyText(key);
        menu.Items.Add(new ToolStripMenuItem("Читать буфер", null, (_, _) => Speak(options)) { ShortcutKeyDisplayString = Label(options.Read,options.DoubleRead) });
        menu.Items.Add(new ToolStripMenuItem("Остановить", null, (_, _) => Cancel()) { ShortcutKeyDisplayString = Label(options.Stop,options.DoubleStop) });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Обрабатывать горячие клавиши",null,(_,_)=>ToggleHotkeys()) { Checked=options.HotkeysEnabled });
        menu.Items.Add("История…", null, (_, _) => OpenSettings(3));
        menu.Items.Add("Настройки…" , null, (_, _) => OpenSettings());
        menu.Items.Add("О программе…", null, (_, _) => OpenSettings(5));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(updateItem);
        menu.Items.Add(checkItem);
        menu.Items.Add(autoItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Выход", null, (_, _) => ExitThread());
    }
    void OpenSettings(int page=0)
    {
        if(updating) { updateDialog?.Activate(); return; }
        if (window is null || !window.IsLoaded)
        {
            window = new Settings(options, (o, startup) => {
                SaveOptions(o with { HotkeysEnabled=options.HotkeysEnabled },startup);
                ShowPlayer(o);
            }, o => Speak(o, sample: "Привет! Так звучит мой голос. TellMeFast читает текст из буфера обмена."), Cancel, history,
                item => Speak(item.VoiceSettings(options.Volume) with { Theme=options.Theme, ShowWidget=options.ShowWidget }, replay:item));
            window.UpdateRequested+=()=>{
                if (available==null) CheckLatest(true,true);
                else InstallUpdate();
            };
            RefreshUpdateItems();
            System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(window);
            window.Show();
        }
        window.SelectPage(page);
        window.WindowState = System.Windows.WindowState.Normal;
        window.Activate();
    }
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    static async Task<string> ClipboardText(bool copy, Keys shortcut, CancellationToken ct)
    {
        if (copy)
        {
            var target = GetForegroundWindow();
            int[] release = [16,17,18,(int)(shortcut & Keys.KeyCode)];
            for (int i = 0; release.Any(k => GetAsyncKeyState(k) < 0); i++)
            {
                if (i >= 150) throw new Exception("Отпустите горячие клавиши и попробуйте снова.");
                await Task.Delay(20, ct);
            }
            if (target == IntPtr.Zero || target != GetForegroundWindow()) throw new Exception("Активное окно изменилось.");
            uint before = GetClipboardSequenceNumber();
            SendKeys.SendWait("^c");
            for (int i = 0; before == GetClipboardSequenceNumber(); i++)
            {
                if (i >= 60) throw new Exception("Не удалось скопировать выделение. Скопируйте текст вручную.");
                await Task.Delay(25, ct);
            }
        }
        for (int i = 0; i < 10; i++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var value = Clipboard.GetText();
                if (value.Length > 0) return value;
            }
            catch (ExternalException) when (i < 9) {}
            await Task.Delay(30, ct);
        }
        throw new Exception("В буфере обмена нет текста.");
    }
    void ShowPlayer(Options o)
    {
        player?.Close();
        player=null;
        if (playback==null) return;
        if (!o.ShowWidget)
        {
            if (playback.State.Paused) Cancel();
            return;
        }
        player=new Player(playback,o.Theme,Cancel);
        player.Show();
    }
    void Cancel()
    {
        var old = active;
        active = null;
        old?.Cancel();
        playback=null;
        player?.Close();
        player=null;
        icon.Text = "TellMeFast";
    }
    async void Speak(Options o, bool copy = false, string? sample = null, Recent? replay=null)
    {
        Cancel();
        window?.ShowStatus("");
        using var current = new CancellationTokenSource();
        active = current;
        icon.Text = "TellMeFast • Чтение";
        try
        {
            var raw = replay?.Text ?? sample ?? await ClipboardText(copy, o.Selection, current.Token);
            current.Token.ThrowIfCancellationRequested();
            var text = replay?.Text ?? o.Prepare(raw);
            if (text.Length == 0) throw new Exception("После применения правил текст пуст.");
            var entry = replay ?? new Recent(text, o.Voice, o.Rate, o.Pitch, DateTimeOffset.Now);
            var ui = SynchronizationContext.Current!;
            void Started()
            {
                if (sample != null || replay != null) return;
                ui.Post(_ => {
                    if (exiting) return;
                    history.Add(entry);
                    if (history.Warning != null) window?.ShowStatus(history.Warning);
                },null);
            }
            var session=new Playback(text,o.Rate);
            playback=session;
            ShowPlayer(o);
            await Task.Run(() => session.Run(o,current.Token,Started,entry.Cache), current.Token);
        }
        catch (Exception e)
        {
            if (active == current && !exiting)
            {
                var msg = Speech.Describe(e);
                icon.ShowBalloonTip(5000, "TellMeFast", msg, ToolTipIcon.Warning);
                window?.ShowStatus(msg);
            }
        }
        finally { if (active == current) Cancel(); }
    }
    protected override void ExitThreadCore()
    {
        exiting = true;
        StopUpdateChecks();
        Cancel();
        keys.Dispose();
        window?.Close();
        icon.Visible = false;
        icon.Dispose();
        menu.Dispose();
        base.ExitThreadCore();
    }
}
