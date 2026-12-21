using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using ZerkiWatch.Core.Diagnostics;

namespace ZerkiWatch.Core.Remote;

/// <summary>What answers a request (the routes of the remote).</summary>
public delegate Task<HttpResponse> RemoteHandler(HttpRequest request, CancellationToken ct);

/// <summary>
/// A small secure web server for the iPhone: it listens on one port, speaks HTTPS with the certificate it is given, and hands every request to a handler.
/// Only visitors from the home network are served (the others are dropped without an answer, whatever the firewall does), at most 32 connections at a time,
/// every read and write has a time limit. A visitor that types http:// instead of https:// is sent to the right address.
/// There is no Windows web service behind it (no http.sys binding to create or to clean up): the port is only ours while the program runs.
/// </summary>
public sealed class RemoteServer : IDisposable
{
    private const int MaxConnections = 32;
    private static readonly Regex HostName = new("^[A-Za-z0-9.-]{1,253}(:[0-9]{1,5})?$", RegexOptions.CultureInvariant);

    private readonly int _requestedPort;
    private readonly Func<X509Certificate2?> _certificate;
    private readonly RemoteHandler _handler;
    private readonly Func<IPAddress, bool> _allow;
    private readonly SemaphoreSlim _slots = new(MaxConnections, MaxConnections);
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    /// <param name="port">The port (0 lets Windows choose one: the tests).</param>
    /// <param name="certificate">The certificate to show; null while there is none (the connection is closed).</param>
    /// <param name="handler">Answers the requests.</param>
    /// <param name="allow">Which visitors are served (by default the home network only).</param>
    public RemoteServer(int port, Func<X509Certificate2?> certificate, RemoteHandler handler, Func<IPAddress, bool>? allow = null)
    {
        _requestedPort = port;
        _certificate = certificate;
        _handler = handler;
        _allow = allow ?? LanAddress.IsLocal;
    }

    /// <summary>The port that is really used (known once the server runs).</summary>
    public int Port { get; private set; }

    public bool IsRunning => _listener != null;

    /// <summary>Starts to listen. Throws a SocketException when the port is already taken (for example by the PowerShell version).</summary>
    public void Start()
    {
        if (_listener != null) return;
        var listener = new TcpListener(IPAddress.Any, _requestedPort) { ExclusiveAddressUse = true };
        listener.Start(32);
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _listener = listener;
        _cts = new CancellationTokenSource();
        CancellationToken ct = _cts.Token;
        _loop = Task.Run(() => AcceptLoopAsync(listener, ct));
    }

    public void Stop()
    {
        TcpListener? listener = _listener;
        CancellationTokenSource? cts = _cts;
        Task? loop = _loop;
        _listener = null;
        _cts = null;
        _loop = null;
        try { cts?.Cancel(); } catch { }
        try { listener?.Stop(); } catch { }
        try { loop?.Wait(2000); } catch { }
        try { cts?.Dispose(); } catch { }
    }

    public void Dispose() => Stop();

    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException)
            {
                if (ct.IsCancellationRequested) break;
                await Task.Delay(100, CancellationToken.None).ConfigureAwait(false);
                continue;
            }
            _ = Task.Run(() => ServeAsync(client, ct));
        }
    }

    private async Task ServeAsync(TcpClient client, CancellationToken ct)
    {
        bool slot = false;
        try
        {
            if (client.Client.RemoteEndPoint is not IPEndPoint endPoint) return;
            IPAddress remote = endPoint.Address;
            if (!_allow(remote)) return;
            slot = _slots.Wait(0);
            if (!slot) return;
            client.NoDelay = true;
            NetworkStream net = client.GetStream();

            // the first byte tells whether this is a secure connection (0x16) or somebody who typed http://
            var first = new byte[1];
            using (var peek = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                peek.CancelAfter(TimeSpan.FromSeconds(10));
                int got = await net.ReadAsync(first.AsMemory(0, 1), peek.Token).ConfigureAwait(false);
                if (got == 0) return;
            }
            var stream = new PrefixedStream(net, first[0]);
            if (first[0] != 0x16)
            {
                await RedirectToHttpsAsync(stream, remote, ct).ConfigureAwait(false);
                return;
            }

            X509Certificate2? certificate = _certificate();
            if (certificate == null) return;
            using var ssl = new SslStream(stream, false);
            using (var handshake = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                handshake.CancelAfter(TimeSpan.FromSeconds(10));
                await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                {
                    ServerCertificate = certificate,
                    ClientCertificateRequired = false,
                    EnabledSslProtocols = SslProtocols.None,
                    CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
                }, handshake.Token).ConfigureAwait(false);
            }

            var reader = new HttpReader(ssl);
            for (int served = 0; served < 200 && !ct.IsCancellationRequested; served++)
            {
                HttpRequest? request;
                HttpResponse response;
                bool keep;
                try
                {
                    using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    idle.CancelAfter(TimeSpan.FromSeconds(served == 0 ? 15 : 30));
                    request = await reader.ReadAsync(remote, idle.Token).ConfigureAwait(false);
                }
                catch (HttpException ex)
                {
                    await SendAsync(ssl, HttpResponse.Text(ex.Status, ex.Message), false, false, ct).ConfigureAwait(false);
                    return;
                }
                if (request == null) return;

                try
                {
                    response = await _handler(request, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    AppLog.Error("remote request " + request.Path, ex);
                    response = HttpResponse.Json(500, new { error = "internal" });
                }
                keep = request.KeepAlive && !response.CloseAfter;
                await SendAsync(ssl, response, keep, request.Method == "HEAD", ct).ConfigureAwait(false);
                if (!keep) return;
            }
        }
        catch (OperationCanceledException)
        {
            // stopping, or a visitor that is too slow
        }
        catch (IOException)
        {
            // the visitor left
        }
        catch (AuthenticationException)
        {
            // a visitor that does not trust the certificate (an iPhone that has not installed it yet) closes the connection by itself
        }
        catch (SocketException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
        catch (Exception ex)
        {
            AppLog.Error("remote connection", ex);
        }
        finally
        {
            if (slot) _slots.Release();
            try { client.Dispose(); } catch { }
        }
    }

    private static async Task SendAsync(Stream stream, HttpResponse response, bool keep, bool headOnly, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        await HttpWriter.WriteAsync(stream, response, keep, headOnly, limit.Token).ConfigureAwait(false);
    }

    /// <summary>Somebody typed http:// : the answer sends the browser to https:// on the same name and our port.</summary>
    private async Task RedirectToHttpsAsync(Stream stream, IPAddress remote, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(5));
        var reader = new HttpReader(stream);
        HttpRequest? request;
        try
        {
            request = await reader.ReadAsync(remote, limit.Token).ConfigureAwait(false);
        }
        catch (HttpException)
        {
            return;
        }
        if (request == null) return;
        string host = request.Header("host") ?? "";
        if (!HostName.IsMatch(host))
        {
            await SendAsync(stream, new HttpResponse { Status = 400, CloseAfter = true }, false, false, ct).ConfigureAwait(false);
            return;
        }
        int colon = host.IndexOf(':');
        string name = colon < 0 ? host : host.Substring(0, colon);
        HttpResponse redirect = new HttpResponse { Status = 301, CloseAfter = true }.With("Location", "https://" + name + ":" + Port + "/");
        await SendAsync(stream, redirect, false, false, ct).ConfigureAwait(false);
    }
}
