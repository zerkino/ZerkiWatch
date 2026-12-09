using System.Globalization;
using Xunit;
using ZerkiWatch.Core.Firewall;
using ZerkiWatch.Core.Modes;

namespace ZerkiWatch.Tests;

public class ModeControllerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zw-mode-" + Guid.NewGuid().ToString("N"));
    private DateTime _now = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private string ModeFile => Path.Combine(_dir, "mode.txt");

    private string CutFile => Path.Combine(_dir, "cut-until.txt");

    private ModeController Make(FakeFirewall fw, NetTests? tests = null)
    {
        fw.Delay = 0;
        NetTests t = tests ?? new NetTests(true, true);
        return new ModeController(fw, _dir, () => Task.FromResult(t), () => _now);
    }

    [Fact]
    public async Task CuttingInternetChangesTheModeSavesItAndRunsTheTests()
    {
        var fw = new FakeFirewall();
        ModeController mc = Make(fw, new NetTests(false, true));
        int changes = 0;
        mc.Changed += (_, _) => Interlocked.Increment(ref changes);

        await mc.SetAsync(NetMode.Local);

        Assert.Equal(NetMode.Local, mc.Mode);
        Assert.Equal(NetMode.Local, fw.Mode);
        Assert.False(mc.Busy);
        Assert.False(mc.Switching);
        Assert.Equal(new NetTests(false, true), mc.Tests);
        Assert.Equal("LOCAL", File.ReadAllText(ModeFile));
        Assert.True(changes >= 2);   // at least "started" and "finished"
        Assert.Null(mc.ErrorKey);
        Assert.Null(mc.ErrorText);
    }

    [Fact]
    public async Task ToggleGoesBackAndForth()
    {
        var fw = new FakeFirewall();
        ModeController mc = Make(fw);
        await mc.ToggleAsync();
        Assert.Equal(NetMode.Local, mc.Mode);
        await mc.ToggleAsync();
        Assert.Equal(NetMode.Internet, mc.Mode);
        Assert.Equal("INTERNET", File.ReadAllText(ModeFile));
    }

    [Fact]
    public async Task AFailedChangeKeepsTheRealModeAndReportsTheLangKey()
    {
        var fw = new FakeFirewall { FailWith = new FirewallException("err.fw_stopped") };
        ModeController mc = Make(fw);

        await mc.SetAsync(NetMode.Local);

        Assert.Equal(NetMode.Internet, mc.Mode);
        Assert.Equal("err.fw_stopped", mc.ErrorKey);
        Assert.Null(mc.ErrorText);
        Assert.Null(mc.Tests);   // the tests are not run after a failure
        Assert.False(mc.Busy);
        Assert.False(File.Exists(ModeFile) && File.ReadAllText(ModeFile) == "LOCAL");
    }

    [Fact]
    public async Task AnUnexpectedErrorIsShownAsPlainText()
    {
        var fw = new FakeFirewall { FailWith = new InvalidOperationException("boom") };
        ModeController mc = Make(fw);
        await mc.SetAsync(NetMode.Local);
        Assert.Null(mc.ErrorKey);
        Assert.Equal("boom", mc.ErrorText);
    }

    [Fact]
    public async Task ASecondRequestWhileOneIsRunningIsIgnored()
    {
        var fw = new FakeFirewall();
        ModeController mc = Make(fw);
        fw.Delay = 400;
        Task first = mc.SetAsync(NetMode.Local);
        for (int i = 0; i < 200 && !mc.Busy; i++) await Task.Delay(10);
        Assert.True(mc.Busy);
        Assert.True(mc.Switching);

        await mc.SetAsync(NetMode.Internet);   // returns at once, changes nothing
        Assert.Equal(NetMode.Internet, fw.Mode);   // the first change is not done yet

        await first;
        Assert.Equal(NetMode.Local, mc.Mode);
        Assert.Equal(NetMode.Local, fw.Mode);
    }

    [Fact]
    public void LoadCachedReadsTheTwoSmallFiles()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(ModeFile, "LOCAL\r\n");
        File.WriteAllText(CutFile, "2026-12-08T12:15:00.0000000Z");
        var mc = Make(new FakeFirewall());
        mc.LoadCached();
        Assert.Equal(NetMode.Local, mc.Mode);
        Assert.Equal(new DateTime(2026, 12, 8, 12, 15, 0, DateTimeKind.Utc), mc.CutUntilUtc);
    }

    [Fact]
    public void LoadCachedIgnoresGarbage()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(ModeFile, "WHATEVER");
        File.WriteAllText(CutFile, "not a date");
        var mc = Make(new FakeFirewall());
        mc.LoadCached();
        Assert.Equal(NetMode.Internet, mc.Mode);
        Assert.Null(mc.CutUntilUtc);
    }

    [Fact]
    public async Task RefreshFollowsAChangeMadeElsewhere()
    {
        var fw = new FakeFirewall();
        ModeController mc = Make(fw);
        int changes = 0;
        mc.Changed += (_, _) => changes++;
        fw.Mode = NetMode.Local;   // the iPhone or the other version cut Internet
        await mc.RefreshAsync();
        Assert.Equal(NetMode.Local, mc.Mode);
        Assert.Equal("LOCAL", File.ReadAllText(ModeFile));
        Assert.Equal(1, changes);
        await mc.RefreshAsync();   // nothing new: no event
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task RetestRunsOnlyTheTests()
    {
        var fw = new FakeFirewall();
        int runs = 0;
        var mc = new ModeController(fw, _dir, () => { runs++; return Task.FromResult(new NetTests(true, false)); }, () => _now);
        await mc.RetestAsync();
        Assert.Equal(1, runs);
        Assert.Equal(new NetTests(true, false), mc.Tests);
        Assert.Equal(NetMode.Internet, fw.Mode);
        Assert.False(mc.Busy);
    }

    [Fact]
    public async Task ATestThatThrowsCountsAsNothingReachable()
    {
        var mc = new ModeController(new FakeFirewall { Delay = 0 }, _dir, () => throw new InvalidOperationException("no"), () => _now);
        await mc.RetestAsync();
        Assert.Equal(new NetTests(false, false), mc.Tests);
    }

    [Fact]
    public async Task TimedCutCutsRemembersTheTimeAndBringsInternetBack()
    {
        var fw = new FakeFirewall();
        ModeController mc = Make(fw);
        DateTime? announced = null;
        bool ended = false;
        mc.TimedCutStarted += (_, until) => announced = until;
        mc.TimedCutEnded += (_, _) => ended = true;

        Assert.True(await mc.StartTimedCutAsync(TimedCutKind.Minutes15));

        DateTime expected = _now.AddMinutes(15);
        Assert.Equal(NetMode.Local, mc.Mode);
        Assert.Equal(expected, mc.CutUntilUtc);
        Assert.Equal(expected, announced);
        Assert.Equal(expected, DateTime.Parse(File.ReadAllText(CutFile), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime());

        _now = _now.AddMinutes(14);
        await mc.TickAsync();
        Assert.Equal(NetMode.Local, mc.Mode);   // not yet
        Assert.False(ended);

        _now = _now.AddMinutes(1);
        await mc.TickAsync();
        Assert.Equal(NetMode.Internet, mc.Mode);
        Assert.Equal(NetMode.Internet, fw.Mode);
        Assert.Null(mc.CutUntilUtc);
        Assert.False(File.Exists(CutFile));
        Assert.True(ended);
    }

    [Theory]
    [InlineData(TimedCutKind.Minutes30, 30)]
    [InlineData(TimedCutKind.Minutes60, 60)]
    public async Task TimedCutDurations(TimedCutKind kind, int minutes)
    {
        ModeController mc = Make(new FakeFirewall());
        await mc.StartTimedCutAsync(kind);
        Assert.Equal(_now.AddMinutes(minutes), mc.CutUntilUtc);
    }

    [Fact]
    public async Task TomorrowAtSevenIsInTheFutureAtSevenLocalTime()
    {
        _now = DateTime.UtcNow;
        ModeController mc = Make(new FakeFirewall());
        await mc.StartTimedCutAsync(TimedCutKind.TomorrowAt7);
        Assert.NotNull(mc.CutUntilUtc);
        DateTime local = mc.CutUntilUtc!.Value.ToLocalTime();
        Assert.Equal(7, local.Hour);
        Assert.Equal(0, local.Minute);
        Assert.True(mc.CutUntilUtc > _now);
        Assert.True(mc.CutUntilUtc < _now.AddHours(33));
    }

    [Fact]
    public async Task RestoringInternetForgetsTheTimer()
    {
        ModeController mc = Make(new FakeFirewall());
        await mc.StartTimedCutAsync(TimedCutKind.Minutes60);
        Assert.True(File.Exists(CutFile));
        await mc.SetAsync(NetMode.Internet);
        Assert.Null(mc.CutUntilUtc);
        Assert.False(File.Exists(CutFile));
    }

    [Fact]
    public async Task CancelKeepsTheCutButForgetsTheReturnTime()
    {
        ModeController mc = Make(new FakeFirewall());
        await mc.StartTimedCutAsync(TimedCutKind.Minutes15);
        Assert.True(await mc.StartTimedCutAsync(TimedCutKind.Cancel));
        Assert.Null(mc.CutUntilUtc);
        Assert.False(File.Exists(CutFile));
        Assert.Equal(NetMode.Local, mc.Mode);
    }

    [Fact]
    public async Task RefreshForgetsTheTimerWhenInternetWasRestoredByAnotherWay()
    {
        var fw = new FakeFirewall();
        ModeController mc = Make(fw);
        await mc.StartTimedCutAsync(TimedCutKind.Minutes15);
        fw.Mode = NetMode.Internet;   // restored from the iPhone, say
        await mc.RefreshAsync();
        Assert.Null(mc.CutUntilUtc);
        Assert.False(File.Exists(CutFile));
    }

    [Fact]
    public async Task TimedCutFailsWhenTheFirewallCannotBeChanged()
    {
        var fw = new FakeFirewall { FailWith = new FirewallException("err.fw_stopped") };
        ModeController mc = Make(fw);
        Assert.False(await mc.StartTimedCutAsync(TimedCutKind.Minutes15));
        Assert.Null(mc.CutUntilUtc);
        Assert.Equal("err.fw_stopped", mc.ErrorKey);
    }
}
