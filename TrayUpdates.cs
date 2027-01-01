sealed partial class Tray
{
    static readonly string AutoOff = Path.Combine(Folder,"updates.disabled");
    readonly ToolStripMenuItem updateItem = new() { Visible=false };
    readonly ToolStripMenuItem checkItem = new($"Проверить обновления…  (v{Release.Current})");
    readonly ToolStripMenuItem autoItem = new("Автопроверка обновлений");
    readonly System.Windows.Forms.Timer updateTimer = new();
    readonly CancellationTokenSource lifetime = new();
    Release? available;
    bool checking, updating;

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
            catch(Exception e) { MessageBox.Show(e.Message,"TellMeFast"); }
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
        checkItem.Text=checking ? "Проверка обновлений…" : $"Проверить обновления…  (v{Release.Current})";
        updateItem.Visible=available!=null;
        updateItem.Enabled=!checking && !updating;
        updateItem.Text=updating ? "Загрузка обновления…" : $"Обновить до {available?.Version}…";
    }

    async void CheckLatest(bool manual)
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
            if (manual && latest==null)
                MessageBox.Show($"Установлена последняя версия TellMeFast {Release.Current}.","TellMeFast");
            else if (!manual && notify)
                icon.ShowBalloonTip(7000,"TellMeFast",$"Доступна версия {latest!.Version}. Выберите «Обновить» в меню трея.",ToolTipIcon.Info);
        }
        catch(Exception e)
        {
            if (manual && !exiting) MessageBox.Show("Не удалось проверить GitHub Releases. "+e.Message,
                "TellMeFast",MessageBoxButtons.OK,MessageBoxIcon.Warning);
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
        if (success && manual && available!=null && !exiting) InstallUpdate();
    }

    async void InstallUpdate()
    {
        if (checking || updating || available is not Release release || exiting) return;
        updating=true;
        RefreshUpdateItems();
        string warning=window?.IsLoaded==true ? "\nНесохранённые изменения в настройках будут потеряны." : "";
        try
        {
            var size=release.Size/1048576d;
            if (MessageBox.Show($"Обновить TellMeFast с {Release.Current} до {release.Version}?\n\n"+
                $"Приложение загрузит {size:F1} МБ с GitHub, остановит чтение и перезапустится в трее. "+
                "Настройки и история сохранятся."+warning,"Обновление TellMeFast",MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
            var progress=new Progress<int>(p=>{
                if (updating && !exiting) updateItem.Text=p==100 ? "Проверка обновления…" : $"Загрузка обновления… {p}%";
            });
            await UpdateInstaller.Prepare(release,progress,lifetime.Token);
            if (!exiting) ExitThread();
        }
        catch(Exception e)
        {
            if (!exiting) MessageBox.Show("Не удалось установить обновление. "+e.Message,"TellMeFast",
                MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        finally
        {
            updating=false;
            if (!exiting)
            {
                RefreshUpdateItems();
                if (autoItem.Checked && !updateTimer.Enabled) ScheduleCheck(TimeSpan.FromHours(1));
            }
        }
    }
}
