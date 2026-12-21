namespace ZerkiWatch.Core.Remote;

/// <summary>The one rule that lets the iPhone reach the PC: inbound, TCP, our port, from the local network only.</summary>
public interface IRemoteFirewall
{
    /// <summary>Makes the rule (and removes the old ones of the same group first).</summary>
    void Allow(int port);

    /// <summary>Removes the rule.</summary>
    void Remove();
}

/// <summary>The Windows Firewall (same COM interface as the cut: no PowerShell, no CIM). Port of the New-NetFirewallRule line of Start-Remote.</summary>
public sealed class WindowsRemoteFirewall : IRemoteFirewall
{
    public const string DefaultGroup = "ZerkiWatch-Remote";
    public const string DefaultRuleName = "ZerkiWatch - iPhone remote";
    public static readonly string[] LegacyGroups = { "ModeReseau-Telecommande" };

    private readonly string _group;
    private readonly string _name;

    public WindowsRemoteFirewall() : this(DefaultGroup, DefaultRuleName)
    {
    }

    public WindowsRemoteFirewall(string group, string ruleName)
    {
        _group = group;
        _name = ruleName;
    }

    private static object NewPolicy() => Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", true)!)!;

    private static object NewRule() => Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule", true)!)!;

    /// <summary>All the rules of the firewall, one by one (the COM collection answers to foreach).</summary>
    private static IEnumerable<object> AllRules(object policy)
    {
        dynamic p = policy;
        object rules = p.Rules;
        foreach (object r in (System.Collections.IEnumerable)rules) yield return r;
    }

    private bool IsOurs(string group) =>
        string.Equals(group, _group, StringComparison.OrdinalIgnoreCase) || LegacyGroups.Contains(group, StringComparer.OrdinalIgnoreCase);

    public void Allow(int port)
    {
        Remove();
        dynamic pol = NewPolicy();
        dynamic rule = NewRule();
        rule.Name = _name;
        rule.Description = "Created by ZerkiWatch. Lets the iPhone remote reach this PC from the local network.";
        rule.Grouping = _group;
        rule.Direction = 1;                 // 1 = inbound
        rule.Action = 1;                    // 1 = allow
        rule.Protocol = 6;                  // TCP
        rule.LocalPorts = port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        rule.RemoteAddresses = "LocalSubnet";
        rule.Profiles = 2147483647;         // all profiles
        rule.Enabled = true;
        pol.Rules.Add(rule);
    }

    public void Remove()
    {
        object policy = NewPolicy();
        dynamic pol = policy;
        var names = new List<string>();
        foreach (object rule in AllRules(policy))
        {
            dynamic r = rule;
            string group = r.Grouping ?? "";
            if (IsOurs(group)) names.Add((string)r.Name);
        }
        // one call per rule: when several rules share a name, Remove takes them one at a time (a call for a rule that is already gone is harmless)
        foreach (string name in names)
        {
            try { pol.Rules.Remove(name); } catch { }
        }
    }

    /// <summary>True when the rule is there and on (the tests and the settings screen look at it).</summary>
    public bool Exists()
    {
        object policy = NewPolicy();
        foreach (object rule in AllRules(policy))
        {
            dynamic r = rule;
            string group = r.Grouping ?? "";
            if (string.Equals(group, _group, StringComparison.OrdinalIgnoreCase) && (bool)r.Enabled) return true;
        }
        return false;
    }
}

/// <summary>Does nothing (the demo and the tests do not touch the firewall).</summary>
public sealed class NoRemoteFirewall : IRemoteFirewall
{
    public void Allow(int port)
    {
    }

    public void Remove()
    {
    }
}
