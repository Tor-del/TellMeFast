using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Button=System.Windows.Controls.Button;
using Brushes=System.Windows.Media.Brushes;
using MouseEventArgs=System.Windows.Input.MouseEventArgs;

partial class Settings : Window
{
    readonly Action<Options,bool?> save;
    readonly Action<Options> preview;
    readonly Action stop;
    readonly RecentHistory history;
    readonly Action<Recent> replay;
    readonly Keys[] keys;
    readonly Button[] inputs,nav,themes;
    readonly System.Windows.Controls.CheckBox[] twice;
    readonly Appearance appearance;
    int page;
    internal event Action? UpdateRequested;
    readonly FrameworkElement[] pages;
    int capture=-1;
    bool? startupChange;
    CancellationTokenSource? export;
    public bool Capturing => capture>=0 && IsActive;
    public static string KeyText(Keys k) => Shortcuts.Label(k);
    public void ShowStatus(string message, bool success=false)
    {
        Status.Text=message;
        Status.ToolTip=string.IsNullOrEmpty(message)?null:message;
        Status.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty,success?"Ink":"Warning");
    }

    internal Settings(Options o, Action<Options,bool?> save, Action<Options> preview, Action stop, RecentHistory history, Action<Recent> replay)
    {
        this.save=save; this.preview=preview; this.stop=stop; this.history=history; this.replay=replay;
        InitializeComponent();
        appearance=new Appearance(this);
        var area=SystemParameters.WorkArea;
        double scale=Math.Min(1,Math.Min(area.Width/Width,area.Height/Height));
        Width*=scale; Height*=scale;
        nav=[Nav0,Nav1,Nav2,Nav3,Nav4,Nav5];
        themes=[Theme0,Theme1,Theme2];
        pages=[VoicePage,KeysPage,RulesPage,HistoryPage,InterfacePage,AboutPage];
        Languages.ItemsSource=new[]{"Русский","English"};
        Languages.SelectedIndex=Ui.Language=="en"?1:0;
        ShowWidget.IsChecked=o.ShowWidget;
        VersionLabel.Text=Ui.VersionLabel(Release.Current);
        SetUpdateState(Ui.UpdateSource,null,false);
        appearance.Changed+=ApplyTheme;
        appearance.Set(o.Theme);
        ConfigureGlass();
        keys=o.Shortcuts();
        inputs=[Shortcut0,Shortcut1,Shortcut2];
        twice=[Twice0,Twice1,Twice2];
        var modes=o.Doubles();
        for(int i=0;i<3;i++)
        {
            inputs[i].Content=KeyText(keys[i]);
            twice[i].IsChecked=modes[i];
            twice[i].IsEnabled=keys[i]!=Keys.None;
        }
        PreviewKeyDown+=KeyDownCapture;
        PreviewMouseDown+=MouseDownCapture;
        Deactivated+=(_,_)=>{ if(capture>=0) EndCapture(); };
        Level0.Value=o.Rate; Level1.Value=o.Pitch; Level2.Value=o.Volume;
        Rules.Text=o.Rules; Skip.IsChecked=o.SkipLinks;
        CleanMarkdown.IsChecked=o.CleanMarkdown;
        SetVoices([o.Voice,"ru-RU-SvetlanaNeural","ru-RU-DmitryNeural","en-US-AriaNeural","en-US-GuyNeural"],o.Voice);
        try { AutoStart.IsChecked=Startup.Enabled(); if(AutoStart.IsChecked==true) startupChange=true; }
        catch(Exception) { AutoStart.IsEnabled=false; ShowStatus(Ui.StartupError); }
        AutoStart.Click+=(_,_)=>startupChange=AutoStart.IsChecked;
        Recents.ItemsSource=history.Items;
        history.Items.CollectionChanged+=HistoryChanged;
        Closed+=(_,_)=>{ export?.Cancel(); history.Items.CollectionChanged-=HistoryChanged; appearance.Dispose(); };
        RefreshHistory();
        SelectPage(0);
    }

    void ChooseTheme(object sender,RoutedEventArgs e) =>
        appearance.Set((ThemeMode)int.Parse((string)((Button)sender).Tag));

    void ApplyTheme()
    {
        Artwork.Source=Glass.For(appearance.Dark);
        Backing.Background=SystemParameters.HighContrast ? (appearance.Dark ? Brushes.Black : Brushes.White) : Brushes.Transparent;
        for(int i=0;i<themes.Length;i++) Highlight(themes[i], i==(int)appearance.Mode);
        SelectPage(page);
    }
    void Highlight(Button button, bool selected)
    {
        button.Background=selected?(System.Windows.Media.Brush)Resources["Selection"]:Brushes.Transparent;
        button.Foreground=(System.Windows.Media.Brush)Resources[selected?"SelectedInk":"Ink"];
        button.BorderBrush=selected?(System.Windows.Media.Brush)Resources["Rim"]:Brushes.Transparent;
    }
    void RequestUpdate(object sender,RoutedEventArgs e)=>UpdateRequested?.Invoke();
    internal void SetUpdateState(string message, Version? next, bool busy)
    {
        UpdateStatus.Text=message;
        UpdateStatus.ToolTip=message;
        UpdateButton.Content=next==null ? Ui.CheckUpdates : Ui.UpdateTo(next);
        UpdateButton.IsEnabled=!busy;
    }

    void ConfigureGlass()
    {
        if (SystemParameters.HighContrast)
        {
            
            return;
        }
        if (!SystemParameters.ClientAreaAnimation) return;

        // Move only the specular reflection. The refracted base stays cached.
        var highlight = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            RadiusX = 230, RadiusY = 165,
            GradientStops =
            {
                new GradientStop(System.Windows.Media.Color.FromArgb(76,255,255,255),0),
                new GradientStop(System.Windows.Media.Color.FromArgb(29,244,251,255),.48),
                new GradientStop(System.Windows.Media.Color.FromArgb(0,255,255,255),1)
            }
        };
        Reflection.Background=highlight;
        Reflection.Opacity=0;
        var rim = new RadialGradientBrush(Colors.White,System.Windows.Media.Color.FromArgb(0,255,255,255))
        {
            MappingMode = BrushMappingMode.Absolute, RadiusX=165, RadiusY=165
        };
        var right = rim.Clone();
        LeftRim.BorderBrush=rim;
        RightRim.BorderBrush=right;
        EdgeLight.Opacity=0;
        Frame.MouseMove+=(_,e)=>{
            var point=e.GetPosition(Reflection);
            if ((highlight.Center-point).LengthSquared<4 && Reflection.Opacity>0) return;
            highlight.Center=highlight.GradientOrigin=point;
            rim.Center=rim.GradientOrigin=e.GetPosition(LeftRim);
            right.Center=right.GradientOrigin=e.GetPosition(RightRim);
            EdgeLight.Opacity=appearance.Dark ? .19 : .55;
            Reflection.Opacity=appearance.Dark ? .10 : .28;
        };
        Frame.MouseLeave+=(_,_)=>EdgeLight.Opacity=Reflection.Opacity=0;
    }
    void HistoryChanged(object? sender,System.Collections.Specialized.NotifyCollectionChangedEventArgs e)=>RefreshHistory();
    void RefreshHistory()
    {
        Clear.IsEnabled=history.Items.Count!=0 && export==null;
        Empty.Visibility=history.Items.Count==0?Visibility.Visible:Visibility.Collapsed;
        Save.Visibility=export==null?Visibility.Visible:Visibility.Collapsed;
        CancelExport.Visibility=ExportProgress.Visibility=export==null?Visibility.Collapsed:Visibility.Visible;
    }
    void Drag(object sender, MouseButtonEventArgs e)
    {
        if(e.LeftButton==MouseButtonState.Pressed && e.OriginalSource is System.Windows.Controls.Image or System.Windows.Controls.TextBlock)
            DragMove();
    }
    void Navigate(object sender,RoutedEventArgs e)=>SelectPage(int.Parse((string)((Button)sender).Tag));
    public void SelectPage(int n)
    {
        string[] titles=[Ui.Voice,Ui.Hotkeys,Ui.ReadingRules,Ui.History,Ui.Interface,Ui.About];
        page=n;
        Heading.Text=titles[n];
        for(int i=0;i<pages.Length;i++)
        {
            pages[i].Visibility=i==n?Visibility.Visible:Visibility.Collapsed;
            Highlight(nav[i], i==n);
        }
        HistoryStop.Visibility=n==3?Visibility.Visible:Visibility.Collapsed;
        if(n==3 && history.Warning!=null) ShowStatus(history.Warning);
    }
    void Dismiss(object sender,RoutedEventArgs e)=>Close();
    void Preview(object sender,RoutedEventArgs e)=>preview(Current());
    void Stop(object sender,RoutedEventArgs e)=>stop();
    void Repeat(object sender,RoutedEventArgs e)=>replay((Recent)((Button)sender).DataContext);
    void CopyItem(object sender,RoutedEventArgs e)
    {
        var entry=(Recent)((Button)sender).DataContext;
        try
        {
            System.Windows.Forms.Clipboard.SetText(entry.CopyText);
            ShowStatus(entry.OriginalText==null ? Ui.ProcessedCopied : Ui.OriginalCopied,true);
        }
        catch(System.Runtime.InteropServices.ExternalException) { ShowStatus(Ui.CopyError); }
    }
    void CancelAudio(object sender,RoutedEventArgs e)=>export?.Cancel();
    async void SaveAudio(object sender,RoutedEventArgs e)
    {
        if(export!=null) return;
        var entry=(Recent)((Button)sender).DataContext;
        var dialog=new Microsoft.Win32.SaveFileDialog {
            Title=Ui.SaveAudio, Filter="MP3 (*.mp3)|*.mp3", DefaultExt=".mp3",
            FileName=$"TellMeFast {entry.When.ToLocalTime():yyyy-MM-dd HH-mm-ss}.mp3"
        };
        using var cancel=new CancellationTokenSource();
        try
        {
            if(dialog.ShowDialog(this)!=true) return;
            export=cancel;
            ShowStatus("");
            ExportProgress.Text=Ui.SavingAudio(0);
            RefreshHistory();
            var progress=new Progress<int>(p=>{
                if(export==cancel) ExportProgress.Text=Ui.SavingAudio(p);
            });
            string path=dialog.FileName;
            await Task.Run(()=>AudioExport.Save(entry,path,progress,cancel.Token));
            ShowStatus(Ui.AudioSaved,true);
        }
        catch(OperationCanceledException) when(cancel.IsCancellationRequested) { ShowStatus(""); }
        catch(Exception ex) { ShowStatus(Ui.AudioError+Speech.Describe(ex)); }
        finally
        {
            export=null;
            RefreshHistory();
        }
    }
    void RemoveItem(object sender,RoutedEventArgs e)
    {
        history.Remove((Recent)((Button)sender).DataContext);
        ShowStatus(history.Warning??"");
    }
    void ClearHistory(object sender,RoutedEventArgs e)
    {
        if(System.Windows.MessageBox.Show(this,Ui.ClearConfirm,"Tell Me Fast",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes) return;
        history.Remove(null);
        ShowStatus(history.Warning??"");
    }
    void Apply(object sender,RoutedEventArgs e)
    {
        try { save(Current(),startupChange); Close(); }
        catch(Exception ex) { ShowStatus(ex.Message); }
    }
    Options Current()=>new((string)Voices.SelectedItem,(int)Level0.Value,(int)Level1.Value,(int)Level2.Value,
        Skip.IsChecked==true,Rules.Text,keys[0],keys[1],keys[2],appearance.Mode,ShowWidget.IsChecked==true,
        Twice0.IsChecked==true,Twice1.IsChecked==true,Twice2.IsChecked==true,
        CleanMarkdown:CleanMarkdown.IsChecked==true,UiLanguage:Languages.SelectedIndex==1?"en":"ru");
    void SetVoices(string[] names,string selected)
    {
        Voices.ItemsSource=names.Append(selected).Distinct().ToArray();
        Voices.SelectedItem=selected;
    }
    async void LoadVoices(object sender,RoutedEventArgs e)
    {
        Refresh.IsEnabled=false;
        ShowStatus(Ui.LoadingVoices);
        try
        {
            var list=await Speech.Voices();
            SetVoices(list,(string)Voices.SelectedItem);
            ShowStatus(Ui.VoiceCount(list.Length));
            if(IsActive) Voices.IsDropDownOpen=true;
        }
        catch(Exception ex) { ShowStatus(Speech.Describe(ex)); }
        finally { Refresh.IsEnabled=true; }
    }
    void BindShortcut(object sender,RoutedEventArgs e)
    {
        var b=(Button)sender;
        b.Focus();
        capture=int.Parse((string)b.Tag);
        b.Content=Ui.Capture;
        ShowStatus("");
    }
    void LostShortcut(object sender,KeyboardFocusChangedEventArgs e) { if(capture>=0) EndCapture(); }
    static Keys WithModifiers(Keys k)
    {
        if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) k|=Keys.Control;
        if(Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) k|=Keys.Alt;
        if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) k|=Keys.Shift;
        return k;
    }
    void MouseDownCapture(object sender, MouseButtonEventArgs e)
    {
        if (!Capturing) return;
        Keys k=WithModifiers(Shortcuts.Button(e.ChangedButton));
        if (k==Keys.LButton)
        {
            EndCapture();
            return;
        }
        e.Handled=true;
        CaptureKey(k);
    }
    void KeyDownCapture(object sender,System.Windows.Input.KeyEventArgs e)
    {
        if(!Capturing) return;
        var key=e.Key==Key.System?e.SystemKey:e.Key;
        e.Handled=true;
        if(!e.IsRepeat) CaptureKey(WithModifiers((Keys)KeyInterop.VirtualKeyFromKey(key)));
    }
    void EndCapture()
    {
        inputs[capture].Content = KeyText(keys[capture]);
        capture = -1;
    }
    public void CaptureKey(Keys key)
    {
        if (!Capturing) return;
        var code = key & Keys.KeyCode;
        if (code is Keys.LControlKey or Keys.RControlKey or Keys.LShiftKey or Keys.RShiftKey or Keys.LMenu or Keys.RMenu or Keys.ControlKey or Keys.ShiftKey or Keys.Menu) return;
        if (code == Keys.Escape) { EndCapture(); return; }
        if (key == Keys.Delete && capture != 0)
        {
            keys[capture] = Keys.None;
            twice[capture].IsChecked=false;
        }
        else if ((key & ~Keys.Shift)==Keys.Oemtilde)
        {
            keys[capture]=key;
            twice[capture].IsChecked=true;
        }
        else if (Shortcuts.Allowed(key)) keys[capture] = key;
        else
        {
            ShowStatus(key switch {
                Keys.RButton => Ui.RightClickHint,
                Keys.Delete => Ui.RequiredKey,
                Keys.Control | Keys.C => Ui.CopyKey,
                _ => Ui.KeyHint
            });
            return;
        }
        twice[capture].IsEnabled=keys[capture]!=Keys.None;
        ShowStatus("");
        EndCapture();
    }

}
