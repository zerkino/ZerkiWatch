using System.Globalization;
using Xunit;
using ZerkiWatch.Core.Apps;
using ZerkiWatch.Core.History;
using ZerkiWatch.Core.Monitoring;
using ZerkiWatch.Core.Net;

namespace ZerkiWatch.Tests;

/// <summary>A folder of its own for each test (history.csv, totals.csv and apps.csv are written there).</summary>
public abstract class HistoryFolder : IDisposable
{
    protected readonly string Dir = Path.Combine(Path.GetTempPath(), "zw-hist-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(Dir, true); } catch { }
    }

    protected static MinuteRecord Rec(DateTime minute, double dl = 1, double rx = 0, double tx = 0, double gpu = -1)
        => new(minute, dl, 1, 20, 50, gpu, rx, tx);
}

public class MinuteRecordTests
{
    [Fact]
    public void TheLineIsTheOneOfThePowerShellVersion()
    {
        var r = new MinuteRecord(new DateTime(2026, 12, 8, 9, 5, 0), 94.1234, 6.8, 33.33, 61.0, -1, 1234567.4, 89);
        Assert.Equal("202612080905,94.123,6.800,33.3,61.0,-1.0,1234567,89", r.ToLine());
    }

    [Fact]
    public void ALineReadsBackExactly()
    {
        var r = new MinuteRecord(new DateTime(2026, 1, 2, 3, 4, 0), 1.5, 0.25, 10.0, 50.5, 0.0, 1000, 2000);
        Assert.True(MinuteRecord.TryParse(r.ToLine(), out MinuteRecord back));
        Assert.Equal(r, back);
    }

    [Fact]
    public void TheLineDoesNotDependOnTheLanguageOfWindows()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
            var r = new MinuteRecord(new DateTime(2026, 12, 8, 9, 5, 0), 94.5, 6.8, 33.3, 61.0, 12.5, 100, 200);
            Assert.Equal("202612080905,94.500,6.800,33.3,61.0,12.5,100,200", r.ToLine());
            Assert.True(MinuteRecord.TryParse("202612080905,94.5,6.8,33.3,61.0,12.5,100,200", out MinuteRecord back));
            Assert.Equal(94.5, back.DlMbps);
            Assert.Equal(12.5, back.Gpu);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("202612080905,1,2,3,4,5,6")]
    [InlineData("2026120809,1,2,3,4,5,6,7")]
    [InlineData("202613080905,1,2,3,4,5,6,7")]
    [InlineData("202612080905,1,2,x,4,5,6,7")]
    [InlineData("202612080905,1,2,NaN,4,5,6,7")]
    [InlineData("202612080905,1,2,Infinity,4,5,6,7")]
    public void ALineThatIsNotARecordIsRefused(string line)
    {
        Assert.False(MinuteRecord.TryParse(line, out _));
    }

    [Fact]
    public void FieldsAddedAtTheEndByAnotherVersionAreIgnored()
    {
        Assert.True(MinuteRecord.TryParse("202612080905,1,2,3,4,5,6,7,8,9", out MinuteRecord r));
        Assert.Equal(6, r.RxBytes);
        Assert.Equal(7, r.TxBytes);
    }

    [Fact]
    public void TheIndexCountsWholeMinutes()
    {
        Assert.Equal(0, MinuteRecord.IndexOf(new DateTime(2020, 1, 1, 0, 0, 0)));
        Assert.Equal(1, MinuteRecord.IndexOf(new DateTime(2020, 1, 1, 0, 1, 59)));
        Assert.Equal(1440, MinuteRecord.IndexOf(new DateTime(2020, 1, 2)));
        Assert.Equal(15, MinuteRecord.IndexOf(new DateTime(2020, 1, 1, 0, 15, 0)) % 60);
    }
}

public class MinuteAggregatorTests
{
    private static readonly DateTime T = new(2026, 12, 8, 10, 30, 0);

    [Fact]
    public void SecondsOfTheSameMinuteAreAveragedAndTheBytesAreAddedUp()
    {
        var a = new MinuteAggregator();
        Assert.False(a.IsOpen);
        Assert.Null(a.Add(T.AddSeconds(5), 1, 10, 1, 20, 50, 30, 100, 10));
        Assert.Null(a.Add(T.AddSeconds(6), 1, 20, 3, 40, 60, 50, 300, 30));
        Assert.True(a.IsOpen);
        Assert.Equal(T, a.OpenMinute);
        Assert.Equal(400, a.PendingRx);
        Assert.Equal(40, a.PendingTx);

        // the next minute closes this one
        MinuteRecord? done = a.Add(T.AddMinutes(1).AddSeconds(1), 1, 99, 99, 99, 99, 99, 5, 6);
        Assert.NotNull(done);
        MinuteRecord r = done.Value;
        Assert.Equal(T, r.Minute);
        Assert.Equal(15, r.DlMbps, 6);
        Assert.Equal(2, r.UlMbps, 6);
        Assert.Equal(30, r.Cpu, 6);
        Assert.Equal(55, r.Ram, 6);
        Assert.Equal(40, r.Gpu, 6);
        Assert.Equal(400, r.RxBytes);
        Assert.Equal(40, r.TxBytes);

        // and the second that closed it opened the next one
        Assert.Equal(T.AddMinutes(1), a.OpenMinute);
        Assert.Equal(5, a.PendingRx);
        Assert.Equal(6, a.PendingTx);
    }

    [Fact]
    public void AMeasureThatTookLongCountsTenSecondsAtMost()
    {
        var a = new MinuteAggregator();
        a.Add(T, 1, 0, 0, 0, 0, 0, 0, 0);
        a.Add(T.AddSeconds(1), 100, 11, 0, 0, 0, 0, 0, 0);   // the computer slept: 10 seconds, not 100
        MinuteRecord? r = a.Flush();
        Assert.NotNull(r);
        Assert.Equal(10.0, r.Value.DlMbps, 6);               // (0 x 1 + 11 x 10) / 11
    }

    [Fact]
    public void TheGraphicsCardIsAveragedOnlyOverTheSecondsThatHaveOne()
    {
        var a = new MinuteAggregator();
        a.Add(T, 1, 0, 0, 0, 0, -1, 0, 0);
        a.Add(T, 1, 0, 0, 0, 0, 60, 0, 0);
        a.Add(T, 1, 0, 0, 0, 0, 40, 0, 0);
        Assert.Equal(50, a.Flush()!.Value.Gpu, 6);
    }

    [Fact]
    public void WithoutAGraphicsCardTheMinuteSaysMinusOne()
    {
        var a = new MinuteAggregator();
        a.Add(T, 1, 5, 0, 0, 0, -1, 0, 0);
        a.Add(T, 1, 5, 0, 0, 0, -1, 0, 0);
        Assert.Equal(-1.0, a.Flush()!.Value.Gpu);
    }

    [Fact]
    public void NothingMeasuredGivesNoRecordAndAFlushStartsFromZero()
    {
        var a = new MinuteAggregator();
        Assert.Null(a.Flush());
        a.Add(T, 0, 5, 5, 5, 5, 5, 0, 0);   // no time passed: nothing to average
        Assert.Null(a.Flush());
        a.Add(T, 1, 8, 0, 0, 0, 0, 7, 0);
        MinuteRecord? r = a.Flush();
        Assert.Equal(8, r!.Value.DlMbps, 6);
        Assert.False(a.IsOpen);
        Assert.Equal(0, a.PendingRx);
        Assert.Null(a.Flush());
    }

    [Fact]
    public void ACounterThatWentBackwardsDoesNotSubtract()
    {
        var a = new MinuteAggregator();
        a.Add(T, 1, 0, 0, 0, 0, 0, -50, -60);
        Assert.Equal(0, a.PendingRx);
        Assert.Equal(0, a.PendingTx);
    }
}

public class HistoryStoreTests : HistoryFolder
{
    private static readonly DateTime Now = new(2026, 12, 8, 12, 0, 30);

    private static readonly DateTime Day = new(2026, 12, 8);

    [Fact]
    public void AppendWritesTheLineAndCountsTheDay()
    {
        var store = new HistoryStore(Dir);
        store.Load(Now);
        store.Append(Rec(new DateTime(2026, 12, 8, 11, 58, 0), 10, 1000, 100));
        store.Append(Rec(new DateTime(2026, 12, 8, 11, 59, 0), 20, 2000, 200));
        Assert.Equal(2, store.Count);
        string[] lines = File.ReadAllLines(store.HistoryFile);
        Assert.Equal(2, lines.Length);
        Assert.Equal("202612081158,10.000,1.000,20.0,50.0,-1.0,1000,100", lines[0]);
        Bytes today = store.DayBytes(Day);
        Assert.Equal(3000, today.Rx);
        Assert.Equal(300, today.Tx);
        Assert.Equal(3300, today.Total);
    }

    [Fact]
    public void ReloadingGivesTheSameMinutesAndTheSameDays()
    {
        var store = new HistoryStore(Dir);
        store.Load(Now);
        store.Append(Rec(new DateTime(2026, 12, 8, 11, 58, 0), 10, 1000, 100));
        store.Append(Rec(new DateTime(2026, 12, 8, 11, 59, 0), 20, 2000, 200));
        store.SaveDays();
        Assert.Equal("2026-12-08,3000,300", File.ReadAllLines(store.DaysFile).Single());

        var again = new HistoryStore(Dir);
        again.Load(Now);
        Assert.Equal(2, again.Count);
        Assert.Equal(3000, again.DayBytes(Day).Rx);
        Assert.Equal(store.Minutes(), again.Minutes());
    }

    [Fact]
    public void LoadForgetsMinutesOlderThanSevenDaysAndWritesTheFileAgain()
    {
        Directory.CreateDirectory(Dir);
        string path = Path.Combine(Dir, "history.csv");
        File.WriteAllLines(path, new[]
        {
            "202612011159,5.000,1.000,20.0,50.0,-1.0,1,1",   // seven days and a minute old: gone
            "202612011200,6.000,1.000,20.0,50.0,-1.0,1,1",   // exactly seven days: stays
            "this is not a record",
            "202612080900,7.000,1.000,20.0,50.0,-1.0,1,1",
        });
        var store = new HistoryStore(Dir);
        store.Load(new DateTime(2026, 12, 8, 12, 0, 0));
        Assert.Equal(2, store.Count);
        Assert.Equal(
            new[] { "202612011200,6.000,1.000,20.0,50.0,-1.0,1,1", "202612080900,7.000,1.000,20.0,50.0,-1.0,1,1" },
            File.ReadAllLines(path));
    }

    [Fact]
    public void MinutesThatAreOutOfOrderInTheFileAreSorted()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllLines(Path.Combine(Dir, "history.csv"), new[]
        {
            "202612080905,1.000,1.000,20.0,50.0,-1.0,1,1",
            "202612080901,1.000,1.000,20.0,50.0,-1.0,1,1",
            "202612080903,1.000,1.000,20.0,50.0,-1.0,1,1",
        });
        var store = new HistoryStore(Dir);
        store.Load(Now);
        Assert.Equal(new[] { 1, 3, 5 }, store.Minutes().Select(m => m.Minute.Minute));
    }

    [Fact]
    public void TheDaysFileOfTheOtherVersionIsReadAndJunkLinesAreLeftOut()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllLines(Path.Combine(Dir, "totals.csv"), new[]
        {
            "2026-12-01,100,10",
            "bad",
            "2026-13-45,1,1",
            "2026-12-02,x,1",
            "2026-12-03,5.5,6,extra",
            "",
        });
        var store = new HistoryStore(Dir);
        store.Load(Now);
        Assert.Equal(100, store.DayBytes(new DateTime(2026, 12, 1)).Rx);
        Assert.Equal(10, store.DayBytes(new DateTime(2026, 12, 1)).Tx);
        Assert.Equal(0, store.DayBytes(new DateTime(2026, 12, 2)).Total);
        Assert.Equal(5.5, store.DayBytes(new DateTime(2026, 12, 3)).Rx);
        Assert.Equal(6, store.DayBytes(new DateTime(2026, 12, 3)).Tx);
    }

    [Fact]
    public void ANewInstallationHasNothingAndDoesNotFail()
    {
        var store = new HistoryStore(Path.Combine(Dir, "does", "not", "exist"));
        store.Load(Now);
        Assert.Equal(0, store.Count);
        Assert.True(store.Series(HistoryRange.Hour, Now).IsEmpty);
        Assert.True(store.Series(HistoryRange.Day, Now).IsEmpty);
        Assert.True(store.Series(HistoryRange.Week, Now).IsEmpty);
        Assert.Empty(store.Months(6));
        IReadOnlyList<DayTotal> days = store.LastDays(7, Now);
        Assert.Equal(7, days.Count);
        Assert.All(days, d => Assert.Equal(0, d.Total));
    }

    [Fact]
    public void TheTotalsOfTheDaysAreWrittenEveryFiveMinutesWhenTheyChanged()
    {
        var store = new HistoryStore(Dir);
        store.Load(Now);
        store.SaveDaysIfDue(DateTime.UtcNow.AddHours(1));   // nothing changed: nothing to write
        Assert.False(File.Exists(store.DaysFile));

        store.Append(Rec(new DateTime(2026, 12, 8, 11, 58, 0), 10, 1000, 100));
        store.SaveDaysIfDue(DateTime.UtcNow);               // too soon
        Assert.False(File.Exists(store.DaysFile));
        store.SaveDaysIfDue(DateTime.UtcNow.AddSeconds(301));
        Assert.True(File.Exists(store.DaysFile));
        Assert.Equal("2026-12-08,1000,100", File.ReadAllLines(store.DaysFile).Single());
    }

    [Fact]
    public void WhenTheDayChangesTheFileIsWrittenAgainWithoutTheOldMinutes()
    {
        var store = new HistoryStore(Dir);
        store.Load(Now);
        store.Append(Rec(new DateTime(2026, 12, 1, 10, 0, 0), 1, 100, 10));
        store.Append(Rec(new DateTime(2026, 12, 1, 10, 1, 0), 1, 100, 10));
        Assert.Equal(2, File.ReadAllLines(store.HistoryFile).Length);
        store.Append(Rec(new DateTime(2026, 12, 9, 10, 0, 0), 1, 50, 5));   // eight days later
        Assert.Equal(1, store.Count);
        Assert.Single(File.ReadAllLines(store.HistoryFile));
        Assert.Equal(200, store.DayBytes(new DateTime(2026, 12, 1)).Rx);    // the minutes are forgotten, the total of the day stays
        Assert.Equal(50, store.DayBytes(new DateTime(2026, 12, 9)).Rx);
    }

    [Fact]
    public void TheHourHasOnePointPerMinute()
    {
        var store = new HistoryStore(Dir);
        store.Append(Rec(new DateTime(2026, 12, 8, 11, 30, 0), 10));
        store.Append(Rec(new DateTime(2026, 12, 8, 11, 31, 0), 30));
        store.Append(Rec(new DateTime(2026, 12, 8, 12, 0, 0), 50));
        HistorySeries s = store.Series(HistoryRange.Hour, Now);
        Assert.Equal(HistoryRange.Hour, s.Range);
        Assert.Equal(60, s.Count);
        Assert.Equal(1, s.StepMinutes);
        Assert.Equal(new DateTime(2026, 12, 8, 11, 1, 0), s.Start);
        Assert.Equal(new DateTime(2026, 12, 8, 11, 30, 0), s.TimeOf(29));
        Assert.Equal(10, s.Dl[29]);
        Assert.Equal(30, s.Dl[30]);
        Assert.Equal(50, s.Dl[59]);
        Assert.Equal(-1, s.Dl[0]);
        Assert.Equal(-1, s.Dl[31]);
        Assert.False(s.IsEmpty);
    }

    [Fact]
    public void TheDayAveragesTheMinutesOfEachQuarterOfAnHour()
    {
        var store = new HistoryStore(Dir);
        store.Append(Rec(new DateTime(2026, 12, 8, 11, 30, 0), 10));
        store.Append(Rec(new DateTime(2026, 12, 8, 11, 31, 0), 30));
        store.Append(Rec(new DateTime(2026, 12, 8, 12, 0, 0), 50));
        HistorySeries s = store.Series(HistoryRange.Day, Now);
        Assert.Equal(96, s.Count);
        Assert.Equal(15, s.StepMinutes);
        Assert.Equal(new DateTime(2026, 12, 7, 12, 15, 0), s.Start);
        Assert.Equal(20, s.Dl[93]);
        Assert.Equal(-1, s.Dl[94]);
        Assert.Equal(50, s.Dl[95]);
    }

    [Fact]
    public void TheWeekAveragesTheMinutesOfEachHour()
    {
        var store = new HistoryStore(Dir);
        store.Append(Rec(new DateTime(2026, 12, 8, 11, 30, 0), 10));
        store.Append(Rec(new DateTime(2026, 12, 8, 11, 31, 0), 30));
        store.Append(Rec(new DateTime(2026, 12, 8, 12, 0, 0), 50));
        HistorySeries s = store.Series(HistoryRange.Week, Now);
        Assert.Equal(168, s.Count);
        Assert.Equal(60, s.StepMinutes);
        Assert.Equal(new DateTime(2026, 12, 1, 13, 0, 0), s.Start);
        Assert.Equal(20, s.Dl[166]);
        Assert.Equal(50, s.Dl[167]);
    }

    [Fact]
    public void AveragesAreRoundedToTwoDecimals()
    {
        var store = new HistoryStore(Dir);
        store.Append(Rec(new DateTime(2026, 12, 8, 11, 30, 0), 10));
        store.Append(Rec(new DateTime(2026, 12, 8, 11, 31, 0), 11.111));
        Assert.Equal(10.56, store.Series(HistoryRange.Day, Now).Dl[93]);
    }

    [Fact]
    public void AMinuteWithoutAGraphicsCardDoesNotCountForTheGraphicsCurve()
    {
        var store = new HistoryStore(Dir);
        store.Append(Rec(new DateTime(2026, 12, 8, 11, 30, 0), 1, gpu: -1));
        store.Append(Rec(new DateTime(2026, 12, 8, 11, 31, 0), 1, gpu: 40));
        store.Append(Rec(new DateTime(2026, 12, 8, 11, 15, 0), 1, gpu: -1));
        HistorySeries s = store.Series(HistoryRange.Day, Now);
        Assert.Equal(40, s.Gpu[93]);
        Assert.Equal(-1, s.Gpu[92]);   // 11:15 has minutes, but none with a graphics card
        Assert.Equal(1, s.Dl[92]);
    }

    [Fact]
    public void MinutesOutsideTheViewAreNotInIt()
    {
        var store = new HistoryStore(Dir);
        store.Append(Rec(new DateTime(2026, 12, 8, 13, 0, 0), 999));    // in the future
        store.Append(Rec(new DateTime(2026, 11, 20, 13, 0, 0), 888));   // long ago
        foreach (HistoryRange range in Enum.GetValues<HistoryRange>())
        {
            HistorySeries s = store.Series(range, Now);
            Assert.DoesNotContain(999.0, s.Dl);
            Assert.DoesNotContain(888.0, s.Dl);
        }
    }

    [Fact]
    public void PeakAndAverageIgnoreThePointsWithoutData()
    {
        (double value, int index) = HistorySeries.Peak(new[] { -1.0, 3, 7, 2 });
        Assert.Equal(7, value);
        Assert.Equal(2, index);
        Assert.Equal((-1.0, -1), HistorySeries.Peak(new[] { -1.0, -1 }));
        Assert.Equal(3, HistorySeries.Average(new[] { -1.0, 2, 4 }));
        Assert.Equal(-1, HistorySeries.Average(new[] { -1.0, -1 }));
        Assert.True(HistorySeries.HasData(new[] { -1.0, 0 }));
        Assert.False(HistorySeries.HasData(new[] { -1.0, -1 }));
    }

    [Fact]
    public void TheLastDaysAreOldestFirstWithZerosForTheDaysWithoutMeasuresAndCountTheMinuteThatGoesOn()
    {
        var store = new HistoryStore(Dir);
        store.Append(Rec(new DateTime(2026, 12, 6, 10, 0, 0), 1, 1000, 100));
        store.Append(Rec(new DateTime(2026, 12, 8, 10, 0, 0), 1, 500, 50));
        store.SetPending(new DateTime(2026, 12, 8, 12, 0, 0), 70, 7);
        IReadOnlyList<DayTotal> days = store.LastDays(3, Now);
        Assert.Equal(new[] { new DateTime(2026, 12, 6), new DateTime(2026, 12, 7), Day }, days.Select(d => d.Day));
        Assert.Equal(1000, days[0].Rx);
        Assert.Equal(100, days[0].Tx);
        Assert.Equal(0, days[1].Total);
        Assert.Equal(570, days[2].Rx);
        Assert.Equal(57, days[2].Tx);
    }

    [Fact]
    public void WhenTheMinuteIsOverItsBytesAreNotCountedTwice()
    {
        var store = new HistoryStore(Dir);
        var minute = new DateTime(2026, 12, 8, 12, 0, 0);
        store.SetPending(minute, 70, 7);
        Assert.Equal(77, store.DayBytes(Day).Total);
        store.Append(Rec(minute, 1, 100, 10));
        Assert.Equal(110, store.DayBytes(Day).Total);
    }

    [Fact]
    public void MonthsAddUpTheDaysNewestFirst()
    {
        var store = new HistoryStore(Dir);
        var older = new[]
        {
            new DayTotal(new DateTime(2026, 9, 15), 1e9, 1e8),
            new DayTotal(new DateTime(2026, 10, 1), 2e9, 0),
            new DayTotal(new DateTime(2026, 10, 31), 3e9, 5e8),
            new DayTotal(new DateTime(2026, 11, 30), 4e9, 0),
        };
        store.Import(new[] { Rec(new DateTime(2026, 12, 8, 10, 0, 0), 1, 1000, 100) }, older);
        store.SetPending(new DateTime(2026, 12, 8, 12, 0, 0), 70, 7);

        IReadOnlyList<MonthTotal> months = store.Months(6);
        Assert.Equal(new[] { new DateTime(2026, 12, 1), new DateTime(2026, 11, 1), new DateTime(2026, 10, 1), new DateTime(2026, 9, 1) }, months.Select(m => m.Month));
        Assert.Equal(1070, months[0].Rx);
        Assert.Equal(107, months[0].Tx);
        Assert.Equal(5e9, months[2].Rx);
        Assert.Equal(5e8, months[2].Tx);
        Assert.Equal(5.5e9, months[2].Total);
        Assert.Equal(2, store.Months(2).Count);
        Assert.Equal(new DateTime(2026, 11, 1), store.Months(2)[1].Month);
    }

    [Fact]
    public void ImportWritesBothFiles()
    {
        var store = new HistoryStore(Dir);
        store.Import(new[] { Rec(new DateTime(2026, 12, 8, 10, 0, 0), 5, 1000, 100) }, new[] { new DayTotal(new DateTime(2026, 12, 1), 5000, 500) });
        Assert.Single(File.ReadAllLines(store.HistoryFile));
        Assert.Equal(new[] { "2026-12-01,5000,500", "2026-12-08,1000,100" }, File.ReadAllLines(store.DaysFile));
    }
}

public class AppTotalsTests : HistoryFolder
{
    private static readonly DateTime Today = new(2026, 12, 8);

    [Theory]
    [InlineData("Steam", "Steam")]
    [InlineData("a,b|c\r\nd", "a b c  d")]
    [InlineData("  padded  ", "padded")]
    [InlineData("", "?")]
    [InlineData("   ", "?")]
    public void ANameCannotHoldTheCharactersThatSeparateTheFields(string raw, string expected)
    {
        Assert.Equal(expected, AppTotals.CleanName(raw));
    }

    [Fact]
    public void ALongNameIsCutAtSixtyLetters()
    {
        Assert.Equal(60, AppTotals.CleanName(new string('x', 100)).Length);
    }

    [Fact]
    public void ProgramsAreAddedUpByDayAndRankedByWhatTheyMoved()
    {
        var apps = new AppTotals(Dir);
        apps.Add(Today, false, "Steam", 1000, 10);
        apps.Add(Today, false, "Steam", 500, 5);
        apps.Add(Today.AddDays(-1), false, "Steam", 100, 0);
        apps.Add(Today, true, "Windows Update", 300, 0);
        apps.Add(Today, false, "Silent", 0, 0);
        Assert.Equal(3, apps.Count);

        IReadOnlyList<TopRow> day = apps.Top(1, Today);
        Assert.Equal(new[] { "Steam", "Windows Update" }, day.Select(r => r.Name));
        Assert.Equal(1500, day[0].Rx);
        Assert.Equal(15, day[0].Tx);
        Assert.Equal(1515, day[0].Total);
        Assert.False(day[0].Service);
        Assert.True(day[1].Service);

        IReadOnlyList<TopRow> week = apps.Top(7, Today);
        Assert.Equal(1600, week[0].Rx);
        Assert.Single(apps.Top(7, Today, 1));
    }

    [Fact]
    public void AnApplicationAndAServiceWithTheSameNameStaySeparate()
    {
        var apps = new AppTotals(Dir);
        apps.Add(Today, false, "Same", 10, 0);
        apps.Add(Today, true, "Same", 20, 0);
        IReadOnlyList<TopRow> top = apps.Top(1, Today);
        Assert.Equal(2, top.Count);
        Assert.True(top[0].Service);
        Assert.False(top[1].Service);
    }

    [Fact]
    public void SaveForgetsDaysOlderThanThirtyFiveAndCleansTheNames()
    {
        var apps = new AppTotals(Dir);
        apps.Add(Today.AddDays(-40), false, "Old", 1, 1);
        apps.Add(Today.AddDays(-34), false, "Edge", 7, 3);
        apps.Add(Today, false, "A,B|C", 10, 20);
        apps.Save(Today);
        Assert.Equal(new[] { "2026-11-04,A,Edge,7,3", "2026-12-08,A,A B C,10,20" }, File.ReadAllLines(apps.FilePath));
        Assert.Equal(2, apps.Count);
    }

    [Fact]
    public void LoadReadsTheFileOfTheOtherVersionAndSkipsJunk()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllLines(Path.Combine(Dir, "apps.csv"), new[]
        {
            "2026-12-08,A,Steam,1000,10",
            "2026-12-08,S,Windows Update,300,0",
            "2026-12-07,A,Steam,100,0",
            "2026-10-01,A,TooOld,5,5",
            "x",
            "2026-12-08,Q,BadKind,1,1",
            "2026-12-08,A,BadNumber,1,x",
        });
        var apps = new AppTotals(Dir);
        apps.Load(Today);
        Assert.Equal(3, apps.Count);
        IReadOnlyList<TopRow> top = apps.Top(35, Today);
        Assert.Equal(new[] { "Steam", "Windows Update" }, top.Select(r => r.Name));
        Assert.Equal(1100, top[0].Rx);
        Assert.True(top[1].Service);
    }

    [Fact]
    public void TheFileIsWrittenEveryFiveMinutesWhenSomethingChanged()
    {
        var apps = new AppTotals(Dir);
        apps.SaveIfDue(DateTime.UtcNow.AddHours(1), Today);   // nothing changed
        Assert.False(File.Exists(apps.FilePath));
        apps.Add(Today, false, "Steam", 1, 1);
        apps.SaveIfDue(DateTime.UtcNow, Today);               // too soon
        Assert.False(File.Exists(apps.FilePath));
        apps.SaveIfDue(DateTime.UtcNow.AddSeconds(301), Today);
        Assert.True(File.Exists(apps.FilePath));
    }

    [Fact]
    public void WhatTheApplicationListSeesIsAddedToTheTotalsOfTheDay()
    {
        var apps = new AppTotals(Dir);
        var usage = new AppUsage { Totals = apps };
        var services = new Dictionary<int, List<string>> { [700] = new List<string> { "Fake Service" } };
        string Label(int pid) => pid >= 9000 ? "Process " + pid : "App " + pid;
        var rows = new List<PidBytes>
        {
            new(100, 5_000_000, 1_000_000),
            new(101, 0, 0),
            new(700, 2000, 0),
            new(4, 10, 0),
            new(9000, 100, 0),
        };
        DateTime now = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);
        usage.Update(new EtwSnapshot(1.0, rows), Label, services, "Windows system", "Others", now);
        usage.Update(new EtwSnapshot(1.0, rows), Label, services, "Windows system", "Others", now.AddSeconds(1));

        IReadOnlyList<TopRow> top = apps.Top(1, now.ToLocalTime().Date);
        Assert.Equal("App 100", top[0].Name);
        Assert.False(top[0].Service);
        Assert.Equal(10_000_000, top[0].Rx);
        Assert.Equal(2_000_000, top[0].Tx);
        Assert.Contains(top, r => r.Service && r.Name == "Fake Service" && r.Rx == 4000);
        Assert.Contains(top, r => r.Service && r.Name == "Windows system" && r.Rx == 20);
        Assert.Contains(top, r => !r.Service && r.Name == "Others" && r.Rx == 200);
        Assert.DoesNotContain(top, r => r.Name == "App 101");
    }
}

public class HistoryRecorderTests : HistoryFolder
{
    private static readonly DateTime Utc = new(2026, 12, 8, 11, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Local = new(2026, 12, 8, 12, 0, 0);

    private static MonitorSnapshot Snap(int second, double dl, double rx, double tx, double? gpu = null) => new()
    {
        TimeUtc = Utc.AddSeconds(second),
        DlMbps = dl,
        UlMbps = 1,
        TotalRxBytes = rx,
        TotalTxBytes = tx,
        CpuPercent = 30,
        RamPercent = 60,
        Hardware = new HardwareSample { GpuAvailable = gpu.HasValue, GpuPercent = gpu ?? 0 },
    };

    [Fact]
    public void SecondsBecomeOneRecordPerMinuteAndTheDayGrowsAtOnce()
    {
        var store = new HistoryStore(Dir);
        store.Load(Local);
        var recorder = new HistoryRecorder(store);
        for (int i = 0; i < 120; i++) recorder.Record(Snap(i, i < 60 ? 10 : 20, 1000.0 * i, 100.0 * i), Local.AddSeconds(i));

        Assert.Equal(1, recorder.Written);   // 12:00 is over, 12:01 goes on
        Assert.Equal(1, store.Count);
        MinuteRecord first = store.Minutes()[0];
        Assert.Equal(Local, first.Minute);
        Assert.Equal(10, first.DlMbps, 6);
        Assert.Equal(1, first.UlMbps, 6);
        Assert.Equal(30, first.Cpu, 6);
        Assert.Equal(60, first.Ram, 6);
        Assert.Equal(-1.0, first.Gpu);                // no graphics card in these measures
        Assert.Equal(59_000, first.RxBytes);          // the first second has no earlier counter to compare with
        Assert.Equal(5_900, first.TxBytes);

        Bytes today = store.DayBytes(new DateTime(2026, 12, 8));
        Assert.Equal(119_000, today.Rx);              // 59 000 written + 60 000 of the minute that goes on
        Assert.Equal(11_900, today.Tx);

        recorder.Close();
        Assert.Equal(2, recorder.Written);
        Assert.Equal(2, store.Count);
        Assert.Equal(20, store.Minutes()[1].DlMbps, 6);
        Assert.Equal(60_000, store.Minutes()[1].RxBytes);
        Assert.Equal(119_000, store.DayBytes(new DateTime(2026, 12, 8)).Rx);   // not counted twice
        Assert.Equal("2026-12-08,119000,11900", File.ReadAllLines(store.DaysFile).Single());

        recorder.Record(Snap(200, 5, 999999, 999999), Local.AddSeconds(200));   // after the end: ignored
        recorder.Close();
        Assert.Equal(2, recorder.Written);
    }

    [Fact]
    public void TheGraphicsCardLoadIsRecordedWhenThereIsOne()
    {
        var store = new HistoryStore(Dir);
        var recorder = new HistoryRecorder(store);
        recorder.Record(Snap(0, 1, 0, 0, 40), Local);
        recorder.Record(Snap(1, 1, 0, 0, 60), Local.AddSeconds(1));
        recorder.Close();
        Assert.Equal(50, store.Minutes().Single().Gpu, 6);
    }

    [Fact]
    public void ACounterThatStartedAgainIsNotCountedAsNegative()
    {
        var store = new HistoryStore(Dir);
        var recorder = new HistoryRecorder(store);
        recorder.Record(Snap(0, 1, 5000, 5000), Local);
        recorder.Record(Snap(1, 1, 100, 100), Local.AddSeconds(1));   // the counters were reset
        recorder.Record(Snap(2, 1, 200, 250), Local.AddSeconds(2));
        recorder.Close();
        MinuteRecord r = store.Minutes().Single();
        Assert.Equal(100, r.RxBytes);
        Assert.Equal(150, r.TxBytes);
    }

    [Fact]
    public void AfterSleepingTheLongSecondCountsTenSecondsButAllItsBytes()
    {
        var store = new HistoryStore(Dir);
        var recorder = new HistoryRecorder(store);
        recorder.Record(Snap(0, 0, 0, 0), Local);
        recorder.Record(Snap(3600, 100, 1_000_000, 0), Local.AddHours(1));   // one hour later
        recorder.Close();
        IReadOnlyList<MinuteRecord> minutes = store.Minutes();
        Assert.Equal(2, minutes.Count);
        Assert.Equal(Local, minutes[0].Minute);
        Assert.Equal(0, minutes[0].DlMbps, 6);
        Assert.Equal(Local.AddHours(1), minutes[1].Minute);
        Assert.Equal(100, minutes[1].DlMbps, 6);
        Assert.Equal(1_000_000, minutes[1].RxBytes);
    }
}

public class DemoHistoryTests : HistoryFolder
{
    private static readonly DateTime Now = new(2026, 12, 17, 14, 37, 20);

    [Fact]
    public void TheDemoHistoryIsFullEverywhereAndTheSameEveryTime()
    {
        var store = new HistoryStore(Path.Combine(Dir, "one"));
        var apps = new AppTotals(Path.Combine(Dir, "one"));
        DemoHistory.Fill(store, apps, Now);

        Assert.InRange(store.Count, 7000, 10079);   // the computer is off on some nights
        foreach (HistoryRange range in Enum.GetValues<HistoryRange>())
        {
            HistorySeries s = store.Series(range, Now);
            Assert.False(s.IsEmpty);
            Assert.True(HistorySeries.HasData(s.Dl));
            Assert.True(HistorySeries.HasData(s.Ul));
            Assert.True(HistorySeries.HasData(s.Cpu));
            Assert.True(HistorySeries.HasData(s.Ram));
            Assert.True(HistorySeries.HasData(s.Gpu));
        }

        // the last hour has no hole (except the minute that goes on, which is not written yet)
        HistorySeries hour = store.Series(HistoryRange.Hour, Now);
        Assert.All(hour.Dl.Take(59), v => Assert.True(v >= 0));
        Assert.Equal(-1, hour.Dl[59]);

        // a week of days, six months, a ranking
        Assert.All(store.LastDays(7, Now), d => Assert.True(d.Total > 1e9));
        IReadOnlyList<MonthTotal> months = store.Months(6);
        Assert.Equal(6, months.Count);
        Assert.Equal(new DateTime(2026, 12, 1), months[0].Month);
        Assert.Equal(new DateTime(2026, 7, 1), months[5].Month);
        IReadOnlyList<TopRow> top = apps.Top(1, Now.Date);
        Assert.Equal(10, top.Count);
        for (int i = 1; i < top.Count; i++) Assert.True(top[i - 1].Total >= top[i].Total);
        IReadOnlyList<TopRow> month = apps.Top(30, Now.Date, 50);
        Assert.Contains(month, r => r.Service);
        Assert.Contains(month, r => !r.Service);
        Assert.True(File.Exists(apps.FilePath));

        // nothing is left to chance: another run gives the same file
        var other = new HistoryStore(Path.Combine(Dir, "two"));
        DemoHistory.Fill(other, new AppTotals(Path.Combine(Dir, "two")), Now);
        Assert.Equal(File.ReadAllText(store.HistoryFile), File.ReadAllText(other.HistoryFile));
        Assert.Equal(File.ReadAllText(store.DaysFile), File.ReadAllText(other.DaysFile));
    }

    [Fact]
    public void TheDemoFilesAreReadBackByTheNormalLoader()
    {
        var store = new HistoryStore(Dir);
        var apps = new AppTotals(Dir);
        DemoHistory.Fill(store, apps, Now);

        var again = new HistoryStore(Dir);
        again.Load(new DateTime(2026, 12, 17, 14, 37, 0));   // the first minute of the demo is exactly seven days old
        Assert.Equal(store.Count, again.Count);
        Assert.Equal(store.DayBytes(Now.Date.AddDays(-3)).Total, again.DayBytes(Now.Date.AddDays(-3)).Total);

        var appsAgain = new AppTotals(Dir);
        appsAgain.Load(Now.Date);
        Assert.Equal(apps.Count, appsAgain.Count);
    }
}
