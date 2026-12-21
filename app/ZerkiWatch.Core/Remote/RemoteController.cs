using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using ZerkiWatch.Core.Diagnostics;

namespace ZerkiWatch.Core.Remote;

public enum RemoteState
{
    /// <summary>Not running.</summary>
    Off,

    /// <summary>Getting ready (firewall rule, certificates, port).</summary>
    Starting,

    /// <summary>The iPhone can connect.</summary>
    On,

    /// <summary>Could not start: see <see cref="RemoteController.ErrorKey"/>.</summary>
    Failed,
}

/// <summary>
/// Starts and stops the iPhone remote: the firewall rule, the authority and the certificate, then the web server. Nothing here blocks the screen:
/// <see cref="StartAsync"/> does its work on another thread and <see cref="Changed"/> tells when the state moved (on that other thread).
/// </summary>
public sealed class RemoteController : IDisposable
{
    public const int DefaultPort = 8765;

    private readonly RemoteServices _services;
    private readonly LocalCa _ca;
    private readonly IRemoteFirewall _firewall;
    private readonly RemoteApi _api;
    private readonly int _requestedPort;
    private readonly object _lock = new();
    private RemoteServer? _server;
    private LeafCertificate? _leaf;
    private int _generation;
    private Timer? _networkTimer;
    private bool _watching;

    public RemoteController(RemoteServices services, ICaKeeper keeper, IRemoteFirewall? firewall = null, int port = DefaultPort)
    {
        _services = services;
        _requestedPort = port;
        _firewall = firewall ?? new WindowsRemoteFirewall();
        _ca = new LocalCa(keeper, services.UtcNow);
        services.Authority = () => _ca.AuthorityBytes();
        _api = new RemoteApi(services);
    }

    public RemoteState State { get; private set; } = RemoteState.Off;

    /// <summary>Why it could not start: a key of lang\*.txt with its values, or a plain text.</summary>
    public string? ErrorKey { get; private set; }

    public object?[] ErrorArgs { get; private set; } = Array.Empty<object?>();

    public string? ErrorText { get; private set; }

    /// <summary>A problem that does not stop the remote (for example the firewall rule that could not be made): a key of lang\*.txt.</summary>
    public string? WarningKey { get; private set; }

    /// <summary>The port that is used (the wanted one until the server runs).</summary>
    public int Port { get; private set; }

    /// <summary>The addresses of this PC on the home network (the certificate names them all).</summary>
    public IReadOnlyList<IPAddress> Addresses { get; private set; } = Array.Empty<IPAddress>();

    /// <summary>The address to give to the iPhone ("https://192.168.1.20:8765/"), or null when the PC has no address on a home network.</summary>
    public string? Url { get; private set; }

    public RemoteApi Api => _api;

    public LocalCa Ca => _ca;

    public PinStore Pin => _services.Pin;

    /// <summary>The state moved. Raised on a worker thread.</summary>
    public event EventHandler? Changed;

    private void Raise()
    {
        try { Changed?.Invoke(this, EventArgs.Empty); }
        catch (Exception ex) { AppLog.Error("remote changed", ex); }
    }

    /// <summary>Makes the remote ready on another thread. Returns when it is on or has failed; never throws.</summary>
    public Task StartAsync()
    {
        int generation;
        lock (_lock)
        {
            if (State == RemoteState.Starting || State == RemoteState.On) return Task.CompletedTask;
            State = RemoteState.Starting;
            ErrorKey = null;
            ErrorArgs = Array.Empty<object?>();
            ErrorText = null;
            WarningKey = null;
            Port = _requestedPort;
            generation = ++_generation;
        }
        Raise();
        return Task.Run(() => StartCore(generation));
    }

    private void StartCore(int generation)
    {
        string stage = "firewall";
        try
        {
            // the rule comes first: nothing listens before it is there, so Windows never asks the person anything
            string? warning = null;
            try
            {
                _firewall.Allow(_requestedPort);
            }
            catch (Exception ex)
            {
                AppLog.Error("remote firewall rule", ex);
                warning = "err.rule_not_created";
            }

            stage = "certificate";
            IReadOnlyList<IPAddress> addresses = LanAddress.All();
            LeafCertificate leaf = _ca.IssueLeaf(addresses);

            stage = "port";
            var server = new RemoteServer(_requestedPort, () => CurrentCertificate(), _api.HandleAsync);
            lock (_lock)
            {
                _leaf = leaf;   // the server may be asked for it as soon as it listens
            }
            server.Start();

            lock (_lock)
            {
                if (generation != _generation)
                {
                    // stopped while it was starting
                    server.Stop();
                    leaf.Dispose();
                    if (_leaf == leaf) _leaf = null;
                    return;
                }
                _server = server;
                Addresses = addresses;
                Port = server.Port;
                Url = BuildUrl(addresses, server.Port);
                WarningKey = warning;
                State = RemoteState.On;
            }
            AppLog.Info("remote: on, port " + server.Port + ", " + (Url ?? "no address on the home network"));
            WatchNetwork();
        }
        catch (SocketException ex) when (stage == "port")
        {
            AppLog.Error("remote port " + _requestedPort, ex);
            Fail("err.port", new object?[] { _requestedPort }, null);
        }
        catch (Exception ex)
        {
            AppLog.Error("remote start (" + stage + ")", ex);
            if (stage == "certificate") Fail("err.cert", new object?[] { ex.Message }, null);
            else Fail(null, Array.Empty<object?>(), ex.Message);
        }
        Raise();
    }

    private void Fail(string? key, object?[] args, string? text)
    {
        LeafCertificate? old;
        lock (_lock)
        {
            old = _leaf;
            _leaf = null;
            State = RemoteState.Failed;
            ErrorKey = key;
            ErrorArgs = args;
            ErrorText = text;
            Url = null;
            Addresses = Array.Empty<IPAddress>();
        }
        try { old?.Dispose(); } catch { }
        try { _firewall.Remove(); } catch { }
    }

    private System.Security.Cryptography.X509Certificates.X509Certificate2? CurrentCertificate()
    {
        lock (_lock) return _leaf?.Certificate;
    }

    private static string? BuildUrl(IReadOnlyList<IPAddress> addresses, int port)
    {
        IPAddress? best = LanAddress.Best();
        if (best == null || !addresses.Contains(best)) best = addresses.Count > 0 ? addresses[0] : null;
        return best == null ? null : "https://" + best + ":" + port + "/";
    }

    /// <summary>Stops the server and removes the firewall rule. The authority stays (the iPhone keeps trusting it).</summary>
    public void Stop()
    {
        RemoteServer? server;
        LeafCertificate? leaf;
        lock (_lock)
        {
            _generation++;
            server = _server;
            leaf = _leaf;
            _server = null;
            _leaf = null;
            State = RemoteState.Off;
            ErrorKey = null;
            ErrorText = null;
            WarningKey = null;
            Url = null;
            Addresses = Array.Empty<IPAddress>();
        }
        UnwatchNetwork();
        try { server?.Stop(); } catch (Exception ex) { AppLog.Error("remote stop", ex); }
        try { _firewall.Remove(); } catch (Exception ex) { AppLog.Error("remote firewall remove", ex); }
        try { leaf?.Dispose(); } catch { }
        Raise();
    }

    public void Dispose()
    {
        Stop();
        _networkTimer?.Dispose();
    }

    // ---- the addresses of the PC change (Wi-Fi again, another router): the certificate has to name the new ones

    private void WatchNetwork()
    {
        lock (_lock)
        {
            if (_watching) return;
            _watching = true;
        }
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
    }

    private void UnwatchNetwork()
    {
        lock (_lock)
        {
            if (!_watching) return;
            _watching = false;
        }
        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
    }

    private void OnNetworkChanged(object? sender, EventArgs e)
    {
        // several events come in a row: one look, a few seconds after the last one
        lock (_lock)
        {
            _networkTimer?.Dispose();
            _networkTimer = new Timer(_ => RefreshAddresses(), null, TimeSpan.FromSeconds(3), Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Looks at the addresses of the PC again; makes a new certificate when one is missing from the current one. Public so that tests can drive it.</summary>
    public void RefreshAddresses()
    {
        try
        {
            LeafCertificate? current;
            lock (_lock)
            {
                if (State != RemoteState.On) return;
                current = _leaf;
            }
            IReadOnlyList<IPAddress> addresses = LanAddress.All();
            if (current != null && current.IsGoodFor(addresses, _services.UtcNow()))
            {
                lock (_lock) Url = BuildUrl(addresses, Port);
                Raise();
                return;
            }
            LeafCertificate fresh = _ca.IssueLeaf(addresses);
            lock (_lock)
            {
                if (State != RemoteState.On)
                {
                    fresh.Dispose();
                    return;
                }
                _leaf = fresh;
                Addresses = addresses;
                Url = BuildUrl(addresses, Port);
            }
            Raise();
        }
        catch (Exception ex)
        {
            AppLog.Error("remote refresh addresses", ex);
        }
    }
}
