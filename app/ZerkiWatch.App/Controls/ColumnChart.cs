using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ZerkiWatch.Controls;

/// <summary>One column: what was received (blue) and sent (amber) during a day or a month.</summary>
public sealed class ColumnItem
{
    public ColumnItem(string caption, double rx, double tx, string valueText, string tip, bool highlight)
    {
        Caption = caption;
        Rx = rx;
        Tx = tx;
        ValueText = valueText;
        Tip = tip;
        Highlight = highlight;
    }

    /// <summary>Under the column ("Thu 17", "Dec 2026").</summary>
    public string Caption { get; }

    public double Rx { get; }

    public double Tx { get; }

    /// <summary>Above the column (the total).</summary>
    public string ValueText { get; }

    /// <summary>The text that comes up under the mouse.</summary>
    public string Tip { get; }

    /// <summary>The column of today (or of this month): brighter than the others.</summary>
    public bool Highlight { get; }
}

/// <summary>One column of the chart: the total above, the bar (sent on top of received), the caption below.</summary>
internal sealed class ColumnCell : Grid
{
    private readonly TextBlock _value = new();
    private readonly Grid _area = new();
    private readonly StackPanel _stack = new();
    private readonly Border _top = new();
    private readonly Border _bottom = new();
    private readonly TextBlock _caption = new();
    private readonly TextBlock _tip = new();   // the text of the little window: changed in place, so that it can stay open while the numbers move
    private double _fraction;
    private double _sentShare;

    public ColumnCell()
    {
        ToolTipService.SetToolTip(this, _tip);
        Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));   // see-through, but the mouse is seen
        CornerRadius = new CornerRadius(8);
        Padding = new Thickness(2, 4, 2, 4);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _value.FontSize = 11.5;
        _value.HorizontalAlignment = HorizontalAlignment.Center;
        _value.Margin = new Thickness(0, 0, 0, 5);
        _value.TextWrapping = TextWrapping.NoWrap;
        SetRow(_value, 0);

        _stack.VerticalAlignment = VerticalAlignment.Bottom;
        _stack.HorizontalAlignment = HorizontalAlignment.Center;
        _stack.Children.Add(_top);
        _stack.Children.Add(_bottom);
        _area.Children.Add(_stack);
        _area.SizeChanged += (_, _) => Apply();
        SetRow(_area, 1);

        _caption.FontSize = 11;
        _caption.HorizontalAlignment = HorizontalAlignment.Center;
        _caption.Margin = new Thickness(0, 6, 0, 0);
        _caption.TextWrapping = TextWrapping.NoWrap;
        _caption.TextTrimming = TextTrimming.CharacterEllipsis;
        SetRow(_caption, 2);

        Children.Add(_value);
        Children.Add(_area);
        Children.Add(_caption);

        PointerEntered += (_, _) => Background = Palette.Brush("ZwCell");
        PointerExited += (_, _) => Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
    }

    public void Set(ColumnItem item, double fraction)
    {
        double total = item.Rx + item.Tx;
        bool bright = item.Highlight;
        _value.Text = item.ValueText;
        _value.Foreground = Palette.Brush(bright ? "ZwText" : "ZwMuted");
        _value.FontWeight = bright ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
        _caption.Text = item.Caption;
        _caption.Foreground = Palette.Brush(bright ? "ZwText" : "ZwMuted");
        _caption.FontWeight = bright ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
        _top.Background = Palette.Brush("ZwUl");
        _bottom.Background = Palette.Brush("ZwDl");
        _stack.Opacity = bright ? 1.0 : 0.7;
        _tip.Text = item.Tip;
        _fraction = fraction;
        _sentShare = total > 0 ? item.Tx / total : 0;
        Apply();
    }

    private void Apply()
    {
        double areaHeight = _area.ActualHeight;
        double areaWidth = _area.ActualWidth;
        if (areaHeight < 4 || areaWidth < 4) return;
        double height = _fraction <= 0 ? 0 : Math.Max(3, areaHeight * _fraction);
        double sent = _sentShare > 0 ? Math.Min(height, Math.Max(2, height * _sentShare)) : 0;
        _stack.Width = Math.Max(8, Math.Min(48, areaWidth * 0.55));
        _top.Height = sent;
        _top.Visibility = sent > 0 ? Visibility.Visible : Visibility.Collapsed;
        _top.CornerRadius = new CornerRadius(5, 5, 0, 0);
        _bottom.Height = Math.Max(0, height - sent);
        _bottom.CornerRadius = sent > 0 ? new CornerRadius(0, 0, 3, 3) : new CornerRadius(5, 5, 3, 3);
    }
}

/// <summary>Columns side by side (the last seven days, the last six months), the biggest one reaching the top.</summary>
public sealed class ColumnChart : Grid
{
    private readonly TextBlock _empty = new();
    private readonly List<ColumnCell> _cells = new();

    public ColumnChart()
    {
        ColumnSpacing = 4;
        _empty.FontSize = 12.5;
        _empty.Foreground = Palette.Brush("ZwMuted");
        _empty.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.VerticalAlignment = VerticalAlignment.Center;
        _empty.TextAlignment = TextAlignment.Center;
        _empty.TextWrapping = TextWrapping.Wrap;
        _empty.IsHitTestVisible = false;
    }

    /// <summary>
    /// Shows the columns. With the same number of columns as before the same cells are kept and only their numbers change,
    /// so the little window of the mouse does not disappear when the totals move (this is called every few seconds).
    /// </summary>
    public void Set(IReadOnlyList<ColumnItem> items, string emptyText)
    {
        double max = 0;
        foreach (ColumnItem item in items) max = Math.Max(max, item.Rx + item.Tx);
        if (_cells.Count != items.Count)
        {
            Children.Clear();
            ColumnDefinitions.Clear();
            _cells.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var cell = new ColumnCell();
                SetColumn(cell, i);
                Children.Add(cell);
                _cells.Add(cell);
            }
        }
        for (int i = 0; i < items.Count; i++) _cells[i].Set(items[i], max > 0 ? (items[i].Rx + items[i].Tx) / max : 0);

        if (max <= 0 && items.Count > 0)
        {
            _empty.Text = emptyText;
            SetColumn(_empty, 0);
            SetColumnSpan(_empty, items.Count);
            if (!Children.Contains(_empty)) Children.Add(_empty);
        }
        else if (Children.Contains(_empty))
        {
            Children.Remove(_empty);
        }
    }
}
