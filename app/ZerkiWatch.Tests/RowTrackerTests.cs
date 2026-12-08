using Xunit;
using ZerkiWatch.Core.Apps;
using ZerkiWatch.Core.Formatting;
using ZerkiWatch.Core.Net;

namespace ZerkiWatch.Tests;

public class RowTrackerTests
{
    private static readonly DateTime T0 = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void EveryApplicationThatMovedAByteIsListedBusiestFirst()
    {
        var tracker = new RowTracker();
        var current = new Dictionary<string, double>();
        for (int i = 0; i < 43; i++) current["App " + i] = 0.000008 * (i + 1);
        IReadOnlyList<AppRow> rows = tracker.Update(current, T0);
        Assert.Equal(43, rows.Count);
        Assert.Equal("App 42", rows[0].Name);
        for (int i = 1; i < rows.Count; i++) Assert.True(rows[i].Mbps <= rows[i - 1].Mbps);
        Assert.Equal("8 bps", Units.FormatAppRate(rows[^1].Mbps, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ARowThatWentQuietStaysFifteenSecondsWithZeroThenGoesAway()
    {
        var tracker = new RowTracker();
        tracker.Update(new Dictionary<string, double> { ["A"] = 1.5, ["B"] = 0.2 }, T0);
        IReadOnlyList<AppRow> rows = tracker.Update(new Dictionary<string, double>(), T0.AddSeconds(14));
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal(0.0, r.Mbps));
        rows = tracker.Update(new Dictionary<string, double> { ["A"] = 0.3 }, T0.AddSeconds(16));
        Assert.Equal(new[] { "A" }, rows.Select(r => r.Name).ToArray());
        Assert.Equal(1, tracker.Tracked);
    }

    [Fact]
    public void AtMostSixtyRows()
    {
        var tracker = new RowTracker();
        var current = new Dictionary<string, double>();
        for (int i = 0; i < 100; i++) current["App " + i] = 0.001 * (i + 1);
        Assert.Equal(60, tracker.Update(current, T0).Count);
    }
}

public class AppUsageTests
{
    private static readonly DateTime T0 = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);

    private static string Label(int pid) => pid >= 9000 ? "Process " + pid : "App " + pid;

    [Fact]
    public void ApplicationsServicesKernelAndEndedProcessesGoToTheRightLists()
    {
        var rows = new List<PidBytes>
        {
            new(100, 5_000_000, 1_000_000),   // 48 Mbps
            new(101, 3, 0),                   // 3 bytes only
            new(102, 0, 0),                   // nothing: not listed
            new(9000, 100, 0),                // ended processes: one "Others" row
            new(9001, 50, 0),
            new(700, 2000, 0),                // a service
            new(4, 10, 0),                    // the kernel
        };
        for (int p = 200; p < 240; p++) rows.Add(new PidBytes(p, p * 10, 0));
        var services = new Dictionary<int, List<string>> { [700] = new List<string> { "Fake Service" } };

        var usage = new AppUsage();
        usage.Update(new EtwSnapshot(1.0, rows), Label, services, "Windows system", "Others", T0);

        string[] names = usage.Apps.Select(a => a.Name).ToArray();
        Assert.Equal(43, usage.Apps.Count);
        Assert.Equal("App 100", names[0]);
        Assert.Contains("App 101", names);
        Assert.DoesNotContain("App 102", names);
        Assert.Single(names, "Others");
        Assert.DoesNotContain("Process 9000", names);
        Assert.Equal("24 bps", Units.FormatAppRate(usage.Apps.First(a => a.Name == "App 101").Mbps, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(new[] { "Fake Service", "Windows system" }.OrderBy(x => x), usage.Services.Select(s => s.Name).OrderBy(x => x));

        // silence: the rows stay 15 s with 0, then go
        usage.Update(new EtwSnapshot(1.0, new List<PidBytes>()), Label, services, "Windows system", "Others", T0.AddSeconds(5));
        Assert.Equal(43, usage.Apps.Count);
        Assert.All(usage.Apps, a => Assert.Equal(0.0, a.Mbps));
        usage.Update(new EtwSnapshot(1.0, new List<PidBytes>()), Label, services, "Windows system", "Others", T0.AddSeconds(21));
        Assert.Empty(usage.Apps);
        Assert.Empty(usage.Services);
    }

    [Fact]
    public void ServicesSharingOneProcessShowTheFirstNameAndTheCount()
    {
        var services = new Dictionary<int, List<string>> { [800] = new List<string> { "Svc A", "Svc B", "Svc C" } };
        var usage = new AppUsage();
        usage.Update(new EtwSnapshot(2.0, new List<PidBytes> { new(800, 1000, 1000) }), Label, services, "Windows system", "Others", T0);
        Assert.Equal("Svc A (+2)", usage.Services.Single().Name);
        Assert.Equal(0.008, usage.Services.Single().Mbps, 6);   // 2000 bytes in 2 s = 1000 B/s = 0.008 Mbps
    }
}
