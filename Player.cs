using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

partial class Player : Window
{
    readonly Playback playback;
    readonly Action stop;
    readonly Appearance appearance;
    readonly DispatcherTimer timer=new() { Interval=TimeSpan.FromMilliseconds(150) };
    bool refreshing,dragging;
    static System.Windows.Point? lastPosition;

    [DllImport("user32.dll")] static extern int GetWindowLongW(nint hwnd,int index);
    [DllImport("user32.dll")] static extern int SetWindowLongW(nint hwnd,int index,int value);

    internal Player(Playback playback, ThemeMode mode, Action stop)
    {
        this.playback=playback;
        this.stop=stop;
        InitializeComponent();
        appearance=new Appearance(this);
        appearance.Set(mode);
        var area=SystemParameters.WorkArea;
        Left=Math.Clamp(lastPosition?.X??area.Right-Width-12,area.Left,Math.Max(area.Left,area.Right-Width));
        Top=Math.Clamp(lastPosition?.Y??area.Bottom-Height-12,area.Top,Math.Max(area.Top,area.Bottom-Height));
        SourceInitialized+=(_,_)=>{
            var hwnd=new WindowInteropHelper(this).Handle;
            const int extended=-20,noActivate=0x08000000;
            SetWindowLongW(hwnd,extended,GetWindowLongW(hwnd,extended)|noActivate);
        };
        Timeline.PreviewMouseLeftButtonDown+=(_,_)=>dragging=true;
        Timeline.PreviewMouseLeftButtonUp+=(_,_)=>FinishDrag();
        Timeline.LostMouseCapture+=(_,_)=>FinishDrag();
        timer.Tick+=(_,_)=>{
            if(dragging && Mouse.LeftButton==MouseButtonState.Released) FinishDrag();
            else Refresh();
        };
        Closed+=(_,_)=>{timer.Stop(); appearance.Dispose();};
        Loaded+=(_,_)=>timer.Start();
        Refresh();
    }

    void MovePlayer(object sender,MouseButtonEventArgs e)
    {
        if(e.LeftButton!=MouseButtonState.Pressed) return;
        DragMove();
        lastPosition=new(Left,Top);
    }

    static string Time(double seconds)
    {
        var t=TimeSpan.FromSeconds(seconds);
        return t.TotalHours>=1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }
    internal void Refresh()
    {
        var state=playback.State;
        Stage.Text=state.Paused?"Пауза":state.Loading?"Подготовка речи…":"Воспроизведение";
        Pause.Content=state.Paused?"\uE768":"\uE769";
        Pause.ToolTip=state.Paused?"Продолжить":"Пауза";
        if (!dragging)
        {
            refreshing=true;
            Timeline.Maximum=Math.Max(.01,state.Duration);
            Timeline.Value=state.Position;
            refreshing=false;
        }
        Clock.Text=$"{Time(Timeline.Value)} / {(state.Estimated?"≈":"")}{Time(state.Duration)}";
    }
    void FinishDrag()
    {
        if(!dragging) return;
        dragging=false;
        playback.Seek(Timeline.Value);
        Refresh();
    }
    void PositionChanged(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        if(refreshing) return;
        if(!dragging) playback.Seek(e.NewValue);
        Refresh();
    }
    void Back(object sender,RoutedEventArgs e) { playback.Seek(playback.State.Position-10); Refresh(); }
    void Forward(object sender,RoutedEventArgs e) { playback.Seek(playback.State.Position+10); Refresh(); }
    void Toggle(object sender,RoutedEventArgs e) { playback.TogglePause(); Refresh(); }
    void Stop(object sender,RoutedEventArgs e)=>stop();
}
