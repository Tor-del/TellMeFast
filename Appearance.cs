using Microsoft.Win32;
using System.Windows;
using System.Windows.Media;
using Brush=System.Windows.Media.Brush;
using Color=System.Windows.Media.Color;

enum ThemeMode { System, Light, Dark }

sealed class Appearance : IDisposable
{
    readonly Window window;
    readonly Dictionary<string,Brush> light=new();
    public bool Dark { get; private set; }
    public ThemeMode Mode { get; private set; }
    public event Action? Changed;
    public Appearance(Window window)
    {
        this.window=window;
        foreach(var name in new[]{"Rim","Selection","Surface","Inset","Frost"})
            light[name]=(Brush)window.Resources[name];
        SystemEvents.UserPreferenceChanged+=PreferenceChanged;
        window.Activated+=Activated;
    }

    static bool WindowsDark()
    {
        try
        {
            using var k=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is 0;
        }
        catch (Exception) { return false; }
    }
    void PreferenceChanged(object sender,UserPreferenceChangedEventArgs args) =>
        window.Dispatcher.InvokeAsync(Refresh);
    void Activated(object? sender,EventArgs args)=>Refresh();
    void Refresh()
    {
        if (Mode==ThemeMode.System && WindowsDark()!=Dark) Set(Mode);
    }

    static Color ColorOf(string hex)=>(Color)System.Windows.Media.ColorConverter.ConvertFromString("#"+hex);
    public void Set(ThemeMode mode)
    {
        Mode=Enum.IsDefined(mode)?mode:ThemeMode.System;
        Dark=Mode==ThemeMode.Dark || (Mode==ThemeMode.System && WindowsDark());
        void Tone(string name,string day,string night) =>
            window.Resources[name]=new SolidColorBrush(ColorOf(Dark?night:day));
        Tone("Ink","142943","F0F6FF");
        Tone("AccentInk","FFFFFF","0F2749");
        window.Resources["Accent"]=Dark
            ? new LinearGradientBrush(ColorOf("F5BEDFFF"),ColorOf("ED87BBF8"),38)
            : new LinearGradientBrush(ColorOf("FA3266BD"),ColorOf("FA204C9E"),38);
        Tone("SelectedInk","13295D","FFFFFF");
        Tone("Muted","304962","CEDDED");
        Tone("PopupFill","FCF8FAFF","FF202B3C");
        Tone("Link","066AF2","80C7FF");
        Tone("Warning","7C2344","FFBAC8");
        Tone("PlayerFill","EEF0F6FE","F01C2739");
        void GlassBrush(string name,string top,string middle,string bottom,double angle=90)
        {
            if(!Dark) { window.Resources[name]=light[name]; return; }
            var brush=new LinearGradientBrush(ColorOf(top),ColorOf(bottom),angle);
            brush.GradientStops.Add(new GradientStop(ColorOf(middle),.48));
            window.Resources[name]=brush;
        }
        GlassBrush("Rim","92DFEEFF","1FCEDEFF","52B8D7F9",45);
        GlassBrush("Selection","A54898FC","9D2266C3","B02B87F1",40);
        GlassBrush("Surface","564F739F","483F5876","70607B99");
        GlassBrush("Frost","2FABCFFF","153D5778","2C7F9FC7");
        GlassBrush("Inset","55040B16","67101A2B","600B1525");
        Changed?.Invoke();
    }
    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged-=PreferenceChanged;
        window.Activated-=Activated;
    }
}
