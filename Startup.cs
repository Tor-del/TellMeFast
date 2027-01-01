using Microsoft.Win32;

static class Startup
{
    const string Path = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = "TellMeFast";
    internal static string Command => $"\"{Application.ExecutablePath}\" --tray";

    public static bool Enabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Path);
        return key?.GetValue(Name) is string;
    }

    // Only touch the current user's Run entry after an explicit save.
    public static void Commit(bool? enabled, Action save)
    {
        if (enabled is null) { save(); return; }
        using var key = Registry.CurrentUser.CreateSubKey(Path);
        var previous = key.GetValue(Name) as string;
        if (enabled.Value) key.SetValue(Name, Command);
        else key.DeleteValue(Name, false);
        try { save(); }
        catch
        {
            if (previous != null) key.SetValue(Name, previous);
            else key.DeleteValue(Name, false);
            throw;
        }
    }
}
