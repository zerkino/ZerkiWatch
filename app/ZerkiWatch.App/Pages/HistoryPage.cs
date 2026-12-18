using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using ZerkiWatch.Controls;
using ZerkiWatch.Core.Formatting;
using ZerkiWatch.Core.History;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Monitoring;

namespace ZerkiWatch;

/// <summary>
/// The History tab: speed and load curves over 1 hour, 24 hours or 7 days, what was used today, day by day and month by month,
/// and which programs used the network the most. Built in code (no XAML file); it reads the files that the PowerShell version also writes.
/// </summary>
public sealed class HistoryPage : UserControl
{
    private readonly ScrollViewer _scroller = new();
    private readonly StackPanel _page = new();
    private readonly Pills _rangePills = new();
    private readonly Pills _topPills = new();
    private readonly TextBlock _speedTitle = NewTitle();
    private readonly TextBlock _speedLegend = NewLegend();
    private readonly HistoryChart _speedChart = new();
    private readonly TextBlock _perfTitle = NewTitle();
    private readonly TextBlock _perfLegend = NewLegend();
    private readonly HistoryChart _perfChart = new();
    private readonly TextBlock _todayTitle = NewTitle();
    private readonly TextBlock _todayTotal = new();
    private readonly TextBlock _todayRxName = new();
    private readonly TextBlock _todayRx = new();
    private readonly TextBlock _todayTxName = new();
    private readonly TextBlock _todayTx = new();
    private readonly TextBlock _yesterdayName = new();
    private readonly TextBlock _yesterday = new();
    private readonly TextBlock _averageName = new();
    private readonly TextBlock _average = new();
    private readonly Grid _ratioBar = new();
    private readonly ColumnDefinition _ratioRx = new();
    private readonly ColumnDefinition _ratioTx = new();
    private readonly TextBlock _weekTitle = NewTitle();
    private readonly ColumnChart _weekChart = new();
    private readonly TextBlock _monthTitle = NewTitle();
    private readonly ColumnChart _monthChart = new();
    private readonly TextBlock _topTitle = NewTitle();
    private readonly TopList _topList = new();
    private readonly TextBlock _topLegend = NewLegend();
    private readonly Grid _rowA = new();
    private readonly Grid _rowB = new();
    private readonly Border _todayCard;
    private readonly Border _weekCard;
    private readonly Border _monthCard;
    private readonly Border _topCard;
    private HistoryStore? _store;
    private AppTotals? _apps;
    private HistoryRange _range = HistoryRange.Day;
    private int _topRange;
    private long _chartKey = -1;
    private int _ticks;
    private bool _narrow;
    private bool _arranged;
    private double _pendingScroll;

    public HistoryPage()
    {
        _scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        _scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        _page.Padding = new Thickness(20, 4, 20, 16);
        _page.Spacing = 16;
        _scroller.Content = _page;
        Content = _scroller;

        // 1 h / 24 h / 7 days
        _rangePills.HorizontalAlignment = HorizontalAlignment.Left;
        _rangePills.Chosen += index =>
        {
            _range = index == 0 ? HistoryRange.Hour : index == 1 ? HistoryRange.Day : HistoryRange.Week;
            RefreshCharts();
        };
        _page.Children.Add(_rangePills);

        // speed
        _speedChart.Height = 220;
        var speed = new StackPanel { Spacing = 10 };
        speed.Children.Add(_speedTitle);
        speed.Children.Add(_speedLegend);
        speed.Children.Add(_speedChart);
        _page.Children.Add(Card(speed));

        // processor, memory, graphics card
        _perfChart.Height = 170;
        var perf = new StackPanel { Spacing = 10 };
        perf.Children.Add(_perfTitle);
        perf.Children.Add(_perfLegend);
        perf.Children.Add(_perfChart);
        _page.Children.Add(Card(perf));

        // today, and the last seven days
        _todayCard = Card(BuildToday());
        _weekChart.Height = 210;
        var week = new StackPanel { Spacing = 10 };
        week.Children.Add(_weekTitle);
        week.Children.Add(_weekChart);
        _weekCard = Card(week);
        _rowA.Children.Add(_todayCard);
        _rowA.Children.Add(_weekCard);
        _page.Children.Add(_rowA);

        // month by month, and the ranking
        _monthChart.MinHeight = 230;
        var months = new Grid { RowSpacing = 10 };
        months.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        months.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(_monthChart, 1);
        months.Children.Add(_monthTitle);
        months.Children.Add(_monthChart);
        _monthCard = Card(months);
        _topCard = Card(BuildTop());
        _rowB.Children.Add(_monthCard);
        _rowB.Children.Add(_topCard);
        _page.Children.Add(_rowB);

        _topPills.Chosen += index =>
        {
            _topRange = index;
            RefreshTop();
        };

        _page.SizeChanged += (_, _) => ArrangeRows();
        ArrangeRows();
        ApplyTexts();
    }

    private static TextBlock NewTitle()
    {
        return new TextBlock { Style = (Style)Application.Current.Resources["ZwTitleStyle"] };
    }

    private static TextBlock NewLegend()
    {
        return new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Palette.Brush("ZwMuted") };
    }

    private static Border Card(UIElement content)
    {
        return new Border { Style = (Style)Application.Current.Resources["ZwCardStyle"], Child = content };
    }

    private UIElement BuildToday()
    {
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(_todayTitle);
        _todayTotal.FontSize = 32;
        _todayTotal.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        _todayTotal.Foreground = Palette.Brush("ZwText");
        _todayTotal.Margin = new Thickness(0, 6, 0, 4);
        stack.Children.Add(_todayTotal);
        stack.Children.Add(Pair(_todayRxName, _todayRx, "ZwDl"));
        stack.Children.Add(Pair(_todayTxName, _todayTx, "ZwUl"));

        // the share of what was received and what was sent
        var ratio = _ratioBar;
        ratio.Height = 6;
        ratio.CornerRadius = new CornerRadius(3);
        ratio.Margin = new Thickness(0, 10, 0, 0);
        ratio.ColumnDefinitions.Add(_ratioRx);
        ratio.ColumnDefinitions.Add(_ratioTx);
        var rxBar = new Border { Background = Palette.Brush("ZwDl"), CornerRadius = new CornerRadius(3, 0, 0, 3) };
        var txBar = new Border { Background = Palette.Brush("ZwUl"), CornerRadius = new CornerRadius(0, 3, 3, 0) };
        Grid.SetColumn(txBar, 1);
        ratio.Children.Add(rxBar);
        ratio.Children.Add(txBar);
        stack.Children.Add(ratio);

        // to compare: yesterday, and what a day usually is (the seven days before today)
        stack.Children.Add(new Border { Height = 1, Background = Palette.Brush("ZwBorder"), Margin = new Thickness(0, 12, 0, 6) });
        stack.Children.Add(Pair(_yesterdayName, _yesterday, "ZwMuted"));
        stack.Children.Add(Pair(_averageName, _average, "ZwMuted"));
        return stack;
    }

    private static Grid Pair(TextBlock name, TextBlock value, string color)
    {
        var row = new Grid { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        name.FontSize = 13;
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.Foreground = Palette.Brush(color);
        value.FontSize = 13;
        value.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        value.Foreground = Palette.Brush("ZwText");
        Grid.SetColumn(value, 1);
        row.Children.Add(name);
        row.Children.Add(value);
        return row;
    }

    private UIElement BuildTop()
    {
        var grid = new Grid { RowSpacing = 12 };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new Grid { ColumnSpacing = 12 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _topTitle.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_topPills, 1);
        header.Children.Add(_topTitle);
        header.Children.Add(_topPills);

        Grid.SetRow(_topList, 1);
        _topLegend.Margin = new Thickness(0, 2, 0, 0);
        Grid.SetRow(_topLegend, 2);
        grid.Children.Add(header);
        grid.Children.Add(_topList);
        grid.Children.Add(_topLegend);
        return grid;
    }

    /// <summary>Two columns when the window is wide enough, one below the other when it is narrow.</summary>
    private void ArrangeRows()
    {
        bool narrow = _page.ActualWidth > 0 && _page.ActualWidth < 880;
        if (_arranged && narrow == _narrow) return;
        _arranged = true;
        _narrow = narrow;
        Place(_rowA, _todayCard, _weekCard, narrow, 1, 2);
        Place(_rowB, _monthCard, _topCard, narrow, 5, 6);
    }

    private static void Place(Grid grid, FrameworkElement a, FrameworkElement b, bool narrow, double weightA, double weightB)
    {
        grid.ColumnDefinitions.Clear();
        grid.RowDefinitions.Clear();
        if (narrow)
        {
            grid.ColumnSpacing = 0;
            grid.RowSpacing = 16;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(a, 0);
            Grid.SetColumn(a, 0);
            Grid.SetRow(b, 1);
            Grid.SetColumn(b, 0);
        }
        else
        {
            grid.ColumnSpacing = 16;
            grid.RowSpacing = 0;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weightA, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weightB, GridUnitType.Star) });
            Grid.SetRow(a, 0);
            Grid.SetColumn(a, 0);
            Grid.SetRow(b, 0);
            Grid.SetColumn(b, 1);
        }
    }

    /// <summary>Gives the page the data it shows (the files are read and written elsewhere).</summary>
    public void Attach(HistoryStore store, AppTotals apps)
    {
        _store = store;
        _apps = apps;
    }

    public void SetRange(HistoryRange range)
    {
        _range = range;
        _rangePills.Select(RangeIndex());
        RefreshCharts();
    }

    /// <summary>Shows the little window of the hover at a place of the curves (0 = left, 1 = right). Only to photograph it.</summary>
    public void PreviewHover(double fraction)
    {
        _speedChart.PreviewHover(fraction);
        _perfChart.PreviewHover(fraction);
    }

    public void ScrollTo(double offset)
    {
        _pendingScroll = offset;
        _scroller.LayoutUpdated -= OnScrollLayout;
        _scroller.LayoutUpdated += OnScrollLayout;
    }

    private void OnScrollLayout(object? sender, object e)
    {
        if (_pendingScroll <= 0 || _scroller.ScrollableHeight <= 0) return;   // not laid out yet
        _scroller.ChangeView(null, Math.Min(_pendingScroll, _scroller.ScrollableHeight), null, true);
        _pendingScroll = 0;
        _scroller.LayoutUpdated -= OnScrollLayout;
    }

    public void ApplyTexts()
    {
        _rangePills.SetItems(new[] { Lang.T("hist.h1"), Lang.T("hist.h24"), Lang.T("hist.d7") }, RangeIndex());
        _topPills.SetItems(new[] { Lang.T("hist.today"), Lang.T("hist.d7"), Lang.T("hist.d30") }, _topRange);
        _speedTitle.Text = Lang.T("hist.speed");
        _perfTitle.Text = Lang.T("hist.perf");
        _todayTitle.Text = Lang.T("hist.today_caps");
        _todayRxName.Text = "\u2193  " + Lang.T("hist.received");
        _todayTxName.Text = "\u2191  " + Lang.T("hist.sent");
        _yesterdayName.Text = Lang.T("hist.yesterday");
        _averageName.Text = Lang.T("hist.avg7");
        _weekTitle.Text = Lang.T("hist.last7");
        _monthTitle.Text = Lang.T("hist.bymonth");
        _topTitle.Text = Lang.T("hist.top");
        _topLegend.Inlines.Clear();
        _topLegend.Inlines.Add(new Run { Text = "\u25CF ", Foreground = Palette.Brush("ZwDl") });
        _topLegend.Inlines.Add(new Run { Text = Lang.T("hist.legend_app") });
        _topLegend.Inlines.Add(new Run { Text = "      " });
        _topLegend.Inlines.Add(new Run { Text = "\u25CF ", Foreground = Palette.Brush("ZwUl") });
        _topLegend.Inlines.Add(new Run { Text = Lang.T("hist.legend_svc") });
        _chartKey = -1;
        RefreshAll();
    }

    private int RangeIndex() => _range == HistoryRange.Hour ? 0 : _range == HistoryRange.Day ? 1 : 2;

    /// <summary>The tab was brought up: everything is read again.</summary>
    public void OnShown()
    {
        _chartKey = -1;
        RefreshAll();
    }

    /// <summary>Every second while the tab is shown: the total of today moves, the curves change once a minute, the ranking every few seconds.</summary>
    public void ShowMonitor(MonitorSnapshot snapshot)
    {
        if (_store == null) return;
        RefreshToday();
        long key = DateTime.Now.Ticks / TimeSpan.TicksPerMinute;
        if (key != _chartKey)
        {
            _chartKey = key;
            RefreshCharts();
        }
        _ticks++;
        if (_ticks % 5 == 0)
        {
            RefreshTop();
            RefreshBars(DateTime.Now);   // the column of today keeps up with the total of today
        }
    }

    private void RefreshAll()
    {
        RefreshToday();
        RefreshCharts();
        RefreshTop();
    }

    private void RefreshToday()
    {
        if (_store == null) return;
        DateTime day = DateTime.Now.Date;
        Bytes today = _store.DayBytes(day);
        _todayTotal.Text = Fmt.Bytes(today.Total);
        _todayRx.Text = Fmt.Bytes(today.Rx);
        _todayTx.Text = Fmt.Bytes(today.Tx);
        double total = Math.Max(1.0, today.Total);
        _ratioRx.Width = new GridLength(Math.Max(0.001, today.Rx / total), GridUnitType.Star);
        _ratioTx.Width = new GridLength(Math.Max(0.001, today.Tx / total), GridUnitType.Star);
        _ratioBar.Opacity = today.Total > 0 ? 1.0 : 0.0;   // nothing measured yet: no bar rather than a half-and-half one

        double before = _store.DayBytes(day.AddDays(-1)).Total;
        _yesterday.Text = before > 0 ? Fmt.Bytes(before) : "--";
        double sum = 0;
        int counted = 0;
        for (int back = 1; back <= 7; back++)
        {
            double part = _store.DayBytes(day.AddDays(-back)).Total;
            if (part <= 0) continue;   // a day without any measure (the PC was off) does not pull the average down
            sum += part;
            counted++;
        }
        _average.Text = counted > 0 ? Fmt.Bytes(sum / counted) : "--";
    }

    private void RefreshTop()
    {
        if (_apps == null) return;
        int days = _topRange == 0 ? 1 : _topRange == 1 ? 7 : 30;
        _topList.SetRows(_apps.Top(days, DateTime.Now.Date, 10), Lang.T("hist.nodata"));
    }

    private void RefreshCharts()
    {
        if (_store == null) return;
        DateTime now = DateTime.Now;
        HistorySeries s = _store.Series(_range, now);
        IReadOnlyList<(int Index, string Text)> xs = XLabels(s);
        Func<int, string> timeText = TimeTextOf(s);
        string empty = Lang.T("hist.nodata_period");

        // speed (Mbps): received filled, sent as a line
        double peak = Math.Max(2.0, Math.Max(HistorySeries.Peak(s.Dl).Value, HistorySeries.Peak(s.Ul).Value));
        (double max, double[] ticks, bool whole) = Axis(peak);
        string yFormat = whole ? "0" : "0.#";
        var dl = new ChartLine(Lang.T("hist.recv"), s.Dl, Palette.Col("ZwDl"), true);
        var ul = new ChartLine(Lang.T("hist.sendw"), s.Ul, Palette.Col("ZwUl"), false);
        _speedChart.Set(new ChartModel
        {
            Lines = new[] { dl, ul },
            Count = s.Count,
            Max = max,
            Ticks = ticks,
            YLabel = v => v.ToString(yFormat, Lang.Culture),
            XLabels = xs,
            TimeText = timeText,
            ValueText = (line, v) => Units.FormatMbps(v, Lang.Culture) + " Mbps",
            EmptyText = empty,
        });
        Legend(_speedLegend, new[]
        {
            (dl.Name, dl.Color, Detail(s.Dl, v => Units.FormatMbps(v, Lang.Culture) + " Mbps")),
            (ul.Name, ul.Color, Detail(s.Ul, v => Units.FormatMbps(v, Lang.Culture) + " Mbps")),
        });

        // processor, memory, graphics card (percent)
        var cpu = new ChartLine(Lang.T("ui.cpu"), s.Cpu, Palette.Col("ZwCpu"), false);
        var ram = new ChartLine(Lang.T("ui.ram"), s.Ram, Palette.Col("ZwRam"), false);
        var gpu = new ChartLine("GPU", s.Gpu, Palette.Col("ZwGpu"), false);
        var lines = new List<ChartLine> { cpu, ram };
        if (HistorySeries.HasData(s.Gpu)) lines.Add(gpu);
        _perfChart.Set(new ChartModel
        {
            Lines = lines,
            Count = s.Count,
            Max = 100,
            Ticks = new[] { 0.0, 25, 50, 75, 100 },
            YLabel = v => v.ToString("0", Lang.Culture),
            XLabels = xs,
            TimeText = timeText,
            ValueText = (line, v) => v.ToString("0", Lang.Culture) + " %",
            EmptyText = empty,
        });
        var legend = new List<(string, Color, string)>();
        foreach (ChartLine line in lines) legend.Add((line.Name, line.Color, Detail(line.Values.ToArray(), v => v.ToString("0", Lang.Culture) + " %")));
        Legend(_perfLegend, legend);

        RefreshBars(now);
    }

    private void RefreshBars(DateTime now)
    {
        if (_store == null) return;
        string empty = Lang.T("hist.nodata_period");

        IReadOnlyList<DayTotal> days = _store.LastDays(7, now);
        var week = new List<ColumnItem>();
        for (int i = 0; i < days.Count; i++)
        {
            DayTotal d = days[i];
            bool today = i == days.Count - 1;
            week.Add(new ColumnItem(
                today ? Lang.T("hist.today") : d.Day.ToString("ddd d", Lang.Culture),
                d.Rx,
                d.Tx,
                Fmt.Bytes(d.Total),
                BarTip(d.Day.ToString("D", Lang.Culture), d.Rx, d.Tx),
                today));
        }
        _weekChart.Set(week, empty);

        // always the last six calendar months, the ones without any measure at zero
        IReadOnlyList<MonthTotal> known = _store.Months(12);
        var months = new List<ColumnItem>();
        var thisMonth = new DateTime(now.Year, now.Month, 1);
        for (int back = 5; back >= 0; back--)
        {
            DateTime month = thisMonth.AddMonths(-back);
            MonthTotal? t = known.FirstOrDefault(m => m.Month == month);
            double rx = t?.Rx ?? 0;
            double tx = t?.Tx ?? 0;
            months.Add(new ColumnItem(
                month.ToString("MMM yyyy", Lang.Culture),
                rx,
                tx,
                Fmt.Bytes(rx + tx),
                BarTip(month.ToString("MMMM yyyy", Lang.Culture), rx, tx),
                back == 0));
        }
        _monthChart.Set(months, empty);
    }

    private static string BarTip(string title, double rx, double tx)
    {
        return title
            + "\n\u2193 " + Lang.T("hist.received") + "  " + Fmt.Bytes(rx)
            + "\n\u2191 " + Lang.T("hist.sent") + "  " + Fmt.Bytes(tx)
            + "\n" + Lang.Tf("hist.total", Fmt.Bytes(rx + tx));
    }

    /// <summary>"peak 142 Mbps · avg 12.3 Mbps", or "--" when nothing was measured.</summary>
    private static string Detail(double[] values, Func<double, string> format)
    {
        (double peak, int at) = HistorySeries.Peak(values);
        if (at < 0) return "--";
        double average = HistorySeries.Average(values);
        return Lang.Tf("hist.peak", format(peak)) + " \u00B7 " + Lang.Tf("hist.avg", format(average));
    }

    private static void Legend(TextBlock box, IReadOnlyList<(string Name, Color Color, string Detail)> items)
    {
        box.Inlines.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            if (i > 0) box.Inlines.Add(new Run { Text = "        " });
            box.Inlines.Add(new Run { Text = "\u25CF ", Foreground = new SolidColorBrush(items[i].Color) });
            box.Inlines.Add(new Run { Text = items[i].Name, Foreground = Palette.Brush("ZwText"), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
            box.Inlines.Add(new Run { Text = "   " + items[i].Detail });
        }
    }

    /// <summary>A scale with whole steps (1, 2, 2.5, 5, 10 times a power of ten), about four lines, the top above the highest point.</summary>
    internal static (double Max, double[] Ticks, bool Whole) Axis(double peak)
    {
        double raw = Math.Max(peak, 0.0001) * 1.05 / 4.0;
        double power = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        double f = raw / power;
        double nice = f <= 1 ? 1 : f <= 2 ? 2 : f <= 2.5 ? 2.5 : f <= 5 ? 5 : 10;
        double step = nice * power;
        int count = Math.Max(2, (int)Math.Ceiling(peak * 1.02 / step - 1e-9));
        var ticks = new double[count + 1];
        for (int i = 0; i <= count; i++) ticks[i] = Math.Round(step * i, 6);
        return (step * count, ticks, Math.Abs(step - Math.Round(step)) < 1e-9);
    }

    private static IReadOnlyList<(int Index, string Text)> XLabels(HistorySeries s)
    {
        var list = new List<(int Index, string Text)>();
        for (int i = 0; i < s.Count; i++)
        {
            DateTime t = s.TimeOf(i);
            bool mark = s.Range switch
            {
                HistoryRange.Hour => t.Minute % 10 == 0,
                HistoryRange.Day => t.Minute == 0 && t.Hour % 3 == 0,
                _ => t.Hour == 0 && t.Minute == 0,
            };
            if (!mark) continue;
            list.Add((i, s.Range == HistoryRange.Week ? t.ToString("ddd d", Lang.Culture) : t.ToString("t", Lang.Culture)));
        }
        return list;
    }

    private static Func<int, string> TimeTextOf(HistorySeries s)
    {
        return i =>
        {
            DateTime t = s.TimeOf(i);
            return s.Range switch
            {
                HistoryRange.Hour => t.ToString("t", Lang.Culture),
                HistoryRange.Day => t.ToString("ddd", Lang.Culture) + " " + t.ToString("t", Lang.Culture),
                _ => t.ToString("ddd d MMM", Lang.Culture) + "  " + t.ToString("t", Lang.Culture),
            };
        };
    }
}
