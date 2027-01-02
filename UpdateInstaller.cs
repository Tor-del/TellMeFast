using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.Win32;

static class UpdateInstaller
{
    internal static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TellMeFast","Updates");
    const string Worker = "TellMeFast.Update.exe";
    static string Package(bool installed) => installed ? "Setup.exe" : "Portable.zip";

    public static bool Installed()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Tor-del\TellMeFast");
        return key?.GetValue("InstallPath") is string directory &&
            string.Equals(Path.Combine(directory,"TellMeFast.exe"),Environment.ProcessPath,StringComparison.OrdinalIgnoreCase);
    }

    static void Clear(string dir)
    {
        try
        {
            if (!Directory.Exists(dir) || File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint)) return;
            foreach (var name in new[] { "Setup.exe","Portable.zip",Worker })
                File.Delete(Path.Combine(dir,name));
            Directory.Delete(dir,false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    internal static void Cleanup()
    {
        try
        {
            if (!Directory.Exists(Root)) return;
            foreach (string dir in Directory.EnumerateDirectories(Root))
                if (Guid.TryParseExact(Path.GetFileName(dir),"N",out _) &&
                    Directory.GetLastWriteTimeUtc(dir)<DateTime.UtcNow.AddMinutes(-30)) Clear(dir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // The main process remains usable until the worker has opened the verified file.
    public static async Task Prepare(Release release, IProgress<int> progress, CancellationToken ct, ThemeMode theme)
    {
        var dir = Directory.CreateDirectory(Path.Combine(Root,Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            await release.Download(Path.Combine(dir,Package(release.Installed)),progress,ct);
            await Handoff(dir,release.Version,release.Digest,ct,theme);
        }
        catch { Clear(dir); throw; }
    }

    internal static async Task Handoff(string dir, Version version, string digest, CancellationToken ct, ThemeMode theme=ThemeMode.System)
    {
        string helper = Path.Combine(dir,Worker);
        await Task.Run(()=>File.Copy(Environment.ProcessPath!,helper),ct);
        ct.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(helper)
        {
            UseShellExecute=false, WorkingDirectory=dir, RedirectStandardOutput=true,
            RedirectStandardInput=true, CreateNoWindow=true, ArgumentList={"--update-worker"}
        };
        using var child = Process.Start(start) ?? throw new IOException("Не удалось запустить обновление.");
        using var input = child.StandardInput;
        input.WriteLine($"{Environment.ProcessId} {version} {digest} {theme}");
        var result = await child.StandardOutput.ReadLineAsync(ct).AsTask().WaitAsync(TimeSpan.FromSeconds(60),ct);
        if (result!="READY") throw new IOException("Не удалось подготовить обновление. Проверьте доступ к папке приложения.");
        ct.ThrowIfCancellationRequested();
        input.WriteLine("APPLY");
    }

    // The portable EXE is the only application file. Never unpack arbitrary archive paths.
    internal static void Extract(Stream zip, string destination)
    {
        using var archive = new ZipArchive(zip,ZipArchiveMode.Read,true);
        var item = archive.GetEntry("TellMeFast.exe");
        if (item == null || item.Length is <=0 or > Release.MaxBytes)
            throw new InvalidDataException("В архиве отсутствует корректный TellMeFast.exe.");
        using var input = item.Open();
        using var output = new FileStream(destination,FileMode.CreateNew,FileAccess.Write);
        input.CopyTo(output);
        if (output.Length!=item.Length) throw new InvalidDataException("Неполный файл обновления.");
    }

    static bool MatchesVersion(string path, Version version)
    {
        var info = FileVersionInfo.GetVersionInfo(path);
        return info.ProductName=="TellMeFast" && new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart)==version;
    }

    static void StartTray(string target, string dir) => Process.Start(new ProcessStartInfo(target)
    {
        UseShellExecute=false, WorkingDirectory=Path.GetDirectoryName(target)!, ArgumentList={"--tray","--updated",Path.GetFileName(dir)}
    })?.Dispose();

    public static async Task CleanupWorker(string id)
    {
        if (!Guid.TryParseExact(id,"N",out _)) return;
        var dir=Path.Combine(Root,id);
        for (int attempt=0;attempt<5 && Directory.Exists(dir);attempt++)
        {
            await Task.Delay(1500).ConfigureAwait(false);
            Clear(dir);
        }
    }

    internal static ProcessStartInfo SetupCommand(string setup, string directory) => new(setup)
    {
        UseShellExecute=false,
        ArgumentList={"/VERYSILENT","/SUPPRESSMSGBOXES","/NORESTART","/NORESTARTAPPLICATIONS",
            "/NOCLOSEAPPLICATIONS","/SP-","/DIR="+directory}
    };

    internal static void RunWorker()
    {
        var self = Environment.ProcessPath!;
        var dir = Path.GetDirectoryName(self)!;
        if (!string.Equals(Path.GetDirectoryName(dir),Root,StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParseExact(Path.GetFileName(dir),"N",out _) || Path.GetFileName(self)!=Worker) return;
        bool stopped=false, replaced=false;
        string? pending=null, backup=null, target=null;
        try
        {
            var args = Console.ReadLine()?.Split(' ');
            if (args is not [var pid,var tag,var hash,var mode] || !Version.TryParse(tag,out var version) || version<=Release.Current) return;
            if(!Enum.TryParse<ThemeMode>(mode,out var theme)) return;
            using var parent = Process.GetProcessById(int.Parse(pid));
            target = parent.MainModule!.FileName;
            if (!MatchesVersion(target,Release.Current)) return;
            var folder = Path.GetDirectoryName(target)!;
            bool installed = File.Exists(Path.Combine(dir,Package(true)));
            var package = Path.Combine(dir,Package(installed));
            using var input = new FileStream(package,FileMode.Open,FileAccess.Read,FileShare.Read);
            if (!Convert.ToHexString(SHA256.HashData(input)).Equals(hash,StringComparison.OrdinalIgnoreCase)) return;
            if (!installed)
            {
                var prefix = Path.Combine(folder,".TellMeFast-"+Guid.NewGuid().ToString("N"));
                pending=prefix+".exe";
                backup=prefix+".bak";
                input.Position=0;
                Extract(input,pending);
                if (!MatchesVersion(pending,version)) return;
            }
            var dialog=new UpdateDialog(version,theme);
            dialog.Busy("Установка обновления","После установки TellMeFast снова появится в трее.");
            Console.WriteLine("READY");
            Console.Out.Flush();
            if (Console.ReadLine()!="APPLY") return;
            dialog.Run(async ()=>{
                await parent.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
                stopped=true;
                if (installed)
                {
                    using var setup=Process.Start(SetupCommand(package,folder)) ?? throw new IOException("Не удалось запустить Setup.");
                    await setup.WaitForExitAsync();
                    if (setup.ExitCode!=0 || !MatchesVersion(target,version))
                        throw new IOException($"Setup завершился с кодом {setup.ExitCode}. Проверьте установленную версию.");
                }
                else
                {
                    File.Replace(pending!,target,backup);
                    replaced=true;
                }
                StartTray(target,dir);
                if (replaced) TryDelete(backup);
            });
        }
        catch (Exception ex)
        {
            if (!stopped) return;
            try
            {
                if (replaced) File.Replace(backup!,target!,null);
                StartTray(target!,dir);
            }
            catch { /* Leave the backup available for recovery. */ }
            MessageBox.Show("Не удалось обновить TellMeFast. "+ex.Message,"TellMeFast",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        finally
        {
            TryDelete(pending);
            TryDelete(Path.Combine(dir,Package(true)));
            TryDelete(Path.Combine(dir,Package(false)));
        }
    }

    static void TryDelete(string? path)
    {
        try { if (path!=null) File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
