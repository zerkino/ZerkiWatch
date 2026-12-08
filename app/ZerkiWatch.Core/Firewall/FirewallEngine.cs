using System.Diagnostics;
using System.Reflection;
using System.ServiceProcess;
using Microsoft.Win32;

namespace ZerkiWatch.Core.Firewall;

public enum NetMode { Internet, Local }

/// <summary>An error whose text depends on the language: <see cref="Key"/> is a key of lang\*.txt, <see cref="Args"/> its {0} {1} values.</summary>
public sealed class FirewallException : Exception
{
    public string Key { get; }

    public object?[] Args { get; }

    public FirewallException(string key, params object?[] args) : base(key + (args.Length > 0 ? " " + string.Join(" ", args) : ""))
    {
        Key = key;
        Args = args;
    }
}

/// <summary>
/// Cuts and restores Internet with two Windows Firewall rules (outbound + inbound) that block everything except the local network
/// (port of the COM engine of the PowerShell version: HNetCfg.FwPolicy2, no PowerShell module, no CIM).
/// The mode is not stored anywhere else: it is "LOCAL" when one of our rule groups holds two enabled rules, so the PowerShell version
/// and this one always agree, and the state survives a crash or a restart of the PC.
/// </summary>
public sealed class FirewallEngine
{
    public const string DefaultGroup = "ZerkiWatch-LocalOnly";
    public const string DefaultRuleOut = "ZerkiWatch - Block Internet (outbound)";
    public const string DefaultRuleIn = "ZerkiWatch - Block Internet (inbound)";
    public static readonly string[] DefaultLegacyGroups = { "ModeReseau-LocalUniquement" };

    private readonly string _group;
    private readonly string[] _legacy;
    private readonly string _ruleOut;
    private readonly string _ruleIn;

    public FirewallEngine() : this(DefaultGroup, DefaultLegacyGroups, DefaultRuleOut, DefaultRuleIn) { }

    public FirewallEngine(string group, string[] legacyGroups, string ruleOut, string ruleIn)
    {
        _group = group;
        _legacy = legacyGroups;
        _ruleOut = ruleOut;
        _ruleIn = ruleIn;
    }

    private IEnumerable<string> Groups => new[] { _group }.Concat(_legacy);

    private bool IsOurs(string group) => group.Length > 0 && Groups.Contains(group, StringComparer.OrdinalIgnoreCase);

    private static object NewPolicy() => Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", true)!)!;

    private static object NewRule() => Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule", true)!)!;

    /// <summary>All the rules of the firewall, one by one (the COM collection answers to foreach).</summary>
    private static IEnumerable<object> AllRules(object policy)
    {
        dynamic p = policy;
        object rules = p.Rules;
        foreach (object r in (System.Collections.IEnumerable)rules) yield return r;
    }

    /// <summary>LOCAL when one of our groups (current or old) holds two enabled rules, else INTERNET.</summary>
    public NetMode GetMode()
    {
        object pol = NewPolicy();
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (object rule in AllRules(pol))
        {
            dynamic r = rule;
            string g = r.Grouping ?? "";
            if (!IsOurs(g)) continue;
            if (!(bool)r.Enabled) continue;
            counts[g] = counts.TryGetValue(g, out int n) ? n + 1 : 1;
        }
        return counts.Values.Any(v => v >= 2) ? NetMode.Local : NetMode.Internet;
    }

    /// <summary>Number of rules of our groups, enabled or not.</summary>
    public int CountOurRules()
    {
        object pol = NewPolicy();
        int n = 0;
        foreach (object rule in AllRules(pol))
        {
            dynamic r = rule;
            string g = r.Grouping ?? "";
            if (IsOurs(g)) n++;
        }
        return n;
    }

    /// <summary>Deletes every rule of our groups (current and old).</summary>
    public void RemoveRules()
    {
        object policy = NewPolicy();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (object rule in AllRules(policy))
        {
            dynamic r = rule;
            string g = r.Grouping ?? "";
            if (IsOurs(g)) names.Add((string)r.Name);
        }
        dynamic pol = policy;
        foreach (string name in names)
        {
            try { pol.Rules.Remove(name); } catch { }
        }
    }

    /// <summary>Restores Internet: removes the rules and flushes the DNS cache.</summary>
    public void SetInternet()
    {
        RemoveRules();
        if (CountOurRules() > 0) throw new FirewallException("err.rules_left");
        FlushDns();
    }

    /// <summary>Cuts Internet (the local network keeps working). Checks the firewall first; rolls back when the rules do not take effect.</summary>
    public void SetLocal()
    {
        EnsureFirewallReady();
        List<string> ranges = LocalRanges.Compute();
        if (ranges.Count == 0) throw new FirewallException("err.ranges");
        SetLocalWithRanges(ranges);
        FlushDns();
    }

    /// <summary>Creates the two blocking rules for the given remote ranges ("a-b" or "a", IPv4 and IPv6). Tests use harmless documentation ranges.</summary>
    public void SetLocalWithRanges(IReadOnlyList<string> remote)
    {
        try
        {
            RemoveRules();
            string csv = string.Join(",", remote);
            AddBlockRule(_ruleOut, _group, 2, csv);   // 2 = outbound
            AddBlockRule(_ruleIn, _group, 1, csv);    // 1 = inbound
            if (GetMode() != NetMode.Local) throw new FirewallException("err.rules_inactive");
        }
        catch
        {
            try { RemoveRules(); } catch { }
            throw;
        }
    }

    /// <summary>One rule that blocks the given remote ranges, for every protocol and every network profile.</summary>
    internal void AddBlockRule(string name, string group, int direction, string csvRemote)
    {
        dynamic pol = NewPolicy();
        dynamic r = NewRule();
        r.Name = name;
        r.Description = "Created by ZerkiWatch. Blocks everything except the local network.";
        r.Grouping = group;
        r.Direction = direction;
        r.Action = 0;               // 0 = block
        r.Protocol = 256;           // any
        r.Profiles = 2147483647;    // all profiles
        r.RemoteAddresses = csvRemote;
        r.Enabled = true;
        pol.Rules.Add(r);
    }

    /// <summary>The Windows Firewall service must run and the three profiles must be on, or the rules would have no effect.</summary>
    public void EnsureFirewallReady()
    {
        if (!IsServiceRunning("mpssvc")) throw new FirewallException("err.fw_stopped");
        IReadOnlyList<string> off = GetDisabledProfiles();
        if (off.Count > 0) throw new FirewallException("err.fw_disabled", string.Join(", ", off));
    }

    public static bool IsServiceRunning(string name)
    {
        try
        {
            using var sc = new ServiceController(name);
            return sc.Status == ServiceControllerStatus.Running;
        }
        catch { return false; }
    }

    /// <summary>Names of the profiles (Domain, Private, Public) whose firewall is switched off.</summary>
    public IReadOnlyList<string> GetDisabledProfiles()
    {
        try
        {
            object pol = NewPolicy();
            var off = new List<string>();
            foreach ((int type, string name) in new[] { (1, "Domain"), (2, "Private"), (4, "Public") })
            {
                object? v = pol.GetType().InvokeMember("FirewallEnabled", BindingFlags.GetProperty, null, pol, new object[] { type });
                if (v is not bool on) throw new InvalidOperationException("unexpected answer");
                if (!on) off.Add(name);
            }
            return off;
        }
        catch
        {
            return DisabledProfilesFromRegistry();
        }
    }

    private static IReadOnlyList<string> DisabledProfilesFromRegistry()
    {
        var off = new List<string>();
        foreach ((string key, string name) in new[] { ("DomainProfile", "Domain"), ("StandardProfile", "Private"), ("PublicProfile", "Public") })
        {
            try
            {
                using RegistryKey? k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\" + key);
                object? v = k?.GetValue("EnableFirewall");
                if (v is int i && i == 0) off.Add(name);
            }
            catch { }
        }
        return off;
    }

    public static void FlushDns()
    {
        try
        {
            var psi = new ProcessStartInfo("ipconfig.exe", "/flushdns")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using Process? p = Process.Start(psi);
            if (p == null) return;
            p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            p.WaitForExit(8000);
        }
        catch { }
    }
}
