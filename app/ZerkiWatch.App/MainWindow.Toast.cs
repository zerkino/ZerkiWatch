using System;
using System.Linq;
using Microsoft.UI.Dispatching;
using ZerkiWatch.Bar;
using ZerkiWatch.Core.Alerts;
using ZerkiWatch.Core.Diagnostics;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Monitoring;

namespace ZerkiWatch;

/// <summary>The alerts (traffic too high, Internet cut for too long) as a small notice of our own, near the clock, instead of the bubble of Windows.</summary>
public sealed partial class MainWindow
{
    private ToastWindow? _toast;
    private DispatcherQueueTimer? _example;   // kept in a field: a timer that nobody holds could be collected before it rings

    /// <summary>The notice is created when the first alert comes (most of the time there is none).</summary>
    private ToastWindow Toast()
    {
        if (_toast != null) return _toast;
        var toast = new ToastWindow();
        toast.Clicked += ShowMain;
        _toast = toast;
        return toast;
    }

    private void ShowAlert(Alert alert, MonitorSnapshot s, string balloonText)
    {
        string title;
        string detail;
        if (alert.Kind == AlertKind.Cut)
        {
            title = Lang.Tf("toast.cut", alert.Minutes);
            detail = Lang.T("toast.hint");
        }
        else
        {
            title = Lang.Tf("toast.speed", alert.Mbps.ToString("0", Lang.Culture));
            string busiest = string.Join(" · ", s.Apps.Where(r => r.Mbps > 0).Take(2).Select(r => r.Name));
            detail = busiest.Length > 0 ? Lang.Tf("toast.main", busiest) : Lang.T("toast.hint");
        }

        // a game or a film uses the whole screen: Windows decides what to do with its own bubble
        if (_fullScreen && !_options.Demo)
        {
            _tray.Balloon("ZerkiWatch", balloonText, true);
            return;
        }
        try
        {
            Toast().ShowAlert(title, detail);
        }
        catch (Exception ex)
        {
            AppLog.Error("alert window", ex);
            _tray.Balloon("ZerkiWatch", balloonText, true);
        }
    }

    /// <summary>--toast: the example of the notice two seconds after the start (to photograph it).</summary>
    private void ScheduleExampleAlert()
    {
        _example = _queue.CreateTimer();
        _example.Interval = TimeSpan.FromSeconds(2);
        _example.IsRepeating = false;
        _example.Tick += (_, _) => ShowExampleAlert();
        _example.Start();
    }

    /// <summary>An example of the notice, with the texts of the model: the "Try the alert" button of the Settings, and --toast.</summary>
    private void ShowExampleAlert()
    {
        try
        {
            Toast().ShowAlert(Lang.Tf("toast.speed", "94"), Lang.Tf("toast.main", "Steam · Windows Update"));
        }
        catch (Exception ex) { AppLog.Error("example alert", ex); }
    }
}
