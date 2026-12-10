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

        // the curves are already full when the window opens
        Assert.Equal(60, x.HistCpu.Count);
        Assert.Equal(60, x.HistRam.Count);
        Assert.Equal(60, x.HistGpu.Count);
        Assert.Equal(x.HistCpu, y.HistCpu);
        Assert.All(x.HistGpu, v => Assert.InRange(v, 0, 100));
        Assert.True(x.Hardware.GpuAvailable);
        Assert.InRange(x.Hardware.GpuPercent, 0, 100);
        Assert.NotEmpty(x.Hardware.GpuName);
        Assert.InRange(x.Hardware.VramUsedBytes, 1, x.Hardware.VramTotalBytes);
        Assert.Equal(3, x.Hardware.Disks.Count);
        Assert.Contains(x.Hardware.AllDrives, d => d.Removable);
        Assert.All(x.Hardware.Disks, d => Assert.InRange(d.UsedBytes, 1, d.TotalBytes));
    }

    [Fact]
    public void TheDemoShowsOnlyTheDisksThatWereChosen()
    {
        using var d = new DemoMonitor();
        d.WantedDisks = new[] { "D:" };
        d.Start();
        MonitorSnapshot s = d.Latest;
        d.Stop();
        Assert.Equal("D:", Assert.Single(s.Hardware.Disks).Letter);
        Assert.True(s.Hardware.AllDrives.Count >= 4);   // the list of every disk stays complete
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
    [Fact]
    public void ACategoryIsReadOnceForAllItsInstancesAndRatesNeedTwoReads()
    {
        var rates = new CategoryRates("Processor", ("% Processor Time", false));
        Dictionary<string, double[]>? first = rates.Read();
        Assert.NotNull(first);
        Assert.True(first!.ContainsKey("_Total"), "instances: " + string.Join(", ", first.Keys));
        Assert.True(double.IsNaN(first["_Total"][0]), "no previous sample yet");

        double spin = 0;
        var end = DateTime.UtcNow.AddMilliseconds(400);
        while (DateTime.UtcNow < end) spin += Math.Sqrt(spin + 1);   // keep one core busy for a moment
        Dictionary<string, double[]>? second = rates.Read();
        Assert.NotNull(second);
        double v = second!["_Total"][0];
        _out.WriteLine("processor _Total " + v.ToString("0.0") + " % (" + second.Count + " instances, spin " + spin.ToString("0") + ")");
        Assert.InRange(v, 0, 100);
    }

    [Fact]
    public void ARawCounterGivesItsValueRightAway()
    {
        var mem = new CategoryRates("Memory", ("Available MBytes", true));
        Dictionary<string, double[]>? rows = mem.Read();
        Assert.NotNull(rows);
        double mb = rows!.Values.First()[0];
        _out.WriteLine("available memory " + mb + " MB, instance [" + rows.Keys.First() + "]");
        Assert.InRange(mb, 1, 100_000_000);
    }

    [Fact]
    public void AMissingCategoryGivesNullAndNeverThrows()
    {
        var none = new CategoryRates("No Such Category At All", ("x", false));
        Assert.Null(none.Read());
    }

    [Fact]
    public void LogicalDiskCountersAreReadForEveryDrive()
    {
        var rates = new CategoryRates("LogicalDisk", ("% Disk Time", false), ("Disk Read Bytes/sec", false), ("Disk Write Bytes/sec", false));
        Assert.NotNull(rates.Read());
        Thread.Sleep(400);
        Dictionary<string, double[]>? rows = rates.Read();
        Assert.NotNull(rows);
        foreach ((string name, double[] v) in rows!) _out.WriteLine("LogicalDisk [" + name + "] time " + v[0].ToString("0.0") + " read " + v[1].ToString("0") + " write " + v[2].ToString("0"));
        Assert.True(rows.ContainsKey("C:") || rows.ContainsKey("_Total"), "instances: " + string.Join(", ", rows.Keys));
        double[] row = rows.ContainsKey("C:") ? rows["C:"] : rows["_Total"];
        Assert.False(double.IsNaN(row[0]));
        Assert.True(row[1] >= 0 && row[2] >= 0);
    }

    [Fact]
    public void TheHardwareSamplerFindsTheDisksAndNeverFailsWithoutAGraphicsCard()
    {
        using var h = new HardwareSampler();
        HardwareSample a = h.Step();
        Thread.Sleep(400);
        HardwareSample b = h.Step();
        Assert.Same(b, h.Latest);
        _out.WriteLine("GPU: available " + b.GpuAvailable + ", " + b.GpuPercent.ToString("0.0") + " %, [" + b.GpuName + "], VRAM " + b.VramUsedBytes / 1048576 + " / " + b.VramTotalBytes / 1048576 + " MB");
        foreach (DriveEntry e in b.AllDrives) _out.WriteLine("drive " + e.Letter + " [" + e.Label + "] " + (e.Removable ? "removable" : "fixed") + " " + e.TotalBytes / 1048576 + " MB");
        foreach (DiskInfo d in b.Disks) _out.WriteLine("shown " + d.Letter + " " + d.UsedBytes / 1048576 + " / " + d.TotalBytes / 1048576 + " MB (" + d.UsedPercent.ToString("0.0") + " %), activity " + (d.HasActivity ? d.ActivityPercent.ToString("0.0") + " %, read " + d.ReadBytesPerSec.ToString("0") + ", write " + d.WriteBytesPerSec.ToString("0") : "n/a"));

        Assert.NotEmpty(b.AllDrives);
        Assert.NotEmpty(b.Disks);
        Assert.True(b.Disks.Count <= 4);
        Assert.NotEmpty(a.AllDrives);
        foreach (DiskInfo d in b.Disks)
        {
            Assert.Matches("^[A-Z]:$", d.Letter);
            Assert.True(d.TotalBytes > 0);
            Assert.InRange(d.UsedBytes, 0, d.TotalBytes);
            Assert.InRange(d.UsedPercent, 0, 100);
            Assert.InRange(d.ActivityPercent, 0, 100);
            Assert.True(d.ReadBytesPerSec >= 0 && d.WriteBytesPerSec >= 0);
        }
        Assert.InRange(b.GpuPercent, 0, 100);
        Assert.True(b.VramUsedBytes >= 0 && b.VramTotalBytes >= 0);
        if (!b.GpuAvailable) Assert.Equal(0, b.GpuPercent);
    }

    [Fact]
    public void TheChosenDisksAreTheOnesThatAreShown()
    {
        using var h = new HardwareSampler();
        h.Wanted = new[] { "c", "Z:" };   // Z: does not exist on a test machine
        HardwareSample s = h.Step();
        Assert.Equal("C:", Assert.Single(s.Disks).Letter);

        h.Wanted = Array.Empty<string>();
        Assert.Empty(h.Step().Disks);

        h.Wanted = null;
        Assert.NotEmpty(h.Step().Disks);
    }

    [Theory]
    [InlineData("c", "C:")]
    [InlineData("D:", "D:")]
    [InlineData(" e:\\ ", "E:")]
    [InlineData("", "")]
    [InlineData("12", "")]
    [InlineData("CD:", "")]
    [InlineData(null, "")]
    public void DriveLettersAreNormalized(string? input, string expected)
    {
        Assert.Equal(expected, HardwareSampler.NormalizeLetter(input));
    }

    [Fact]
    public void TheDisksLineOfTheSettingsFileIsReadLikeTheOldVersionDoes()
    {
        var cfg = new ZerkiWatch.Core.Config.ConfigFile("unused.txt");
        Assert.Null(HardwareSampler.WantedFromConfig(cfg));   // no line: the default disks

        cfg.Parse("Disks=C:,d:, ,x,12,C:\r\n");
        Assert.Equal(new[] { "C:", "D:", "X:" }, HardwareSampler.WantedFromConfig(cfg));

        cfg.Parse("Disks=\r\n");
        Assert.Empty(HardwareSampler.WantedFromConfig(cfg)!);   // a line with nothing: no disk at all

        HardwareSampler.WantedToConfig(cfg, new[] { "C:", "E:" });
        Assert.Equal("C:,E:", cfg.Get("Disks"));
        HardwareSampler.WantedToConfig(cfg, null);
        Assert.False(cfg.Has("Disks"));
    }

    [Fact]
    public void TheVideoMemorySizeIsReadWhateverWayTheDriverStoresIt()
    {
        long twelveGiB = 12L * 1024 * 1024 * 1024;
        Assert.Equal(twelveGiB, GpuInfo.Size(BitConverter.GetBytes(twelveGiB)));
        Assert.Equal(1073741824.0, GpuInfo.Size(new byte[] { 0, 0, 0, 0x40 }));   // four bytes only
        Assert.Equal(twelveGiB, GpuInfo.Size(twelveGiB));
        Assert.Equal(2147483648.0, GpuInfo.Size(int.MinValue));                   // a DWORD of 2 GB comes back negative
        Assert.Equal(3221225472.0, GpuInfo.Size(3221225472u));
        Assert.Equal(4096.0, GpuInfo.Size("4096"));
        Assert.Equal(0, GpuInfo.Size(null));
        Assert.Equal(0, GpuInfo.Size("no"));
        Assert.Equal(0, GpuInfo.Size(-5L));
    }

    [Fact]
    public void TheRegistryAnswerIsEitherNothingOrAUsableAdapter()
    {
        GpuAdapter? g = GpuInfo.ReadBest();
        _out.WriteLine(g == null ? "no adapter in the registry" : "adapter [" + g.Name + "] " + g.MemoryBytes / 1048576 + " MB");
        if (g != null)
        {
            Assert.True(g.MemoryBytes >= 0);
            Assert.False(string.IsNullOrWhiteSpace(g.Name));
        }
    }

    [Fact]
    public void ATickCarriesTheHardwareAndTheHistoriesKeep60Samples()
    {
        using var m = new MonitorService();
        m.Hardware.Step();
        MonitorSnapshot last = m.Tick();
        for (int i = 0; i < 64; i++) last = m.Tick();
        Assert.Equal(60, last.HistCpu.Count);
        Assert.Equal(60, last.HistRam.Count);
        Assert.Equal(60, last.HistGpu.Count);
        Assert.Equal(40, last.HistDl.Count);
        Assert.Same(m.Hardware.Latest, last.Hardware);
        Assert.NotEmpty(last.Hardware.Disks);
    }

    [Fact]
    public void ADiskThatIsFullShows100AndAnEmptyOneShows0()
    {
        Assert.Equal(100, new DiskInfo("C:", "", false, 1000, 1000, false, 0, 0, 0).UsedPercent);
        Assert.Equal(0, new DiskInfo("C:", "", false, 1000, 0, false, 0, 0, 0).UsedPercent);
        Assert.Equal(0, new DiskInfo("C:", "", false, 0, 0, false, 0, 0, 0).UsedPercent);   // a drive of unknown size never divides by zero
        Assert.Equal(25, new DiskInfo("C:", "", false, 400, 100, false, 0, 0, 0).UsedPercent);
    }
}
