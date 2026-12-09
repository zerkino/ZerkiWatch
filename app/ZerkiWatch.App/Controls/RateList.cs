using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using ZerkiWatch.Core.Apps;
using ZerkiWatch.Core.Formatting;
using ZerkiWatch.Core.Localization;

namespace ZerkiWatch.Controls;

/// <summary>One line: name, rate and a thin bar.</summary>
internal sealed class RateRowView : Grid
{
    private readonly TextBlock _name = new();
    private readonly TextBlock _rate = new();
    private readonly Grid _track = new();
    private readonly Border _fill = new();
    private double _fraction;

    public RateRowView()
    {
        Margin = new Thickness(0, 0, 0, 9);
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _name.FontSize = 13;
        _name.TextTrimming = TextTrimming.CharacterEllipsis;
        _name.MaxLines = 1;
        SetColumn(_name, 0);

        _rate.FontSize = 13;
        _rate.Margin = new Thickness(12, 0, 0, 0);
        _rate.TextAlignment = TextAlignment.Right;
        SetColumn(_rate, 1);

        _track.Height = 3;
        _track.CornerRadius = new CornerRadius(1.5);
        _track.Margin = new Thickness(0, 5, 0, 0);
        _track.Background = Palette.Brush("ZwTrack");
        _fill.CornerRadius = new CornerRadius(1.5);
        _fill.HorizontalAlignment = HorizontalAlignment.Left;
        _track.Children.Add(_fill);
        SetRow(_track, 1);
        SetColumn(_track, 0);
        SetColumnSpan(_track, 2);
        _track.SizeChanged += (_, _) => ApplyFraction();

        Children.Add(_name);
        Children.Add(_rate);
        Children.Add(_track);
    }

    public void Set(string name, string rate, double fraction, bool active, Brush accent)
    {
        _name.Text = name;
        _rate.Text = rate;
        _name.Foreground = Palette.Brush(active ? "ZwText" : "ZwMuted");
        _rate.Foreground = Palette.Brush(active ? "ZwText" : "ZwMuted");
        _fill.Background = accent;
        _fraction = Math.Max(0, Math.Min(1, fraction));
        ApplyFraction();
    }

    private void ApplyFraction()
    {
        double w = _track.ActualWidth;
        _fill.Width = _fraction <= 0 ? 0 : Math.Max(3, w * _fraction);
    }
}

/// <summary>The list of applications (or services) with their rate: rows are reused from one second to the next, so nothing flickers.</summary>
public sealed class RateList : StackPanel
{
    private readonly List<RateRowView> _rows = new();
    private readonly TextBlock _empty = new();

    public RateList()
    {
        _empty.FontSize = 12.5;
        _empty.TextWrapping = TextWrapping.Wrap;
        _empty.Foreground = Palette.Brush("ZwMuted");
        _empty.Margin = new Thickness(0, 4, 0, 0);
    }

    public void SetRows(IReadOnlyList<AppRow> rows, Brush accent, string emptyText)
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
        double max = rows.Max(r => r.Mbps);
        for (int i = 0; i < rows.Count; i++)
        {
            RateRowView view;
            if (i < _rows.Count) view = _rows[i];
            else
            {
                view = new RateRowView();
                _rows.Add(view);
                Children.Add(view);
            }
            AppRow r = rows[i];
            double fraction = max > 0 ? Math.Sqrt(r.Mbps / max) : 0;
            view.Set(r.Name, Units.FormatAppRate(r.Mbps, Lang.Culture), fraction, r.Mbps > 0, accent);
        }
        while (_rows.Count > rows.Count)
        {
            Children.RemoveAt(Children.Count - 1);
            _rows.RemoveAt(_rows.Count - 1);
        }
    }
}
