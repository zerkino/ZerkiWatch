using System;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.Graphics;
using WinRT.Interop;
using ZerkiWatch.Core.Diagnostics;

namespace ZerkiWatch.Bar;

/// <summary>What the alert looks like: an amber dot, a title in bold and a softer second line, in a small panel with an amber border.</summary>
internal sealed class ToastView : Grid
{
    public const double MaxWidthDip = 340;

    private readonly TextBlock _title;
    private readonly TextBlock _detail;

    public ToastView()
    {
        MaxWidth = MaxWidthDip;
        CornerRadius = new CornerRadius(8);
        BorderThickness = new Thickness(1);
        BorderBrush = Palette.Brush("ZwAmber");
        Padding = new Thickness(14, 10, 14, 10);
        ColumnSpacing = 10;
        var gradient = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        gradient.GradientStops.Add(new GradientStop { Color = Palette.Col("ZwBarTop"), Offset = 0 });
        gradient.GradientStops.Add(new GradientStop { Color = Palette.Col("ZwBarBottom"), Offset = 1 });
        Background = gradient;
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var amber = Palette.Col("ZwAmber");
        var dot = new Grid { Width = 15, Height = 15, VerticalAlignment = VerticalAlignment.Center };
        dot.Children.Add(new Ellipse { Width = 15, Height = 15, Fill = new SolidColorBrush(Palette.Alpha(amber, 0x42)) });
        dot.Children.Add(new Ellipse { Width = 9, Height = 9, Fill = Palette.Brush("ZwAmber") });

        _title = Ui.Text(13, "ZwText", Ui.Sans, Microsoft.UI.Text.FontWeights.SemiBold);
        _title.TextWrapping = TextWrapping.Wrap;
        _title.MaxLines = 2;
        _title.TextTrimming = TextTrimming.CharacterEllipsis;
        _title.VerticalAlignment = VerticalAlignment.Top;
        _detail = Ui.Text(12, "ZwMuted", Ui.Sans, Microsoft.UI.Text.FontWeights.Normal);
        _detail.TextWrapping = TextWrapping.Wrap;
        _detail.MaxLines = 2;
        _detail.TextTrimming = TextTrimming.CharacterEllipsis;
        _detail.VerticalAlignment = VerticalAlignment.Top;
        var texts = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(_title);
        texts.Children.Add(_detail);

        SetColumn(dot, 0);
        SetColumn(texts, 1);
        Children.Add(dot);
        Children.Add(texts);
        ProtectedCursor = Microsoft.UI.Input.InputSystemCursor.Create(Microsoft.UI.Input.InputSystemCursorShape.Hand);
    }

    public void Set(string title, string detail)
    {
        _title.Text = title;
        _detail.Text = detail;
        _detail.Visibility = detail.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }
}

/// <summary>
/// The alert as a small notice of our own instead of the bubble of Windows: bottom right, above the taskbar, never taking the focus.
/// It goes away by itself after a few seconds (not while the mouse is on it); a click opens the main window, a right click closes it.
/// </summary>
internal sealed class ToastWindow : Window
{
    private const double MarginDip = 16;
    private const int ShowSeconds = 8;
    private const int AfterHoverSeconds = 3;
    private const int FadeMs = 220;
    private const int WatchMs = 200;

    private readonly IntPtr _hwnd;
    private readonly ToastView _view = new();
    private readonly DispatcherQueueTimer _life;
    private readonly DispatcherQueueTimer _gone;
    private readonly DispatcherQueueTimer _watch;
    private bool _closing;
    private bool _hovered;

    public ToastWindow()
    {
        Title = "ZerkiWatch - alert";
        _hwnd = WindowNative.GetWindowHandle(this);
        var presenter = OverlappedPresenter.Create();
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.IsAlwaysOnTop = true;
        AppWindow.SetPresenter(presenter);
        AppWindow.IsShownInSwitchers = false;
        Native.MakeToolWindow(_hwnd);
        Native.SmoothFrame(_hwnd);

        _life = DispatcherQueue.CreateTimer();
        _life.IsRepeating = false;
        _life.Tick += (_, _) => Dismiss();
        _gone = DispatcherQueue.CreateTimer();
        _gone.IsRepeating = false;
        _gone.Interval = TimeSpan.FromMilliseconds(FadeMs + 40);
        _gone.Tick += (_, _) => Leave();
        // Where the mouse is, is read from the system a few times per second: the notice never takes the focus, and a window that nobody
        // has clicked does not always receive the "pointer entered" events, whereas this works for every mouse, pen and touch screen.
        _watch = DispatcherQueue.CreateTimer();
        _watch.Interval = TimeSpan.FromMilliseconds(WatchMs);
        _watch.IsRepeating = true;
        _watch.Tick += (_, _) => Watch();

        _view.PointerPressed += OnPressed;
        Content = _view;
    }

    /// <summary>A click on the notice: the owner brings up the main window.</summary>
    public event Action? Clicked;

    public bool IsShown { get; private set; }

    /// <summary>Shows the notice (or changes the one that is already there) and starts its few seconds.</summary>
    public void ShowAlert(string title, string detail)
    {
        _view.Set(title, detail);
        Resize();
        if (_closing)
        {
            _gone.Stop();
            _closing = false;
            _view.Opacity = 1;
        }
        if (!IsShown)
        {
            IsShown = true;
            Native.ShowNoActivate(_hwnd);
            Native.Raise(_hwnd, true);
            Fx.Move(_view, "Opacity", 0, 1, FadeMs, v => _view.Opacity = v);
            _watch.Start();
            AppLog.Info("alert window shown: " + title + " / " + detail + " " + Native.Describe(_hwnd));
        }
        // the few seconds start now, unless the mouse is already on the notice (then they start when it leaves)
        _hovered = CursorOver();
        _life.Stop();
        if (!_hovered)
        {
            _life.Interval = TimeSpan.FromSeconds(ShowSeconds);
            _life.Start();
        }
    }

    /// <summary>Fades away, then leaves the screen.</summary>
    public void Dismiss()
    {
        if (!IsShown || _closing) return;
        _closing = true;
        _life.Stop();
        Fx.Move(_view, "Opacity", 1, 0, FadeMs, v => _view.Opacity = v);
        _gone.Start();
    }

    private void Leave()
    {
        _watch.Stop();
        Native.Hide(_hwnd);
        IsShown = false;
        _closing = false;
        _hovered = false;
        _view.Opacity = 1;
    }

    /// <summary>While the mouse is on the notice it stays; a few seconds after the mouse has left, it goes.</summary>
    private void Watch()
    {
        if (!IsShown || _closing) return;
        bool over = CursorOver();
        if (over == _hovered) return;
        _hovered = over;
        _life.Stop();
        if (over) return;
        _life.Interval = TimeSpan.FromSeconds(AfterHoverSeconds);
        _life.Start();
    }

    private bool CursorOver()
    {
        Native.GetCursorPos(out Native.Pt at);
        PointInt32 place = AppWindow.Position;
        SizeInt32 size = AppWindow.Size;
        return at.X >= place.X && at.X < place.X + size.Width && at.Y >= place.Y && at.Y < place.Y + size.Height;
    }

    /// <summary>Ends the window for good (the program is closing).</summary>
    public void Shutdown()
    {
        try
        {
            _life.Stop();
            _gone.Stop();
            _watch.Stop();
            Native.Hide(_hwnd);
            Close();
        }
        catch (Exception ex)
        {
            AppLog.Error("close alert window", ex);
        }
    }

    private void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        Microsoft.UI.Input.PointerPointProperties p = e.GetCurrentPoint(_view).Properties;
        e.Handled = true;
        if (p.IsRightButtonPressed)
        {
            Dismiss();
        }
        else if (p.IsLeftButtonPressed)
        {
            Dismiss();
            Clicked?.Invoke();
        }
    }

    /// <summary>Gives the window the size of its content and puts it at the bottom right, above the taskbar.</summary>
    private void Resize()
    {
        _view.Measure(new Size(ToastView.MaxWidthDip, double.PositiveInfinity));
        Size wanted = _view.DesiredSize;
        double dpi = Native.Dpi(_hwnd);
        int width = (int)Math.Ceiling(wanted.Width * dpi - 0.02);
        int height = (int)Math.Ceiling(wanted.Height * dpi - 0.02);
        RectInt32 work = DisplayArea.Primary.WorkArea;
        int margin = (int)Math.Round(MarginDip * dpi);
        int x = Math.Max(work.X, work.X + work.Width - width - margin);
        int y = Math.Max(work.Y, work.Y + work.Height - height - margin);
        AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
        Native.RoundRegion(_hwnd, width, height, (int)Math.Round(8 * dpi));
    }
}
