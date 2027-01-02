using System.Windows.Media;
using System.Windows.Media.Imaging;
using ScreenReader.Edge;
using System.Security.Cryptography;
using System.IO.Compression;
using System.Text.Json;

static class Checks
{
#if CI_UPDATE_TEST
    // Compiled only in the throwaway old version on the hosted Windows runner.
    public static void UpgradeFixture(string package, Version version)
    {
        Ui.Apply("en");
        try
        {
            var dir=Directory.CreateDirectory(Path.Combine(UpdateInstaller.Root,Guid.NewGuid().ToString("N")));
            var file=Path.Combine(dir.FullName,package.EndsWith(".zip") ? "Portable.zip" : "Setup.exe");
            File.Copy(package,file);
            using var input=File.OpenRead(file);
            string hash=Convert.ToHexString(SHA256.HashData(input));
            UpdateInstaller.Handoff(dir.FullName,version,hash,default).GetAwaiter().GetResult();
        }
        catch(Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode=1; }
    }
#endif
    static void Check(bool ok) { if(!ok) throw new Exception("Test failed"); }
    static void CheckUpdates()
    {
        var old = new Version(1,9,0);
        var next = new Version(1,10,0);
        byte[] bytes = "example"u8.ToArray();
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        string Metadata(bool preview=false, bool draft=false)
        {
            var assets=new[] {"Setup-x64.exe","Portable-x64.zip"}.Select(suffix=>{
                var name=$"TellMeFast-{next}-{suffix}";
                return new {name,size=bytes.Length,digest="sha256:"+hash.ToLowerInvariant(),
                    browser_download_url=$"https://github.com/Tor-del/TellMeFast/releases/download/v{next}/{name}"};
            });
            return JsonSerializer.Serialize(new {tag_name="v"+next,prerelease=preview,draft,assets});
        }
        static void Reject(Action action)
        {
            try { action(); } catch(InvalidDataException) { return; }
            throw new Exception("Unsafe update accepted");
        }
        var data=Metadata();
        Check(Release.Parse(data,next,true)==null && Release.Parse(data,new Version(2,0,0),true)==null);
        Check(Release.Parse(Metadata(true),old,true)==null && Release.Parse(Metadata(draft:true),old,true)==null);
        var release=Release.Parse(data,old,false)!;
        Check(release.Version==next && release.Url.AbsolutePath.EndsWith("Portable-x64.zip"));
        Check(Release.Parse(data,old,true)!.Url.AbsolutePath.EndsWith("Setup-x64.exe"));
        Reject(()=>Release.Parse(data.Replace("github.com","other.invalid"),old,true));
        Reject(()=>Release.Parse(data.Replace("sha256:",""),old,true));
        Check(Release.AllowedRedirect(new Uri("https://release-assets.githubusercontent.com/file")));
        Check(!Release.AllowedRedirect(new Uri("https://github.com.invalid/")));
        Check(!Release.AllowedRedirect(new Uri("http://github.com/")));
        void Copy(byte[] payload) => release.CopyVerified(new MemoryStream(payload),Stream.Null,null,default).GetAwaiter().GetResult();
        Copy(bytes);
        Reject(()=>Copy(bytes[1..]));
        Reject(()=>Copy([..bytes,0]));
        Reject(()=>Copy("damaged"u8.ToArray()));
        using var buffer=new MemoryStream();
        using(var archive=new ZipArchive(buffer,ZipArchiveMode.Create,true))
        {
            archive.CreateEntry("../not-an-app");
            using var file=archive.CreateEntry("TellMeFast.exe").Open();
            file.Write(bytes);
        }
        var temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            buffer.Position=0;
            UpdateInstaller.Extract(buffer,temp);
            Check(File.ReadAllBytes(temp).SequenceEqual(bytes));
        }
        finally { File.Delete(temp); }
        var start=UpdateInstaller.SetupCommand("Setup.exe",@"C:\Example Path");
        Check(start.ArgumentList.Contains(@"/DIR=C:\Example Path") && start.ArgumentList.Contains("/NORESTART"));
        Check(start.ArgumentList.Contains("/LANG=russian"));
        Console.WriteLine("Release selection, redirects, SHA-256, portable extraction and setup arguments OK");
    }
    static void CheckShortcuts()
    {
        Check(Shortcuts.Allowed(Keys.PageDown) && Shortcuts.Allowed(Keys.PageUp));
        Check(Shortcuts.Allowed(Keys.CapsLock) && Shortcuts.Allowed(Keys.CapsLock,true));
        Check(Shortcuts.Label(Keys.Capital)=="Caps Lock" && Shortcuts.Label(Keys.Control|Keys.CapsLock)=="Ctrl+Caps Lock");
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
        Check(Shortcuts.Allowed(Keys.Oemtilde,true) && !Shortcuts.Allowed(Keys.Oemtilde));
        Check(Shortcuts.Label(Keys.Oemtilde)=="~ / Ё");
        var taps=new DoubleTap();
        Check(!taps.Tap(Keys.F6,100,1) && taps.Tap(Keys.F6,500,1));
        Check(!taps.Tap(Keys.F6,550,1) && !taps.Tap(Keys.F6,951,1));
        Check(!taps.Tap(Keys.F6,990,2) && !taps.Tap(Keys.XButton1,1010,2));
        Check(taps.Tap(Keys.XButton1,1210,2));
        Check(!taps.Tap(Keys.F6,uint.MaxValue-10,1) && taps.Tap(Keys.F6,20,1));
        var defaults=JsonSerializer.Deserialize<Options>("{}")!;
        Check(defaults.HotkeysEnabled && defaults.CleanMarkdown && !defaults.Doubles().Any(x=>x));
        var saved=new Options(Read:Keys.Oemtilde,Selection:Keys.Control|Keys.XButton1,Stop:Keys.MButton,
            DoubleRead:true,DoubleStop:true,HotkeysEnabled:false,CleanMarkdown:false);
        Check(System.Text.Json.JsonSerializer.Deserialize<Options>(System.Text.Json.JsonSerializer.Serialize(saved))==saved);
        Console.WriteLine("Keyboard and mouse mappings OK");
    }
    sealed class ExportProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int percent)=>report(percent);
    }

    static void CheckHistoryExport(Options options)
    {
        const string raw="  ## **SQL**\r\n\r\nhttps://example.com  ";
        var entry=Recent.FromInput(raw,options);
        var restored=JsonSerializer.Deserialize<Recent>(JsonSerializer.Serialize(entry))!;
        Check(restored.Text=="эс кью эл" && restored.CopyText==raw);
        var legacy=JsonSerializer.Deserialize<Recent>(JsonSerializer.Serialize(new {
            entry.Text,entry.Voice,entry.Rate,entry.Pitch,entry.When
        }))!;
        Check(legacy.OriginalText==null && legacy.CopyText==entry.Text && legacy.CopyHint==Ui.CopyProcessed);

        var longEntry=Recent.FromInput(new string('a',1000),options);
        Check(Speech.Parts(longEntry.Text).Count()==2);
        // Two MPEG-2 Layer III frames at 24 kHz, 48 kbps, with distinct padding data.
        byte[] first=new byte[144];
        first[0]=0xff; first[1]=0xf3; first[2]=0x64; first[3]=0xc0;
        byte[] second=first.ToArray();
        second[^1]=1;
        longEntry.Cache.Add(1,second);
        longEntry.Cache.Add(0,first);
        var dir=Directory.CreateTempSubdirectory("TellMeFast-");
        var path=Path.Combine(dir.FullName,"test.mp3");
        try
        {
            File.WriteAllText(path,"previous");
            using var cancel=new CancellationTokenSource();
            try
            {
                AudioExport.Save(longEntry,path,new ExportProgress(_=>cancel.Cancel()),cancel.Token).GetAwaiter().GetResult();
                throw new Exception("Export ignored cancellation");
            }
            catch(OperationCanceledException) when(cancel.IsCancellationRequested) { }
            Check(File.ReadAllText(path)=="previous" && dir.GetFiles().Length==1);
            using(File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None))
            {
                try
                {
                    AudioExport.Save(longEntry,path,new ExportProgress(_=>{}),default).GetAwaiter().GetResult();
                    throw new Exception("Export replaced a locked file");
                }
                catch(Exception e) when(e is IOException or UnauthorizedAccessException) { }
            }
            Check(File.ReadAllText(path)=="previous" && dir.GetFiles().Length==1);
            var progress=new List<int>();
            AudioExport.Save(longEntry,path,new ExportProgress(progress.Add),default).GetAwaiter().GetResult();
            Check(progress.SequenceEqual([50,100]) && File.ReadAllBytes(path).SequenceEqual(first.Concat(second)));
            using var stream=File.OpenRead(path);
            Check(NAudio.Wave.Mp3Frame.LoadFromStream(stream).SampleRate==24000);
            Check(NAudio.Wave.Mp3Frame.LoadFromStream(stream).RawData.SequenceEqual(second));
        }
        finally { File.Delete(path); dir.Delete(); }
        Console.WriteLine("Original text, legacy history, MP3 ordering and cancellation OK");
    }

    public static void Run(string[] args)
    {
        try
        {
            CheckShortcuts();
            Check(Ui.Resolve(null,"english","ru")=="en" && Ui.Resolve(null,"russian","en")=="ru");
            Check(Ui.Resolve("ru","english","en")=="ru" && Ui.Resolve("en","russian","ru")=="en");
            Check(Ui.Resolve(null,null,"ru")=="ru" && Ui.Resolve(null,null,"de")=="en");
            CheckUpdates();
            var legacy=JsonSerializer.Deserialize<Options>("{}")!;
            Check(legacy.ShowWidget && legacy.Theme==ThemeMode.System);
            var dark=legacy with { Theme=ThemeMode.Dark, ShowWidget=false };
            Check(JsonSerializer.Deserialize<Options>(JsonSerializer.Serialize(dark))==dark);
            var session=new Playback(new string('a',1000),0);
            Check(session.State.Estimated && session.State.Loading);
            session.Measure(0,30);
            session.Measure(1,40);
            session.Seek(46);
            Check(session.State.Position==46 && !session.State.Estimated && session.State.Duration==70);
            session.TogglePause();
            session.Seek(-5);
            Check(session.State.Paused && session.State.Position==0);
            session.Seek(100);
            Check(session.State.Position>69 && session.State.Position<=70);
            Console.WriteLine("Theme migration, playback pause and cross-chunk seeking OK");
            var o=new Options(SkipLinks:true,Rules:"SQL => эс кью эл\r\n[1] =>");
            Check(o.Prepare("## **SQL** ###")=="эс кью эл");
            Check(o.Prepare("> - *Пример* [ссылки](https://example.com/a_(b))")=="Пример ссылки");
            Check(o.Prepare("![Фото](img.png) и ~~текст~~")=="Фото и текст");
            Check(o.Prepare("C# #тег #123 и `List<T>`")=="C# #тег #123 и List<T>");
            Check(o.Prepare("~~~python\n# комментарий\n~~~")=="# комментарий");
            Check((o with { CleanMarkdown=false }).Prepare("## **текст**")=="## **текст**");
            Console.WriteLine("Markdown speech and literal mode OK");
            Check(o.Prepare(" SQL[1] https://example.com ")=="эс кью эл");
            var sample=new string('я',419)+"🎧"+new string('a',2500)+"< & >";
            Check(string.Concat(Speech.Parts(sample))==sample);
            Check(EdgeSpeechClient.ParseAudioFrame("\0\nPath:audioABC"u8).SequenceEqual("ABC"u8.ToArray()));
            Check(EdgeSpeechClient.ToServiceVoiceName(o.Voice).Contains("SvetlanaNeural"));
            Console.WriteLine("Rules, chunks, ScreenReader.Edge OK");
            CheckHistoryExport(o);
            var history=new RecentHistory(Path.GetFullPath("obj/test-history.dat"));
            if(args.Contains("ui"))
            {
                ApplicationConfiguration.Initialize();
                Recent? repeated=null;
                for(int n=0;n<21;n++)
                    history.Add(Recent.FromInput(n%2==0 ? "Это **пример** текста, который можно снова прослушать с начала, даже если чтение прервалось." : "Сообщение "+n, o with { Rate=n }));
                Check(history.Items.Count==20 && history.Items[0].Rate==20);
                var testOptions=o with { Read=Keys.PageDown, Selection=Keys.Control|Keys.XButton1, Stop=Keys.MButton, DoubleRead=true };
                var f=new Settings(testOptions,(_,_)=>{},_=>{},()=>{},history,r=>repeated=r);
                System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(f);
                f.Show();
                var matte=Glass.Surface;
                var pixel=new byte[4];
                byte Alpha(int x,int y)
                {
                    matte.CopyPixels(new System.Windows.Int32Rect(x*2,y*2,1,1),pixel,4,0);
                    return pixel[3];
                }
                Check(Alpha(0,0)==0 && Alpha(10,250)<Alpha(100,250));
                Check(Alpha(100,250) is >180 and <255 && Alpha(500,250) is >205 and <255);
                Console.WriteLine("Glass transparency and panel opacity OK");
                void Click(System.Windows.Controls.Button b) => b.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                for(int i=0;i<12;i++)
                {
                    if(i==0) Click(f.Theme1);
                    if(i==6) Click(f.Theme2);
                    f.SelectPage(i%6);
                    f.UpdateLayout();
                    if(i%6==2)
                        Check(ReferenceEquals(((System.Windows.Controls.Border)f.Rules.Parent).Background,f.Resources["Inset"]));
                    var img=new RenderTargetBitmap(870,578,96,96,PixelFormats.Pbgra32);
                    img.Render(f.Frame);
                    if (i==0 && args.Contains("contrast"))
                    {
                        var scene=new DrawingVisual();
                        using (var context=scene.RenderOpen())
                        {
                            var rect=new System.Windows.Rect(0,0,870,578);
                            context.DrawRectangle(System.Windows.Media.Brushes.Black,null,rect);
                            context.DrawImage(img,rect);
                        }
                        img=new RenderTargetBitmap(870,578,96,96,PixelFormats.Pbgra32);
                        img.Render(scene);
                    }
                    var enc=new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(img));
                    using var file=File.Create($"obj/ui{i}.png");
                    enc.Save(file);
                }
                Check(f.CleanMarkdown.IsChecked==true);
                Check(f.Twice0.IsChecked==true && f.Twice1.IsChecked==false && f.Twice2.IsChecked==false);
                Check(f.VersionLabel.Text.Contains(Release.Current.ToString()));
                bool checkRequested=false;
                f.UpdateRequested+=()=>checkRequested=true;
                Click(f.UpdateButton);
                Check(checkRequested);
                f.SetUpdateState("Проверка…",null,true);
                Check(!f.UpdateButton.IsEnabled);
                f.SelectPage(3);
                f.UpdateLayout();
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
                var copyButton=actions.Single(b=>b.ToolTip?.ToString()==Ui.CopyOriginal);
                var exportButton=actions.Single(b=>b.ToolTip?.ToString()==Ui.SaveAudio);
                Check(copyButton.IsEnabled && exportButton.IsEnabled);
                f.Clear.IsEnabled=false;
                Check(!exportButton.IsEnabled);
                f.Clear.IsEnabled=true;
                if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")=="true")
                {
                    Click(copyButton);
                    Check(Clipboard.GetText()==first.OriginalText && first.OriginalText!=first.Text);
                }
                var click=new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent);
                actions.Single(b=>b.ToolTip?.ToString()=="Слушать с начала").RaiseEvent(click);
                Check(repeated==first);
                actions.Single(b=>b.ToolTip?.ToString()=="Удалить").RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Check(history.Items.Count==19);
                foreach(var mode in new[]{ThemeMode.Light,ThemeMode.Dark})
                {
                    var dialog=new UpdateDialog(new Version(2,0,0),mode);
                    if(mode==ThemeMode.Dark) dialog.Owner=f;
                    dialog.Report(37,41943040);
                    dialog.Run(async ()=>{
                        await Task.Yield();
                        Check(dialog.IsVisible && dialog.Bar.Value==37 && dialog.Percent.Text=="37%");
                        dialog.UpdateLayout();
                        var img=new RenderTargetBitmap(452,260,96,96,PixelFormats.Pbgra32);
                        img.Render(dialog);
                        var png=new PngBitmapEncoder();
                        png.Frames.Add(BitmapFrame.Create(img));
                        using var output=File.Create($"obj/update{mode}.png");
                        png.Save(output);
                        dialog.Report(100,41943040);
                        Check(dialog.Bar.IsIndeterminate && !dialog.Abort.IsEnabled);
                        dialog.Close();
                        Check(dialog.IsVisible);
                    });
                    Check(!dialog.IsVisible);
                }
                Console.WriteLine("Modal update progress with and without settings owner OK");
                f.Close();
                Ui.Apply("en");
                Options? savedLanguage=null;
                var english=new Settings(testOptions, (saved,_)=>savedLanguage=saved,_=>{},()=>{},history,_=>{});
                english.Show();
                Check(english.Languages.SelectedIndex==1 && english.Save.Content.ToString()=="Save");
                Check(english.CleanMarkdown.Content.ToString()=="Read Markdown without formatting");
                Check(english.Shortcut1.Content.ToString()=="Ctrl+Mouse 4" && Ui.EnableKeys=="Enable hotkeys");
                for(int page=0;page<6;page++)
                {
                    english.SelectPage(page);
                    english.UpdateLayout();
                    var image=new RenderTargetBitmap(870,578,96,96,PixelFormats.Pbgra32);
                    image.Render(english.Frame);
                    var png=new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(image));
                    using var output=File.Create($"obj/en{page}.png");
                    png.Save(output);
                }
                english.Languages.SelectedIndex=0;
                Click(english.Save);
                Check(savedLanguage?.UiLanguage=="ru" && savedLanguage.Voice==testOptions.Voice);
                Ui.Apply("ru");
                Console.WriteLine("Installer defaults, English interface and language selection OK");
                bool stopped=false;
                foreach(var mode in new[]{ThemeMode.Light,ThemeMode.Dark})
                {
                    session.Seek(12);
                    var player=new Player(session,mode,()=>stopped=true);
                    player.Show();
                    player.UpdateLayout();
                    var bitmap=new RenderTargetBitmap(378,155,96,96,PixelFormats.Pbgra32);
                    bitmap.Render(player);
                    var encoder=new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var file=File.Create($"obj/player{mode}.png");
                    encoder.Save(file);
                    Check(player.Stage.Text=="Пауза");
                    Click(player.Pause);
                    Check(!session.State.Paused);
                    player.Timeline.Value=42;
                    Check(session.State.Position==42);
                    Click(player.Pause);
                    Click(Buttons(player).Single(b=>b.ToolTip?.ToString()=="Остановить"));
                    Check(stopped);
                    player.Close();
                }
                Console.WriteLine("Settings pages, update action and playback widget OK");
                Console.WriteLine("History limit, repeat and delete OK");
                if(history.Warning==null)
                {
                    var restored=new RecentHistory(Path.GetFullPath("obj/test-history.dat"));
                    Check(restored.Items.Count==19 && restored.Items[1].Text==history.Items[1].Text &&
                        restored.Items[1].OriginalText==history.Items[1].OriginalText);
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
                    hotkeys.Apply(bindings with { Read=Keys.CapsLock },()=>{});
                    var doubleKeys=bindings with { Read=Keys.Oemtilde, DoubleRead=true, Selection=Keys.PageDown, DoubleSelection=true, Stop=Keys.CapsLock, DoubleStop=true };
                    hotkeys.Apply(doubleKeys,()=>{});
                    hotkeys.Apply(doubleKeys with { HotkeysEnabled=false },()=>{});
                    using(var other=new Hotkeys())
                        other.Apply(bindings with { Selection=Keys.None, Stop=Keys.None },()=>{});
                    hotkeys.Apply(doubleKeys,()=>{});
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
                var entry=Recent.FromInput("Проверка.".PadRight(420)+"Проверка.",o with { CleanMarkdown=false });
                var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".mp3");
                try
                {
                    var first=Speech.Fetch("Проверка.",o,timeout.Token).GetAwaiter().GetResult();
                    entry.Cache.Add(0,first);
                    AudioExport.Save(entry,path,new ExportProgress(_=>{}),timeout.Token).GetAwaiter().GetResult();
                    Check(entry.Cache.Find(1) is { Length: >0 } second && File.ReadAllBytes(path).SequenceEqual(first.Concat(second)));
                    using var reader=new NAudio.Wave.Mp3FileReader(path);
                    Check(reader.TotalTime.TotalSeconds>0 && reader.WaveFormat.SampleRate==24000);
                    Console.WriteLine($"Edge TTS and partial-cache MP3 export OK ({reader.TotalTime.TotalSeconds:F2}s)");
                }
                finally { File.Delete(path); }
            }
        }
        catch(Exception e) { Console.WriteLine(e); Environment.ExitCode=1; }
    }
}

