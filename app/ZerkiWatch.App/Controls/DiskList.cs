using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Monitoring;

namespace ZerkiWatch.Controls;

/// <summary>One disk: letter and name, space used, a bar, and below it the activity with the read and write speeds.</summary>
internal sealed class DiskRowView : Grid
{
    private readonly Run _letter = new();
    private readonly Run _label = new();
    private readonly TextBlock _space = new();
    private readonly Grid _track = new();
    private readonly Border _fill = new();
    private readonly StackPanel _stats = new();
    private readonly TextBlock _activity = new();
    private readonly TextBlock _read = new();
    private readonly TextBlock _write = new();
    private double _fraction;

    public DiskRowView()
    {
        Margin = new Thickness(0, 0, 0, 13);
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var name = new TextBlock { FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1 };
        _letter.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        _letter.Foreground = Palette.Brush("ZwText");
        _label.Foreground = Palette.Brush("ZwMuted");
        name.Inlines.Add(_letter);
        name.Inlines.Add(_label);
        SetColumn(name, 0);

        _space.FontSize = 12.5;
        _space.Foreground = Palette.Brush("ZwMuted");
        _space.Margin = new Thickness(12, 0, 0, 0);
        _space.TextAlignment = TextAlignment.Right;
        SetColumn(_space, 1);

        _track.Height = 5;
        _track.CornerRadius = new CornerRadius(2.5);
        _track.Margin = new Thickness(0, 5, 0, 0);
        _track.Background = Palette.Brush("ZwTrack");
        _fill.CornerRadius = new CornerRadius(2.5);
        _fill.HorizontalAlignment = HorizontalAlignment.Left;
        _track.Children.Add(_fill);
        SetRow(_track, 1);
        SetColumnSpan(_track, 2);
        _track.SizeChanged += (_, _) => ApplyFraction();

        _stats.Orientation = Orientation.Horizontal;
        _stats.Spacing = 18;
        _stats.Margin = new Thickness(0, 5, 0, 0);
        foreach (TextBlock t in new[] { _activity, _read, _write })
        {
            t.FontSize = 11.5;
            t.Foreground = Palette.Brush("ZwMuted");
            _stats.Children.Add(t);
        }
        SetRow(_stats, 2);
        SetColumnSpan(_stats, 2);

        Children.Add(name);
        Children.Add(_space);
        Children.Add(_track);
        Children.Add(_stats);
    }

    public void Set(DiskInfo d)
    {
        _letter.Text = d.Letter;
        string label = d.Label.Length > 0 ? d.Label : Lang.T(d.Removable ? "menu.removable" : "menu.disk");
        _label.Text = "   " + label;
        _space.Text = Fmt.DiskPair(d.UsedBytes, d.TotalBytes);
        _fill.Background = Palette.Brush(d.UsedPercent >= 90 ? "ZwRed" : "ZwDsk");
        _fraction = d.UsedPercent / 100.0;
        ApplyFraction();

        _stats.Visibility = d.HasActivity ? Visibility.Visible : Visibility.Collapsed;
        if (d.HasActivity)
        {
            _activity.Text = Lang.Tf("ui.disk_activity", Math.Round(d.ActivityPercent).ToString("0", Lang.Culture));
            _read.Text = Lang.Tf("ui.disk_read", Fmt.BytesPerSec(d.ReadBytesPerSec));
            _write.Text = Lang.Tf("ui.disk_write", Fmt.BytesPerSec(d.WriteBytesPerSec));
            _activity.Foreground = d.ActivityPercent >= 60 ? Palette.LoadBrush(d.ActivityPercent) : Palette.Brush("ZwMuted");
        }
    }

    private void ApplyFraction()
    {
        double w = _track.ActualWidth;
        _fill.Width = _fraction <= 0 ? 0 : Math.Max(4, w * Math.Min(1, _fraction));
        _fill.Height = _track.Height;
    }
}

/// <summary>The disks that are shown, one row each (rows are reused from one second to the next, so nothing flickers).</summary>
public sealed class DiskList : StackPanel
{
    private readonly List<DiskRowView> _rows = new();
    private readonly TextBlock _empty = new();

    public DiskList()
    {
        _empty.FontSize = 12.5;
        _empty.TextWrapping = TextWrapping.Wrap;
        _empty.Foreground = Palette.Brush("ZwMuted");
        _empty.Margin = new Thickness(0, 4, 0, 0);
    }

    public void SetDisks(IReadOnlyList<DiskInfo> disks, string emptyText)
    {
        if (disks.Count == 0)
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
        for (int i = 0; i < disks.Count; i++)
        {
            DiskRowView view;
            if (i < _rows.Count) view = _rows[i];
            else
            {
                view = new DiskRowView();
                _rows.Add(view);
                Children.Add(view);
            }
            view.Set(disks[i]);
        }
        while (_rows.Count > disks.Count)
        {
            Children.RemoveAt(Children.Count - 1);
            _rows.RemoveAt(_rows.Count - 1);
        }
    }
}
