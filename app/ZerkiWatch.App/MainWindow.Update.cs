using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using ZerkiWatch.Core;
using ZerkiWatch.Core.Diagnostics;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Update;

namespace ZerkiWatch;

/// <summary>
/// "Is there a newer version?" Only when the person asks (button of the About card) or, if they turned it on, a few seconds after the start.
/// Nothing is downloaded or installed: the page of the release on GitHub is opened in their browser. The demo never goes on the network:
/// --update uptodate|newer|offline gives a canned answer (to photograph the card).
/// </summary>
public sealed partial class MainWindow
{
    private const int StartupCheckSeconds = 10;
    private const int RetrySeconds = 90;

    private UpdateInfo? _update;                  // what GitHub said last (null: nothing yet, or no answer)
    private bool _checking;
    private bool _checkRetried;
    private DispatcherQueueTimer? _updateTimer;   // in a field: a timer that nobody holds could be collected before it rings

    /// <summary>At the start: the check that the person asked for in the settings (off at first), or the canned answer of the demo.</summary>
    private void StartUpdateChecks()
    {
        if (_options.Demo)
        {
            if (_options.Update != null) ScheduleUpdateCheck(2);
            return;
        }
        if (_config.GetBool("UpdCheck", false)) ScheduleUpdateCheck(StartupCheckSeconds);
    }

    private void ScheduleUpdateCheck(int seconds)
    {
        _updateTimer?.Stop();
        DispatcherQueueTimer timer = _queue.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(seconds);
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            if (_closed) return;
            try { _ = CheckUpdateAsync(false); }
            catch (Exception ex) { AppLog.Error("update check", ex); }
        };
        _updateTimer = timer;
        timer.Start();
    }

    /// <summary>
    /// Asks GitHub. <paramref name="manual"/>: the person pressed the button, so the answer is shown in the card; otherwise it is the check of the start,
    /// which only speaks (a notice near the clock) when something newer exists.
    /// </summary>
    private async Task CheckUpdateAsync(bool manual)
    {
        if (_checking || _closed) return;
        _checking = true;
        try
        {
            Post(() => SettingsView.ShowUpdate(UpdateStatus.Checking, ""));
            UpdateInfo? info = null;
            try
            {
                info = _options.Demo ? await DemoAnswerAsync(_options.Update) : await UpdateCheck.CheckAsync(AppInfo.FullVersion);
            }
            catch (Exception ex) { AppLog.Error("update check", ex); }

            if (info == null) AppLog.Info("update check: no answer from GitHub");
            else AppLog.Info("update check: this is " + AppInfo.FullVersion + ", GitHub has " + (info.Tag.Length > 0 ? info.Tag : "no release") + (info.Newer ? " (newer)" : " (nothing newer)"));
            Post(() => ShowUpdateResult(info, manual));

            if (info == null && !manual && !_checkRetried && !_closed)
            {
                _checkRetried = true;   // a PC that has just started often has no network yet: one more try later, not more
                Post(() => ScheduleUpdateCheck(RetrySeconds));
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("update check", ex);
        }
        finally
        {
            _checking = false;
        }
    }

    private void ShowUpdateResult(UpdateInfo? info, bool manual)
    {
        _update = info;
        if (info == null)
        {
            SettingsView.ShowUpdate(UpdateStatus.Offline, "");
            return;
        }
        if (!info.Newer)
        {
            SettingsView.ShowUpdate(UpdateStatus.UpToDate, info.Tag);
            return;
        }
        SettingsView.ShowUpdate(UpdateStatus.Newer, info.Tag);
        if (!manual) _tray.Balloon("ZerkiWatch", Lang.Tf("about.newer", info.Tag), false);
    }

    /// <summary>The demo has no network: it answers by itself (after a moment, long enough to see "Checking...").</summary>
    private static async Task<UpdateInfo?> DemoAnswerAsync(string? kind)
    {
        await Task.Delay(600).ConfigureAwait(false);
        return kind switch
        {
            "newer" => new UpdateInfo("8.1.0", UpdateCheck.ReleasesPage + "/tag/v8.1.0", true),
            "offline" => null,
            _ => new UpdateInfo(AppInfo.FullVersion, UpdateCheck.ReleasesPage, false),
        };
    }

    private void OpenDownloadPage() => OpenWeb(_update?.Url ?? UpdateCheck.ReleasesPage);

    /// <summary>Opens a page of GitHub in the browser of the person, and nothing else than a page of GitHub.</summary>
    private void OpenWeb(string url)
    {
        if (!url.StartsWith("https://github.com/", StringComparison.Ordinal)) url = UpdateCheck.ReleasesPage;
        if (_options.Demo)
        {
            AppLog.Info("open page (demo, nothing is opened): " + url);
            return;
        }
        AppLog.Info("open page: " + url);
        try
        {
            // through Explorer: the program runs with administrator rights, the browser of the person must not
            Process.Start(new ProcessStartInfo("explorer.exe", url) { UseShellExecute = false });
        }
        catch (Exception ex)
        {
            AppLog.Error("open page", ex);
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex2) { AppLog.Error("open page (second try)", ex2); }
        }
    }

    private void SetUpdateOnStart(bool on)
    {
        SaveSetting("UpdCheck", on ? "1" : "0");
        AppLog.Info("check for updates at the start: " + (on ? "on" : "off"));
    }

    /// <summary>The switch "continuous totals" of the Settings tab: what each program uses, day after day (on unless config.txt says Cumul=0, like the PowerShell version).</summary>
    private void SetCumul(bool on)
    {
        _appTotals.Recording = on;
        SaveSetting("Cumul", on ? "1" : "0");
        AppLog.Info("totals per program: " + (on ? "on" : "off"));
    }
}
