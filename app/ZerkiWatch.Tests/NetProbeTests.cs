using Xunit;
using Xunit.Abstractions;
using ZerkiWatch.Core.Net;

namespace ZerkiWatch.Tests;

[Collection("system")]
public class NetProbeTests
{
    private readonly ITestOutputHelper _out;

    public NetProbeTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public async Task InternetIsReachableFromTheRunnerAndTheAnswerIsFast()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        bool ok = await NetProbe.TestInternetAsync();
        _out.WriteLine("Internet: " + ok + " in " + sw.ElapsedMilliseconds + " ms");
        Assert.True(ok);
        Assert.True(sw.ElapsedMilliseconds < 3500);
    }

    [Fact]
    public async Task TheRouterTestAnswersWithinTheTimeout()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        List<string> gw = NetProbe.GetGatewayList();
        bool box = await NetProbe.TestBoxAsync();
        _out.WriteLine("gateways: " + string.Join(", ", gw) + " - answer: " + box + " in " + sw.ElapsedMilliseconds + " ms");
        Assert.True(sw.ElapsedMilliseconds < 4000);
    }
}
