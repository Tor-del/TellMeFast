using System.Windows.Media;
using System.Windows.Media.Imaging;
using ScreenReader.Edge;

static class Checks
{
    static void Check(bool ok) { if(!ok) throw new Exception("Test failed"); }
    static void CheckShortcuts()
    {
        Check(Shortcuts.Allowed(Keys.PageDown) && Shortcuts.Allowed(Keys.PageUp));
        Check(Shortcuts.Label(Keys.Next)=="Page Down" && Shortcuts.Label(Keys.Prior)=="Page Up");
        Check(Shortcuts.Allowed(Keys.Alt | Keys.Home) && Shortcuts.Allowed(Keys.F8));
        Check(!Shortcuts.Allowed(Keys.A) && !Shortcuts.Allowed(Keys.F12));
        Check(Shortcuts.Allowed(Keys.Control | Keys.Alt | Keys.R));
        Check(!Shortcuts.Allowed(Keys.LButton) && !Shortcuts.Allowed(Keys.RButton));
        Check(Shortcuts.Allowed(Keys.Shift | Keys.RButton) && Shortcuts.Allowed(Keys.Control | Keys.LButton));
        Check(Shortcuts.Allowed(Keys.MButton) && Shortcuts.Allowed(Keys.XButton1) && Shortcuts.Allowed(Keys.XButton2));
        Check(MouseShortcuts.Decode(0x20B, 1 << 16)==Keys.XButton1);
        Check(MouseShortcuts.Decode(0x20C, 2 << 16)==Keys.XButton2);
        Check(MouseShortcuts.Decode(0x207, 0)==Keys.MButton);
        Check(MouseShortcuts.Decode(0x20A, 120 << 16)==Keys.None);
        Check(Shortcuts.Button(System.Windows.Input.MouseButton.XButton2)==Keys.XButton2);
        var saved=new Options(Read:Keys.PageDown,Selection:Keys.Control|Keys.XButton1,Stop:Keys.MButton);
        Check(System.Text.Json.JsonSerializer.Deserialize<Options>(System.Text.Json.JsonSerializer.Serialize(saved))==saved);
        Console.WriteLine("Keyboard and mouse mappings OK");
    }
    public static void Run(string[] args)
    {
        try
        {
            CheckShortcuts();
            var o=new Options(SkipLinks:true,Rules:"SQL => эс кью эл\r\n[1] =>");
            Check(o.Prepare(" SQL[1] https://example.com ")=="эс кью эл");
            var sample=new string('я',419)+"🎧"+new string('a',2500)+"< & >";
            Check(string.Concat(Speech.Parts(sample))==sample);
            Check(EdgeSpeechClient.ParseAudioFrame("\0\nPath:audioABC"u8).SequenceEqual("ABC"u8.ToArray()));
            Check(EdgeSpeechClient.ToServiceVoiceName(o.Voice).Contains("SvetlanaNeural"));
            Console.WriteLine("Rules, chunks, ScreenReader.Edge OK");
            var history=new RecentHistory(Path.GetFullPath("obj/test-history.dat"));
            if(args.Contains("ui"))
            {
                ApplicationConfiguration.Initialize();
                Recent? repeated=null;
                for(int n=0;n<21;n++)
                    history.Add(new Recent(n%2==0 ? "Это пример текста, который можно снова прослушать с начала, даже если чтение прервалось." : "Сообщение "+n, o.Voice,n,0,DateTimeOffset.Now));
                Check(history.Items.Count==20 && history.Items[0].Rate==20);
                var testOptions=o with { Read=Keys.PageDown, Selection=Keys.Control|Keys.XButton1, Stop=Keys.MButton };
                var f=new Settings(testOptions,(_,_)=>{},_=>{},()=>{},history,r=>repeated=r);
                System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(f);
                f.Show();
                for(int i=0;i<4;i++)
                {
                    f.SelectPage(i);
                    f.UpdateLayout();
                    var img=new RenderTargetBitmap(870,578,96,96,PixelFormats.Pbgra32);
                    img.Render(f.Frame);
                    var enc=new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(img));
                    using var file=File.Create($"obj/ui{i}.png");
                    enc.Save(file);
                }
                Check(f.Voices.Text==o.Voice);
                Check((string)f.Shortcut0.Content=="Page Down" && (string)f.Shortcut1.Content=="Ctrl+Мышь 4" &&
                    (string)f.Shortcut2.Content=="Мышь 3");
                var first=history.Items[0];
                var row=f.Recents.ItemContainerGenerator.ContainerFromIndex(0);
                IEnumerable<System.Windows.Controls.Button> Buttons(System.Windows.DependencyObject root)
                {
                    for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                    {
                        var child=VisualTreeHelper.GetChild(root,i);
                        if(child is System.Windows.Controls.Button b) yield return b;
                        else foreach(var nested in Buttons(child)) yield return nested;
                    }
                }
                var actions=Buttons(row).ToArray();
                var click=new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent);
                actions.Single(b=>b.ToolTip?.ToString()=="Слушать с начала").RaiseEvent(click);
                Check(repeated==first);
                actions.Single(b=>b.ToolTip?.ToString()=="Удалить").RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Check(history.Items.Count==19);
                f.Close();
                Console.WriteLine("History limit, repeat and delete OK");
                if(history.Warning==null)
                {
                    var restored=new RecentHistory(Path.GetFullPath("obj/test-history.dat"));
                    Check(restored.Items.Count==19 && restored.Items[0].Text==history.Items[0].Text);
                    Console.WriteLine("DPAPI persistence OK");
                }
                else Console.WriteLine("DPAPI unavailable");
                history.Remove(null);
                Check(!File.Exists("obj/test-history.dat"));
                Console.WriteLine("WPF OK");
            }
            if(args.Contains("quiet"))
            {
                if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS")=="true")
                {
                    // The Windows runner provides an isolated desktop for global registrations.
                    using var hotkeys = new Hotkeys();
                    var bindings = new Options(Read:Keys.PageDown, Selection:Keys.XButton1, Stop:Keys.MButton);
                    hotkeys.Apply(bindings, () => {});
                    hotkeys.Apply(bindings with { Read=Keys.PageUp, Selection=Keys.None, Stop=Keys.None }, () => {});
                    Console.WriteLine("Global keyboard registration and mouse hook lifecycle OK");
                }
                using var tray=new Tray(true);
                Application.DoEvents();
                Check(Application.OpenForms.Count==0);
                tray.ExitThread();
                Console.WriteLine("Tray OK");
            }
            if(args.Contains("network"))
            {
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(45));
                Console.WriteLine(Speech.Fetch("Проверка.",o,timeout.Token).GetAwaiter().GetResult().Length);
            }
        }
        catch(Exception e) { Console.WriteLine(e); Environment.ExitCode=1; }
    }
}

