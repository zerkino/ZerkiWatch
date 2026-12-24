using System.Diagnostics;
using System.Net;
using System.Text;
using Xunit;
using ZerkiWatch.Core;
using ZerkiWatch.Core.Update;

namespace ZerkiWatch.Tests;

public class UpdateTests
{
    // the releases of the project as GitHub lists them today (tags and addresses are the real ones; the other fields of the answer are left out, the program ignores them)
    private const string Real = """
        [{"tag_name":"v7.0.0","name":"ZerkiWatch 7","html_url":"https://github.com/zerkino/ZerkiWatch/releases/tag/v7.0.0","draft":false,"prerelease":false,"assets":[]},
         {"tag_name":"v6.1.3","html_url":"https://github.com/zerkino/ZerkiWatch/releases/tag/v6.1.3","draft":false,"prerelease":false},
         {"tag_name":"v6.1.2","html_url":"https://github.com/zerkino/ZerkiWatch/releases/tag/v6.1.2","draft":false,"prerelease":false},
         {"tag_name":"v6.1.1","html_url":"https://github.com/zerkino/ZerkiWatch/releases/tag/v6.1.1","draft":false,"prerelease":false},
         {"tag_name":"v6.1","html_url":"https://github.com/zerkino/ZerkiWatch/releases/tag/v6.1","draft":false,"prerelease":false}]
        """;

    private static string Release(string tag, bool pre = false, bool draft = false, string? url = null)
    {
        url ??= "https://github.com/zerkino/ZerkiWatch/releases/tag/" + tag;
        return "{\"tag_name\":\"" + tag + "\",\"html_url\":\"" + url + "\",\"draft\":" + (draft ? "true" : "false") + ",\"prerelease\":" + (pre ? "true" : "false") + "}";
    }

    private static string List(params string[] releases) => "[" + string.Join(",", releases) + "]";

    private static AppVersion V(string text)
    {
        Assert.True(AppVersion.TryParse(text, out AppVersion? v), text + " is not read as a version");
        return v!;
    }

    // ---------- the versions ----------

    [Theory]
    [InlineData("8.0.0-preview.1", "8.0.0")]
    [InlineData("8.0.0-preview.1", "8.0.0-preview.2")]
    [InlineData("8.0.0-preview.2", "8.0.0-preview.10")]
    [InlineData("8.0.0-alpha", "8.0.0-beta")]
    [InlineData("8.0.0-beta", "8.0.0-rc.1")]
    [InlineData("8.0.0-rc.1", "8.0.0")]
    [InlineData("8.0.0-preview.9", "8.0.0-preview.beta")]
    [InlineData("8.0.0-preview.1", "8.0.0-preview.1.1")]
    [InlineData("7.0.0", "8.0.0-preview.1")]
    [InlineData("6.1", "6.1.1")]
    [InlineData("6.1.3", "7.0.0")]
    [InlineData("v7.0.0", "v7.0.1")]
    [InlineData("1.9", "1.10")]
    [InlineData("1.2.3", "1.2.3.1")]
    public void AVersionIsOlderThanTheNextOne(string older, string newer)
    {
        Assert.True(V(older).CompareTo(V(newer)) < 0, older + " should be older than " + newer);
        Assert.True(V(newer).CompareTo(V(older)) > 0, newer + " should be newer than " + older);
    }

    [Theory]
    [InlineData("6.1", "6.1.0")]
    [InlineData("v8.0.0", "8.0.0")]
    [InlineData("V8.0.0", "8.0.0")]
    [InlineData("8.0.0+abc", "8.0.0")]
    [InlineData("8.0.0-preview.1+abc123", "v8.0.0-preview.1")]
    [InlineData(" 7.0.0 ", "7.0.0")]
    public void TheseAreTheSameVersion(string a, string b)
    {
        Assert.Equal(0, V(a).CompareTo(V(b)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("v")]
    [InlineData("1..2")]
    [InlineData("1.2.3.4.5")]
    [InlineData("1.x")]
    [InlineData("-1.0")]
    [InlineData("8.0.0-")]
    [InlineData("8.0.0-a..b")]
    [InlineData("99999999999.0")]
    [InlineData("1,5")]
    public void ThisIsNotAVersion(string text)
    {
        Assert.False(AppVersion.TryParse(text, out _));
    }

    [Fact]
    public void TheTextKeepsTheLabelButNotTheVOrTheBuild()
    {
        AppVersion v = V("v8.0.0-preview.1+9f3c2d1");
        Assert.Equal("8.0.0-preview.1", v.Text);
        Assert.True(v.IsPreRelease);
        Assert.False(V("8.0.0").IsPreRelease);
        Assert.False(AppVersion.TryParse(null, out _));
    }

    [Fact]
    public void TheVersionOfTheProgramIsReadableAndStartsWithItsThreeNumbers()
    {
        Assert.True(AppVersion.TryParse(AppInfo.FullVersion, out AppVersion? mine), "the program's own version '" + AppInfo.FullVersion + "' is not read as a version");
        Assert.StartsWith(AppInfo.Version, mine!.Text);
        Assert.DoesNotContain("+", AppInfo.FullVersion);   // the commit added by the build is not part of it
    }

    // ---------- the answer of GitHub ----------

    [Fact]
    public void ThePreviewIsNotBehindTheScriptVersionThatIsTheLatestRelease()
    {
        UpdateInfo? info = UpdateCheck.Parse(Real, "8.0.0-preview.1");
        Assert.NotNull(info);
        Assert.False(info!.Newer);
        Assert.Equal("7.0.0", info.Tag);
        Assert.EndsWith("/releases/tag/v7.0.0", info.Url);
    }

    [Fact]
    public void ANewerStableReleaseIsOffered()
    {
        string json = List(Release("v8.0.0"), Release("v7.0.0"), Release("v6.1.3"));
        UpdateInfo? info = UpdateCheck.Parse(json, "7.0.0");
        Assert.NotNull(info);
        Assert.True(info!.Newer);
        Assert.Equal("8.0.0", info.Tag);
        Assert.Equal("https://github.com/zerkino/ZerkiWatch/releases/tag/v8.0.0", info.Url);
    }

    [Fact]
    public void TheOrderOfTheListDoesNotMatter()
    {
        string json = List(Release("v6.1"), Release("v8.0.1"), Release("v7.0.0"), Release("v8.0.0"));
        UpdateInfo? info = UpdateCheck.Parse(json, "7.0.0");
        Assert.Equal("8.0.1", info!.Tag);
        Assert.True(info.Newer);
    }

    [Fact]
    public void AStableProgramNeverHearsOfAPreview()
    {
        string json = List(Release("v8.0.0-preview.1", pre: true), Release("v7.0.0"));
        UpdateInfo? info = UpdateCheck.Parse(json, "7.0.0");
        Assert.NotNull(info);
        Assert.False(info!.Newer);
        Assert.Equal("7.0.0", info.Tag);
    }

    [Fact]
    public void APreviewHearsOfANewerPreviewThenOfTheFinalVersion()
    {
        string previews = List(Release("v8.0.0-preview.2", pre: true), Release("v8.0.0-preview.1", pre: true), Release("v7.0.0"));
        UpdateInfo? next = UpdateCheck.Parse(previews, "8.0.0-preview.1");
        Assert.True(next!.Newer);
        Assert.Equal("8.0.0-preview.2", next.Tag);

        UpdateInfo? same = UpdateCheck.Parse(previews, "8.0.0-preview.2");
        Assert.False(same!.Newer);

        string final = List(Release("v8.0.0"), Release("v8.0.0-preview.2", pre: true), Release("v7.0.0"));
        UpdateInfo? last = UpdateCheck.Parse(final, "8.0.0-preview.2");
        Assert.True(last!.Newer);
        Assert.Equal("8.0.0", last.Tag);
    }

    [Fact]
    public void ADraftIsNotARelease()
    {
        string json = List(Release("v9.0.0", draft: true), Release("v7.0.0"));
        UpdateInfo? info = UpdateCheck.Parse(json, "7.0.0");
        Assert.False(info!.Newer);
        Assert.Equal("7.0.0", info.Tag);
    }

    [Theory]
    [InlineData("https://evil.example/download")]
    [InlineData("http://github.com/zerkino/ZerkiWatch/releases")]
    [InlineData("https://github.com.evil.example/zerkino")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("javascript:alert(1)")]
    [InlineData("")]
    public void OnlyAnAddressOfGitHubIsEverGiven(string address)
    {
        string json = List(Release("v8.0.0", url: address));
        UpdateInfo? info = UpdateCheck.Parse(json, "7.0.0");
        Assert.True(info!.Newer);
        Assert.Equal(UpdateCheck.ReleasesPage, info.Url);
    }

    [Fact]
    public void ARealAddressIsKept()
    {
        UpdateInfo? info = UpdateCheck.Parse(List(Release("v8.0.0")), "7.0.0");
        Assert.StartsWith("https://github.com/zerkino/", info!.Url);
    }

    [Fact]
    public void OneReleaseAloneIsReadToo()
    {
        UpdateInfo? info = UpdateCheck.Parse(Release("v8.0.0"), "7.0.0");
        Assert.NotNull(info);
        Assert.True(info!.Newer);
        Assert.Equal("8.0.0", info.Tag);
    }

    [Fact]
    public void NoReleaseMeansNothingNewer()
    {
        UpdateInfo? info = UpdateCheck.Parse("[]", "7.0.0");
        Assert.NotNull(info);
        Assert.False(info!.Newer);
        Assert.Equal("", info.Tag);
        Assert.Equal(UpdateCheck.ReleasesPage, info.Url);
    }

    [Theory]
    [InlineData("{\"message\":\"API rate limit exceeded for 203.0.113.5.\",\"documentation_url\":\"https://docs.github.com/rest\"}")]
    [InlineData("{\"message\":\"Not Found\"}")]
    [InlineData("not json at all")]
    [InlineData("")]
    [InlineData("[1,2")]
    [InlineData("42")]
    [InlineData("\"text\"")]
    [InlineData("null")]
    public void WhatIsNotAReleaseIsNotAnAnswer(string json)
    {
        Assert.Null(UpdateCheck.Parse(json, "7.0.0"));
    }

    [Fact]
    public void WithoutAReadableVersionOfItsOwnThereIsNothingToCompare()
    {
        Assert.Null(UpdateCheck.Parse(Real, "banana"));
        Assert.Null(UpdateCheck.Parse(Real, ""));
    }

    [Fact]
    public void OddItemsInTheListAreSkipped()
    {
        string json = "[1, null, \"x\", {\"tag_name\":5}, {\"tag_name\":\"nightly\"}, {\"nothing\":true}, " + Release("v7.0.1") + "]";
        UpdateInfo? info = UpdateCheck.Parse(json, "7.0.0");
        Assert.NotNull(info);
        Assert.True(info!.Newer);
        Assert.Equal("7.0.1", info.Tag);
    }

    // ---------- asking GitHub (a handler of the test instead of the network) ----------

    private sealed class Fake : HttpMessageHandler
    {
        public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Respond { get; set; } =
            (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]", Encoding.UTF8, "application/json") });

        public HttpRequestMessage? Last { get; private set; }

        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Last = request;
            Calls++;
            return Respond(request, cancellationToken);
        }
    }

    private static Fake Answering(string json, HttpStatusCode code = HttpStatusCode.OK) => new()
    {
        Respond = (_, _) => Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") }),
    };

    [Fact]
    public async Task TheQuestionIsPutLikeGitHubWantsIt()
    {
        Fake handler = Answering(Real);
        UpdateInfo? info = await UpdateCheck.CheckAsync("8.0.0-preview.1", handler);
        Assert.NotNull(info);
        Assert.False(info!.Newer);
        Assert.Equal(UpdateCheck.ReleasesApi, handler.Last!.RequestUri!.ToString());
        Assert.Equal(HttpMethod.Get, handler.Last.Method);
        Assert.StartsWith("ZerkiWatch/", handler.Last.Headers.UserAgent.ToString());   // GitHub refuses a question without a name
        Assert.Contains("application/vnd.github+json", handler.Last.Headers.Accept.ToString());
    }

    [Fact]
    public async Task ANewerReleaseComesBackAsNewer()
    {
        UpdateInfo? info = await UpdateCheck.CheckAsync("7.0.0", Answering(List(Release("v8.0.0"), Release("v7.0.0"))));
        Assert.True(info!.Newer);
        Assert.Equal("8.0.0", info.Tag);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task AnErrorOfTheServerIsNoAnswer(HttpStatusCode code)
    {
        Assert.Null(await UpdateCheck.CheckAsync("7.0.0", Answering(Real, code)));
    }

    [Fact]
    public async Task AnAnswerThatIsNotJsonIsNoAnswer()
    {
        Assert.Null(await UpdateCheck.CheckAsync("7.0.0", Answering("<html>Sign in to the Wi-Fi</html>")));
    }

    [Fact]
    public async Task NoConnectionIsNoAnswer()
    {
        var offline = new Fake { Respond = (_, _) => throw new HttpRequestException("No such host is known.") };
        Assert.Null(await UpdateCheck.CheckAsync("7.0.0", offline));
    }

    [Fact]
    public async Task ASlowServerIsGivenUpOn()
    {
        var slow = new Fake
        {
            Respond = async (_, cancel) =>
            {
                await Task.Delay(Timeout.Infinite, cancel);
                return new HttpResponseMessage(HttpStatusCode.OK);
            },
        };
        var watch = Stopwatch.StartNew();
        UpdateInfo? info = await UpdateCheck.CheckAsync("7.0.0", slow, timeout: TimeSpan.FromMilliseconds(300));
        Assert.Null(info);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), "took " + watch.Elapsed);
    }

    [Fact]
    public async Task TheCallerCanCancel()
    {
        var slow = new Fake
        {
            Respond = async (_, cancel) =>
            {
                await Task.Delay(Timeout.Infinite, cancel);
                return new HttpResponseMessage(HttpStatusCode.OK);
            },
        };
        using var source = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        Assert.Null(await UpdateCheck.CheckAsync("7.0.0", slow, cancel: source.Token));
    }

    [Fact]
    public async Task TheHandlerOfTheCallerIsNotDisposed()
    {
        Fake handler = Answering(Real);
        Assert.NotNull(await UpdateCheck.CheckAsync("7.0.0", handler));
        Assert.NotNull(await UpdateCheck.CheckAsync("7.0.0", handler));   // would throw (and give null) if the first call had disposed it
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task AnotherAddressCanBeAsked()
    {
        Fake handler = Answering(Real);
        await UpdateCheck.CheckAsync("7.0.0", handler, url: "https://example.invalid/releases");
        Assert.Equal("https://example.invalid/releases", handler.Last!.RequestUri!.ToString());
    }
}
