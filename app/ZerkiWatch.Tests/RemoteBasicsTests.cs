using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Remote;

namespace ZerkiWatch.Tests;

public class PinStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zw-pin-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private string PinFile => Path.Combine(_dir, "password.txt");

    [Fact]
    public void ChoosesSixDigitsOnceAndKeepsThem()
    {
        var store = new PinStore(_dir);
        string pin = store.Get();

        Assert.Matches("^[0-9]{6}$", pin);
        Assert.Equal(pin, store.Get());
        Assert.Equal(pin, new PinStore(_dir).Get());
        Assert.Equal(pin, File.ReadAllText(PinFile).Trim());
    }

    [Fact]
    public void ReadsTheFileOfThePowerShellVersionWhateverItHolds()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(PinFile, "abc 12\r\n", Encoding.ASCII);   // an old code may contain what a new one cannot

        Assert.Equal("abc 12", new PinStore(_dir).Get());
    }

    [Fact]
    public void AnEmptyFileGetsANewCode()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(PinFile, "\r\n");

        string pin = new PinStore(_dir).Get();

        Assert.Matches("^[0-9]{6}$", pin);
    }

    [Theory]
    [InlineData("1234", true)]
    [InlineData("abcd-EFGH_12!", true)]
    [InlineData("123", false)]
    [InlineData("12 34", false)]
    [InlineData("12\t34", false)]
    [InlineData("pässword", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ANewCodeFollowsTheRule(string? value, bool valid)
    {
        Assert.Equal(valid, PinStore.IsValid(value));
    }

    [Fact]
    public void TheLimitIsSixtyFourCharacters()
    {
        Assert.True(PinStore.IsValid(new string('a', 64)));
        Assert.False(PinStore.IsValid(new string('a', 65)));
    }

    [Fact]
    public void SetKeepsAValidCodeAndRefusesTheOthers()
    {
        var store = new PinStore(_dir);
        string first = store.Get();

        Assert.False(store.Set("12"));
        Assert.Equal(first, store.Get());

        Assert.True(store.Set(" Secret-42 "));   // spaces around are dropped
        Assert.Equal("Secret-42", store.Get());
        Assert.Equal("Secret-42", new PinStore(_dir).Get());
    }

    [Fact]
    public void MatchesComparesTheWholeCode()
    {
        var store = new PinStore(_dir);
        store.Set("123456");

        Assert.True(store.Matches("123456"));
        Assert.False(store.Matches("123457"));
        Assert.False(store.Matches("12345"));
        Assert.False(store.Matches("1234567"));
        Assert.False(store.Matches(""));
        Assert.False(store.Matches(null));
    }

    [Fact]
    public void RegenerateGivesAnotherSixDigitsAndKeepsThem()
    {
        var store = new PinStore(_dir);
        store.Set("111111");

        string again = store.Regenerate();

        Assert.Matches("^[0-9]{6}$", again);
        Assert.Equal(again, new PinStore(_dir).Get());
    }
}

public class PinGateTests
{
    private DateTime _now = new(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void FiveWrongCodesLockTheDeviceForAMinute()
    {
        var gate = new PinGate(() => _now);
        for (int i = 0; i < 4; i++) Assert.Equal(PinVerdict.Wrong, gate.Attempt("a", () => false));
        Assert.Equal(0, gate.WaitSeconds("a"));

        Assert.Equal(PinVerdict.Wrong, gate.Attempt("a", () => false));   // the fifth
        Assert.Equal(60, gate.WaitSeconds("a"));

        bool asked = false;
        Assert.Equal(PinVerdict.Locked, gate.Attempt("a", () => { asked = true; return true; }));
        Assert.False(asked);   // the code is not even looked at while locked

        _now = _now.AddSeconds(61);
        Assert.Equal(0, gate.WaitSeconds("a"));
        Assert.Equal(PinVerdict.Ok, gate.Attempt("a", () => true));
    }

    [Fact]
    public void AnotherDeviceIsNotLockedOut()
    {
        var gate = new PinGate(() => _now);
        for (int i = 0; i < 5; i++) gate.Attempt("thief", () => false);

        Assert.Equal(PinVerdict.Locked, gate.Attempt("thief", () => true));
        Assert.Equal(PinVerdict.Ok, gate.Attempt("owner", () => true));
    }

    [Fact]
    public void TheWaitGrowsWithEachLockoutAndAGoodCodeStartsOver()
    {
        var gate = new PinGate(() => _now);
        for (int i = 0; i < 5; i++) gate.Attempt("a", () => false);
        Assert.Equal(60, gate.WaitSeconds("a"));

        _now = _now.AddSeconds(61);
        for (int i = 0; i < 5; i++) gate.Attempt("a", () => false);
        Assert.Equal(120, gate.WaitSeconds("a"));

        _now = _now.AddSeconds(121);
        Assert.Equal(PinVerdict.Ok, gate.Attempt("a", () => true));   // right code: the counters start over
        for (int i = 0; i < 5; i++) gate.Attempt("a", () => false);
        Assert.Equal(60, gate.WaitSeconds("a"));
    }

    [Fact]
    public void TheWaitNeverPassesAQuarterOfAnHour()
    {
        var gate = new PinGate(() => _now);
        for (int round = 0; round < 12; round++)
        {
            for (int i = 0; i < 5; i++) gate.Attempt("a", () => false);
            _now = _now.AddSeconds(gate.WaitSeconds("a") + 1);
        }
        for (int i = 0; i < 5; i++) gate.Attempt("a", () => false);

        Assert.Equal(900, gate.WaitSeconds("a"));
    }

    [Fact]
    public void ADeviceNeverSeenWaitsNothing()
    {
        Assert.Equal(0, new PinGate(() => _now).WaitSeconds("nobody"));
    }
}

public class LanAddressTests
{
    [Theory]
    [InlineData("192.168.1.20", true)]
    [InlineData("192.169.1.20", false)]
    [InlineData("10.0.0.7", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.255.254", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("172.15.0.1", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("169.254.10.1", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("fd12:3456:789a::1", true)]
    [InlineData("2001:4860:4860::8888", false)]
    [InlineData("::ffff:192.168.1.20", true)]
    [InlineData("::ffff:8.8.8.8", false)]
    public void OnlyTheHomeNetworkIsServed(string address, bool local)
    {
        Assert.Equal(local, LanAddress.IsLocal(IPAddress.Parse(address)));
    }

    [Fact]
    public void TheAddressesOfThePcAreIPv4AndNeverLoopback()
    {
        foreach (IPAddress ip in LanAddress.All())
        {
            Assert.Equal(System.Net.Sockets.AddressFamily.InterNetwork, ip.AddressFamily);
            Assert.False(IPAddress.IsLoopback(ip));
            byte[] b = ip.GetAddressBytes();
            Assert.False(b[0] == 169 && b[1] == 254, "a self-assigned address is not a home address");
        }
        IPAddress? best = LanAddress.Best();
        if (best != null) Assert.Equal(System.Net.Sockets.AddressFamily.InterNetwork, best.AddressFamily);
    }
}

public class MiniHttpTests
{
    private static HttpReader Reader(string raw) => new(new MemoryStream(Encoding.ASCII.GetBytes(raw)));

    [Fact]
    public async Task ReadsARequestWithItsQueryAndHeaders()
    {
        HttpRequest? r = await Reader("GET /api/history?range=24h&x=a%20b+c HTTP/1.1\r\nHost: pc\r\nX-Pin: 123456\r\n\r\n").ReadAsync(IPAddress.Loopback, default);

        Assert.NotNull(r);
        Assert.Equal("GET", r!.Method);
        Assert.Equal("/api/history", r.Path);
        Assert.Equal("24h", r.QueryValue("range"));
        Assert.Equal("a b c", r.QueryValue("x"));
        Assert.Null(r.QueryValue("missing"));
        Assert.Equal("123456", r.Header("x-pin"));
        Assert.Equal("pc", r.Header("host"));
        Assert.True(r.KeepAlive);
        Assert.Equal(IPAddress.Loopback, r.Remote);
    }

    [Fact]
    public async Task ReadsSeveralRequestsOfOneConnectionThenNull()
    {
        HttpReader reader = Reader("GET /a HTTP/1.1\r\nHost: x\r\n\r\nGET /b HTTP/1.1\r\nHost: x\r\n\r\n");

        Assert.Equal("/a", (await reader.ReadAsync(IPAddress.Loopback, default))!.Path);
        Assert.Equal("/b", (await reader.ReadAsync(IPAddress.Loopback, default))!.Path);
        Assert.Null(await reader.ReadAsync(IPAddress.Loopback, default));
    }

    [Fact]
    public async Task ABodyIsThrownAwayAndTheNextRequestIsStillRead()
    {
        HttpReader reader = Reader("POST /api/set?mode=local HTTP/1.1\r\nContent-Length: 5\r\n\r\nhelloGET /x HTTP/1.1\r\n\r\n");

        HttpRequest? first = await reader.ReadAsync(IPAddress.Loopback, default);
        HttpRequest? second = await reader.ReadAsync(IPAddress.Loopback, default);

        Assert.Equal("POST", first!.Method);
        Assert.Equal("local", first.QueryValue("mode"));
        Assert.Equal("/x", second!.Path);
    }

    [Fact]
    public async Task ConnectionCloseAndHttp10StopKeepAlive()
    {
        HttpRequest? close = await Reader("GET / HTTP/1.1\r\nConnection: close\r\n\r\n").ReadAsync(IPAddress.Loopback, default);
        HttpRequest? old = await Reader("GET / HTTP/1.0\r\n\r\n").ReadAsync(IPAddress.Loopback, default);
        HttpRequest? oldKeep = await Reader("GET / HTTP/1.0\r\nConnection: keep-alive\r\n\r\n").ReadAsync(IPAddress.Loopback, default);

        Assert.False(close!.KeepAlive);
        Assert.False(old!.KeepAlive);
        Assert.True(oldKeep!.KeepAlive);
    }

    [Theory]
    [InlineData("GET / HTTP/1.1\r\nTransfer-Encoding: chunked\r\n\r\n", 501)]
    [InlineData("get / HTTP/1.1\r\n\r\n", 400)]
    [InlineData("GET / FTP/1.1\r\n\r\n", 400)]
    [InlineData("GET x HTTP/1.1\r\n\r\n", 400)]
    [InlineData("GET / HTTP/1.1\r\nno colon here\r\n\r\n", 400)]
    [InlineData("GET / HTTP/1.1\r\nContent-Length: abc\r\n\r\n", 400)]
    [InlineData("GET / HTTP/1.1\r\nContent-Length: 999999\r\n\r\n", 413)]
    [InlineData("GET / HTTP/1.1\r\nHost: x\r\n", 400)]
    public async Task WhatCannotBeServedIsRefusedWithAReason(string raw, int status)
    {
        HttpException ex = await Assert.ThrowsAsync<HttpException>(() => Reader(raw).ReadAsync(IPAddress.Loopback, default));

        Assert.Equal(status, ex.Status);
    }

    [Fact]
    public async Task AHeaderThatIsTooBigIsRefused()
    {
        HttpException ex = await Assert.ThrowsAsync<HttpException>(
            () => Reader("GET / HTTP/1.1\r\nX: " + new string('a', 20000) + "\r\n\r\n").ReadAsync(IPAddress.Loopback, default));

        Assert.Equal(431, ex.Status);
    }

    [Fact]
    public void AWrongPercentSequenceKeepsTheTextAsItIs()
    {
        IReadOnlyDictionary<string, string> q = HttpReader.ParseQuery("a=%zz&b=%41&c&=d");

        Assert.Equal("%zz", q["a"]);
        Assert.Equal("A", q["b"]);
        Assert.Equal("", q["c"]);
        Assert.Equal("d", q[""]);
    }

    [Fact]
    public void TheAnswerCarriesTheSecurityHeadersAndTheRightLength()
    {
        byte[] bytes = HttpWriter.Build(HttpResponse.Json(200, new { a = 1 }), keepAlive: true, headOnly: false);
        string text = Encoding.UTF8.GetString(bytes);

        Assert.StartsWith("HTTP/1.1 200 OK\r\n", text);
        Assert.Contains("Content-Type: application/json; charset=utf-8\r\n", text);
        Assert.Contains("Content-Length: 7\r\n", text);
        Assert.Contains("Cache-Control: no-store\r\n", text);
        Assert.Contains("X-Content-Type-Options: nosniff\r\n", text);
        Assert.Contains("Referrer-Policy: no-referrer\r\n", text);
        Assert.Contains("Connection: keep-alive\r\n\r\n{\"a\":1}", text);
    }

    [Fact]
    public void ACacheControlOfTheHandlerReplacesTheDefault()
    {
        byte[] bytes = HttpWriter.Build(HttpResponse.Bytes("image/png", new byte[] { 1, 2, 3 }).With("Cache-Control", "public, max-age=3600"), false, false);
        string head = Encoding.ASCII.GetString(bytes, 0, bytes.Length - 3);

        Assert.Contains("Cache-Control: public, max-age=3600\r\n", head);
        Assert.DoesNotContain("no-store", head);
        Assert.Contains("Connection: close\r\n\r\n", head);
    }

    [Fact]
    public void AHeadAnswerHasTheLengthButNoBody()
    {
        byte[] bytes = HttpWriter.Build(HttpResponse.Text(200, "hello"), true, headOnly: true);
        string text = Encoding.UTF8.GetString(bytes);

        Assert.Contains("Content-Length: 5\r\n", text);
        Assert.EndsWith("\r\n\r\n", text);
    }

    [Fact]
    public void ALineBreakInAHeaderCannotAddAnotherHeader()
    {
        byte[] bytes = HttpWriter.Build(new HttpResponse().With("X-A", "v\r\nEvil: 1"), false, false);
        string text = Encoding.UTF8.GetString(bytes);

        Assert.DoesNotContain("\r\nEvil:", text);
        Assert.Contains("X-A: vEvil: 1\r\n", text);
    }

    [Fact]
    public async Task APrefixedStreamGivesBackTheByteThatWasAlreadyRead()
    {
        using var inner = new MemoryStream(new byte[] { 2, 3, 4 });
        var stream = new PrefixedStream(inner, 1);
        var buffer = new byte[8];

        int first = await stream.ReadAsync(buffer.AsMemory(0, 8));
        int second = await stream.ReadAsync(buffer.AsMemory(1, 7));

        Assert.Equal(1, first);
        Assert.Equal(1, buffer[0]);
        Assert.Equal(3, second);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, buffer.Take(4).ToArray());
    }
}

public class RemotePageTests
{
    private static LangDb Db(string code)
    {
        LangDb db = LangDb.LoadEmbedded();
        db.Select(code);
        return db;
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("it")]
    [InlineData("pt")]
    public void ThePageIsMadeInTheLanguageOfTheProgram(string code)
    {
        LangDb db = Db(code);

        string html = RemotePage.Html(db);

        Assert.StartsWith("<!doctype html>", html);
        Assert.Contains("<html lang=\"" + code + "\">", html);
        Assert.DoesNotContain("__LANG__", html);
        Assert.DoesNotContain("/*LANGJSON*/", html);
        Assert.Contains("\"p.lang\":\"" + code + "\"", html);
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("de")]
    public void TheTextsAreValidJsonThatCannotCloseAScript(string code)
    {
        LangDb db = Db(code);

        string json = RemotePage.LanguageJson(db);

        using JsonDocument doc = JsonDocument.Parse(json);
        Assert.Equal(code, doc.RootElement.GetProperty("p.lang").GetString());
        Assert.Equal(db.T("p.net_on"), doc.RootElement.GetProperty("p.net_on").GetString());
        Assert.DoesNotContain("<", json);
        Assert.DoesNotContain(">", json);
        Assert.DoesNotContain("&", json);
    }

    [Fact]
    public void EveryTextThePageAsksForExistsInTheSixLanguages()
    {
        string html = Encoding.UTF8.GetString(RemotePage.Asset("page.html"));
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (Match m in Regex.Matches(html, "data-t=\"(p\\.[a-z0-9_]+)\"")) keys.Add(m.Groups[1].Value);
        foreach (Match m in Regex.Matches(html, "'(p\\.[a-z0-9_]+)'")) keys.Add(m.Groups[1].Value);
        keys.Remove("p.lang");   // added by the program, not read from the language files

        Assert.True(keys.Count > 40, "the page should use many texts, found " + keys.Count);
        LangDb db = LangDb.LoadEmbedded();
        foreach (string code in db.Codes)
        {
            foreach (string key in keys)
            {
                Assert.True(db.Raw(code, key) != null, code + ": the page uses \"" + key + "\" but the language file does not have it");
            }
        }
    }

    [Fact]
    public void ThePageHasNoExternalAddress()
    {
        string html = Encoding.UTF8.GetString(RemotePage.Asset("page.html"));

        Assert.DoesNotContain("http://", html);
        Assert.DoesNotContain("https://", html);
        Assert.DoesNotContain("<script src", html);
        Assert.DoesNotContain("<link rel=\"stylesheet\"", html);
    }

    [Fact]
    public void TheIconsAreRealPicturesAndTheManifestIsJson()
    {
        byte[] png = { 0x89, 0x50, 0x4E, 0x47 };
        Assert.Equal(png, RemotePage.Asset("icon-180.png").Take(4).ToArray());
        Assert.Equal(png, RemotePage.Asset("icon-512.png").Take(4).ToArray());

        using JsonDocument manifest = JsonDocument.Parse(RemotePage.Asset("manifest.webmanifest"));
        Assert.Equal("ZerkiWatch", manifest.RootElement.GetProperty("name").GetString());
        Assert.Equal("standalone", manifest.RootElement.GetProperty("display").GetString());
        Assert.Equal(2, manifest.RootElement.GetProperty("icons").GetArrayLength());
    }
}
