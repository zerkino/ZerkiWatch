using System.Globalization;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Xunit;
using ZerkiWatch.Core.Firewall;
using ZerkiWatch.Core.Remote;

namespace ZerkiWatch.Tests;

/// <summary>How an iPhone that installed the authority checks a server: the certificate has to chain to it and to name the address that was asked for.</summary>
internal static class TestTrust
{
    public static RemoteCertificateValidationCallback Only(byte[] authority) =>
        (sender, certificate, chain, errors) => Accepts(authority, certificate, errors);

    public static bool Accepts(byte[] authorityBytes, X509Certificate? certificate, SslPolicyErrors errors)
    {
        if (certificate == null) return false;
        if ((errors & (SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateNotAvailable)) != 0) return false;
        using X509Certificate2 root = X509CertificateLoader.LoadCertificate(authorityBytes);
        using var own = new X509Chain();
        own.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        own.ChainPolicy.CustomTrustStore.Add(root);
        own.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        using var leaf = new X509Certificate2(certificate);
        return own.Build(leaf);
    }
}

internal static class TestClients
{
    /// <summary>A web client that trusts the authority of this remote (like an iPhone that installed it), pointed at the given name or address.</summary>
    public static HttpClient Create(RemoteController remote, string host = "127.0.0.1")
    {
        var handler = new SocketsHttpHandler
        {
            SslOptions = new SslClientAuthenticationOptions { RemoteCertificateValidationCallback = TestTrust.Only(remote.Ca.AuthorityBytes()) },
            ConnectTimeout = TimeSpan.FromSeconds(10),
        };
        return new HttpClient(handler, true)
        {
            BaseAddress = new Uri("https://" + host + ":" + remote.Port + "/"),
            Timeout = TimeSpan.FromSeconds(20),
        };
    }

    public static HttpRequestMessage Request(HttpMethod method, string path, string? pin = RemoteRig.Pin)
    {
        var request = new HttpRequestMessage(method, path);
        if (pin != null) request.Headers.Add("X-Pin", pin);
        return request;
    }
}

/// <summary>An answer that was read from a connection.</summary>
internal sealed record Reply(int Status, Dictionary<string, string> Headers, byte[] Body)
{
    public string Text => Encoding.UTF8.GetString(Body);
}

/// <summary>A connection that the test drives by hand, byte by byte: plain, or secure with a client that trusts the given authority.</summary>
internal sealed class RawConnection : IDisposable
{
    private readonly TcpClient _tcp;
    private readonly Stream _stream;
    private readonly List<byte> _buffer = new();

    private RawConnection(TcpClient tcp, Stream stream)
    {
        _tcp = tcp;
        _stream = stream;
    }

    public static async Task<RawConnection> PlainAsync(int port)
    {
        var tcp = new TcpClient();
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await tcp.ConnectAsync(IPAddress.Loopback, port, limit.Token);
        }
        catch
        {
            tcp.Dispose();
            throw;
        }
        return new RawConnection(tcp, tcp.GetStream());
    }

    public static async Task<RawConnection> SecureAsync(int port, byte[] authority, string host = "127.0.0.1")
    {
        RawConnection plain = await PlainAsync(port);
        try
        {
            var ssl = new SslStream(plain._stream, false);
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = host,
                RemoteCertificateValidationCallback = TestTrust.Only(authority),
            }, limit.Token);
            return new RawConnection(plain._tcp, ssl);
        }
        catch
        {
            plain.Dispose();
            throw;
        }
    }

    public async Task SendAsync(string text)
    {
        byte[] bytes = Encoding.Latin1.GetBytes(text);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await _stream.WriteAsync(bytes, limit.Token);
        await _stream.FlushAsync(limit.Token);
    }

    /// <summary>Reads more bytes; false when the other side closed the connection.</summary>
    private async Task<bool> FillAsync()
    {
        var chunk = new byte[8192];
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        int n;
        try
        {
            n = await _stream.ReadAsync(chunk, limit.Token);
        }
        catch (IOException)
        {
            return false;
        }
        if (n == 0) return false;
        _buffer.AddRange(new ArraySegment<byte>(chunk, 0, n));
        return true;
    }

    private int IndexOfHeadEnd()
    {
        for (int i = 0; i + 3 < _buffer.Count; i++)
        {
            if (_buffer[i] == '\r' && _buffer[i + 1] == '\n' && _buffer[i + 2] == '\r' && _buffer[i + 3] == '\n') return i;
        }
        return -1;
    }

    /// <summary>The next answer, or null when the connection ended before a whole one came.</summary>
    public async Task<Reply?> ReadReplyAsync()
    {
        int end;
        while ((end = IndexOfHeadEnd()) < 0)
        {
            if (!await FillAsync()) return null;
        }
        string head = Encoding.Latin1.GetString(_buffer.GetRange(0, end).ToArray());
        _buffer.RemoveRange(0, end + 4);
        string[] lines = head.Split("\r\n");
        int status = int.Parse(lines[0].Split(' ')[1], CultureInfo.InvariantCulture);
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < lines.Length; i++)
        {
            int colon = lines[i].IndexOf(':');
            if (colon > 0) headers[lines[i].Substring(0, colon).Trim()] = lines[i].Substring(colon + 1).Trim();
        }
        int length = headers.TryGetValue("Content-Length", out string? text) ? int.Parse(text, CultureInfo.InvariantCulture) : 0;
        while (_buffer.Count < length)
        {
            if (!await FillAsync()) return null;
        }
        byte[] body = _buffer.GetRange(0, length).ToArray();
        _buffer.RemoveRange(0, length);
        return new Reply(status, headers, body);
    }

    /// <summary>True when the other side closes the connection (nothing more comes) within ten seconds.</summary>
    public async Task<bool> ClosedByPeerAsync()
    {
        var one = new byte[1];
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            return await _stream.ReadAsync(one, limit.Token) == 0;
        }
        catch (IOException)
        {
            return true;   // a reset closes the connection as well
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        try { _stream.Dispose(); } catch { }
        try { _tcp.Dispose(); } catch { }
    }
}

/// <summary>The whole remote over a real secure connection on this PC: the controller, the server, the certificate, the routes.</summary>
public sealed class RemoteServerTests : IAsyncLifetime
{
    private readonly RemoteRig _rig = new();
    private readonly FakeRemoteFirewall _firewall = new();
    private RemoteController _remote = null!;

    public async Task InitializeAsync()
    {
        _remote = new RemoteController(_rig.Services, new FileCa(Path.Combine(_rig.Dir, "ca")), _firewall, port: 0);
        await _remote.StartAsync();
        Assert.Equal(RemoteState.On, _remote.State);
    }

    public Task DisposeAsync()
    {
        _remote.Dispose();
        _rig.Dispose();
        return Task.CompletedTask;
    }

    private byte[] Authority => _remote.Ca.AuthorityBytes();

    [Fact]
    public async Task ThePageComesOverHttpsFromAPhoneThatTrustsTheAuthority()
    {
        using HttpClient client = TestClients.Create(_remote);

        using HttpResponseMessage r = await client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("text/html", r.Content.Headers.ContentType?.MediaType);
        string html = await r.Content.ReadAsStringAsync();
        Assert.StartsWith("<!doctype html>", html);
        Assert.True(r.Headers.TryGetValues("Content-Security-Policy", out IEnumerable<string>? policy));
        Assert.Contains("default-src 'none'", string.Join(" ", policy!));
        Assert.True(r.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task TheStatusComesWithTheCodeAndIsRefusedWithout()
    {
        using HttpClient client = TestClients.Create(_remote);

        using (HttpResponseMessage ok = await client.SendAsync(TestClients.Request(HttpMethod.Get, "/api/status")))
        {
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
            using JsonDocument doc = JsonDocument.Parse(await ok.Content.ReadAsStringAsync());
            Assert.Equal("INTERNET", doc.RootElement.GetProperty("mode").GetString());
        }

        using HttpResponseMessage denied = await client.SendAsync(TestClients.Request(HttpMethod.Get, "/api/status", pin: null));
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
    }

    [Fact]
    public async Task FiveWrongCodesOverTheWireLockTheDevice()
    {
        using HttpClient client = TestClients.Create(_remote);
        for (int i = 0; i < 5; i++)
        {
            using HttpResponseMessage wrong = await client.SendAsync(TestClients.Request(HttpMethod.Get, "/api/status", "wrong" + i));
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }

        using HttpResponseMessage locked = await client.SendAsync(TestClients.Request(HttpMethod.Get, "/api/status"));

        Assert.Equal(HttpStatusCode.TooManyRequests, locked.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(60), locked.Headers.RetryAfter?.Delta);
    }

    [Fact]
    public async Task ASwitchTravelsAllTheWayToTheFirewall()
    {
        using HttpClient client = TestClients.Create(_remote);

        using HttpResponseMessage r = await client.SendAsync(TestClients.Request(HttpMethod.Post, "/api/set?mode=local"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(NetMode.Local, _rig.Firewall.Mode);
        await _rig.IdleAsync();
    }

    [Fact]
    public async Task AWrongMethodOverTheWireChangesNothing()
    {
        using HttpClient client = TestClients.Create(_remote);

        using HttpResponseMessage r = await client.SendAsync(TestClients.Request(HttpMethod.Get, "/api/set?mode=local"));

        Assert.Equal(HttpStatusCode.MethodNotAllowed, r.StatusCode);
        Assert.Equal(NetMode.Internet, _rig.Firewall.Mode);
    }

    [Fact]
    public async Task ManyRequestsFollowEachOtherOnTheSameClient()
    {
        using HttpClient client = TestClients.Create(_remote);

        for (int i = 0; i < 12; i++)
        {
            using HttpResponseMessage r = await client.SendAsync(TestClients.Request(HttpMethod.Get, "/api/short?f=state"));
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.Equal(_rig.Lang.T("short.on"), await r.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task AHeadRequestGetsTheHeadersWithoutTheBody()
    {
        using HttpClient client = TestClients.Create(_remote);

        using HttpResponseMessage r = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/"));

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.True(r.Content.Headers.ContentLength > 0);
        Assert.Empty(await r.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task ThePhoneCanDownloadTheAuthorityThatSignedTheServer()
    {
        using HttpClient client = TestClients.Create(_remote);

        using HttpResponseMessage r = await client.GetAsync("/ca.cer");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("application/x-x509-ca-cert", r.Content.Headers.ContentType?.MediaType);
        byte[] bytes = await r.Content.ReadAsByteArrayAsync();
        Assert.Equal(Authority, bytes);
        using X509Certificate2 downloaded = X509CertificateLoader.LoadCertificate(bytes);
        Assert.Equal(LocalCa.CaSubject, downloaded.Subject);
        Assert.False(downloaded.HasPrivateKey);   // only the public part leaves the PC
    }

    [Fact]
    public async Task TheServerShowsACertificateSignedByTheAuthorityThatNamesTheAddresses()
    {
        X509Certificate2? seen = null;
        byte[] authority = Authority;
        var handler = new SocketsHttpHandler
        {
            SslOptions = new SslClientAuthenticationOptions
            {
                RemoteCertificateValidationCallback = (sender, certificate, chain, errors) =>
                {
                    if (certificate != null) seen = new X509Certificate2(certificate);
                    return TestTrust.Accepts(authority, certificate, errors);
                },
            },
        };
        using var client = new HttpClient(handler, true) { BaseAddress = new Uri("https://127.0.0.1:" + _remote.Port + "/") };

        using HttpResponseMessage r = await client.GetAsync("/manifest.webmanifest");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.NotNull(seen);
        try
        {
            Assert.Equal(LocalCa.LeafSubject, seen!.Subject);
            Assert.Equal(LocalCa.CaSubject, seen.Issuer);
            string names = seen.Extensions["2.5.29.17"]!.Format(false);
            Assert.Contains("127.0.0.1", names);
            foreach (IPAddress ip in _remote.Addresses) Assert.Contains(ip.ToString(), names);
        }
        finally
        {
            seen!.Dispose();
        }
    }

    [Fact]
    public async Task EveryAddressOfThePcAndLocalhostIsNamedInTheCertificate()
    {
        var hosts = new List<string> { "127.0.0.1", "localhost" };
        hosts.AddRange(_remote.Addresses.Select(a => a.ToString()));

        foreach (string host in hosts)
        {
            using HttpClient client = TestClients.Create(_remote, host);
            using HttpResponseMessage r = await client.GetAsync("/manifest.webmanifest");
            Assert.True(r.StatusCode == HttpStatusCode.OK, host + " answered " + r.StatusCode);
        }
    }

    [Fact]
    public async Task ANameThatIsNotInTheCertificateIsRefused()
    {
        await Assert.ThrowsAnyAsync<AuthenticationException>(() => RawConnection.SecureAsync(_remote.Port, Authority, "evil.example.com"));
    }

    [Fact]
    public async Task AnotherAuthorityIsNotTrusted()
    {
        byte[] stranger = new LocalCa(new FileCa(Path.Combine(_rig.Dir, "stranger"))).AuthorityBytes();

        await Assert.ThrowsAnyAsync<AuthenticationException>(() => RawConnection.SecureAsync(_remote.Port, stranger));
    }

    [Fact]
    public async Task APhoneThatDoesNotTrustTheAuthorityIsRefusedAndTheServerGoesOn()
    {
        using var untrusting = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };

        HttpRequestException ex = await Assert.ThrowsAsync<HttpRequestException>(() => untrusting.GetAsync("https://127.0.0.1:" + _remote.Port + "/"));
        Assert.IsAssignableFrom<AuthenticationException>(ex.InnerException);

        using HttpClient trusting = TestClients.Create(_remote);
        using HttpResponseMessage r = await trusting.GetAsync("/manifest.webmanifest");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    [Fact]
    public async Task APlainHttpVisitorIsSentToHttps()
    {
        using RawConnection c = await RawConnection.PlainAsync(_remote.Port);
        await c.SendAsync("GET /api/status?x=1 HTTP/1.1\r\nHost: 127.0.0.1:8765\r\nConnection: close\r\n\r\n");

        Reply? reply = await c.ReadReplyAsync();

        Assert.NotNull(reply);
        Assert.Equal(301, reply!.Status);
        Assert.Equal("https://127.0.0.1:" + _remote.Port + "/", reply.Headers["Location"]);   // our port, whatever the visitor typed
        Assert.True(await c.ClosedByPeerAsync());
    }

    [Theory]
    [InlineData("Host: bad host with spaces\r\n")]
    [InlineData("Host: evil.example.com/../x\r\n")]
    [InlineData("")]
    public async Task APlainHttpVisitorWithAStrangeHostGets400(string hostLine)
    {
        using RawConnection c = await RawConnection.PlainAsync(_remote.Port);
        await c.SendAsync("GET / HTTP/1.1\r\n" + hostLine + "\r\n");

        Reply? reply = await c.ReadReplyAsync();

        Assert.NotNull(reply);
        Assert.Equal(400, reply!.Status);
        Assert.False(reply.Headers.ContainsKey("Location"));
    }

    [Fact]
    public async Task TwoRequestsSentTogetherAreBothAnswered()
    {
        using RawConnection c = await RawConnection.SecureAsync(_remote.Port, Authority);
        await c.SendAsync("GET /manifest.webmanifest HTTP/1.1\r\nHost: x\r\n\r\nGET /icon-180.png HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n");

        Reply? first = await c.ReadReplyAsync();
        Reply? second = await c.ReadReplyAsync();

        Assert.NotNull(first);
        Assert.Equal(200, first!.Status);
        Assert.Equal("application/manifest+json; charset=utf-8", first.Headers["Content-Type"]);
        Assert.Equal("keep-alive", first.Headers["Connection"]);
        Assert.NotNull(second);
        Assert.Equal(200, second!.Status);
        Assert.Equal("image/png", second.Headers["Content-Type"]);
        Assert.Equal("close", second.Headers["Connection"]);
        Assert.True(await c.ClosedByPeerAsync());
    }

    [Theory]
    [InlineData("BLAH\r\n\r\n", 400)]
    [InlineData("get / HTTP/1.1\r\n\r\n", 400)]
    [InlineData("GET / HTTP/2.0\r\n\r\n", 400)]
    [InlineData("GET nothing HTTP/1.1\r\n\r\n", 400)]
    [InlineData("POST / HTTP/1.1\r\nTransfer-Encoding: chunked\r\n\r\n", 501)]
    [InlineData("POST / HTTP/1.1\r\nContent-Length: 999999\r\n\r\n", 413)]
    public async Task ABadRequestGetsAnErrorAndTheConnectionIsClosed(string raw, int status)
    {
        using RawConnection c = await RawConnection.SecureAsync(_remote.Port, Authority);
        await c.SendAsync(raw);

        Reply? reply = await c.ReadReplyAsync();

        Assert.NotNull(reply);
        Assert.Equal(status, reply!.Status);
        Assert.Equal("close", reply.Headers["Connection"]);
        Assert.True(await c.ClosedByPeerAsync());
    }

    [Fact]
    public async Task AVisitorThatSaysNothingDoesNotBlockTheOthers()
    {
        using var silent = new TcpClient();
        await silent.ConnectAsync(IPAddress.Loopback, _remote.Port);

        using HttpClient client = TestClients.Create(_remote);
        using HttpResponseMessage r = await client.GetAsync("/manifest.webmanifest");

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    [Fact]
    public async Task AtMostThirtyTwoVisitorsAreServedAtOnce()
    {
        var idle = new List<TcpClient>();
        try
        {
            for (int i = 0; i < 32; i++)
            {
                var tcp = new TcpClient();
                idle.Add(tcp);
                await tcp.ConnectAsync(IPAddress.Loopback, _remote.Port);
            }
            await Task.Delay(500);   // the server has given a place to each of them

            using RawConnection extra = await RawConnection.PlainAsync(_remote.Port);

            Assert.True(await extra.ClosedByPeerAsync());   // no place left: it is closed at once
        }
        finally
        {
            foreach (TcpClient tcp in idle) tcp.Dispose();
        }
    }
}

/// <summary>The web server alone, with a handler of the test: what it gives to the handler and what it does when something goes wrong.</summary>
public sealed class RemoteServerDirectTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zw-srv-" + Guid.NewGuid().ToString("N"));
    private readonly LocalCa _ca;
    private readonly LeafCertificate _leaf;
    private readonly List<RemoteServer> _servers = new();

    public RemoteServerDirectTests()
    {
        Directory.CreateDirectory(_dir);
        _ca = new LocalCa(new FileCa(_dir));
        _leaf = _ca.IssueLeaf(new[] { IPAddress.Loopback });
    }

    public void Dispose()
    {
        foreach (RemoteServer s in _servers) s.Dispose();
        _leaf.Dispose();
        try { Directory.Delete(_dir, true); } catch { }
    }

    private RemoteServer Start(RemoteHandler handler, Func<IPAddress, bool>? allow = null, Func<X509Certificate2?>? certificate = null)
    {
        var server = new RemoteServer(0, certificate ?? (() => _leaf.Certificate), handler, allow);
        _servers.Add(server);
        server.Start();
        return server;
    }

    [Fact]
    public async Task AHandlerThatThrowsGets500AndTheServerKeepsWorking()
    {
        int calls = 0;
        RemoteServer server = Start((request, ct) =>
        {
            if (Interlocked.Increment(ref calls) == 1) throw new InvalidOperationException("boom");
            return Task.FromResult(HttpResponse.Text(200, "fine"));
        });

        using RawConnection c = await RawConnection.SecureAsync(server.Port, _ca.AuthorityBytes());
        await c.SendAsync("GET / HTTP/1.1\r\nHost: x\r\n\r\nGET / HTTP/1.1\r\nHost: x\r\n\r\n");
        Reply? first = await c.ReadReplyAsync();
        Reply? second = await c.ReadReplyAsync();

        Assert.NotNull(first);
        Assert.Equal(500, first!.Status);
        Assert.Contains("internal", first.Text);
        Assert.DoesNotContain("boom", first.Text);   // the reason stays in the log, not on the network
        Assert.NotNull(second);
        Assert.Equal(200, second!.Status);           // the same connection goes on
        Assert.Equal("fine", second.Text);
    }

    [Fact]
    public async Task TheHandlerSeesTheMethodThePathTheQueryTheHeadersAndTheVisitor()
    {
        HttpRequest? seen = null;
        RemoteServer server = Start((request, ct) =>
        {
            seen = request;
            return Task.FromResult(HttpResponse.Text(200, "ok"));
        });

        using RawConnection c = await RawConnection.SecureAsync(server.Port, _ca.AuthorityBytes());
        await c.SendAsync("POST /a/b?x=1&y=two+words&z=%C3%A9 HTTP/1.1\r\nHost: h\r\nX-Pin: 9\r\nContent-Length: 4\r\nConnection: close\r\n\r\nbody");
        Reply? reply = await c.ReadReplyAsync();

        Assert.NotNull(reply);
        Assert.Equal(200, reply!.Status);
        Assert.NotNull(seen);
        Assert.Equal("POST", seen!.Method);
        Assert.Equal("/a/b", seen.Path);
        Assert.Equal("1", seen.QueryValue("x"));
        Assert.Equal("two words", seen.QueryValue("y"));
        Assert.Equal("\u00E9", seen.QueryValue("z"));
        Assert.Equal("9", seen.Header("x-pin"));
        Assert.Equal(IPAddress.Loopback, seen.Remote);
        Assert.False(seen.KeepAlive);
    }

    [Fact]
    public async Task AVisitorThatIsNotOnTheHomeNetworkIsDroppedWithoutAnAnswer()
    {
        int calls = 0;
        RemoteServer server = Start((request, ct) =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult(HttpResponse.Text(200, "never"));
        }, allow: _ => false);

        using RawConnection c = await RawConnection.PlainAsync(server.Port);
        try
        {
            await c.SendAsync("GET / HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n");
        }
        catch (IOException)
        {
            // the server has already closed the connection: that is what this test wants to see
        }

        Assert.True(await c.ClosedByPeerAsync());
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task WithoutACertificateTheConnectionIsClosed()
    {
        RemoteServer server = Start((request, ct) => Task.FromResult(HttpResponse.Text(200, "x")), certificate: () => null);

        await Assert.ThrowsAnyAsync<Exception>(() => RawConnection.SecureAsync(server.Port, _ca.AuthorityBytes()));
    }

    [Fact]
    public async Task StartingTwiceOrStoppingTwiceIsHarmless()
    {
        RemoteServer server = Start((request, ct) => Task.FromResult(HttpResponse.Text(200, "x")));
        int port = server.Port;
        Assert.True(port > 0);
        Assert.True(server.IsRunning);

        server.Start();   // already running: nothing changes
        Assert.Equal(port, server.Port);

        server.Stop();
        server.Stop();

        Assert.False(server.IsRunning);
        using var tcp = new TcpClient();
        await Assert.ThrowsAnyAsync<SocketException>(async () => await tcp.ConnectAsync(IPAddress.Loopback, port));
    }
}

/// <summary>Starting and stopping the remote: the order of the steps, what is reported when one fails, what is cleaned up.</summary>
public sealed class RemoteControllerTests : IDisposable
{
    /// <summary>A store of certificates that cannot make an authority.</summary>
    private sealed class BrokenKeeper : ICaKeeper
    {
        public X509Certificate2? Find(DateTime nowUtc) => null;

        public X509Certificate2 Create(DateTime nowUtc) => throw new CryptographicException("the store is locked");
    }

    private readonly RemoteRig _rig = new();
    private readonly List<RemoteController> _controllers = new();

    public void Dispose()
    {
        foreach (RemoteController c in _controllers) c.Dispose();
        _rig.Dispose();
    }

    private RemoteController Make(IRemoteFirewall firewall, int port = 0, ICaKeeper? keeper = null)
    {
        var controller = new RemoteController(_rig.Services, keeper ?? new FileCa(Path.Combine(_rig.Dir, "ca")), firewall, port);
        _controllers.Add(controller);
        return controller;
    }

    [Fact]
    public async Task StartingMakesTheRemoteReadyAndNamesTheAddress()
    {
        var firewall = new FakeRemoteFirewall();
        RemoteController remote = Make(firewall);
        int changes = 0;
        remote.Changed += (_, _) => Interlocked.Increment(ref changes);
        Assert.Equal(RemoteState.Off, remote.State);

        await remote.StartAsync();

        Assert.Equal(RemoteState.On, remote.State);
        Assert.Null(remote.ErrorKey);
        Assert.Null(remote.WarningKey);
        Assert.True(remote.Port > 0);
        Assert.Equal(new[] { "allow 0" }, firewall.Calls.ToArray());   // the rule comes before the server
        if (remote.Url != null)
        {
            Assert.StartsWith("https://", remote.Url);
            Assert.EndsWith(":" + remote.Port + "/", remote.Url);
        }
        Assert.True(changes >= 2, "'starting' and 'on' should both be announced");
    }

    [Fact]
    public async Task StartingTwiceDoesNotStartTwo()
    {
        var firewall = new FakeRemoteFirewall();
        RemoteController remote = Make(firewall);

        await remote.StartAsync();
        int port = remote.Port;
        await remote.StartAsync();

        Assert.Equal(RemoteState.On, remote.State);
        Assert.Equal(port, remote.Port);
        Assert.Equal(new[] { "allow 0" }, firewall.Calls.ToArray());
    }

    [Fact]
    public async Task StoppingClosesThePortAndRemovesTheFirewallRule()
    {
        var firewall = new FakeRemoteFirewall();
        RemoteController remote = Make(firewall);
        await remote.StartAsync();
        int port = remote.Port;

        remote.Stop();

        Assert.Equal(RemoteState.Off, remote.State);
        Assert.Null(remote.Url);
        Assert.Empty(remote.Addresses);
        Assert.Equal(new[] { "allow 0", "remove" }, firewall.Calls.ToArray());
        using var tcp = new TcpClient();
        await Assert.ThrowsAnyAsync<SocketException>(async () => await tcp.ConnectAsync(IPAddress.Loopback, port));
    }

    [Fact]
    public async Task TheRemoteCanBeStartedAgainAfterAStop()
    {
        RemoteController remote = Make(new FakeRemoteFirewall());
        await remote.StartAsync();
        remote.Stop();

        await remote.StartAsync();

        Assert.Equal(RemoteState.On, remote.State);
        using HttpClient client = TestClients.Create(remote);
        using HttpResponseMessage r = await client.GetAsync("/manifest.webmanifest");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    [Fact]
    public async Task ThePhoneKeepsTrustingTheSameAuthorityWhenTheProgramRunsAgain()
    {
        RemoteController first = Make(new FakeRemoteFirewall());
        await first.StartAsync();
        byte[] before = first.Ca.AuthorityBytes();
        Assert.True(first.Ca.CreatedNow);
        first.Stop();

        // the next run of the program: a new controller on the same store of certificates
        RemoteController second = Make(new FakeRemoteFirewall());
        await second.StartAsync();

        Assert.Equal(RemoteState.On, second.State);
        Assert.False(second.Ca.CreatedNow);                   // found, not made again: nothing to install on the phone a second time
        Assert.Equal(before, second.Ca.AuthorityBytes());     // only the certificate of the server is new
        using HttpClient client = TestClients.Create(second);
        using HttpResponseMessage r = await client.GetAsync("/manifest.webmanifest");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    [Fact]
    public async Task APortThatIsTakenIsReportedAndTheRuleIsRemoved()
    {
        var blocker = new TcpListener(IPAddress.Any, 0);
        blocker.Start();
        try
        {
            int port = ((IPEndPoint)blocker.LocalEndpoint).Port;
            var firewall = new FakeRemoteFirewall();
            RemoteController remote = Make(firewall, port);

            await remote.StartAsync();

            Assert.Equal(RemoteState.Failed, remote.State);
            Assert.Equal("err.port", remote.ErrorKey);
            Assert.Equal(port, Assert.IsType<int>(remote.ErrorArgs[0]));
            Assert.Null(remote.Url);
            Assert.Equal(new[] { "allow " + port, "remove" }, firewall.Calls.ToArray());
            Assert.Contains(port.ToString(CultureInfo.InvariantCulture), _rig.Lang.Tf(remote.ErrorKey!, remote.ErrorArgs));
        }
        finally
        {
            blocker.Stop();
        }
    }

    [Fact]
    public async Task ARemoteThatFailedCanBeStartedAgainWhenThePortIsFree()
    {
        var blocker = new TcpListener(IPAddress.Any, 0);
        blocker.Start();
        int port = ((IPEndPoint)blocker.LocalEndpoint).Port;
        RemoteController remote = Make(new FakeRemoteFirewall(), port);
        await remote.StartAsync();
        Assert.Equal(RemoteState.Failed, remote.State);

        blocker.Stop();
        await remote.StartAsync();

        Assert.Equal(RemoteState.On, remote.State);
        Assert.Null(remote.ErrorKey);
        Assert.Equal(port, remote.Port);
    }

    [Fact]
    public async Task AFirewallRuleThatCannotBeMadeIsOnlyAWarning()
    {
        var firewall = new FakeRemoteFirewall { FailOnAllow = new InvalidOperationException("no rule") };
        RemoteController remote = Make(firewall);

        await remote.StartAsync();

        Assert.Equal(RemoteState.On, remote.State);
        Assert.Equal("err.rule_not_created", remote.WarningKey);
        remote.Stop();
        Assert.Null(remote.WarningKey);
    }

    [Fact]
    public async Task AnAuthorityThatCannotBeMadeStopsTheStartWithACertificateError()
    {
        var firewall = new FakeRemoteFirewall();
        RemoteController remote = Make(firewall, keeper: new BrokenKeeper());

        await remote.StartAsync();

        Assert.Equal(RemoteState.Failed, remote.State);
        Assert.Equal("err.cert", remote.ErrorKey);
        Assert.Equal("the store is locked", remote.ErrorArgs[0]?.ToString());
        Assert.Equal(new[] { "allow 0", "remove" }, firewall.Calls.ToArray());
        Assert.Contains("the store is locked", _rig.Lang.Tf(remote.ErrorKey!, remote.ErrorArgs));
    }

    [Fact]
    public async Task LookingAtTheAddressesAgainKeepsTheRemoteRunning()
    {
        RemoteController remote = Make(new FakeRemoteFirewall());
        await remote.StartAsync();

        remote.RefreshAddresses();

        Assert.Equal(RemoteState.On, remote.State);
        using HttpClient client = TestClients.Create(remote);
        using HttpResponseMessage r = await client.GetAsync("/manifest.webmanifest");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    [Fact]
    public void LookingAtTheAddressesWhileTheRemoteIsOffDoesNothing()
    {
        var firewall = new FakeRemoteFirewall();
        RemoteController remote = Make(firewall);

        remote.RefreshAddresses();

        Assert.Equal(RemoteState.Off, remote.State);
        Assert.Empty(firewall.Calls);
    }

    [Fact]
    public async Task TheCodeOfTheRemoteIsTheOneOfThePinStore()
    {
        RemoteController remote = Make(new FakeRemoteFirewall());
        await remote.StartAsync();

        Assert.Same(_rig.PinStore, remote.Pin);
        Assert.Equal(RemoteRig.Pin, remote.Pin.Get());
    }
}
