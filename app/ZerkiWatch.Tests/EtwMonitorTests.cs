using System.Net;
using System.Net.Sockets;
using Xunit;
using Xunit.Abstractions;
using ZerkiWatch.Core.Net;

namespace ZerkiWatch.Tests;

/// <summary>Real network trace on the CI runner (Windows, administrator): the bytes sent and received by this very test process must be counted.</summary>
[Collection("system")]
public class EtwMonitorTests
{
    private readonly ITestOutputHelper _out;

    public EtwMonitorTests(ITestOutputHelper output) => _out = output;

    private static async Task<EtwMonitor> StartAsync(bool ignoreSelf)
    {
        var etw = new EtwMonitor("ZerkiWatchCiTest") { IgnoreSelfTraffic = ignoreSelf };
        etw.Start();
        for (int i = 0; i < 100 && etw.Status == "starting"; i++) await Task.Delay(100);
        return etw;
    }

    /// <summary>Takes the counts every half second until this process shows at least the wanted bytes (events arrive with a small delay).</summary>
    private async Task<(long Rx, long Tx)> WaitForMine(EtwMonitor etw, long wantRx, long wantTx)
    {
        int pid = Environment.ProcessId;
        long rx = 0, tx = 0;
        for (int i = 0; i < 40; i++)
        {
            await Task.Delay(500);
            foreach (PidBytes r in etw.Take().Rows)
            {
                if (r.Pid != pid) continue;
                rx += r.Rx;
                tx += r.Tx;
            }
            if (rx >= wantRx && tx >= wantTx) break;
        }
        _out.WriteLine("this process (pid " + pid + "): rx=" + rx + " tx=" + tx + ", events seen: " + etw.EventCount + ", status: " + etw.Status);
        return (rx, tx);
    }

    [Fact]
    public async Task LoopbackBytesAreCounted()
    {
        using EtwMonitor etw = await StartAsync(false);
        Assert.Equal("ok", etw.Status);
        await Task.Delay(1500);
        etw.Take();

        const int n = 3_000_000;
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        Task<long> server = Task.Run(async () =>
        {
            using TcpClient c = await listener.AcceptTcpClientAsync();
            NetworkStream s = c.GetStream();
            var buf = new byte[65536];
            long got = 0;
            while (got < n)
            {
                int r = await s.ReadAsync(buf);
                if (r <= 0) break;
                got += r;
            }
            return got;
        });
        using (var client = new TcpClient())
        {
            await client.ConnectAsync(IPAddress.Loopback, port);
            await client.GetStream().WriteAsync(new byte[n]);
        }
        Assert.Equal(n, await server);
        listener.Stop();

        (long rx, long tx) = await WaitForMine(etw, n, n);
        Assert.True(tx >= n, "sent bytes counted: " + tx + " (expected at least " + n + ")");
        Assert.True(rx >= n, "received bytes counted: " + rx + " (expected at least " + n + ")");
        Assert.True(tx < 2L * n && rx < 2L * n, "no double counting: tx=" + tx + " rx=" + rx);
    }

    [Fact]
    public async Task RealInternetDownloadIsCounted()
    {
        using EtwMonitor etw = await StartAsync(true);
        Assert.Equal("ok", etw.Status);
        await Task.Delay(1500);
        etw.Take();

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("ZerkiWatch-CI");
        byte[] body = await http.GetByteArrayAsync("https://raw.githubusercontent.com/zerkino/ZerkiWatch/main/ZerkiWatch.bat");
        _out.WriteLine("downloaded " + body.Length + " bytes");
        Assert.True(body.Length > 100_000);

        (long rx, long tx) = await WaitForMine(etw, 100_000, 100);
        Assert.True(rx >= 100_000, "received bytes counted: " + rx);
        Assert.True(tx > 0, "sent bytes counted: " + tx);
    }
}
