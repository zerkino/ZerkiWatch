using System.Globalization;
using System.Net;
using ZerkiWatch.Core.Diagnostics;
using ZerkiWatch.Core.Firewall;
using ZerkiWatch.Core.History;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Modes;
using ZerkiWatch.Core.Monitoring;
using ZerkiWatch.Core.Platform;

namespace ZerkiWatch.Core.Remote;

/// <summary>What the remote needs from the rest of the program.</summary>
public sealed class RemoteServices
{
    public ModeController Mode { get; init; } = null!;

    /// <summary>The latest numbers of the monitor.</summary>
    public Func<MonitorSnapshot> Snapshot { get; init; } = null!;

    public HistoryStore History { get; init; } = null!;

    public AppTotals Totals { get; init; } = null!;

    public PinStore Pin { get; init; } = null!;

    public PinGate Gate { get; init; } = new();

    public IPowerActions Power { get; init; } = null!;

    /// <summary>The public part of the authority, to download on the iPhone (null when there is none).</summary>
    public Func<byte[]?> Authority { get; set; } = () => null;

    public Func<DateTime> Now { get; init; } = () => DateTime.Now;

    public Func<DateTime> UtcNow { get; init; } = () => DateTime.UtcNow;

    public LangDb Lang { get; init; } = ZerkiWatch.Core.Localization.Lang.Db;

    /// <summary>Delay before a "sleep" is carried out, so that the answer reaches the iPhone first.</summary>
    public int SleepDelayMs { get; init; } = 900;
}

/// <summary>
/// The routes of the iPhone remote (port of Handle-Remote): the page and its files, then /api/status, /api/set, /api/toggle, /api/short, /api/cut,
/// /api/power and /api/history. Every /api/ route needs the code in the X-Pin header. The answers keep the shapes of the PowerShell version,
/// so a Shortcut that was made for it still works.
/// </summary>
public sealed class RemoteApi
{
    private const double GB = 1024.0 * 1024.0 * 1024.0;
    private const int PowerSeconds = 30;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly HashSet<string> ApiRoutes = new(StringComparer.Ordinal)
    {
        "/api/status", "/api/set", "/api/toggle", "/api/short", "/api/cut", "/api/power", "/api/history",
    };

    private readonly RemoteServices _s;
    private readonly object _lock = new();
    private string _powerAct = "";
    private DateTime _powerUntil;
    private string? _pageLang;
    private byte[]? _pageBytes;
    private byte[]? _manifest;

    public RemoteApi(RemoteServices services)
    {
        _s = services;
    }

    /// <summary>Raised when a request came with the right code: who, and when.</summary>
    public event Action<IPAddress>? Authenticated;

    public DateTime? LastSeenUtc { get; private set; }

    public IPAddress? LastClient { get; private set; }

    public Task<HttpResponse> HandleAsync(HttpRequest req, CancellationToken ct) => HandleCoreAsync(req);

    private async Task<HttpResponse> HandleCoreAsync(HttpRequest req)
    {
        string path = req.Path;
        switch (path)
        {
            case "/":
                return Only(req, "GET, HEAD") ?? Page();
            case "/ca.cer":
                {
                    HttpResponse? wrong = Only(req, "GET, HEAD");
                    if (wrong != null) return wrong;
                    byte[]? ca = SafeAuthority();
                    if (ca == null) return HttpResponse.Json(404, new { error = "ca" });
                    return HttpResponse.Bytes("application/x-x509-ca-cert", ca).With("Content-Disposition", "attachment; filename=\"ZerkiWatch-CA.cer\"");
                }
            case "/manifest.webmanifest":
                return Only(req, "GET, HEAD") ?? Asset("application/manifest+json; charset=utf-8", _manifest ??= RemotePage.Asset("manifest.webmanifest"));
            case "/icon-180.png":
            case "/apple-touch-icon.png":
            case "/favicon.ico":
                return Only(req, "GET, HEAD") ?? Asset("image/png", RemotePage.Asset("icon-180.png"));
            case "/icon-512.png":
                return Only(req, "GET, HEAD") ?? Asset("image/png", RemotePage.Asset("icon-512.png"));
        }
        if (!ApiRoutes.Contains(path)) return HttpResponse.Json(404, new { error = "not found" });

        HttpResponse? denied = Authorize(req);
        if (denied != null) return denied;

        switch (path)
        {
            case "/api/history":
                return Only(req, "GET") ?? HttpResponse.Json(200, History(req.QueryValue("range")));
            case "/api/short":
                return Only(req, "GET") ?? HttpResponse.Text(200, ShortText(req.QueryValue("f") ?? ""));
            case "/api/set":
                {
                    HttpResponse? wrong = Only(req, "POST");
                    if (wrong != null) return wrong;
                    string? want = req.QueryValue("mode");
                    if (want != "local" && want != "internet") return HttpResponse.Json(400, new { error = "mode" });
                    return await SwitchAsync(want == "local" ? NetMode.Local : NetMode.Internet, false).ConfigureAwait(false);
                }
            case "/api/toggle":
                {
                    if (req.Method != "GET" && req.Method != "POST") return MethodNotAllowed("GET, POST");
                    NetMode target = _s.Mode.Mode == NetMode.Local ? NetMode.Internet : NetMode.Local;
                    return await SwitchAsync(target, true).ConfigureAwait(false);
                }
            case "/api/cut":
                return Only(req, "POST") ?? await CutAsync(req.QueryValue("m")).ConfigureAwait(false);
            case "/api/power":
                return Only(req, "POST") ?? Power(req.QueryValue("action"));
            default:
                return Only(req, "GET, POST") ?? HttpResponse.Json(200, Status());
        }
    }

    // ---- who may ask

    /// <summary>Null when the code is right, else the answer to send (401 wrong code, 429 too many tries).</summary>
    private HttpResponse? Authorize(HttpRequest req)
    {
        string client = req.Remote.ToString();
        string given = req.Header("x-pin") ?? "";
        if (given.Length == 0)
        {
            // no code at all is not a guess (a page of another site cannot add the header): it does not count as a wrong try
            return _s.Gate.WaitSeconds(client) > 0 ? Locked(client) : HttpResponse.Json(401, new { error = "pin" });
        }
        PinVerdict verdict = _s.Gate.Attempt(client, () => _s.Pin.Matches(given));
        switch (verdict)
        {
            case PinVerdict.Ok:
                LastClient = req.Remote;
                LastSeenUtc = _s.UtcNow();
                Authenticated?.Invoke(req.Remote);
                return null;
            case PinVerdict.Locked:
                return Locked(client);
            default:
                if (_s.Gate.WaitSeconds(client) > 0) AppLog.Info("remote: too many wrong codes from " + client + ", locked for " + _s.Gate.WaitSeconds(client) + " s");
                return HttpResponse.Json(401, new { error = "pin" });
        }
    }

    private HttpResponse Locked(string client)
    {
        int wait = Math.Max(1, _s.Gate.WaitSeconds(client));
        return HttpResponse.Json(429, new { error = "locked", wait }).With("Retry-After", wait.ToString(Inv));
    }

    private static HttpResponse? Only(HttpRequest req, string allowed)
    {
        foreach (string m in allowed.Split(',', StringSplitOptions.TrimEntries))
        {
            if (req.Method == m) return null;
        }
        return MethodNotAllowed(allowed);
    }

    private static HttpResponse MethodNotAllowed(string allowed) =>
        HttpResponse.Json(405, new { error = "method" }).With("Allow", allowed);

    // ---- the page and its files

    private HttpResponse Page()
    {
        string code = _s.Lang.Code;
        byte[] bytes;
        lock (_lock)
        {
            if (_pageBytes == null || _pageLang != code)
            {
                _pageBytes = System.Text.Encoding.UTF8.GetBytes(RemotePage.Html(_s.Lang));
                _pageLang = code;
            }
            bytes = _pageBytes;
        }
        return HttpResponse.Bytes("text/html; charset=utf-8", bytes)
            .With("Content-Security-Policy", "default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; manifest-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'");
    }

    private static HttpResponse Asset(string type, byte[] data) =>
        HttpResponse.Bytes(type, data).With("Cache-Control", "public, max-age=3600");

    private byte[]? SafeAuthority()
    {
        try { return _s.Authority(); }
        catch (Exception ex)
        {
            AppLog.Error("remote authority", ex);
            return null;
        }
    }

    // ---- the numbers

    private static double R(double v, int digits) => double.IsFinite(v) ? Math.Round(v, digits) : 0;

    private static object RowList(IReadOnlyList<ZerkiWatch.Core.Apps.AppRow> rows) =>
        rows.Take(25).Select(r => new { n = r.Name, m = R(r.Mbps, 3) }).ToArray();

    /// <summary>The answer of /api/status: the same names as the PowerShell version, and a few more for the new page.</summary>
    public object Status()
    {
        MonitorSnapshot s = _s.Snapshot();
        HardwareSample hw = s.Hardware;
        ModeController mode = _s.Mode;
        DateTime? until = mode.CutUntilUtc;
        NetTests? tests = mode.Tests;
        return new
        {
            mode = mode.Mode == NetMode.Local ? "LOCAL" : "INTERNET",
            cutUntil = until == null ? "" : until.Value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", Inv),
            dl = R(s.DlMbps, 2),
            ul = R(s.UlMbps, 2),
            hd = s.HistDl.Select(v => R(v, 2)).ToArray(),
            hu = s.HistUl.Select(v => R(v, 2)).ToArray(),
            apps = RowList(s.Apps),
            svc = RowList(s.Services),
            etw = s.EtwStatus == "ok",
            cpu = R(s.CpuPercent, 0),
            ram = R(s.RamPercent, 0),
            ramUsed = R(s.RamUsedBytes / GB, 1),
            ramTot = R(s.RamTotalBytes / GB, 1),
            link = R(s.LinkMbps, 0),
            gpu = hw.GpuAvailable ? R(hw.GpuPercent, 0) : -1,
            gpuName = hw.GpuName,
            vramUsed = R(hw.VramUsedBytes / GB, 1),
            vramTot = R(hw.VramTotalBytes / GB, 1),
            disks = hw.Disks.Select(d => new
            {
                l = d.Letter,
                name = d.Label,
                type = d.Removable ? "removable" : "fixed",
                used = R(d.UsedBytes / GB, 0),
                tot = R(d.TotalBytes / GB, 0),
                pct = R(d.UsedPercent, 0),
                act = d.HasActivity ? R(d.ActivityPercent, 0) : -1,
            }).ToArray(),
            power = PowerState(),
            busy = mode.Busy,
            tests = tests == null ? null : new { internet = tests.Internet, box = tests.Box },
            check = Check(mode, tests),
            pc = Environment.MachineName,
            version = AppInfo.Version,
            now = _s.UtcNow().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", Inv),
        };
    }

    /// <summary>
    /// The line that says whether the last switch really worked ("Internet still answers: a VPN gets around the block"), the same sentence as on the PC.
    /// Null when there is nothing to say yet.
    /// </summary>
    private object? Check(ModeController mode, NetTests? tests)
    {
        LangDb lang = _s.Lang;
        if (mode.ErrorKey != null || mode.ErrorText != null)
            return new { text = lang.Tf("p.err", ErrorText()), tone = "bad" };
        if (tests != null)
        {
            TestLines t = TestMessages.From(mode.Mode == NetMode.Local, tests.Internet, tests.Box);
            return new { text = lang.T(t.MessageKey), tone = t.MessageTone.ToString().ToLowerInvariant() };
        }
        if (mode.Busy) return new { text = lang.T("ui.testing"), tone = "muted" };
        return null;
    }

    /// <summary>The curves of one view, the totals of the days and months, and the biggest programs (port of Get-HistPayload).</summary>
    public object History(string? range)
    {
        HistoryRange r = range switch
        {
            "24h" => HistoryRange.Day,
            "7d" => HistoryRange.Week,
            _ => HistoryRange.Hour,
        };
        string name = r switch
        {
            HistoryRange.Day => "24h",
            HistoryRange.Week => "7d",
            _ => "1h",
        };
        DateTime now = _s.Now();
        DateTime today = now.Date;
        HistorySeries series = _s.History.Series(r, now);
        Bytes todayBytes = _s.History.DayBytes(today);
        return new
        {
            range = name,
            n = series.Count,
            step = series.StepMinutes * 60,
            start = new DateTimeOffset(DateTime.SpecifyKind(series.Start, DateTimeKind.Local)).ToUnixTimeSeconds(),
            dl = series.Dl,
            ul = series.Ul,
            cpu = series.Cpu,
            ram = series.Ram,
            gpu = series.Gpu,
            totals = new
            {
                todayRx = Math.Round(todayBytes.Rx),
                todayTx = Math.Round(todayBytes.Tx),
                days = _s.History.LastDays(7, today).Select(d => new { d = HistoryStore.DayKey(d.Day), rx = d.Rx, tx = d.Tx }).ToArray(),
                months = _s.History.Months(6).Select(m => new { m = m.Month.ToString("yyyy-MM", Inv), rx = m.Rx, tx = m.Tx }).ToArray(),
            },
            top = new { d1 = Top(1, today), d7 = Top(7, today), d30 = Top(30, today) },
        };
    }

    private object Top(int days, DateTime today) =>
        _s.Totals.Top(days, today).Select(t => new { n = t.Name, k = t.Service ? "S" : "A", rx = t.Rx, tx = t.Tx }).ToArray();

    /// <summary>One short line for a Shortcut or a widget of the phone (port of Get-ShortText).</summary>
    public string ShortText(string field)
    {
        MonitorSnapshot s = _s.Snapshot();
        LangDb lang = _s.Lang;
        string state = lang.T(_s.Mode.Mode == NetMode.Local ? "short.local" : "short.on");
        string dl = s.DlMbps.ToString("0.0", Inv);
        string ul = s.UlMbps.ToString("0.0", Inv);
        string cpu = s.CpuPercent.ToString("0", Inv);
        string ram = s.RamPercent.ToString("0", Inv);
        switch (field)
        {
            case "state":
            case "etat":
                return state;
            case "speed":
            case "debit":
                return lang.Tf("short.speed", dl, ul);
            case "cpu":
                return lang.Tf("short.cpu", cpu);
            case "ram":
                return lang.Tf("short.ram", ram);
            default:
                return lang.Tf("short.all", state, dl, ul, cpu, ram);
        }
    }

    // ---- the commands

    private string ErrorText()
    {
        ModeController mode = _s.Mode;
        if (mode.ErrorKey != null) return _s.Lang.Tf(mode.ErrorKey, mode.ErrorArgs);
        return mode.ErrorText ?? "error";
    }

    /// <summary>Cuts or restores Internet; the answer comes as soon as the firewall is changed. <paramref name="plain"/> answers with a line of text (Shortcuts).</summary>
    private async Task<HttpResponse> SwitchAsync(NetMode target, bool plain)
    {
        AppLog.Info("remote: " + (target == NetMode.Local ? "cut Internet" : "restore Internet"));
        SwitchOutcome outcome = await _s.Mode.SwitchAsync(target).ConfigureAwait(false);
        string modeName = _s.Mode.Mode == NetMode.Local ? "LOCAL" : "INTERNET";
        switch (outcome)
        {
            case SwitchOutcome.Busy:
                return plain
                    ? HttpResponse.Text(409, _s.Lang.T("p.busy"))
                    : HttpResponse.Json(409, new { error = "busy", mode = modeName });
            case SwitchOutcome.Failed:
                {
                    string err = ErrorText();
                    return plain
                        ? HttpResponse.Text(500, _s.Lang.Tf("p.err", err))
                        : HttpResponse.Json(500, new { error = err, mode = modeName });
                }
            default:
                return plain ? HttpResponse.Text(200, ShortText("state")) : HttpResponse.Json(200, Status());
        }
    }

    private async Task<HttpResponse> CutAsync(string? m)
    {
        TimedCutKind? kind = m switch
        {
            "15" => TimedCutKind.Minutes15,
            "30" => TimedCutKind.Minutes30,
            "60" => TimedCutKind.Minutes60,
            "tomorrow" => TimedCutKind.TomorrowAt7,
            "cancel" => TimedCutKind.Cancel,
            _ => null,
        };
        if (kind == null) return HttpResponse.Json(400, new { error = "m" });
        AppLog.Info("remote: timed cut " + m);
        bool wasBusy = _s.Mode.Busy;
        bool ok = await _s.Mode.StartTimedCutAsync(kind.Value, quick: true).ConfigureAwait(false);
        string modeName = _s.Mode.Mode == NetMode.Local ? "LOCAL" : "INTERNET";
        if (!ok)
        {
            return wasBusy || _s.Mode.Busy && _s.Mode.ErrorKey == null && _s.Mode.ErrorText == null
                ? HttpResponse.Json(409, new { error = "busy", mode = modeName })
                : HttpResponse.Json(500, new { error = ErrorText(), mode = modeName });
        }
        return HttpResponse.Json(200, Status());
    }

    /// <summary>The announced restart or shutdown (what, and how many seconds are left): the phone shows a countdown with a Cancel button.</summary>
    public object PowerState()
    {
        string act;
        int secs = 0;
        lock (_lock)
        {
            if (_powerAct.Length > 0)
            {
                secs = (int)Math.Ceiling((_powerUntil - _s.UtcNow()).TotalSeconds);
                if (secs <= 0)
                {
                    _powerAct = "";
                    secs = 0;
                }
            }
            act = _powerAct;
        }
        return new { act, secs };
    }

    private HttpResponse Power(string? action)
    {
        string a = action ?? "";
        if (a != "lock" && a != "screen" && a != "sleep" && a != "restart" && a != "shutdown" && a != "cancel")
            return HttpResponse.Json(400, new { error = "action" });
        bool scheduled;
        lock (_lock) scheduled = _powerAct.Length > 0 && _powerUntil > _s.UtcNow();
        if ((a == "restart" || a == "shutdown") && scheduled)
            return HttpResponse.Json(409, new { error = "already scheduled", power = PowerState() });
        AppLog.Info("remote: power action " + a);

        string? error;
        switch (a)
        {
            case "lock":
                error = _s.Power.Lock();
                break;
            case "screen":
                error = _s.Power.ScreenOff();
                break;
            case "sleep":
                error = null;   // done after the answer is sent
                break;
            case "cancel":
                error = _s.Power.CancelShutdown();
                if (error == null) lock (_lock) _powerAct = "";
                break;
            default:
                error = _s.Power.Shutdown(a == "restart", PowerSeconds, _s.Lang.T("power.reason"));
                if (error == null)
                {
                    lock (_lock)
                    {
                        _powerAct = a;
                        _powerUntil = _s.UtcNow().AddSeconds(PowerSeconds);
                    }
                }
                break;
        }
        if (error != null) return HttpResponse.Json(500, new { error, power = PowerState() });
        if (a == "sleep")
        {
            // the answer has to leave before the PC falls asleep
            _ = Task.Run(async () =>
            {
                await Task.Delay(_s.SleepDelayMs).ConfigureAwait(false);
                string? sleepError = _s.Power.Sleep();
                if (sleepError != null) AppLog.Info("remote: sleep failed: " + sleepError);
            });
        }
        return HttpResponse.Json(200, new { ok = true, act = a, power = PowerState() });
    }
}
