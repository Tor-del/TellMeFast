using System.Windows;

partial class UpdateDialog : Window
{
    bool finished;
    CancellationTokenSource? download;

    internal UpdateDialog(Version version, ThemeMode mode)
    {
        InitializeComponent();
        var appearance=new Appearance(this);
        appearance.Set(mode);
        Versions.Text=$"TellMeFast   {Release.Current}  →  {version}";
        Closed+=(_,_)=>appearance.Dispose();
        Closing+=(_,e)=>{
            if(finished) return;
            e.Cancel=true;
            RequestCancel();
        };
        MouseLeftButtonDown+=(_,e)=>{ if(e.LeftButton==System.Windows.Input.MouseButtonState.Pressed) DragMove(); };
    }

    void CancelDownload(object sender,RoutedEventArgs e)=>RequestCancel();
    void RequestCancel()
    {
        if(download==null || !Abort.IsEnabled) return;
        Abort.IsEnabled=false;
        Stage.Text="Отмена загрузки…";
        download.Cancel();
    }

    internal void Report(int percent,long size)
    {
        if(finished || download?.IsCancellationRequested==true) return;
        Bar.Value=percent;
        Percent.Text=$"{percent}%";
        Stage.Text="Загрузка обновления";
        Detail.Text=$"С GitHub Releases · {size/1048576d:F1} МБ";
        if(percent==100) Busy("Проверка обновления","Проверяем SHA-256 и готовим файлы к установке.");
    }

    internal void Busy(string title,string detail)
    {
        Stage.Text=title;
        Detail.Text=detail;
        Percent.Text="";
        Bar.IsIndeterminate=true;
        Abort.IsEnabled=false;
        Abort.Visibility=Visibility.Collapsed;
    }

    // Both the tray process and the installer worker run an STA message loop
    // here. Close only once the operation has completed or acknowledged cancel.
    internal void Run(Func<Task> operation)
    {
        Exception? error=null;
        async void Start(object sender,RoutedEventArgs args)
        {
            Loaded-=Start;
            try { await Task.Yield(); await operation(); }
            catch(Exception ex) { error=ex; }
            finally { finished=true; Close(); }
        }
        Loaded+=Start;
        ShowDialog();
        if(error!=null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }

    internal bool Download(Release release,ThemeMode mode,CancellationToken lifetime)
    {
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        download=cancel;
        Report(0,release.Size);
        try
        {
            Run(()=>UpdateInstaller.Prepare(release,new Progress<int>(p=>Report(p,release.Size)),cancel.Token,mode));
            return true;
        }
        catch(OperationCanceledException) when(cancel.IsCancellationRequested) { return false; }
        finally { download=null; }
    }
}
