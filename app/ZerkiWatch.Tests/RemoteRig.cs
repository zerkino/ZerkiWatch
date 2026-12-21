using System.Net;
using System.Text.Json;
using Xunit;
using ZerkiWatch.Core.Apps;
using ZerkiWatch.Core.Firewall;
using ZerkiWatch.Core.History;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Modes;
using ZerkiWatch.Core.Monitoring;
using ZerkiWatch.Core.Platform;
using ZerkiWatch.Core.Remote;

namespace ZerkiWatch.Tests;

/// <summary>A firewall for the remote that only remembers what it was asked.</summary>
public sealed class FakeRemoteFirewall : IRemoteFirewall
{
    private readonly List<string> _calls = new();

    /// <summary>When set, Allow throws it (after noting the call).</summary>
    public Exception? FailOnAllow { get; set; }

    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (_calls) return _calls.ToArray();
        }
    }

    public void Allow(int port)
    {
        lock (_calls) _calls.Add("allow " + port);
        if (FailOnAllow != null) throw FailOnAllow;
    }

    public void Remove()
    {
        lock (_calls) _calls.Add("remove");
    }
}

/// <summary>
/// Everything the iPhone remote needs, made of fakes: a firewall that remembers, power actions that only note what was asked, canned numbers and a clock
/// that stands still (the tests move it). The language is English.
/// </summary>
public sealed class RemoteRig : IDisposable
{
    public const string Pin = "123456";
    public const string Client = "192.168.1.50";
    private const double GB = 1024.0 * 1024.0 * 1024.0;

    private TaskCompletionSource<bool>? _testsGate;

    public RemoteRig()
    {
        Directory.CreateDirectory(Dir);
        DateTime real = DateTime.UtcNow;
        UtcNow = new DateTime(real.Ticks - real.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
        Lang = LangDb.LoadEmbedded();
        Lang.Select("en");
        Firewall = new FakeFirewall { Delay = 0 };
        Power = new FakePowerActions();
        Mode = new ModeController(Firewall, Dir, RunTestsAsync, () => UtcNow);
        History = new HistoryStore(Dir);
        Totals = new AppTotals(Dir);
        PinStore = new PinStore(Dir);
        PinStore.Set(Pin);
        Gate = new PinGate(() => UtcNow);
        Snapshot = new MonitorSnapshot
        {
            DlMbps = 94.37,
            UlMbps = 6.2,
            HistDl = new[] { 80.0, 90.0, 94.37 },
            HistUl = new[] { 5.0, 6.0, 6.2 },
            LinkMbps = 1000,
            Apps = new[] { new AppRow("Chrome", 61.2), new AppRow("Steam", 22.4) },
            Services = new[] { new AppRow("Windows Update", 4.2) },
            EtwStatus = "ok",
            CpuPercent = 23.4,
            RamPercent = 61.2,
            RamUsedBytes = 20L * 1024 * 1024 * 1024,
            RamTotalBytes = 32L * 1024 * 1024 * 1024,
            Hardware = new HardwareSample
            {
                GpuAvailable = true,
                GpuPercent = 41,
                GpuName = "Test GPU",
                VramUsedBytes = 4.3 * GB,
                VramTotalBytes = 12 * GB,
                Disks = new[] { new DiskInfo("C:", "Windows", false, 931L * 1024 * 1024 * 1024, 412L * 1024 * 1024 * 1024, true, 3, 0, 0) },
            },
        };
        Services = new RemoteServices
        {
            Mode = Mode,
            Snapshot = () => Snapshot,
            History = History,
            Totals = Totals,
            Pin = PinStore,
            Gate = Gate,
            Power = Power,
            Now = () => UtcNow.ToLocalTime(),
            UtcNow = () => UtcNow,
            Lang = Lang,
            SleepDelayMs = 30,
        };
        Api = new RemoteApi(Services);
    }

    public string Dir { get; } = Path.Combine(Path.GetTempPath(), "zw-remote-" + Guid.NewGuid().ToString("N"));

    /// <summary>The clock of the remote. It stands still until a test moves it.</summary>
    public DateTime UtcNow { get; set; }

    public FakeFirewall Firewall { get; }

    public FakePowerActions Power { get; }

    public NetTests Tests { get; set; } = new(true, true);

    public MonitorSnapshot Snapshot { get; set; }

    public ModeController Mode { get; }

    public HistoryStore History { get; }

    public AppTotals Totals { get; }

    public PinStore PinStore { get; }

    public PinGate Gate { get; }

    public LangDb Lang { get; }

    public RemoteServices Services { get; }

    public RemoteApi Api { get; }

    /// <summary>Makes the two network tests wait until <see cref="ReleaseTests"/> (the answer of a switch must not wait for them).</summary>
    public void HoldTests()
    {
        _testsGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public void ReleaseTests()
    {
        _testsGate?.TrySetResult(true);
    }

    private async Task<NetTests> RunTestsAsync()
    {
        TaskCompletionSource<bool>? gate = _testsGate;
        if (gate != null) await gate.Task.ConfigureAwait(false);
        return Tests;
    }

    /// <summary>Waits until no change and no test is running.</summary>
    public async Task IdleAsync()
    {
        for (int i = 0; i < 300 && Mode.Busy; i++) await Task.Delay(10);
        Assert.False(Mode.Busy);
    }

    /// <summary>Calls the API like the web server would: <paramref name="pathAndQuery"/> is "/api/status?x=1"; <paramref name="pin"/> null sends no code.</summary>
    public Task<HttpResponse> Call(string method, string pathAndQuery, string? pin = Pin, string remote = Client)
    {
        string path = pathAndQuery;
        string query = "";
        int q = pathAndQuery.IndexOf('?');
        if (q >= 0)
        {
            path = pathAndQuery.Substring(0, q);
            query = pathAndQuery.Substring(q + 1);
        }
        var headers = new Dictionary<string, string>(StringComparer.Ordinal);
        if (pin != null) headers["x-pin"] = pin;
        var request = new HttpRequest
        {
            Method = method,
            Path = path,
            Query = HttpReader.ParseQuery(query),
            Headers = headers,
            Remote = IPAddress.Parse(remote),
        };
        return Api.HandleAsync(request, CancellationToken.None);
    }

    public static JsonDocument Json(HttpResponse response) => JsonDocument.Parse(response.Body);

    public static string Header(HttpResponse response, string name)
    {
        foreach (KeyValuePair<string, string> h in response.Headers)
        {
            if (string.Equals(h.Key, name, StringComparison.OrdinalIgnoreCase)) return h.Value;
        }
        return "";
    }

    public static string Iso(DateTime utc) => utc.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);

    public void Dispose()
    {
        ReleaseTests();
        try { Directory.Delete(Dir, true); } catch { }
    }
}
