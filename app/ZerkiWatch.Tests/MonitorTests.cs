using Xunit;
using Xunit.Abstractions;
using ZerkiWatch.Core.Apps;
using ZerkiWatch.Core.Monitoring;

namespace ZerkiWatch.Tests;

[Collection("system")]
public class MonitorTests
{
    private readonly ITestOutputHelper _out;

    public MonitorTests(ITestOutputHelper output)
    {
        _out = output;
    }

    [Fact]
    public void NetSamplerReturnsSpeedsThatAreNeverNegative()
    {
        var s = new NetSampler();
        s.Sample();
        Thread.Sleep(400);
        (double dl, double ul) = s.Sample();
        _out.WriteLine("adapters: [" + s.AdapterName + "] link " + s.LinkMbps + " Mbps, dl " + dl + ", ul " + ul);
        Assert.True(dl >= 0 && dl < 20000);
        Assert.True(ul >= 0 && ul < 20000);
        Assert.True(s.TotalRxBytes >= 0 && s.TotalTxBytes >= 0);
    }

    [Fact]
    public void PickAdaptersNeverThrowsAndSkipsLoopback()
    {
        var list = NetSampler.PickAdapters();
        foreach (var ni in list)
        {
            _out.WriteLine(ni.Name + " | " + ni.Description + " | " + ni.NetworkInterfaceType);
            Assert.NotEqual(System.Net.NetworkInformation.NetworkInterfaceType.Loopback, ni.NetworkInterfaceType);
        }
    }

    [Fact]
    public void MemoryAndProcessorAreSane()
    {
        var s = new SystemSampler();
        (long used, long total, double pct) = s.Memory();
        _out.WriteLine("RAM " + used / 1048576 + " / " + total / 1048576 + " MB (" + pct.ToString("0.0") + " %)");
        Assert.True(total > 256L * 1024 * 1024);
        Assert.InRange(used, 1, total);
        Assert.InRange(pct, 0.1, 100);

        Assert.Equal(0, s.CpuPercent());   // first call: nothing to compare with
        Thread.Sleep(300);
        double cpu = s.CpuPercent();
        _out.WriteLine("CPU " + cpu.ToString("0.0") + " %");
        Assert.InRange(cpu, 0, 100);
    }

    [Fact]
    public void OneTickBuildsACompleteSnapshotAndTheHistoryGrows()
    {
        using var m = new MonitorService();
        MonitorSnapshot? seen = null;
        m.Updated += s => seen = s;

        MonitorSnapshot a = m.Tick();
        Thread.Sleep(200);
        MonitorSnapshot b = m.Tick();

        Assert.Same(b, m.Latest);
        Assert.Same(b, seen);
        Assert.Single(a.HistDl);
        Assert.Equal(2, b.HistDl.Count);
        Assert.Equal(2, b.HistUl.Count);
        Assert.True(b.RamTotalBytes > 0);
        Assert.InRange(b.RamPercent, 0.1, 100);
        Assert.InRange(b.CpuPercent, 0, 100);
        Assert.NotNull(b.Apps);
        Assert.NotNull(b.Services);
        Assert.Equal("starting", b.EtwStatus);   // the trace was not started in this test
        _out.WriteLine("adapter [" + b.AdapterName + "], dl " + b.DlMbps.ToString("0.000") + " Mbps");
    }

    [Fact]
    public void TheHistoryKeepsTheLast40Samples()
    {
        using var m = new MonitorService();
        MonitorSnapshot last = m.Tick();
        for (int i = 0; i < 44; i++) last = m.Tick();
        Assert.Equal(40, last.HistDl.Count);
        Assert.Equal(40, last.HistUl.Count);
    }

    [Fact]
    public async Task TheRealMonitorRunsOnItsOwnAndStopsCleanly()
    {
        using var m = new MonitorService();
        int updates = 0;
        m.Updated += _ => Interlocked.Increment(ref updates);
        m.Start();
        for (int i = 0; i < 60 && Volatile.Read(ref updates) < 2; i++) await Task.Delay(100);
        m.Stop();
        int after = Volatile.Read(ref updates);
        _out.WriteLine("updates: " + after + ", trace: " + m.Latest.EtwStatus + ", apps: " + m.Latest.Apps.Count + ", services: " + m.Latest.Services.Count);
        Assert.True(after >= 2);
        await Task.Delay(1500);
        Assert.Equal(after, Volatile.Read(ref updates));   // nothing after Stop
    }

    [Fact]
    public void TheDemoIsFullOfLifeAndTheSameEveryTime()
    {
        MonitorSnapshot Take()
        {
            using var d = new DemoMonitor();
            d.Start();
            MonitorSnapshot s = d.Latest;
            d.Stop();
            return s;
        }

        MonitorSnapshot x = Take();
        MonitorSnapshot y = Take();
        Assert.Equal(40, x.HistDl.Count);
        Assert.Equal(x.HistDl, y.HistDl);
        Assert.Equal("ok", x.EtwStatus);
        Assert.True(x.Apps.Count >= 10);
        Assert.True(x.Services.Count >= 3);
        for (int i = 1; i < x.Apps.Count - 1; i++) Assert.True(x.Apps[i - 1].Mbps >= x.Apps[i].Mbps);
        Assert.Equal(0, x.Apps[^1].Mbps);   // a quiet row, shown "--"
        Assert.InRange(x.CpuPercent, 0, 100);
        Assert.InRange(x.RamPercent, 0, 100);
        Assert.True(x.Apps.Any(a => a.Mbps > 0 && a.Mbps < 0.01), "the demo must show the tiny rates too (kbps / bps)");
    }

    [Fact]
    public void TheDemoKeepsMovingWhenStarted()
    {
        using var d = new DemoMonitor();
        int n = 0;
        d.Updated += _ => Interlocked.Increment(ref n);
        d.Start();
        Thread.Sleep(2300);
        d.Stop();
        Assert.True(n >= 1, "got " + n);
    }
}
