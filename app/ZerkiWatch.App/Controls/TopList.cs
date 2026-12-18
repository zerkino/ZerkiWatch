using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using ZerkiWatch.Core.History;

namespace ZerkiWatch.Controls;

/// <summary>One line of the ranking: a colored dot (application or service), the name, the total and what was received and sent, and a thin bar.</summary>
internal sealed class TopRowView : Grid
{
    private readonly Run _dot = new() { Text = "\u25CF  " };
    private readonly Run _label = new();
    private readonly Run _total = new();
    private readonly Run _detail = new();
    private readonly Grid _track = new();
    private readonly Border _fill = new();
    private double _fraction;

    public TopRowView()
    {
        Margin = new Thickness(0, 0, 0, 11);
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var name = new TextBlock { FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1, Foreground = Palette.Brush("ZwText") };
        _dot.FontSize = 10;
        name.Inlines.Add(_dot);
        name.Inlines.Add(_label);
        SetColumn(name, 0);

        var amount = new TextBlock { FontSize = 13, Margin = new Thickness(14, 0, 0, 0), TextAlignment = TextAlignment.Right, MaxLines = 1 };
        _total.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        _total.Foreground = Palette.Brush("ZwText");
        _detail.FontSize = 11.5;
        _detail.Foreground = Palette.Brush("ZwMuted");
        amount.Inlines.Add(_total);
        amount.Inlines.Add(_detail);
        SetColumn(amount, 1);

        _track.Height = 4;
        _track.CornerRadius = new CornerRadius(2);
        _track.Margin = new Thickness(0, 6, 0, 0);
        _track.Background = Palette.Brush("ZwTrack");
        _fill.CornerRadius = new CornerRadius(2);
        _fill.HorizontalAlignment = HorizontalAlignment.Left;
        _track.Children.Add(_fill);
        SetRow(_track, 1);
        SetColumnSpan(_track, 2);
        _track.SizeChanged += (_, _) => ApplyFraction();

        Children.Add(name);
        Children.Add(amount);
        Children.Add(_track);
    }

    public void Set(TopRow row, double fraction)
    {
        Brush accent = Palette.Brush(row.Service ? "ZwUl" : "ZwDl");
        _dot.Foreground = accent;
        _label.Text = row.Name;
        _total.Text = Fmt.Bytes(row.Total);
        _detail.Text = "   \u2193 " + Fmt.Bytes(row.Rx) + "   \u2191 " + Fmt.Bytes(row.Tx);
        _fill.Background = accent;
        _fraction = Math.Max(0, Math.Min(1, fraction));
        ApplyFraction();
    }

    private void ApplyFraction()
    {
        double w = _track.ActualWidth;
        _fill.Width = _fraction <= 0 ? 0 : Math.Max(4, w * _fraction);
        _fill.Height = _track.Height;
    }
}

/// <summary>The ranking of the programs that used the network the most. Rows are reused from one refresh to the next, so nothing flickers.</summary>
public sealed class TopList : StackPanel
{
    private readonly List<TopRowView> _rows = new();
    private readonly TextBlock _empty = new();

    public TopList()
    {
        _empty.FontSize = 12.5;
        _empty.TextWrapping = TextWrapping.Wrap;
        _empty.Foreground = Palette.Brush("ZwMuted");
        _empty.Margin = new Thickness(0, 4, 0, 0);
    }

    public void SetRows(IReadOnlyList<TopRow> rows, string emptyText)
    {
        if (rows.Count == 0)
        {
            if (_rows.Count > 0 || !Children.Contains(_empty))
            {
                Children.Clear();
                _rows.Clear();
                Children.Add(_empty);
            }
            _empty.Text = emptyText;
            return;
        }
        if (Children.Contains(_empty)) Children.Remove(_empty);
        double max = 0;
        foreach (TopRow r in rows) max = Math.Max(max, r.Total);
        for (int i = 0; i < rows.Count; i++)
        {
            TopRowView view;
            if (i < _rows.Count) view = _rows[i];
            else
            {
                view = new TopRowView();
                _rows.Add(view);
                Children.Add(view);
            }
            view.Set(rows[i], max > 0 ? rows[i].Total / max : 0);
        }
        while (_rows.Count > rows.Count)
        {
            Children.RemoveAt(Children.Count - 1);
            _rows.RemoveAt(_rows.Count - 1);
        }
    }
}
