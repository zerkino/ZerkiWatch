using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;
using ZerkiWatch.Core.Firewall;

namespace ZerkiWatch.Tests;

/// <summary>
/// Runs the real firewall engine on the CI runner (Windows, administrator). Throw-away group and TEST-NET ranges (192.0.2.0/24 and 198.51.100.0/24
/// are reserved for documentation): blocking them cuts nothing real. NEVER calls SetLocal(): it would cut the runner's Internet.
/// </summary>
[Collection("system")]
public class FirewallEngineTests : IDisposable
{
    private const string Group = "ZW-CI-TEST";
    private const string LegacyGroup = "ZW-CI-TEST-OLD";
    private static readonly string[] Rng = { "192.0.2.0-192.0.2.255", "198.51.100.0-198.51.100.255" };

    private readonly ITestOutputHelper _out;
    private readonly FirewallEngine _fw = new(Group, new[] { LegacyGroup }, "ZW-CI-TEST out", "ZW-CI-TEST in");

    public FirewallEngineTests(ITestOutputHelper output)
    {
        _out = output;
        _fw.RemoveRules();
    }

    public void Dispose()
    {
        try { _fw.RemoveRules(); } catch { }
    }

    private static string Netsh(string args)
    {
        var psi = new ProcessStartInfo("netsh.exe", args) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        using Process p = Process.Start(psi)!;
        string o = p.StandardOutput.ReadToEnd();
        p.WaitForExit(15000);
        return o;
    }

    [Fact]
    public void CutAndRestoreWithThrowAwayRules()
    {
        Assert.Equal(NetMode.Internet, _fw.GetMode());

        var sw = Stopwatch.StartNew();
        _fw.SetLocalWithRanges(Rng);
        _out.WriteLine("SetLocalWithRanges: " + sw.ElapsedMilliseconds + " ms");

        sw.Restart();
        Assert.Equal(NetMode.Local, _fw.GetMode());
        _out.WriteLine("GetMode (all rules enumerated): " + sw.ElapsedMilliseconds + " ms");
        Assert.Equal(2, _fw.CountOurRules());

        // Windows itself sees two enabled blocking rules, one per direction, for the given ranges
        string outRule = Netsh("advfirewall firewall show rule name=\"ZW-CI-TEST out\"");
        string inRule = Netsh("advfirewall firewall show rule name=\"ZW-CI-TEST in\"");
        _out.WriteLine(outRule);
        Assert.Contains("Block", outRule);
        Assert.Contains("192.0.2.0", outRule);
        Assert.Contains("Out", outRule);
        Assert.Contains("Block", inRule);
        Assert.Contains("In", inRule);
        Assert.Contains("Yes", outRule);   // Enabled: Yes

        sw.Restart();
        _fw.RemoveRules();
        _out.WriteLine("RemoveRules: " + sw.ElapsedMilliseconds + " ms");
        Assert.Equal(NetMode.Internet, _fw.GetMode());
        Assert.Equal(0, _fw.CountOurRules());
        Assert.Contains("No rules match", Netsh("advfirewall firewall show rule name=\"ZW-CI-TEST out\""));

        // a second cycle works the same way
        _fw.SetLocalWithRanges(Rng);
        Assert.Equal(NetMode.Local, _fw.GetMode());
        _fw.RemoveRules();
        Assert.Equal(NetMode.Internet, _fw.GetMode());
    }

    [Fact]
    public void AnOldGroupWithTwoEnabledRulesReadsAsLocalAndIsRemoved()
    {
        _fw.AddBlockRule("ZW-CI-TEST old 1", LegacyGroup, 2, Rng[0]);
        _fw.AddBlockRule("ZW-CI-TEST old 2", LegacyGroup, 1, Rng[0]);
        Assert.Equal(NetMode.Local, _fw.GetMode());
        _fw.RemoveRules();
        Assert.Equal(0, _fw.CountOurRules());
        Assert.Equal(NetMode.Internet, _fw.GetMode());
    }

    [Fact]
    public void OneRuleAloneIsNotLocal()
    {
        _fw.AddBlockRule("ZW-CI-TEST alone", Group, 2, Rng[0]);
        Assert.Equal(NetMode.Internet, _fw.GetMode());
        Assert.Equal(1, _fw.CountOurRules());
        _fw.RemoveRules();
    }

    [Fact]
    public void TheFirewallServiceAndProfilesAreReadable()
    {
        Assert.True(FirewallEngine.IsServiceRunning("mpssvc"));
        IReadOnlyList<string> off = _fw.GetDisabledProfiles();
        _out.WriteLine("profiles switched off: " + (off.Count == 0 ? "(none)" : string.Join(", ", off)));
        Assert.True(off.Count <= 3);
    }

    [Fact]
    public void LocalRangesOfThisPcCanBeComputed()
    {
        List<string> r = LocalRanges.Compute();
        _out.WriteLine(string.Join("\n", r));
        Assert.True(r.Count >= 9);
    }
}
