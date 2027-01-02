sealed partial class Tray
{
    static readonly string AutoOff = Path.Combine(Folder,"updates.disabled");
    readonly ToolStripMenuItem updateItem = new() { Visible=false };
    readonly ToolStripMenuItem checkItem = new(Ui.CheckMenu(Release.Current));
    readonly ToolStripMenuItem autoItem = new(Ui.AutoUpdates);
    readonly System.Windows.Forms.Timer updateTimer = new();
    readonly CancellationTokenSource lifetime = new();
    Release? available;
    bool checking, updating;
    string updateStatus=Ui.UpdateSource;

    void StartUpdateChecks()
    {
        updateItem.Click+=(_,_)=>InstallUpdate();
        checkItem.Click+=(_,_)=>CheckLatest(true);
        autoItem.Checked=!File.Exists(AutoOff);
        autoItem.Click+=(_,_)=>{
            try
            {
                Directory.CreateDirectory(Folder);
                if (autoItem.Checked) File.WriteAllText(AutoOff,"");
                else File.Delete(AutoOff);
                autoItem.Checked=!autoItem.Checked;
                if (autoItem.Checked) ScheduleCheck(TimeSpan.FromSeconds(2));
                else updateTimer.Stop();
            }
            catch(Exception e) { MessageBox.Show(e.Message,"Tell Me Fast"); }
        };
        updateTimer.Tick+=(_,_)=>{
            updateTimer.Stop();
            CheckLatest(false);
        };
        _=Task.Run(UpdateInstaller.Cleanup);
        if (autoItem.Checked) ScheduleCheck(TimeSpan.FromSeconds(15));
    }

    void ScheduleCheck(TimeSpan delay)
    {
        updateTimer.Stop();
        updateTimer.Interval=(int)delay.TotalMilliseconds;
        updateTimer.Start();
    }

    void StopUpdateChecks()
    {
        updateTimer.Dispose();
        lifetime.Cancel();
        lifetime.Dispose();
    }

    void RefreshUpdateItems()
    {
        checkItem.Enabled=!checking && !updating;
        checkItem.Text=checking ? Ui.Checking : Ui.CheckMenu(Release.Current);
        updateItem.Visible=available!=null;
        updateItem.Enabled=!checking && !updating;
        updateItem.Text=updating ? Ui.Downloading : Ui.UpdateMenu(available?.Version);
        window?.SetUpdateState(checking ? Ui.CheckingGithub :
            updating ? updateItem.Text! : available!=null ? Ui.Available(available.Version) : updateStatus,
            available?.Version,checking || updating);
    }

    async void CheckLatest(bool manual,bool inline=false)
    {
        if (checking || updating || exiting) return;
        checking=true;
        RefreshUpdateItems();
        bool success=false;
        try
        {
            var latest=await Release.Latest(UpdateInstaller.Installed(),lifetime.Token);
            if (exiting || (!manual && !autoItem.Checked)) return;
            success=true;
            bool notify=latest!=null && latest.Version!=available?.Version;
            available=latest;
            updateStatus=Ui.Current;
            if (manual && !inline && latest==null)
                MessageBox.Show(Ui.CurrentVersion(Release.Current),"Tell Me Fast");
            else if (!manual && notify)
                icon.ShowBalloonTip(7000,"Tell Me Fast",Ui.Notification(latest!.Version),ToolTipIcon.Info);
        }
        catch(Exception e)
        {
            updateStatus=Ui.CheckFailed+e.Message;
            if (manual && !inline && !exiting) MessageBox.Show(updateStatus,
                "Tell Me Fast",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        finally
        {
            checking=false;
            if (!exiting)
            {
                RefreshUpdateItems();
                if (autoItem.Checked) ScheduleCheck(success ? TimeSpan.FromDays(1) : TimeSpan.FromHours(1));
            }
        }
        if (success && manual && !inline && available!=null && !exiting) InstallUpdate();
    }

    UpdateDialog? updateDialog;
    void InstallUpdate()
    {
        if (checking || updating || available is not Release release || exiting) return;
        updating=true;
        RefreshUpdateItems();
        string warning=window?.IsLoaded==true ? Ui.Unsaved : "";
        try
        {
            var size=release.Size/1048576d;
            if (MessageBox.Show(Ui.ConfirmUpdate(Release.Current, release.Version)+
                Ui.UpdateInfo(size)+
                Ui.KeepData+warning,Ui.UpdateTitle,MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
            updateDialog=new UpdateDialog(release.Version,options.Theme);
            if(window?.IsVisible==true)
            {
                updateDialog.Owner=window;
                updateDialog.WindowStartupLocation=System.Windows.WindowStartupLocation.CenterOwner;
            }
            menu.Enabled=false;
            if (updateDialog.Download(release,options.Theme,lifetime.Token) && !exiting) ExitThread();
        }
        catch(Exception e)
        {
            if (!exiting) MessageBox.Show(Ui.InstallError+e.Message,"Tell Me Fast",
                MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        finally
        {
            updateDialog=null;
            updating=false;
            if (!exiting)
            {
                menu.Enabled=true;
                RefreshUpdateItems();
                if (autoItem.Checked && !updateTimer.Enabled) ScheduleCheck(TimeSpan.FromHours(1));
            }
        }
    }
}
