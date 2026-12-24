using Xunit;
using ZerkiWatch.Core;

namespace ZerkiWatch.Tests;

public class StartupOptionsTests
{
    [Fact]
    public void NoArgumentIsTheNormalStart()
    {
        StartupOptions o = StartupOptions.Parse(Array.Empty<string>());
        Assert.False(o.Demo);
        Assert.False(o.DemoCut);
        Assert.Equal("home", o.Tab);
        Assert.Null(o.Lang);
        Assert.Equal(1060, o.Width);
        Assert.Equal(700, o.Height);
    }

    [Fact]
    public void DemoFlagsAndValuesInBothForms()
    {
        StartupOptions o = StartupOptions.Parse(new[] { "--demo", "--tab", "PERF", "--lang=FR", "--size", "1100x720" });
        Assert.True(o.Demo);
        Assert.False(o.DemoCut);
        Assert.Equal("perf", o.Tab);
        Assert.Equal("fr", o.Lang);
        Assert.Equal(1100, o.Width);
        Assert.Equal(720, o.Height);
    }

    [Fact]
    public void QuitOnCloseIsOffByDefault()
    {
        Assert.False(StartupOptions.Parse(Array.Empty<string>()).QuitOnClose);
        Assert.True(StartupOptions.Parse(new[] { "--quit-on-close" }).QuitOnClose);
    }

    [Fact]
    public void DemoCutImpliesDemo()
    {
        StartupOptions o = StartupOptions.Parse(new[] { "--demo-cut" });
        Assert.True(o.Demo);
        Assert.True(o.DemoCut);
    }

    [Fact]
    public void BadValuesAreIgnoredAndSizesAreClamped()
    {
        StartupOptions o = StartupOptions.Parse(new[] { "something", "--size", "abc", "--tab" });
        Assert.Equal(1060, o.Width);
        Assert.Equal("home", o.Tab);
        StartupOptions big = StartupOptions.Parse(new[] { "--size=99999x10" });
        Assert.Equal(4000, big.Width);
        Assert.Equal(480, big.Height);
    }

    [Fact]
    public void TheStartWithWindowsLaunchesHiddenNearTheClock()
    {
        Assert.False(StartupOptions.Parse(Array.Empty<string>()).Tray);
        Assert.True(StartupOptions.Parse(new[] { "tray" }).Tray);
        Assert.True(StartupOptions.Parse(new[] { "--tray", "--lang", "fr" }).Tray);
    }

    [Fact]
    public void TheBarFollowsTheSavedChoiceUnlessTheCommandLineSaysOtherwise()
    {
        Assert.Null(StartupOptions.Parse(Array.Empty<string>()).Bar);
        Assert.True(StartupOptions.Parse(new[] { "--demo", "--bar" }).Bar);
        Assert.False(StartupOptions.Parse(new[] { "--no-bar", "--tab", "perf" }).Bar);
        Assert.False(StartupOptions.Parse(new[] { "--BAR", "--No-Bar" }).Bar);   // the last one wins
    }

    [Fact]
    public void TheWidgetFollowsTheSavedChoiceUnlessTheCommandLineSaysOtherwise()
    {
        Assert.Null(StartupOptions.Parse(Array.Empty<string>()).Widget);
        Assert.True(StartupOptions.Parse(new[] { "--demo", "--widget" }).Widget);
        Assert.False(StartupOptions.Parse(new[] { "--no-widget" }).Widget);
        Assert.False(StartupOptions.Parse(new[] { "--widget", "--no-widget" }).Widget);   // the last one wins
        Assert.Null(StartupOptions.Parse(new[] { "--bar" }).Widget);                       // the bar and the widget are independent
    }

    [Fact]
    public void TheExampleAlertIsOffUnlessAsked()
    {
        Assert.False(StartupOptions.Parse(Array.Empty<string>()).Toast);
        Assert.True(StartupOptions.Parse(new[] { "--demo", "--toast" }).Toast);
    }

    [Fact]
    public void TheSettingsTabCanBeScrolledForScreenshots()
    {
        Assert.Equal(0, StartupOptions.Parse(Array.Empty<string>()).Scroll);
        Assert.Equal(400, StartupOptions.Parse(new[] { "--tab", "settings", "--scroll", "400" }).Scroll);
        Assert.Equal(12.5, StartupOptions.Parse(new[] { "--scroll=12.5" }).Scroll);
        Assert.Equal(0, StartupOptions.Parse(new[] { "--scroll", "-30" }).Scroll);        // never negative
        Assert.Equal(0, StartupOptions.Parse(new[] { "--scroll", "abc" }).Scroll);        // not a number: ignored
        Assert.Equal(20000, StartupOptions.Parse(new[] { "--scroll", "999999" }).Scroll);
    }

    [Fact]
    public void TheHistoryTabCanBeChosenForScreenshots()
    {
        StartupOptions normal = StartupOptions.Parse(Array.Empty<string>());
        Assert.Null(normal.Range);
        Assert.True(normal.Hover < 0);   // no little window unless asked

        StartupOptions week = StartupOptions.Parse(new[] { "--demo", "--tab", "history", "--range", "Week", "--hover", "0.7" });
        Assert.Equal("history", week.Tab);
        Assert.Equal("week", week.Range);
        Assert.Equal(0.7, week.Hover);

        Assert.Equal("hour", StartupOptions.Parse(new[] { "--range=hour" }).Range);
        Assert.Equal(0.25, StartupOptions.Parse(new[] { "--hover=0.25" }).Hover);
        Assert.Equal(1, StartupOptions.Parse(new[] { "--hover", "7" }).Hover);            // kept between 0 and 1
        Assert.Equal(0, StartupOptions.Parse(new[] { "--hover", "-3" }).Hover);
        Assert.True(StartupOptions.Parse(new[] { "--hover", "abc" }).Hover < 0);          // not a number: ignored
        Assert.Null(StartupOptions.Parse(new[] { "--range", " " }).Range);                // empty: ignored
    }

    [Fact]
    public void TheRemoteFollowsTheSavedChoiceUnlessTheCommandLineSaysOtherwise()
    {
        StartupOptions normal = StartupOptions.Parse(Array.Empty<string>());
        Assert.Null(normal.Remote);
        Assert.Equal(8765, normal.RemotePort);
        Assert.True(StartupOptions.Parse(new[] { "--demo", "--remote" }).Remote);
        Assert.False(StartupOptions.Parse(new[] { "--no-remote" }).Remote);
        Assert.False(StartupOptions.Parse(new[] { "--REMOTE", "--No-Remote" }).Remote);   // the last one wins
        Assert.Equal("remote", StartupOptions.Parse(new[] { "--tab", "remote" }).Tab);
    }

    [Fact]
    public void TheCheckForUpdatesCanBeAnsweredByTheDemo()
    {
        Assert.Null(StartupOptions.Parse(Array.Empty<string>()).Update);
        Assert.Equal("newer", StartupOptions.Parse(new[] { "--demo", "--update", "Newer" }).Update);
        Assert.Equal("offline", StartupOptions.Parse(new[] { "--update=offline" }).Update);
        Assert.Null(StartupOptions.Parse(new[] { "--update", " " }).Update);    // empty: ignored
        Assert.Null(StartupOptions.Parse(new[] { "--update" }).Update);         // nothing after it: ignored
    }

    [Fact]
    public void TheWelcomeWindowComesAtAFirstStartUnlessTheCommandLineSaysOtherwise()
    {
        Assert.Null(StartupOptions.Parse(Array.Empty<string>()).Welcome);
        Assert.True(StartupOptions.Parse(new[] { "--welcome" }).Welcome);
        Assert.False(StartupOptions.Parse(new[] { "--no-welcome" }).Welcome);
        Assert.False(StartupOptions.Parse(new[] { "--Welcome", "--No-Welcome" }).Welcome);   // the last one wins
    }

    [Fact]
    public void TheRemotePortCanBeChangedForTests()
    {
        Assert.Equal(8800, StartupOptions.Parse(new[] { "--remote-port", "8800" }).RemotePort);
        Assert.Equal(8801, StartupOptions.Parse(new[] { "--remote-port=8801" }).RemotePort);
        Assert.Equal(1024, StartupOptions.Parse(new[] { "--remote-port", "80" }).RemotePort);          // never a port below 1024
        Assert.Equal(65535, StartupOptions.Parse(new[] { "--remote-port", "99999" }).RemotePort);
        Assert.Equal(8765, StartupOptions.Parse(new[] { "--remote-port", "abc" }).RemotePort);         // not a number: ignored
    }
}
