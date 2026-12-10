using System.Xml.Linq;
using Xunit;
using Xunit.Abstractions;
using ZerkiWatch.Core.Alerts;
using ZerkiWatch.Core.Platform;

namespace ZerkiWatch.Tests;

[Collection("system")]
public class PlatformTests
{
    private readonly ITestOutputHelper _out;

    public PlatformTests(ITestOutputHelper output)
    {
        _out = output;
    }

    private static string UniqueName() => "ZerkiWatchCiTest" + Guid.NewGuid().ToString("N");

    // ---------- one instance at a time ----------

    [Fact]
    public void ASecondStartIsNotTheFirstAndWakesTheFirstUp()
    {
        string name = UniqueName();
        using var first = new SingleInstance(name);
        Assert.True(first.IsFirst);
        using var woke = new ManualResetEventSlim();
        first.ListenForShow(() => woke.Set());

        using (var second = new SingleInstance(name))
        {
            Assert.False(second.IsFirst);
            second.SignalFirst();
            Assert.True(woke.Wait(3000), "the first instance was not woken up");
        }

        using var third = new SingleInstance(name);
        Assert.False(third.IsFirst);   // the first one is still there
    }

    [Fact]
    public void OnceTheFirstHasEndedTheNextStartIsTheFirst()
    {
        string name = UniqueName();
        var a = new SingleInstance(name);
        Assert.True(a.IsFirst);
        a.Dispose();
        using var b = new SingleInstance(name);
        Assert.True(b.IsFirst);
    }

    [Fact]
    public void TheScriptVersionIsRecognizedByItsMutex()
    {
        using var m = new Mutex(false, SingleInstance.OldScriptMutex);
        Assert.True(SingleInstance.OldScriptRunning());
    }

    // ---------- start with Windows ----------

    [Fact]
    public void TheTaskXmlIsWellFormedAndKeepsOddCharacters()
    {
        string exe = @"C:\Program Files\Zerki & Co\ZerkiWatch.exe";
        string user = @"PC\Big <Boss>";
        string xml = Autostart.BuildXml(exe, "tray", user);
        XDocument doc = XDocument.Parse(xml);
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        Assert.Equal(exe, doc.Descendants(ns + "Command").Single().Value);
        Assert.Equal("tray", doc.Descendants(ns + "Arguments").Single().Value);
        Assert.Equal(@"C:\Program Files\Zerki & Co", doc.Descendants(ns + "WorkingDirectory").Single().Value);
        Assert.All(doc.Descendants(ns + "UserId"), u => Assert.Equal(user, u.Value));
        Assert.Equal("HighestAvailable", doc.Descendants(ns + "RunLevel").Single().Value);
        Assert.Equal("PT15S", doc.Descendants(ns + "Delay").Single().Value);
        Assert.Equal("PT0S", doc.Descendants(ns + "ExecutionTimeLimit").Single().Value);
        Assert.Equal("false", doc.Descendants(ns + "DisallowStartIfOnBatteries").Single().Value);
    }

    [Fact]
    public void TheStartupTaskIsCreatedReadBackAndRemovedByWindows()
    {
        string name = "ZerkiWatchCiTest";
        Autostart.Set(false, null, name);
        Assert.False(Autostart.IsEnabled(name));

        string exe = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        string? error = Autostart.Set(true, exe, name);
        _out.WriteLine("create: " + (error ?? "ok"));
        Assert.Null(error);
        try
        {
            Assert.True(Autostart.IsEnabled(name));
            string? xml = Autostart.ReadXml(name);
            Assert.NotNull(xml);
            _out.WriteLine(xml);
            Assert.Contains("HighestAvailable", xml);
            Assert.Contains("cmd.exe", xml, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("tray", xml);
            Assert.Contains("PT15S", xml);
        }
        finally
        {
            Assert.Null(Autostart.Set(false, null, name));
        }
        Assert.False(Autostart.IsEnabled(name));
    }

    [Fact]
    public void AMissingProgramIsReportedAndNoTaskIsLeftBehind()
    {
        string name = "ZerkiWatchCiTest2";
        string? error = Autostart.Set(true, @"C:\no\such\folder\ZerkiWatch.exe", name);
        Assert.NotNull(error);
        Assert.False(Autostart.IsEnabled(name));
    }

    // ---------- alerts ----------

    private static readonly DateTime T0 = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void AlertsAreOffByDefault()
    {
        var e = new AlertEngine();
        for (int i = 0; i < 60; i++) Assert.Empty(e.Check(9000, "Steam", true, false, T0.AddMinutes(i * 10)));
    }

    [Fact]
    public void TrafficMustStayHighForTenSecondsAndThenAlertsOnlyOnce()
    {
        var e = new AlertEngine { SpeedLimitMbps = 100 };
        for (int i = 0; i < 9; i++) Assert.Empty(e.Check(120, "Steam", false, false, T0));
        Alert a = Assert.Single(e.Check(120, "Steam", false, false, T0));
        Assert.Equal(AlertKind.Speed, a.Kind);
        Assert.Equal("Steam", a.App);
        Assert.Equal(120, a.Mbps);
        for (int i = 0; i < 40; i++) Assert.Empty(e.Check(130, "Steam", false, false, T0));   // still high: no second alert
    }

    [Fact]
    public void TheSpeedAlertIsArmedAgainOnlyBelowSeventyPercentOfTheLimit()
    {
        var e = new AlertEngine { SpeedLimitMbps = 100 };
        for (int i = 0; i < 10; i++) e.Check(150, "a", false, false, T0);
        for (int i = 0; i < 20; i++) e.Check(80, "a", false, false, T0);   // lower, but not under 70
        for (int i = 0; i < 15; i++) Assert.Empty(e.Check(150, "a", false, false, T0));
        for (int i = 0; i < 3; i++) e.Check(50, "a", false, false, T0);     // calm: armed again
        for (int i = 0; i < 9; i++) Assert.Empty(e.Check(150, "a", false, false, T0));
        Assert.Single(e.Check(150, "a", false, false, T0));
    }

    [Fact]
    public void ACalmSecondInTheMiddleRestartsTheCount()
    {
        var e = new AlertEngine { SpeedLimitMbps = 100 };
        for (int i = 0; i < 6; i++) Assert.Empty(e.Check(150, "a", false, false, T0));
        Assert.Empty(e.Check(10, "a", false, false, T0));
        for (int i = 0; i < 9; i++) Assert.Empty(e.Check(150, "a", false, false, T0));
        Assert.Single(e.Check(150, "a", false, false, T0));
    }

    [Fact]
    public void InternetCutForTooLongAlertsOnceAndStartsOverAfterTheReturn()
    {
        var e = new AlertEngine { CutMinutes = 30 };
        Assert.Empty(e.Check(0, "", true, false, T0));
        Assert.Empty(e.Check(0, "", true, false, T0.AddMinutes(29.9)));
        Alert a = Assert.Single(e.Check(0, "", true, false, T0.AddMinutes(30)));
        Assert.Equal(AlertKind.Cut, a.Kind);
        Assert.Equal(30, a.Minutes);
        Assert.Empty(e.Check(0, "", true, false, T0.AddMinutes(31)));
        Assert.Empty(e.Check(0, "", false, false, T0.AddMinutes(32)));   // Internet is back
        Assert.Empty(e.Check(0, "", true, false, T0.AddMinutes(33)));
        Assert.Single(e.Check(0, "", true, false, T0.AddMinutes(63)));
    }

    [Fact]
    public void ACutThatEndsByItselfNeverAlerts()
    {
        var e = new AlertEngine { CutMinutes = 5 };
        for (int m = 0; m < 20; m++) Assert.Empty(e.Check(0, "", true, true, T0.AddMinutes(m)));
    }

    [Fact]
    public void BothAlertsInTheSameSecondAreBothGiven()
    {
        var e = new AlertEngine { SpeedLimitMbps = 10, CutMinutes = 1 };
        for (int i = 0; i < 9; i++) e.Check(50, "x", true, false, T0);
        IReadOnlyList<Alert> both = e.Check(50, "x", true, false, T0.AddMinutes(2));
        Assert.Equal(2, both.Count);
        Assert.Contains(both, a => a.Kind == AlertKind.Speed);
        Assert.Contains(both, a => a.Kind == AlertKind.Cut);
    }

    [Fact]
    public void TheLimitsAreKeptInsideTheirRange()
    {
        var e = new AlertEngine { SpeedLimitMbps = -5, CutMinutes = 99999 };
        Assert.Equal(0, e.SpeedLimitMbps);
        Assert.Equal(1440, e.CutMinutes);
        e.SpeedLimitMbps = 123456;
        Assert.Equal(10000, e.SpeedLimitMbps);
    }
}
