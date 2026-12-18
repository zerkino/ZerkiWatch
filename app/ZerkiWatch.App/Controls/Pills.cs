using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ZerkiWatch.Controls;

/// <summary>A few choices side by side, one of them selected (1 h, 24 h, 7 days).</summary>
public sealed class Pills : Grid
{
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    private readonly List<Button> _buttons = new();
    private int _selected;

    public Pills()
    {
        var frame = new Border
        {
            Background = Palette.Brush("ZwTrack"),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(3),
            Child = _row,
        };
        Children.Add(frame);
    }

    /// <summary>The number of the choice that was clicked (not raised when the choice is changed from the code).</summary>
    public event Action<int>? Chosen;

    public int Selected => _selected;

    public void SetItems(IReadOnlyList<string> texts, int selected)
    {
        _selected = selected;
        if (_buttons.Count != texts.Count)
        {
            _row.Children.Clear();
            _buttons.Clear();
            for (int i = 0; i < texts.Count; i++)
            {
                int index = i;
                var button = new Button
                {
                    Padding = new Thickness(13, 5, 13, 6),
                    CornerRadius = new CornerRadius(8),
                    BorderThickness = new Thickness(0),
                    FontSize = 12.5,
                    MinWidth = 0,
                };
                button.Click += (_, _) => Choose(index);
                _buttons.Add(button);
                _row.Children.Add(button);
            }
        }
        for (int i = 0; i < texts.Count; i++) _buttons[i].Content = texts[i];
        Restyle();
    }

    public void Select(int index)
    {
        _selected = index;
        Restyle();
    }

    private void Choose(int index)
    {
        if (index == _selected) return;
        _selected = index;
        Restyle();
        Chosen?.Invoke(index);
    }

    private void Restyle()
    {
        for (int i = 0; i < _buttons.Count; i++)
        {
            bool on = i == _selected;
            _buttons[i].Background = on ? Palette.Brush("ZwBarBorder") : new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
            _buttons[i].Foreground = Palette.Brush(on ? "ZwText" : "ZwMuted");
            _buttons[i].FontWeight = on ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
        }
    }
}
