using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;
using ZerkiWatch.Core;
using ZerkiWatch.Core.Apps;
using ZerkiWatch.Core.Firewall;
using ZerkiWatch.Core.History;
using ZerkiWatch.Core.Modes;
using ZerkiWatch.Core.Monitoring;
using ZerkiWatch.Core.Remote;

namespace ZerkiWatch.Tests;

internal static class ApiWait
{
    /// <summary>A call that has to be quick: it fails after ten seconds instead of hanging the whole run.</summary>
    public static Task<HttpResponse> Soon(this Task<HttpResponse> call) => call.WaitAsync(TimeSpan.FromSeconds(10));
}

/// <summary>The routes of the iPhone remote, called directly (no network): every test gets its own rig of fakes.</summary>
public abstract class RemoteApiTestBase : IDisposable
{
    protected RemoteRig Rig { get; } = new();

    public void Dispose()
    {
        Rig.Dispose();
    }

    protected static string Text(HttpResponse response) => Encoding.UTF8.GetString(response.Body);

    /// <summary>A text field of the JSON answer.</summary>
    protected static string Prop(HttpResponse response, string name)
    {
        using JsonDocument doc = RemoteRig.Json(response);
        return doc.RootElement.GetProperty(name).GetString() ?? "";
    }
}

public class RemoteApiFilesTests : RemoteApiTestBase
{
    [Fact]
    public async Task ThePageOpensWithoutTheCodeAndItsPolicyKeepsEverythingElseOut()
    {
        HttpResponse r = await Rig.Call("GET", "/", pin: null).Soon();

        Assert.Equal(200, r.Status);
        Assert.Equal("text/html; charset=utf-8", r.ContentType);
        string html = Text(r);
        Assert.StartsWith("<!doctype html>", html);
        Assert.Contains("<html lang=\"en\">", html);
        string policy = RemoteRig.Header(r, "Content-Security-Policy");
        Assert.Contains("default-src 'none'", policy);
        Assert.Contains("connect-src 'self'", policy);
        Assert.Contains("frame-ancestors 'none'", policy);
        Assert.DoesNotContain("unsafe-eval", policy);
    }

    [Fact]
    public async Task ThePageIsMadeAgainWhenTheLanguageChanges()
    {
        HttpResponse en = await Rig.Call("GET", "/", null).Soon();
        Rig.Lang.Select("fr");
        HttpResponse fr = await Rig.Call("GET", "/", null).Soon();

        Assert.Contains("<html lang=\"en\">", Text(en));
        Assert.Contains("<html lang=\"fr\">", Text(fr));
    }

    [Theory]
    [InlineData("/icon-180.png")]
    [InlineData("/apple-touch-icon.png")]
    [InlineData("/favicon.ico")]
    [InlineData("/icon-512.png")]
    public async Task TheIconsAreOpenToEveryone(string path)
    {
        HttpResponse r = await Rig.Call("GET", path, null).Soon();

        Assert.Equal(200, r.Status);
        Assert.Equal("image/png", r.ContentType);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, r.Body.Take(4).ToArray());
        Assert.Contains("max-age", RemoteRig.Header(r, "Cache-Control"));
    }

    [Fact]
    public async Task TheManifestIsOpenToEveryone()
    {
        HttpResponse r = await Rig.Call("GET", "/manifest.webmanifest", null).Soon();

        Assert.Equal(200, r.Status);
        Assert.StartsWith("application/manifest+json", r.ContentType);
        using JsonDocument doc = RemoteRig.Json(r);
        Assert.Equal("ZerkiWatch", doc.RootElement.GetProperty("name").GetString());
    }

    [Fact]
    public async Task TheAuthorityIsOfferedOnlyWhenThereIsOne()
    {
        HttpResponse none = await Rig.Call("GET", "/ca.cer", null).Soon();
        Assert.Equal(404, none.Status);

        byte[] certificate = { 0x30, 0x82, 0x01, 0x02, 0x03 };
        Rig.Services.Authority = () => certificate;
        HttpResponse got = await Rig.Call("GET", "/ca.cer", null).Soon();

        Assert.Equal(200, got.Status);
        Assert.Equal("application/x-x509-ca-cert", got.ContentType);
        Assert.Equal(certificate, got.Body);
        Assert.Contains("ZerkiWatch-CA.cer", RemoteRig.Header(got, "Content-Disposition"));

        Rig.Services.Authority = () => throw new InvalidOperationException("the key is gone");
        HttpResponse broken = await Rig.Call("GET", "/ca.cer", null).Soon();
        Assert.Equal(404, broken.Status);   // a broken store of certificates does not break the server
    }

    [Fact]
    public async Task OnlyReadingMethodsOpenThePageAndItsFiles()
    {
        Assert.Equal(200, (await Rig.Call("HEAD", "/", null).Soon()).Status);

        HttpResponse post = await Rig.Call("POST", "/", null).Soon();
        Assert.Equal(405, post.Status);
        Assert.Equal("GET, HEAD", RemoteRig.Header(post, "Allow"));
        Assert.Equal(405, (await Rig.Call("DELETE", "/icon-180.png", null).Soon()).Status);
        Assert.Equal(405, (await Rig.Call("POST", "/ca.cer", null).Soon()).Status);
        Assert.Equal(405, (await Rig.Call("POST", "/manifest.webmanifest", null).Soon()).Status);
    }

    [Theory]
    [InlineData("/nothing")]
    [InlineData("/api/nothing")]
    [InlineData("/api/")]
    [InlineData("/../secret.txt")]
    [InlineData("/page.html")]
    public async Task UnknownPathsAreNotFoundWithoutAskingForTheCode(string path)
    {
        HttpResponse r = await Rig.Call("GET", path, null).Soon();

        Assert.Equal(404, r.Status);
        Assert.Equal("not found", Prop(r, "error"));
    }
}

public class RemoteApiAuthTests : RemoteApiTestBase
{
    private async Task WrongCodesAsync(string remote = RemoteRig.Client)
    {
        for (int i = 0; i < 5; i++)
        {
            HttpResponse r = await Rig.Call("GET", "/api/status", pin: "wrong" + i, remote: remote).Soon();
            Assert.Equal(401, r.Status);
        }
    }

    [Theory]
    [InlineData("GET", "/api/status")]
    [InlineData("GET", "/api/short")]
    [InlineData("GET", "/api/history")]
    [InlineData("GET", "/api/toggle")]
    [InlineData("POST", "/api/set?mode=local")]
    [InlineData("POST", "/api/cut?m=15")]
    [InlineData("POST", "/api/power?action=lock")]
    public async Task EveryCommandWantsTheCode(string method, string path)
    {
        HttpResponse r = await Rig.Call(method, path, pin: null).Soon();

        Assert.Equal(401, r.Status);
        Assert.Equal("pin", Prop(r, "error"));
        Assert.Equal(NetMode.Internet, Rig.Firewall.Mode);   // nothing was done
        Assert.Empty(Rig.Power.Calls);
    }

    [Fact]
    public async Task AWrongCodeIsRefusedAndTheRightOneAccepted()
    {
        HttpResponse wrong = await Rig.Call("GET", "/api/status", pin: "000000").Soon();
        Assert.Equal(401, wrong.Status);
        Assert.Equal("pin", Prop(wrong, "error"));

        HttpResponse longer = await Rig.Call("GET", "/api/status", pin: RemoteRig.Pin + "0").Soon();
        Assert.Equal(401, longer.Status);

        Assert.Equal(200, (await Rig.Call("GET", "/api/status").Soon()).Status);
    }

    [Fact]
    public async Task FiveWrongCodesLockTheDeviceForAMinuteEvenForTheRightCode()
    {
        await WrongCodesAsync();

        HttpResponse locked = await Rig.Call("GET", "/api/status").Soon();   // the right code, but too late
        Assert.Equal(429, locked.Status);
        Assert.Equal("locked", Prop(locked, "error"));
        using (JsonDocument doc = RemoteRig.Json(locked))
        {
            Assert.Equal(60, doc.RootElement.GetProperty("wait").GetInt32());
        }
        Assert.Equal("60", RemoteRig.Header(locked, "Retry-After"));
        Assert.Equal(429, (await Rig.Call("GET", "/api/status", pin: null).Soon()).Status);   // no code at all gets the same answer

        Rig.UtcNow = Rig.UtcNow.AddSeconds(59);
        Assert.Equal(429, (await Rig.Call("GET", "/api/status").Soon()).Status);
        Rig.UtcNow = Rig.UtcNow.AddSeconds(2);
        Assert.Equal(200, (await Rig.Call("GET", "/api/status").Soon()).Status);
    }

    [Fact]
    public async Task TheSecondLockoutIsTwiceAsLong()
    {
        await WrongCodesAsync();
        Rig.UtcNow = Rig.UtcNow.AddSeconds(61);
        await WrongCodesAsync();   // five wrong codes again, right after the first lockout ended

        HttpResponse locked = await Rig.Call("GET", "/api/status").Soon();

        Assert.Equal(429, locked.Status);
        using JsonDocument doc = RemoteRig.Json(locked);
        Assert.Equal(120, doc.RootElement.GetProperty("wait").GetInt32());
    }

    [Fact]
    public async Task AnotherDeviceIsNotLockedOut()
    {
        await WrongCodesAsync();

        HttpResponse other = await Rig.Call("GET", "/api/status", remote: "192.168.1.51").Soon();

        Assert.Equal(200, other.Status);
    }

    [Fact]
    public async Task NoCodeAtAllIsNotAWrongTry()
    {
        for (int i = 0; i < 20; i++)
        {
            Assert.Equal(401, (await Rig.Call("GET", "/api/status", pin: null).Soon()).Status);
        }

        Assert.Equal(200, (await Rig.Call("GET", "/api/status").Soon()).Status);
    }

    [Fact]
    public async Task ANewCodeWorksAtOnceAndTheOldOneStops()
    {
        Assert.True(Rig.PinStore.Set("new-code-77"));

        Assert.Equal(200, (await Rig.Call("GET", "/api/status", pin: "new-code-77").Soon()).Status);
        Assert.Equal(401, (await Rig.Call("GET", "/api/status").Soon()).Status);
    }

    [Fact]
    public async Task TheRightCodeNotesWhoCameAndWhen()
    {
        IPAddress? seen = null;
        Rig.Api.Authenticated += ip => seen = ip;

        await Rig.Call("GET", "/api/status", pin: "bad-code", remote: "192.168.1.77").Soon();
        Assert.Null(seen);
        Assert.Null(Rig.Api.LastClient);

        await Rig.Call("GET", "/api/status", remote: "192.168.1.77").Soon();

        Assert.Equal(IPAddress.Parse("192.168.1.77"), seen);
        Assert.Equal(IPAddress.Parse("192.168.1.77"), Rig.Api.LastClient);
        Assert.Equal(Rig.UtcNow, Rig.Api.LastSeenUtc!.Value);
    }

    [Theory]
    [InlineData("GET", "/api/set?mode=local", "POST")]
    [InlineData("GET", "/api/cut?m=15", "POST")]
    [InlineData("GET", "/api/power?action=lock", "POST")]
    [InlineData("POST", "/api/history", "GET")]
    [InlineData("POST", "/api/short", "GET")]
    [InlineData("DELETE", "/api/status", "GET, POST")]
    [InlineData("PUT", "/api/toggle", "GET, POST")]
    public async Task AWrongMethodIsRefusedAndTheAllowedOnesAreListed(string method, string path, string allowed)
    {
        HttpResponse r = await Rig.Call(method, path).Soon();

        Assert.Equal(405, r.Status);
        Assert.Equal(allowed, RemoteRig.Header(r, "Allow"));
        Assert.Equal(NetMode.Internet, Rig.Firewall.Mode);   // a link that a browser opened by itself cannot cut Internet
        Assert.Empty(Rig.Power.Calls);
    }
}

public class RemoteApiStatusTests : RemoteApiTestBase
{
    private async Task<JsonDocument> StatusAsync()
    {
        HttpResponse r = await Rig.Call("GET", "/api/status").Soon();
        Assert.Equal(200, r.Status);
        Assert.Equal("application/json; charset=utf-8", r.ContentType);
        return RemoteRig.Json(r);
    }

    private static double[] Numbers(JsonElement array) => array.EnumerateArray().Select(e => e.GetDouble()).ToArray();

    [Fact]
    public async Task TheStatusCarriesTheNumbersOfTheMonitor()
    {
        using JsonDocument doc = await StatusAsync();
        JsonElement j = doc.RootElement;

        Assert.Equal("INTERNET", j.GetProperty("mode").GetString());
        Assert.Equal("", j.GetProperty("cutUntil").GetString());
        Assert.Equal(94.37, j.GetProperty("dl").GetDouble());
        Assert.Equal(6.2, j.GetProperty("ul").GetDouble());
        Assert.Equal(new[] { 80.0, 90.0, 94.37 }, Numbers(j.GetProperty("hd")));
        Assert.Equal(new[] { 5.0, 6.0, 6.2 }, Numbers(j.GetProperty("hu")));
        Assert.True(j.GetProperty("etw").GetBoolean());
        Assert.Equal(23.0, j.GetProperty("cpu").GetDouble());
        Assert.Equal(61.0, j.GetProperty("ram").GetDouble());
        Assert.Equal(20.0, j.GetProperty("ramUsed").GetDouble());
        Assert.Equal(32.0, j.GetProperty("ramTot").GetDouble());
        Assert.Equal(1000.0, j.GetProperty("link").GetDouble());
        Assert.False(j.GetProperty("busy").GetBoolean());
        Assert.Equal(JsonValueKind.Null, j.GetProperty("tests").ValueKind);
        Assert.Equal(JsonValueKind.Null, j.GetProperty("check").ValueKind);
        Assert.Equal("", j.GetProperty("power").GetProperty("act").GetString());
        Assert.Equal(0, j.GetProperty("power").GetProperty("secs").GetInt32());
        Assert.Equal(Environment.MachineName, j.GetProperty("pc").GetString());
        Assert.Equal(AppInfo.Version, j.GetProperty("version").GetString());
        Assert.Equal(RemoteRig.Iso(Rig.UtcNow), j.GetProperty("now").GetString());
    }

    [Fact]
    public async Task TheProgramsAndTheServicesComeWithTheirSpeed()
    {
        using JsonDocument doc = await StatusAsync();
        JsonElement j = doc.RootElement;

        JsonElement apps = j.GetProperty("apps");
        Assert.Equal(2, apps.GetArrayLength());
        Assert.Equal("Chrome", apps[0].GetProperty("n").GetString());
        Assert.Equal(61.2, apps[0].GetProperty("m").GetDouble());
        Assert.Equal("Steam", apps[1].GetProperty("n").GetString());
        JsonElement services = j.GetProperty("svc");
        Assert.Equal(1, services.GetArrayLength());
        Assert.Equal("Windows Update", services[0].GetProperty("n").GetString());
        Assert.Equal(4.2, services[0].GetProperty("m").GetDouble());
    }

    [Fact]
    public async Task OnlyTheTwentyFiveBiggestProgramsTravel()
    {
        Rig.Snapshot = Rig.Snapshot with { Apps = Enumerable.Range(0, 40).Select(i => new AppRow("App" + i, 40 - i)).ToArray() };

        using JsonDocument doc = await StatusAsync();
        JsonElement apps = doc.RootElement.GetProperty("apps");

        Assert.Equal(25, apps.GetArrayLength());
        Assert.Equal("App0", apps[0].GetProperty("n").GetString());
    }

    [Fact]
    public async Task TheGraphicsCardAndTheDisksAreThere()
    {
        using JsonDocument doc = await StatusAsync();
        JsonElement j = doc.RootElement;

        Assert.Equal(41.0, j.GetProperty("gpu").GetDouble());
        Assert.Equal("Test GPU", j.GetProperty("gpuName").GetString());
        Assert.Equal(4.3, j.GetProperty("vramUsed").GetDouble());
        Assert.Equal(12.0, j.GetProperty("vramTot").GetDouble());
        JsonElement disks = j.GetProperty("disks");
        Assert.Equal(1, disks.GetArrayLength());
        JsonElement c = disks[0];
        Assert.Equal("C:", c.GetProperty("l").GetString());
        Assert.Equal("Windows", c.GetProperty("name").GetString());
        Assert.Equal("fixed", c.GetProperty("type").GetString());
        Assert.Equal(412.0, c.GetProperty("used").GetDouble());
        Assert.Equal(931.0, c.GetProperty("tot").GetDouble());
        Assert.Equal(44.0, c.GetProperty("pct").GetDouble());
        Assert.Equal(3.0, c.GetProperty("act").GetDouble());
    }

    [Fact]
    public async Task WithoutAGraphicsCounterTheGpuIsMinusOneAndAnIdleUsbDiskHasNoActivity()
    {
        Rig.Snapshot = Rig.Snapshot with
        {
            Hardware = new HardwareSample
            {
                GpuAvailable = false,
                Disks = new[] { new DiskInfo("D:", "USB", true, 64L * 1024 * 1024 * 1024, 16L * 1024 * 1024 * 1024, false, 0, 0, 0) },
            },
        };

        using JsonDocument doc = await StatusAsync();
        JsonElement j = doc.RootElement;

        Assert.Equal(-1.0, j.GetProperty("gpu").GetDouble());
        JsonElement usb = j.GetProperty("disks")[0];
        Assert.Equal("removable", usb.GetProperty("type").GetString());
        Assert.Equal(25.0, usb.GetProperty("pct").GetDouble());
        Assert.Equal(-1.0, usb.GetProperty("act").GetDouble());
    }

    [Fact]
    public async Task ANumberThatIsNotANumberDoesNotBreakTheAnswer()
    {
        Rig.Snapshot = Rig.Snapshot with { DlMbps = double.NaN, UlMbps = double.PositiveInfinity, CpuPercent = double.NegativeInfinity };

        using JsonDocument doc = await StatusAsync();
        JsonElement j = doc.RootElement;

        Assert.Equal(0.0, j.GetProperty("dl").GetDouble());
        Assert.Equal(0.0, j.GetProperty("ul").GetDouble());
        Assert.Equal(0.0, j.GetProperty("cpu").GetDouble());
    }

    [Fact]
    public async Task TheStatusCanAlsoBeAskedWithPost()
    {
        HttpResponse r = await Rig.Call("POST", "/api/status").Soon();

        Assert.Equal(200, r.Status);
    }

    [Fact]
    public async Task AfterACutTheStatusSaysWhetherInternetReallyStopped()
    {
        Rig.Tests = new NetTests(true, true);   // a VPN: Internet still answers
        await Rig.Call("POST", "/api/set?mode=local").Soon();
        await Rig.IdleAsync();

        using JsonDocument doc = await StatusAsync();
        JsonElement j = doc.RootElement;

        Assert.Equal("LOCAL", j.GetProperty("mode").GetString());
        Assert.True(j.GetProperty("tests").GetProperty("internet").GetBoolean());
        Assert.True(j.GetProperty("tests").GetProperty("box").GetBoolean());
        JsonElement check = j.GetProperty("check");
        Assert.Equal("warn", check.GetProperty("tone").GetString());
        Assert.Equal(Rig.Lang.T("ui.warn_still"), check.GetProperty("text").GetString());
    }

    [Fact]
    public async Task WhenInternetReallyStoppedTheLineIsGood()
    {
        Rig.Tests = new NetTests(false, true);
        await Rig.Call("POST", "/api/set?mode=local").Soon();
        await Rig.IdleAsync();

        using JsonDocument doc = await StatusAsync();
        JsonElement check = doc.RootElement.GetProperty("check");

        Assert.Equal("good", check.GetProperty("tone").GetString());
        Assert.Equal(Rig.Lang.T("ui.all_ok"), check.GetProperty("text").GetString());
    }

    [Fact]
    public async Task WhenInternetDoesNotComeBackTheLineWarns()
    {
        Rig.Tests = new NetTests(false, true);
        await Rig.Call("POST", "/api/set?mode=internet").Soon();
        await Rig.IdleAsync();

        using JsonDocument doc = await StatusAsync();
        JsonElement check = doc.RootElement.GetProperty("check");

        Assert.Equal("INTERNET", doc.RootElement.GetProperty("mode").GetString());
        Assert.Equal("warn", check.GetProperty("tone").GetString());
        Assert.Equal(Rig.Lang.T("ui.no_internet"), check.GetProperty("text").GetString());
    }

    [Fact]
    public async Task WhileTheTestsRunTheLineSaysSo()
    {
        Rig.HoldTests();
        await Rig.Call("POST", "/api/set?mode=local").Soon();

        using JsonDocument doc = await StatusAsync();
        JsonElement j = doc.RootElement;

        Assert.True(j.GetProperty("busy").GetBoolean());
        Assert.Equal(JsonValueKind.Null, j.GetProperty("tests").ValueKind);
        Assert.Equal("muted", j.GetProperty("check").GetProperty("tone").GetString());
        Assert.Equal(Rig.Lang.T("ui.testing"), j.GetProperty("check").GetProperty("text").GetString());

        Rig.ReleaseTests();
        await Rig.IdleAsync();
    }

    [Fact]
    public async Task AFailedChangeShowsTheErrorInTheLine()
    {
        Rig.Firewall.FailWith = new FirewallException("err.rules_left");
        HttpResponse failed = await Rig.Call("POST", "/api/set?mode=local").Soon();
        Assert.Equal(500, failed.Status);
        await Rig.IdleAsync();

        using JsonDocument doc = await StatusAsync();
        JsonElement check = doc.RootElement.GetProperty("check");

        Assert.Equal("INTERNET", doc.RootElement.GetProperty("mode").GetString());
        Assert.Equal("bad", check.GetProperty("tone").GetString());
        Assert.Equal("Error: " + Rig.Lang.T("err.rules_left"), check.GetProperty("text").GetString());
    }
}

public class RemoteApiSwitchTests : RemoteApiTestBase
{
    [Fact]
    public async Task SetLocalCutsInternetAndAnswersWithTheNewStatus()
    {
        HttpResponse r = await Rig.Call("POST", "/api/set?mode=local").Soon();

        Assert.Equal(200, r.Status);
        Assert.Equal("LOCAL", Prop(r, "mode"));
        Assert.Equal(NetMode.Local, Rig.Firewall.Mode);
        Assert.Equal(NetMode.Local, Rig.Mode.Mode);
        await Rig.IdleAsync();
        Assert.Equal("LOCAL", File.ReadAllText(Path.Combine(Rig.Dir, "mode.txt")));
    }

    [Fact]
    public async Task SetInternetRestoresIt()
    {
        await Rig.Call("POST", "/api/set?mode=local").Soon();
        await Rig.IdleAsync();

        HttpResponse r = await Rig.Call("POST", "/api/set?mode=internet").Soon();

        Assert.Equal(200, r.Status);
        Assert.Equal("INTERNET", Prop(r, "mode"));
        Assert.Equal(NetMode.Internet, Rig.Firewall.Mode);
    }

    [Theory]
    [InlineData("/api/set")]
    [InlineData("/api/set?mode=")]
    [InlineData("/api/set?mode=LOCAL")]
    [InlineData("/api/set?mode=off")]
    public async Task AnUnknownModeIsRefused(string path)
    {
        HttpResponse r = await Rig.Call("POST", path).Soon();

        Assert.Equal(400, r.Status);
        Assert.Equal("mode", Prop(r, "error"));
        Assert.Equal(NetMode.Internet, Rig.Firewall.Mode);
    }

    [Fact]
    public async Task TheAnswerDoesNotWaitForTheNetworkTests()
    {
        Rig.HoldTests();

        HttpResponse r = await Rig.Call("POST", "/api/set?mode=local").Soon();   // never comes back if it waits for the tests

        Assert.Equal(200, r.Status);
        Assert.True(Rig.Mode.Busy);   // the tests are still waiting
        using (JsonDocument doc = RemoteRig.Json(r))
        {
            Assert.True(doc.RootElement.GetProperty("busy").GetBoolean());
        }

        Rig.ReleaseTests();
        await Rig.IdleAsync();
        Assert.NotNull(Rig.Mode.Tests);
    }

    [Fact]
    public async Task AChangeWhileTheTestsRunIsAnsweredBusyAndChangesNothing()
    {
        Rig.HoldTests();
        await Rig.Call("POST", "/api/set?mode=local").Soon();

        HttpResponse again = await Rig.Call("POST", "/api/set?mode=internet").Soon();

        Assert.Equal(409, again.Status);
        Assert.Equal("busy", Prop(again, "error"));
        Assert.Equal("LOCAL", Prop(again, "mode"));
        Assert.Equal(NetMode.Local, Rig.Firewall.Mode);

        Rig.ReleaseTests();
        await Rig.IdleAsync();
        Assert.Equal(200, (await Rig.Call("POST", "/api/set?mode=internet").Soon()).Status);   // then it works again
    }

    [Fact]
    public async Task AFirewallErrorIsAnswered500WithTheTextOfTheError()
    {
        Rig.Firewall.FailWith = new FirewallException("err.fw_stopped");

        HttpResponse r = await Rig.Call("POST", "/api/set?mode=local").Soon();

        Assert.Equal(500, r.Status);
        Assert.Equal(Rig.Lang.T("err.fw_stopped"), Prop(r, "error"));
        Assert.Equal("INTERNET", Prop(r, "mode"));
        Assert.Equal(NetMode.Internet, Rig.Firewall.Mode);
        await Rig.IdleAsync();
    }

    [Fact]
    public async Task AnUnexpectedErrorKeepsItsOwnWords()
    {
        Rig.Firewall.FailWith = new InvalidOperationException("boom");

        HttpResponse r = await Rig.Call("POST", "/api/set?mode=local").Soon();

        Assert.Equal(500, r.Status);
        Assert.Equal("boom", Prop(r, "error"));
        await Rig.IdleAsync();
    }

    [Fact]
    public async Task TheToggleOfAShortcutAnswersWithOneLine()
    {
        HttpResponse cut = await Rig.Call("GET", "/api/toggle").Soon();

        Assert.Equal(200, cut.Status);
        Assert.StartsWith("text/plain", cut.ContentType);
        Assert.Equal(Rig.Lang.T("short.local"), Text(cut));
        Assert.Equal(NetMode.Local, Rig.Firewall.Mode);
        await Rig.IdleAsync();

        HttpResponse back = await Rig.Call("POST", "/api/toggle").Soon();

        Assert.Equal(200, back.Status);
        Assert.Equal(Rig.Lang.T("short.on"), Text(back));
        Assert.Equal(NetMode.Internet, Rig.Firewall.Mode);
    }

    [Fact]
    public async Task TheToggleSaysBusyInPlainWordsToo()
    {
        Rig.HoldTests();
        await Rig.Call("GET", "/api/toggle").Soon();

        HttpResponse again = await Rig.Call("GET", "/api/toggle").Soon();

        Assert.Equal(409, again.Status);
        Assert.Equal(Rig.Lang.T("p.busy"), Text(again));
        Rig.ReleaseTests();
        await Rig.IdleAsync();
    }

    [Fact]
    public async Task TheToggleReportsAnErrorInPlainWords()
    {
        Rig.Firewall.FailWith = new InvalidOperationException("boom");

        HttpResponse r = await Rig.Call("GET", "/api/toggle").Soon();

        Assert.Equal(500, r.Status);
        Assert.Equal("Error: boom", Text(r));
        await Rig.IdleAsync();
    }
}

public class RemoteApiCutTests : RemoteApiTestBase
{
    [Theory]
    [InlineData("15", 15)]
    [InlineData("30", 30)]
    [InlineData("60", 60)]
    public async Task ATimedCutCutsInternetAndSaysWhenItComesBack(string m, int minutes)
    {
        HttpResponse r = await Rig.Call("POST", "/api/cut?m=" + m).Soon();

        Assert.Equal(200, r.Status);
        Assert.Equal("LOCAL", Prop(r, "mode"));
        Assert.Equal(RemoteRig.Iso(Rig.UtcNow.AddMinutes(minutes)), Prop(r, "cutUntil"));
        Assert.Equal(NetMode.Local, Rig.Firewall.Mode);
        Assert.Equal(Rig.UtcNow.AddMinutes(minutes), Rig.Mode.CutUntilUtc!.Value);
        await Rig.IdleAsync();
        Assert.True(File.Exists(Path.Combine(Rig.Dir, "cut-until.txt")));
    }

    [Fact]
    public async Task ATimedCutOnAnInternetThatIsAlreadyCutOnlySetsTheTimer()
    {
        await Rig.Call("POST", "/api/set?mode=local").Soon();
        await Rig.IdleAsync();

        HttpResponse r = await Rig.Call("POST", "/api/cut?m=30").Soon();

        Assert.Equal(200, r.Status);
        Assert.Equal(RemoteRig.Iso(Rig.UtcNow.AddMinutes(30)), Prop(r, "cutUntil"));
        Assert.Equal(NetMode.Local, Rig.Firewall.Mode);
    }

    [Fact]
    public async Task StayingCutOffForgetsTheTimerButKeepsInternetCut()
    {
        await Rig.Call("POST", "/api/cut?m=15").Soon();
        await Rig.IdleAsync();

        HttpResponse r = await Rig.Call("POST", "/api/cut?m=cancel").Soon();

        Assert.Equal(200, r.Status);
        Assert.Equal("LOCAL", Prop(r, "mode"));
        Assert.Equal("", Prop(r, "cutUntil"));
        Assert.Equal(NetMode.Local, Rig.Firewall.Mode);
        Assert.Null(Rig.Mode.CutUntilUtc);
        Assert.False(File.Exists(Path.Combine(Rig.Dir, "cut-until.txt")));
    }

    [Fact]
    public async Task TomorrowMorningMeansSevenOClockLocalTime()
    {
        HttpResponse r = await Rig.Call("POST", "/api/cut?m=tomorrow").Soon();

        Assert.Equal(200, r.Status);
        DateTime until = DateTime.Parse(Prop(r, "cutUntil"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        Assert.Equal(DateTimeKind.Utc, until.Kind);
        Assert.Equal(7, until.ToLocalTime().Hour);
        Assert.Equal(0, until.ToLocalTime().Minute);
        Assert.InRange((until - Rig.UtcNow).TotalHours, 6.5, 31.5);
        Assert.Equal(NetMode.Local, Rig.Firewall.Mode);
    }

    [Theory]
    [InlineData("/api/cut")]
    [InlineData("/api/cut?m=")]
    [InlineData("/api/cut?m=5")]
    [InlineData("/api/cut?m=forever")]
    public async Task AnUnknownDurationIsRefused(string path)
    {
        HttpResponse r = await Rig.Call("POST", path).Soon();

        Assert.Equal(400, r.Status);
        Assert.Equal("m", Prop(r, "error"));
        Assert.Equal(NetMode.Internet, Rig.Firewall.Mode);
    }

    [Fact]
    public async Task ATimedCutWhileTheTestsRunIsAnsweredBusy()
    {
        Rig.HoldTests();
        await Rig.Call("POST", "/api/set?mode=local").Soon();

        HttpResponse r = await Rig.Call("POST", "/api/cut?m=15").Soon();

        Assert.Equal(409, r.Status);
        Assert.Equal("busy", Prop(r, "error"));
        Assert.Null(Rig.Mode.CutUntilUtc);
        Rig.ReleaseTests();
        await Rig.IdleAsync();
    }

    [Fact]
    public async Task ATimedCutThatCannotCutInternetIsAnError()
    {
        Rig.Firewall.FailWith = new InvalidOperationException("boom");

        HttpResponse r = await Rig.Call("POST", "/api/cut?m=15").Soon();

        Assert.Equal(500, r.Status);
        Assert.Equal("boom", Prop(r, "error"));
        Assert.Null(Rig.Mode.CutUntilUtc);
        await Rig.IdleAsync();
    }
}

public class RemoteApiPowerTests : RemoteApiTestBase
{
    private async Task<(string Act, int Secs)> PowerStateAsync()
    {
        HttpResponse r = await Rig.Call("GET", "/api/status").Soon();
        using JsonDocument doc = RemoteRig.Json(r);
        JsonElement power = doc.RootElement.GetProperty("power");
        return (power.GetProperty("act").GetString() ?? "", power.GetProperty("secs").GetInt32());
    }

    [Theory]
    [InlineData("lock")]
    [InlineData("screen")]
    public async Task LockAndScreenOffAreDoneAtOnce(string action)
    {
        HttpResponse r = await Rig.Call("POST", "/api/power?action=" + action).Soon();

        Assert.Equal(200, r.Status);
        Assert.Equal(new[] { action }, Rig.Power.Calls.ToArray());
        using JsonDocument doc = RemoteRig.Json(r);
        Assert.True(doc.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal(action, doc.RootElement.GetProperty("act").GetString());
        Assert.Equal("", doc.RootElement.GetProperty("power").GetProperty("act").GetString());
    }

    [Theory]
    [InlineData("restart")]
    [InlineData("shutdown")]
    public async Task RestartAndShutdownAreAnnouncedForThirtySecondsWithACountdown(string action)
    {
        HttpResponse r = await Rig.Call("POST", "/api/power?action=" + action).Soon();

        Assert.Equal(200, r.Status);
        Assert.Equal(new[] { action + " 30" }, Rig.Power.Calls.ToArray());
        using (JsonDocument doc = RemoteRig.Json(r))
        {
            JsonElement power = doc.RootElement.GetProperty("power");
            Assert.Equal(action, power.GetProperty("act").GetString());
            Assert.Equal(30, power.GetProperty("secs").GetInt32());
        }

        Rig.UtcNow = Rig.UtcNow.AddSeconds(12);
        (string act, int secs) = await PowerStateAsync();
        Assert.Equal(action, act);
        Assert.Equal(18, secs);

        Rig.UtcNow = Rig.UtcNow.AddSeconds(18);   // the time is up: Windows does it, there is nothing left to cancel
        (act, secs) = await PowerStateAsync();
        Assert.Equal("", act);
        Assert.Equal(0, secs);
    }

    [Fact]
    public async Task ASecondAnnouncementWhileOneIsRunningIsRefused()
    {
        await Rig.Call("POST", "/api/power?action=restart").Soon();

        HttpResponse r = await Rig.Call("POST", "/api/power?action=shutdown").Soon();

        Assert.Equal(409, r.Status);
        Assert.Equal("already scheduled", Prop(r, "error"));
        Assert.Equal(new[] { "restart 30" }, Rig.Power.Calls.ToArray());   // the second one never reached Windows
        using JsonDocument doc = RemoteRig.Json(r);
        Assert.Equal("restart", doc.RootElement.GetProperty("power").GetProperty("act").GetString());
    }

    [Fact]
    public async Task CancellingStopsTheCountdownAndAllowsANewOne()
    {
        await Rig.Call("POST", "/api/power?action=shutdown").Soon();

        HttpResponse cancel = await Rig.Call("POST", "/api/power?action=cancel").Soon();

        Assert.Equal(200, cancel.Status);
        (string act, int secs) = await PowerStateAsync();
        Assert.Equal("", act);
        Assert.Equal(0, secs);
        Assert.Equal(200, (await Rig.Call("POST", "/api/power?action=restart").Soon()).Status);
        Assert.Equal(new[] { "shutdown 30", "cancel", "restart 30" }, Rig.Power.Calls.ToArray());
    }

    [Fact]
    public async Task CancellingWhenNothingWasAnnouncedIsNotAnError()
    {
        HttpResponse r = await Rig.Call("POST", "/api/power?action=cancel").Soon();

        Assert.Equal(200, r.Status);
        Assert.Equal(new[] { "cancel" }, Rig.Power.Calls.ToArray());
    }

    [Fact]
    public async Task WhenTheTimeIsUpANewAnnouncementIsAccepted()
    {
        await Rig.Call("POST", "/api/power?action=restart").Soon();
        Rig.UtcNow = Rig.UtcNow.AddSeconds(31);

        HttpResponse r = await Rig.Call("POST", "/api/power?action=shutdown").Soon();

        Assert.Equal(200, r.Status);
    }

    [Fact]
    public async Task SleepGoesToSleepAfterTheAnswerHasLeft()
    {
        HttpResponse r = await Rig.Call("POST", "/api/power?action=sleep").Soon();

        Assert.Equal(200, r.Status);
        Assert.Equal("sleep", Prop(r, "act"));
        for (int i = 0; i < 200 && !Rig.Power.Calls.Contains("sleep"); i++) await Task.Delay(25);
        Assert.Contains("sleep", Rig.Power.Calls);
    }

    [Fact]
    public async Task WhenWindowsRefusesTheErrorIsAnswered()
    {
        Rig.Power.FailWith = "access denied";

        HttpResponse locked = await Rig.Call("POST", "/api/power?action=lock").Soon();
        Assert.Equal(500, locked.Status);
        Assert.Equal("access denied", Prop(locked, "error"));

        HttpResponse restart = await Rig.Call("POST", "/api/power?action=restart").Soon();
        Assert.Equal(500, restart.Status);
        (string act, int secs) = await PowerStateAsync();
        Assert.Equal("", act);   // nothing was announced
        Assert.Equal(0, secs);

        Rig.Power.FailWith = null;
        Assert.Equal(200, (await Rig.Call("POST", "/api/power?action=restart").Soon()).Status);
    }

    [Theory]
    [InlineData("/api/power")]
    [InlineData("/api/power?action=")]
    [InlineData("/api/power?action=format")]
    [InlineData("/api/power?action=RESTART")]
    public async Task AnUnknownActionIsRefusedAndNothingIsDone(string path)
    {
        HttpResponse r = await Rig.Call("POST", path).Soon();

        Assert.Equal(400, r.Status);
        Assert.Equal("action", Prop(r, "error"));
        Assert.Empty(Rig.Power.Calls);
    }
}

public class RemoteApiHistoryTests : RemoteApiTestBase
{
    private DateTime _minute;   // the minute that is going on, in the local time of the PC

    /// <summary>Two minutes of curves (the older one has no graphics card and no bytes), two programs today and one three days ago.</summary>
    private void Fill()
    {
        DateTime now = Rig.UtcNow.ToLocalTime();
        _minute = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0);
        Rig.History.Append(new MinuteRecord(_minute.AddMinutes(-2), 40, 4, 10, 50, -1, 0, 0));
        Rig.History.Append(new MinuteRecord(_minute, 60, 6, 30, 52, 20, 5_000_000, 500_000));
        Rig.Totals.Add(now.Date, false, "Chrome", 9_000_000, 1_000_000);
        Rig.Totals.Add(now.Date, true, "Windows Update", 4_000_000, 100_000);
        Rig.Totals.Add(now.Date.AddDays(-3), false, "Steam", 50_000_000, 2_000_000);
    }

    private async Task<JsonDocument> HistoryAsync(string? range)
    {
        HttpResponse r = await Rig.Call("GET", range == null ? "/api/history" : "/api/history?range=" + range).Soon();
        Assert.Equal(200, r.Status);
        return RemoteRig.Json(r);
    }

    private static double[] Numbers(JsonElement j, string name) => j.GetProperty(name).EnumerateArray().Select(e => e.GetDouble()).ToArray();

    [Fact]
    public async Task TheLastHourHasOnePointPerMinute()
    {
        Fill();

        using JsonDocument doc = await HistoryAsync("1h");
        JsonElement j = doc.RootElement;

        Assert.Equal("1h", j.GetProperty("range").GetString());
        Assert.Equal(60, j.GetProperty("n").GetInt32());
        Assert.Equal(60, j.GetProperty("step").GetInt32());   // seconds
        double[] dl = Numbers(j, "dl");
        Assert.Equal(60, dl.Length);
        Assert.Equal(60.0, dl[59]);       // the minute that is going on
        Assert.Equal(40.0, dl[57]);
        Assert.Equal(-1.0, dl[58]);       // the PC measured nothing that minute
        Assert.Equal(-1.0, dl[0]);
        Assert.Equal(6.0, Numbers(j, "ul")[59]);
        Assert.Equal(30.0, Numbers(j, "cpu")[59]);
        Assert.Equal(10.0, Numbers(j, "cpu")[57]);
        Assert.Equal(52.0, Numbers(j, "ram")[59]);
        Assert.Equal(20.0, Numbers(j, "gpu")[59]);
        Assert.Equal(-1.0, Numbers(j, "gpu")[57]);   // no graphics-card load that minute
        long expectedStart = new DateTimeOffset(DateTime.SpecifyKind(_minute.AddMinutes(-59), DateTimeKind.Local)).ToUnixTimeSeconds();
        Assert.Equal(expectedStart, j.GetProperty("start").GetInt64());
    }

    [Fact]
    public async Task TheLastDayHasOnePointPerQuarterOfAnHour()
    {
        Fill();

        using JsonDocument doc = await HistoryAsync("24h");
        JsonElement j = doc.RootElement;

        Assert.Equal("24h", j.GetProperty("range").GetString());
        Assert.Equal(96, j.GetProperty("n").GetInt32());
        Assert.Equal(900, j.GetProperty("step").GetInt32());
        double[] dl = Numbers(j, "dl");
        Assert.Equal(96, dl.Length);
        Assert.InRange(dl[95], 40.0, 60.0);   // the quarter of an hour that is going on: the average of its minutes
        Assert.Equal(96, Numbers(j, "gpu").Length);
    }

    [Fact]
    public async Task TheLastWeekHasOnePointPerHour()
    {
        Fill();

        using JsonDocument doc = await HistoryAsync("7d");
        JsonElement j = doc.RootElement;

        Assert.Equal("7d", j.GetProperty("range").GetString());
        Assert.Equal(168, j.GetProperty("n").GetInt32());
        Assert.Equal(3600, j.GetProperty("step").GetInt32());
        double[] dl = Numbers(j, "dl");
        Assert.Equal(168, dl.Length);
        Assert.InRange(dl[167], 40.0, 60.0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1y")]
    [InlineData("24H")]
    public async Task AnUnknownRangeMeansTheLastHour(string? range)
    {
        using JsonDocument doc = await HistoryAsync(range);

        Assert.Equal("1h", doc.RootElement.GetProperty("range").GetString());
        Assert.Equal(60, doc.RootElement.GetProperty("n").GetInt32());
    }

    [Fact]
    public async Task TheTotalsOfTheDaysAndMonthsComeToo()
    {
        Fill();

        using JsonDocument doc = await HistoryAsync("1h");
        JsonElement totals = doc.RootElement.GetProperty("totals");

        Assert.Equal(5_000_000.0, totals.GetProperty("todayRx").GetDouble());
        Assert.Equal(500_000.0, totals.GetProperty("todayTx").GetDouble());
        JsonElement days = totals.GetProperty("days");
        Assert.Equal(7, days.GetArrayLength());
        Assert.Equal(HistoryStore.DayKey(_minute.Date.AddDays(-6)), days[0].GetProperty("d").GetString());   // the oldest first
        Assert.Equal(HistoryStore.DayKey(_minute.Date), days[6].GetProperty("d").GetString());              // today last
        Assert.Equal(5_000_000.0, days[6].GetProperty("rx").GetDouble());
        Assert.Equal(500_000.0, days[6].GetProperty("tx").GetDouble());
        JsonElement months = totals.GetProperty("months");
        Assert.True(months.GetArrayLength() >= 1);
        Assert.Equal(_minute.ToString("yyyy-MM", CultureInfo.InvariantCulture), months[0].GetProperty("m").GetString());   // the newest first
    }

    [Fact]
    public async Task TheBiggestProgramsAreRankedForOneSevenAndThirtyDays()
    {
        Fill();

        using JsonDocument doc = await HistoryAsync("1h");
        JsonElement top = doc.RootElement.GetProperty("top");

        JsonElement d1 = top.GetProperty("d1");
        Assert.Equal(2, d1.GetArrayLength());
        Assert.Equal("Chrome", d1[0].GetProperty("n").GetString());
        Assert.Equal("A", d1[0].GetProperty("k").GetString());
        Assert.Equal(9_000_000.0, d1[0].GetProperty("rx").GetDouble());
        Assert.Equal(1_000_000.0, d1[0].GetProperty("tx").GetDouble());
        Assert.Equal("Windows Update", d1[1].GetProperty("n").GetString());
        Assert.Equal("S", d1[1].GetProperty("k").GetString());

        JsonElement d7 = top.GetProperty("d7");
        Assert.Equal(3, d7.GetArrayLength());
        Assert.Equal("Steam", d7[0].GetProperty("n").GetString());
        Assert.Equal(3, top.GetProperty("d30").GetArrayLength());
    }

    [Fact]
    public async Task ANewInstallationHasAnEmptyHistory()
    {
        using JsonDocument doc = await HistoryAsync("24h");
        JsonElement j = doc.RootElement;

        Assert.All(Numbers(j, "dl"), v => Assert.Equal(-1.0, v));
        Assert.Equal(0.0, j.GetProperty("totals").GetProperty("todayRx").GetDouble());
        Assert.Equal(0, j.GetProperty("totals").GetProperty("months").GetArrayLength());
        Assert.Equal(0, j.GetProperty("top").GetProperty("d1").GetArrayLength());
    }
}

public class RemoteApiShortTests : RemoteApiTestBase
{
    private async Task<string> ShortAsync(string? field)
    {
        HttpResponse r = await Rig.Call("GET", field == null ? "/api/short" : "/api/short?f=" + field).Soon();
        Assert.Equal(200, r.Status);
        Assert.StartsWith("text/plain", r.ContentType);
        return Text(r);
    }

    [Theory]
    [InlineData("state")]
    [InlineData("etat")]
    public async Task TheStateIsOneLine(string field)
    {
        Assert.Equal(Rig.Lang.T("short.on"), await ShortAsync(field));

        await Rig.Call("POST", "/api/set?mode=local").Soon();
        await Rig.IdleAsync();

        Assert.Equal(Rig.Lang.T("short.local"), await ShortAsync(field));
    }

    [Theory]
    [InlineData("speed")]
    [InlineData("debit")]
    public async Task TheSpeedIsOneLine(string field)
    {
        Assert.Equal(Rig.Lang.Tf("short.speed", "94.4", "6.2"), await ShortAsync(field));
    }

    [Fact]
    public async Task TheProcessorAndTheMemoryAreOneLineEach()
    {
        Assert.Equal(Rig.Lang.Tf("short.cpu", "23"), await ShortAsync("cpu"));
        Assert.Equal(Rig.Lang.Tf("short.ram", "61"), await ShortAsync("ram"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("all")]
    [InlineData("anything")]
    public async Task EverythingElseGivesTheWholeLine(string? field)
    {
        string expected = Rig.Lang.Tf("short.all", Rig.Lang.T("short.on"), "94.4", "6.2", "23", "61");

        Assert.Equal(expected, await ShortAsync(field));
    }
}

/// <summary>The quick ways of the mode controller (the iPhone wants its answer as soon as the firewall is changed).</summary>
public class ModeControllerQuickTests : RemoteApiTestBase
{
    private static Task<T> Soon<T>(Task<T> task) => task.WaitAsync(TimeSpan.FromSeconds(10));

    [Fact]
    public async Task SwitchAsyncComesBackBeforeTheTestsEnd()
    {
        Rig.HoldTests();

        SwitchOutcome outcome = await Soon(Rig.Mode.SwitchAsync(NetMode.Local));

        Assert.Equal(SwitchOutcome.Done, outcome);
        Assert.Equal(NetMode.Local, Rig.Mode.Mode);
        Assert.True(Rig.Mode.Busy);          // the tests are still running
        Assert.False(Rig.Mode.Switching);    // the firewall is done
        Assert.Null(Rig.Mode.Tests);

        Rig.ReleaseTests();
        await Rig.IdleAsync();
        Assert.Equal(new NetTests(true, true), Rig.Mode.Tests);
    }

    [Fact]
    public async Task SwitchAsyncSaysBusyWhileAnotherChangeRuns()
    {
        Rig.HoldTests();
        await Soon(Rig.Mode.SwitchAsync(NetMode.Local));

        SwitchOutcome second = await Soon(Rig.Mode.SwitchAsync(NetMode.Internet));

        Assert.Equal(SwitchOutcome.Busy, second);
        Assert.Equal(NetMode.Local, Rig.Mode.Mode);
        Assert.Equal(NetMode.Local, Rig.Firewall.Mode);

        Rig.ReleaseTests();
        await Rig.IdleAsync();
    }

    [Fact]
    public async Task SwitchAsyncSaysFailedAndKeepsTheReason()
    {
        Rig.Firewall.FailWith = new FirewallException("err.fw_stopped");

        SwitchOutcome outcome = await Soon(Rig.Mode.SwitchAsync(NetMode.Local));

        Assert.Equal(SwitchOutcome.Failed, outcome);
        Assert.Equal("err.fw_stopped", Rig.Mode.ErrorKey);
        Assert.Equal(NetMode.Internet, Rig.Mode.Mode);
        await Rig.IdleAsync();
        Assert.Null(Rig.Mode.Tests);   // the tests are not run after a failure
    }

    [Fact]
    public async Task AQuickTimedCutDoesNotWaitForTheTests()
    {
        Rig.HoldTests();
        DateTime? announced = null;
        Rig.Mode.TimedCutStarted += (_, until) => announced = until;

        bool ok = await Soon(Rig.Mode.StartTimedCutAsync(TimedCutKind.Minutes30, quick: true));

        Assert.True(ok);
        Assert.Equal(NetMode.Local, Rig.Mode.Mode);
        Assert.Equal(Rig.UtcNow.AddMinutes(30), Rig.Mode.CutUntilUtc!.Value);
        Assert.Equal(Rig.UtcNow.AddMinutes(30), announced!.Value);
        Assert.True(Rig.Mode.Busy);   // the tests are still waiting

        Rig.ReleaseTests();
        await Rig.IdleAsync();
    }

    [Fact]
    public async Task AQuickTimedCutThatCannotCutReturnsFalse()
    {
        Rig.Firewall.FailWith = new InvalidOperationException("boom");

        bool ok = await Soon(Rig.Mode.StartTimedCutAsync(TimedCutKind.Minutes15, quick: true));

        Assert.False(ok);
        Assert.Null(Rig.Mode.CutUntilUtc);
        Assert.Equal(NetMode.Internet, Rig.Mode.Mode);
        await Rig.IdleAsync();
    }

    [Fact]
    public async Task AQuickTimedCutWhileBusyReturnsFalse()
    {
        Rig.HoldTests();
        await Soon(Rig.Mode.SwitchAsync(NetMode.Local));

        bool ok = await Soon(Rig.Mode.StartTimedCutAsync(TimedCutKind.Minutes15, quick: true));

        Assert.False(ok);
        Assert.Null(Rig.Mode.CutUntilUtc);
        Rig.ReleaseTests();
        await Rig.IdleAsync();
    }

    [Fact]
    public async Task TheSlowTimedCutStillWaitsForTheTests()
    {
        bool ok = await Soon(Rig.Mode.StartTimedCutAsync(TimedCutKind.Minutes15));

        Assert.True(ok);
        Assert.False(Rig.Mode.Busy);
        Assert.NotNull(Rig.Mode.Tests);
        Assert.Equal(Rig.UtcNow.AddMinutes(15), Rig.Mode.CutUntilUtc!.Value);
    }
}
