using System.Windows.Media;
using System.Windows.Media.Imaging;
using ScreenReader.Edge;

static class Checks
{
    static void Check(bool ok) { if(!ok) throw new Exception("Test failed"); }
    public static void Run(string[] args)
    {
        try
        {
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
                var f=new Settings(o,(_,_)=>{},_=>{},()=>{},history,r=>repeated=r);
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

