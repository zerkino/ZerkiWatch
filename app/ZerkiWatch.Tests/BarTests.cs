using System.Globalization;
using Xunit;
using ZerkiWatch.Core.Bar;
using ZerkiWatch.Core.Config;

namespace ZerkiWatch.Tests;

public class BarSettingsTests
{
    [Fact]
    public void DefaultsShowEverythingOnTopAtTheDefaultPlace()
    {
        BarSettings s = BarSettings.Load(new ConfigFile("x"));
        Assert.Equal(BarSettings.AllItems, s.Items);
        Assert.Equal(1.0, s.Scale);
        Assert.True(s.Top);
        Assert.True(s.BarVisible);
        Assert.False(s.Compact);
        Assert.False(s.Dock);
        Assert.False(s.WidgetVisible);
        Assert.Null(s.X);
        Assert.Null(s.Y);
        Assert.Null(s.WidgetX);
    }

    [Fact]
    public void ReadsTheKeysOfThePowerShellVersion()
    {
        var c = new ConfigFile("x");
        c.Parse("X=-1500\nY=1020\nScale=1.25\nTop=0\nBar=0\nWidget=1\nWX=40\nWY=60\nItems=mode,dl,ul\nDock=1\n");
        BarSettings s = BarSettings.Load(c);
        Assert.Equal(-1500, s.X);
        Assert.Equal(1020, s.Y);
        Assert.Equal(1.25, s.Scale);
        Assert.False(s.Top);
        Assert.False(s.BarVisible);
        Assert.True(s.WidgetVisible);
        Assert.Equal(40, s.WidgetX);
        Assert.Equal(60, s.WidgetY);
        Assert.Equal(BarSettings.MiniItems, s.Items);
        Assert.True(s.Dock);
    }

    [Fact]
    public void TheDockChoiceRoundTripsAndLeavesThePlaceAlone()
    {
        var c = new ConfigFile("x");
        c.Parse("X=-20\nY=700\nScale=1.25\n");
        var s = BarSettings.Load(c);
        s.Dock = true;
        s.Save(c);
        Assert.Equal("1", c.Get("Dock"));
        BarSettings back = BarSettings.Load(c);
        Assert.True(back.Dock);
        Assert.Equal(-20, back.X);   // the place and the size of the free bar are kept for later
        Assert.Equal(700, back.Y);
        Assert.Equal(1.25, back.Scale);
        back.Dock = false;
        back.Save(c);
        Assert.Equal("0", c.Get("Dock"));
        Assert.False(BarSettings.Load(c).Dock);
    }

    [Theory]
    [InlineData("mode,dl,ul", "mode,dl,ul")]
    [InlineData("ul, DL ,mode", "mode,dl,ul")]
    [InlineData("cpu,cpu,ram", "cpu,ram")]
    [InlineData("gpu,nothing,dsk,1", "gpu,dsk")]
    [InlineData("", "")]
    [InlineData("xyz", "")]
    public void ItemsAreCleanedAndPutInTheFixedOrder(string text, string expected)
    {
        string got = string.Join(",", BarSettings.ParseItems(text).Select(BarSettings.KeyOf));
        Assert.Equal(expected, got);
    }

    [Fact]
    public void UnknownOrEmptyItemsKeepTheDefault()
    {
        var c = new ConfigFile("x");
        c.Parse("Items=hello,world");
        Assert.Equal(BarSettings.AllItems, BarSettings.Load(c).Items);
    }

    [Theory]
    [InlineData("0.3")]
    [InlineData("2.5")]
    [InlineData("abc")]
    public void ScaleOutsideTheValidRangeIsIgnored(string scale)
    {
        var c = new ConfigFile("x");
        c.Parse("Scale=" + scale);
        Assert.Equal(1.0, BarSettings.Load(c).Scale);
    }

    [Fact]
    public void OnlyOneOfXAndYMeansNoPosition()
    {
        var c = new ConfigFile("x");
        c.Parse("X=100");
        BarSettings s = BarSettings.Load(c);
        Assert.Null(s.X);
        Assert.Null(s.Y);
    }

    [Fact]
    public void SetItemsRefusesAnEmptyListAndSorts()
    {
        var s = new BarSettings();
        Assert.False(s.SetItems(Array.Empty<BarItem>()));
        Assert.Equal(BarSettings.AllItems, s.Items);
        Assert.True(s.SetItems(new[] { BarItem.Ram, BarItem.Mode, BarItem.Ram }));
        Assert.Equal(new[] { BarItem.Mode, BarItem.Ram }, s.Items);
        Assert.True(s.Has(BarItem.Ram));
        Assert.False(s.Has(BarItem.Cpu));
    }

    [Fact]
    public void SavingKeepsTheOtherKeysAndRoundTrips()
    {
        var c = new ConfigFile("x");
        c.Parse("Lang=de\nAlertSpeed=50\nTheme=dark\n");
        var s = new BarSettings { Scale = 0.85, Top = false, BarVisible = false, Compact = true, WidgetVisible = true, X = -20, Y = 700, WidgetX = 5, WidgetY = 6 };
        s.SetItems(BarSettings.MiniItems);
        s.Save(c);

        Assert.Equal("de", c.Get("Lang"));
        Assert.Equal("50", c.Get("AlertSpeed"));
        Assert.Equal("dark", c.Get("Theme"));
        Assert.Equal("0.85", c.Get("Scale"));
        Assert.Equal("mode,dl,ul", c.Get("Items"));
        Assert.Equal("1", c.Get("BarCompact"));

        BarSettings back = BarSettings.Load(c);
        Assert.Equal(0.85, back.Scale);
        Assert.False(back.Top);
        Assert.False(back.BarVisible);
        Assert.True(back.Compact);
        Assert.True(back.WidgetVisible);
        Assert.Equal(-20, back.X);
        Assert.Equal(700, back.Y);
        Assert.Equal(5, back.WidgetX);
        Assert.Equal(6, back.WidgetY);
        Assert.Equal(BarSettings.MiniItems, back.Items);
    }

    [Fact]
    public void ForgettingThePositionRemovesTheKeys()
    {
        var c = new ConfigFile("x");
        c.Parse("X=1\nY=2\nWX=3\nWY=4\n");
        new BarSettings().Save(c);
        Assert.False(c.Has("X"));
        Assert.False(c.Has("Y"));
        Assert.False(c.Has("WX"));
        Assert.False(c.Has("WY"));
    }

    [Fact]
    public void ScaleIsWrittenWithADotWhateverTheCulture()
    {
        CultureInfo old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var c = new ConfigFile("x");
            new BarSettings { Scale = 1.25 }.Save(c);
            Assert.Equal("1.25", c.Get("Scale"));
        }
        finally
        {
            CultureInfo.CurrentCulture = old;
        }
    }

    [Fact]
    public void ClampScaleStaysBetweenHalfAndDouble()
    {
        Assert.Equal(0.5, BarSettings.ClampScale(0.1));
        Assert.Equal(2.0, BarSettings.ClampScale(9));
        Assert.Equal(1.1, BarSettings.ClampScale(1.1));
    }
}

public class BarGeometryTests
{
    private static readonly PxRect Screen = new(0, 0, 1920, 1080);
    private static readonly PxRect Work = new(0, 0, 1920, 1040);   // taskbar of 40 px at the bottom

    [Fact]
    public void IntersectGivesTheCommonPart()
    {
        PxRect common = new PxRect(-50, 10, 200, 40).Intersect(new PxRect(0, 0, 100, 100));
        Assert.Equal(new PxRect(0, 10, 100, 40), common);
        Assert.Equal(new PxRect(500, 500, 10, 10), new PxRect(500, 500, 10, 10).Intersect(Screen));
        Assert.Equal(0, new PxRect(3000, 0, 10, 10).Intersect(Screen).Width);
    }

    [Theory]
    [InlineData(100, 100, true)]
    [InlineData(-700, 100, false)]      // only 0 px visible
    [InlineData(-650, 100, false)]      // 50 px: not enough
    [InlineData(-600, 100, true)]       // 100 px visible
    [InlineData(100, 1075, false)]      // 5 px visible in height
    [InlineData(100, 1050, true)]       // 30 px visible in height
    [InlineData(2500, 100, false)]
    public void ABarThatCannotBeSeenIsNotReachable(int x, int y, bool expected)
    {
        Assert.Equal(expected, BarGeometry.IsReachable(new PxRect(x, y, 700, 46), new[] { Screen }));
    }

    [Fact]
    public void ASecondScreenMakesNegativePlacesValid()
    {
        PxRect left = new(-1920, 0, 1920, 1080);
        Assert.True(BarGeometry.IsReachable(new PxRect(-1500, 300, 700, 46), new[] { left, Screen }));
        Assert.False(BarGeometry.IsReachable(new PxRect(-1500, 300, 700, 46), new[] { Screen }));
    }

    [Fact]
    public void NearestAreaIsTheOneWithMostOfTheWindow()
    {
        PxRect left = new(-1920, 0, 1920, 1040);
        PxRect right = new(0, 0, 1920, 1040);
        Assert.Equal(left, BarGeometry.NearestArea(new PxRect(-600, 100, 700, 46), new[] { right, left }));
        Assert.Equal(right, BarGeometry.NearestArea(new PxRect(-100, 100, 700, 46), new[] { left, right }));
        Assert.Equal(right, BarGeometry.NearestArea(new PxRect(9000, 9000, 10, 10), new[] { right, left }));
    }

    [Fact]
    public void ABarNearAnEdgeSticksToIt()
    {
        var bar = new PxRect(7, 12, 700, 46);
        Assert.Equal(new PxPoint(0, 0), BarGeometry.Snap(bar, Work, 12));
        var nearRight = new PxRect(1920 - 700 - 5, 500, 700, 46);
        Assert.Equal(new PxPoint(1920 - 700, 500), BarGeometry.Snap(nearRight, Work, 12));
        var nearBottom = new PxRect(300, 1040 - 46 - 9, 700, 46);
        Assert.Equal(new PxPoint(300, 1040 - 46), BarGeometry.Snap(nearBottom, Work, 12));
    }

    [Fact]
    public void ABarFarFromTheEdgesDoesNotMove()
    {
        var bar = new PxRect(300, 400, 700, 46);
        Assert.Equal(new PxPoint(300, 400), BarGeometry.Snap(bar, Work, 12));
    }

    [Fact]
    public void ClampKeepsTheWholeBarInTheArea()
    {
        Assert.Equal(new PxPoint(1220, 994), BarGeometry.Clamp(new PxRect(1500, 1030, 700, 46), Work));
        Assert.Equal(new PxPoint(0, 0), BarGeometry.Clamp(new PxRect(-30, -5, 700, 46), Work));
        Assert.Equal(new PxPoint(400, 300), BarGeometry.Clamp(new PxRect(400, 300, 700, 46), Work));
        Assert.Equal(new PxPoint(0, 50), BarGeometry.Clamp(new PxRect(50, 50, 3000, 46), new PxRect(0, 0, 1000, 800)));   // wider than the area: starts at its left edge
    }

    [Fact]
    public void DefaultPlaceIsInTheTaskbarLeftOfTheClock()
    {
        PxPoint p = BarGeometry.DefaultPosition(700, 36, Screen, Work, 12, 240);
        Assert.Equal(1920 - 700 - 240, p.X);
        Assert.Equal(1040 + (40 - 36) / 2, p.Y);   // centred in the 40 px taskbar
    }

    [Fact]
    public void ABarJustTallerThanTheTaskbarRestsOnTheBottomEdgeOfTheScreen()
    {
        // 46 px in a 40 px taskbar: centring it would push its lower edge off the screen
        PxPoint p = BarGeometry.DefaultPosition(700, 46, Screen, Work, 12, 240);
        Assert.Equal(1080 - 46, p.Y);
    }

    [Fact]
    public void ABarMuchTallerThanTheTaskbarSitsAboveIt()
    {
        PxPoint p = BarGeometry.DefaultPosition(700, 69, Screen, Work, 12, 240);   // size 150 %
        Assert.Equal(1040 - 69 - 12, p.Y);
    }

    [Fact]
    public void WithoutATaskbarAtTheBottomTheBarSitsAboveTheEdge()
    {
        PxPoint p = BarGeometry.DefaultPosition(700, 46, Screen, new PxRect(0, 0, 1920, 1080), 12, 240);
        Assert.Equal(1080 - 46 - 12, p.Y);
        PxPoint left = BarGeometry.DefaultPosition(700, 46, Screen, new PxRect(60, 0, 1860, 1080), 12, 240);
        Assert.Equal(1080 - 46 - 12, left.Y);
    }

    [Fact]
    public void ABarWiderThanTheScreenStartsAtTheLeft()
    {
        PxPoint p = BarGeometry.DefaultPosition(900, 46, new PxRect(0, 0, 1000, 768), new PxRect(0, 0, 1000, 768), 12, 240);
        Assert.Equal(12, p.X);
    }

    // A taskbar of 48 px at the bottom of a 1024 x 768 screen, notification area from x = 790, bar of 737 x 46 at normal size (what the test machine has).
    private static readonly PxRect SmallScreen = new(0, 0, 1024, 768);
    private static readonly PxRect SmallTaskbar = new(0, 720, 1024, 48);

    [Fact]
    public void TheDockedBarTakesTheHeightOfTheTaskbarAndSitsLeftOfTheClock()
    {
        DockPlan? found = BarGeometry.Dock(SmallTaskbar, SmallScreen, 790, 737, 46, 4, 260);
        Assert.NotNull(found);
        DockPlan plan = found!.Value;
        Assert.True(plan.Visible);
        Assert.Equal((48 - 8) / 46.0, plan.Scale, 6);
        Assert.Equal(790 - 641 - 8, plan.Position.X);   // 641 px wide once made smaller, 8 px from the icons
        Assert.Equal(720 + (48 - 40) / 2, plan.Position.Y);   // 40 px high, centred
    }

    [Fact]
    public void TheDockedBarNeverGetsHugeOrTiny()
    {
        DockPlan tall = BarGeometry.Dock(new PxRect(0, 1000, 1920, 120), new PxRect(0, 0, 1920, 1120), 1700, 737, 46, 4, 260)!.Value;
        Assert.Equal(BarGeometry.DockMaxScale, tall.Scale);
        DockPlan thin = BarGeometry.Dock(new PxRect(0, 744, 1024, 24), SmallScreen, 790, 737, 46, 4, 260)!.Value;
        Assert.Equal(BarGeometry.DockMinScale, thin.Scale);
        Assert.True(thin.Visible);
    }

    [Fact]
    public void TheDockedBarKeepsAwayFromTheLeftEdgeOfTheTaskbar()
    {
        // the clock is so far to the left that the bar would start off the screen
        DockPlan plan = BarGeometry.Dock(SmallTaskbar, SmallScreen, 300, 737, 46, 4, 260)!.Value;
        Assert.Equal(4, plan.Position.X);
    }

    [Fact]
    public void WithoutTheStartOfTheNotificationAreaAFixedWidthIsLeftForIt()
    {
        DockPlan plan = BarGeometry.Dock(SmallTaskbar, SmallScreen, null, 737, 46, 4, 260)!.Value;
        Assert.Equal(1024 - 260 - 641 - 8, plan.Position.X);
    }

    [Fact]
    public void ATaskbarAtTheTopWorksTheSame()
    {
        DockPlan plan = BarGeometry.Dock(new PxRect(0, 0, 1024, 48), SmallScreen, 790, 737, 46, 4, 260)!.Value;
        Assert.Equal((48 - 8) / 46.0, plan.Scale, 6);
        Assert.Equal(4, plan.Position.Y);
    }

    [Fact]
    public void ATaskbarOnASideOfTheScreenLeavesTheBarWhereItIs()
    {
        Assert.Null(BarGeometry.Dock(new PxRect(0, 0, 48, 768), SmallScreen, null, 737, 46, 4, 260));
        Assert.Null(BarGeometry.Dock(new PxRect(976, 0, 48, 768), SmallScreen, null, 737, 46, 4, 260));
    }

    [Fact]
    public void ATaskbarThatHidesItselfTakesTheBarAway()
    {
        // 2 px of it are left on the screen
        DockPlan hidden = BarGeometry.Dock(new PxRect(0, 766, 1024, 48), SmallScreen, 790, 737, 46, 4, 260)!.Value;
        Assert.False(hidden.Visible);
        // half of it or more is on the screen: the bar is there
        Assert.True(BarGeometry.Dock(new PxRect(0, 744, 1024, 48), SmallScreen, 790, 737, 46, 4, 260)!.Value.Visible);
    }

    [Theory]
    [InlineData(0.0, 46.0)]
    [InlineData(737.0, 0.0)]
    public void ABarWithoutASizeIsNotPlaced(double width, double height)
    {
        Assert.Null(BarGeometry.Dock(SmallTaskbar, SmallScreen, 790, width, height, 4, 260));
    }

    [Fact]
    public void WidgetStartsAtTheTopRight()
    {
        PxPoint p = BarGeometry.DefaultWidgetPosition(230, Work, 40, 60);
        Assert.Equal(1920 - 230 - 40, p.X);
        Assert.Equal(60, p.Y);
    }
}

public class BarFormatTests
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    [Theory]
    [InlineData(0.0, "0", "kbps")]
    [InlineData(0.0004, "0", "kbps")]
    [InlineData(0.85, "850", "kbps")]
    [InlineData(0.05, "50", "kbps")]
    [InlineData(1.0, "1.00", "Mbps")]
    [InlineData(4.567, "4.57", "Mbps")]
    [InlineData(12.34, "12.3", "Mbps")]
    [InlineData(99.0, "99.0", "Mbps")]
    [InlineData(123.4, "123", "Mbps")]
    [InlineData(950.0, "950", "Mbps")]
    [InlineData(1250.0, "1.25", "Gbps")]
    [InlineData(12500.0, "12.5", "Gbps")]
    [InlineData(-5.0, "0", "kbps")]
    [InlineData(double.NaN, "0", "kbps")]
    public void TheUnitFollowsTheSize(double mbps, string value, string unit)
    {
        (string v, string u) = BarFormat.Rate(mbps, Inv);
        Assert.Equal(value, v);
        Assert.Equal(unit, u);
    }

    [Fact]
    public void FrenchUsesACommaForRates()
    {
        (string v, string u) = BarFormat.Rate(12.34, CultureInfo.GetCultureInfo("fr-FR"));
        Assert.Equal("12,3", v);
        Assert.Equal("Mbps", u);
    }

    [Theory]
    [InlineData(0.0, "0")]
    [InlineData(41.6, "42")]
    [InlineData(100.0, "100")]
    [InlineData(-1.0, "--")]
    [InlineData(double.NaN, "--")]
    public void PercentIsWholeOrDashes(double percent, string expected)
    {
        Assert.Equal(expected, BarFormat.Percent(percent, Inv));
    }

    [Theory]
    [InlineData(-1.0, 0.0)]
    [InlineData(0.0, 0.0)]
    [InlineData(25.0, 0.25)]
    [InlineData(100.0, 1.0)]
    [InlineData(250.0, 1.0)]
    public void MeterFractionStaysBetweenZeroAndOne(double percent, double expected)
    {
        Assert.Equal(expected, BarFormat.Fraction(percent), 6);
    }
}

public class DialTests
{
    [Theory]
    [InlineData(0, 0, 0, 10)]
    [InlineData(9.5, 0, 0, 10)]        // 9.5 + 5 % = 9.975
    [InlineData(10, 0, 0, 20)]         // 10 + 5 % = 10.5
    [InlineData(40, 0, 0, 50)]
    [InlineData(94, 0, 0, 100)]        // 98.7: a download at its best nearly fills the ring
    [InlineData(96, 0, 0, 150)]        // 100.8
    [InlineData(94, 0, 100, 100)]      // a 100 Mbps cable fills the ring at 100
    [InlineData(150, 0, 100, 150)]     // never below the peak, whatever the link says
    [InlineData(30, 0, 1000, 50)]      // 31.5
    [InlineData(800, 0, 0, 1000)]      // 840
    [InlineData(20000, 0, 0, 21000)]   // above the list: full at the peak plus 5 %
    [InlineData(5, 70, 0, 75)]         // the speed of the moment counts too: 73.5
    public void TheRingIsFullAtARoundSpeedThatFollowsThePeak(double peak, double current, double link, double expected)
    {
        Assert.Equal(expected, BarFormat.DialMax(new[] { 1.0, peak, 2.0 }, current, link));
    }

    [Fact]
    public void WithoutHistoryTheRingStartsAtTen()
    {
        Assert.Equal(10, BarFormat.DialMax(Array.Empty<double>(), 0, 0));
        Assert.Equal(10, BarFormat.DialMax(new[] { double.NaN, -5, double.PositiveInfinity }, double.NaN, 0));
    }

    [Theory]
    [InlineData(50, 100, 0.5)]
    [InlineData(150, 100, 1.0)]
    [InlineData(-5, 100, 0.0)]
    [InlineData(double.NaN, 100, 0.0)]
    [InlineData(10, 0, 0.0)]
    public void TheArcStaysBetweenZeroAndOne(double mbps, double max, double expected)
    {
        Assert.Equal(expected, BarFormat.DialFraction(mbps, max), 6);
    }
}

public class WidgetSettingsTests
{
    [Fact]
    public void TheWidgetHasItsOwnSizeAndItsOwnTop()
    {
        var c = new ConfigFile("x");
        c.Parse("Scale=1.5\nTop=0\nWScale=0.85\nWTop=1\n");
        BarSettings s = BarSettings.Load(c);
        Assert.Equal(1.5, s.Scale);
        Assert.False(s.Top);
        Assert.Equal(0.85, s.WidgetScale);
        Assert.True(s.WidgetTop);

        BarSettings empty = BarSettings.Load(new ConfigFile("x"));
        Assert.Equal(1.0, empty.WidgetScale);
        Assert.True(empty.WidgetTop);
    }

    [Theory]
    [InlineData("WScale=9")]
    [InlineData("WScale=0.1")]
    [InlineData("WScale=abc")]
    public void ASizeOutOfRangeKeepsTheDefault(string line)
    {
        var c = new ConfigFile("x");
        c.Parse(line + "\n");
        Assert.Equal(1.0, BarSettings.Load(c).WidgetScale);
    }

    [Fact]
    public void SizeAndTopOfTheWidgetRoundTrip()
    {
        var c = new ConfigFile("x");
        new BarSettings { WidgetScale = 1.25, WidgetTop = false }.Save(c);
        Assert.Equal("1.25", c.Get("WScale"));
        Assert.Equal("0", c.Get("WTop"));
        BarSettings back = BarSettings.Load(c);
        Assert.Equal(1.25, back.WidgetScale);
        Assert.False(back.WidgetTop);
    }
}

