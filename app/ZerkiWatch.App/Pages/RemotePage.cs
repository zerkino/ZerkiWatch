using System;
using System.Globalization;
using System.Net;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using ZerkiWatch.Controls;
using ZerkiWatch.Core.Diagnostics;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Modes;
using ZerkiWatch.Core.Remote;

namespace ZerkiWatch;

/// <summary>
/// The iPhone tab: the switch of the remote, how it is doing, then the two things to do on the iPhone, each with its QR code:
/// 1. install the certificate (once), 2. open the remote (the password is already inside the code). The password can be copied, changed or drawn again here.
/// Built in code (no XAML file). The switch is reported by an event; everything else is read from the <see cref="RemoteController"/>.
/// </summary>
public sealed class RemotePage : UserControl
{
    private const double QrSize = 190;

    private RemoteController? _remote;
    private bool _wanted = true;
    private bool _loading;
    private bool _narrow;
    private bool _arranged;
    private string _certText = "";
    private string _pageText = "";
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _flashTimer;
    private readonly System.Collections.Generic.List<Button> _flashing = new();

    private readonly ScrollViewer _scroller = new();
    private readonly StackPanel _page = new();

    // the top card
    private readonly TextBlock _title = new() { FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = Palette.Brush("ZwText"), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _sub = Text(13, "ZwMuted");
    private readonly Microsoft.UI.Xaml.Shapes.Ellipse _dot = new() { Width = 10, Height = 10, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _status = Text(13, "ZwText", true);
    private readonly TextBlock _detail = Text(12.5, "ZwMuted");
    private readonly ToggleSwitch _switch = new() { OnContent = "", OffContent = "", MinWidth = 0, Margin = new Thickness(0, 0, -8, 0), VerticalAlignment = VerticalAlignment.Top };

    // step 1: the certificate
    private readonly Grid _steps = new();
    private readonly Border _certCard;
    private readonly Border _pairCard;
    private readonly TextBlock _certTitle = Text(15, "ZwText", true);
    private readonly TextBlock _certSub = Text(12.5, "ZwMuted");
    private readonly QrView _certQr = new();
    private readonly TextBlock _certAddress = new() { FontFamily = new FontFamily("Consolas"), FontSize = 11, Foreground = Palette.Brush("ZwMuted"), TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, MaxWidth = 190 };
    private readonly TextBlock _cert1 = Text(13, "ZwText");
    private readonly TextBlock _cert2 = Text(13, "ZwText");
    private readonly TextBlock _cert3 = Text(13, "ZwText");
    private readonly TextBlock _cert4 = Text(13, "ZwText");
    private readonly TextBlock _fingerprint = new() { FontFamily = new FontFamily("Consolas"), FontSize = 11.5, Foreground = Palette.Brush("ZwMuted"), TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };

    // step 2: the remote itself
    private readonly TextBlock _pairTitle = Text(15, "ZwText", true);
    private readonly TextBlock _pairSub = Text(12.5, "ZwMuted");
    private readonly QrView _pairQr = new();
    private readonly TextBlock _addressLabel = NewLabel();
    private readonly TextBlock _address = new() { FontFamily = new FontFamily("Consolas"), FontSize = 13.5, Foreground = Palette.Brush("ZwText"), IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap };
    private readonly Button _copyAddress = SmallButton();
    private readonly TextBlock _pinLabel = NewLabel();
    private readonly TextBlock _pin = new() { FontFamily = new FontFamily("Consolas"), FontSize = 26, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = Palette.Brush("ZwText"), IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap };
    private readonly Button _copyPin = SmallButton();
    private readonly Button _change = SmallButton();
    private readonly Button _generate = SmallButton();
    private readonly StackPanel _pinRow = new() { Spacing = 8 };
    private readonly StackPanel _pinEditor = new() { Spacing = 8, Visibility = Visibility.Collapsed };
    private readonly TextBox _pinBox = new() { MaxLength = PinStore.MaxLength, FontFamily = new FontFamily("Consolas"), FontSize = 16, MinWidth = 200 };
    private readonly Button _save = SmallButton();
    private readonly Button _cancel = SmallButton();
    private readonly TextBlock _pinHint = Text(12, "ZwMuted");
    private readonly TextBlock _pinError = Text(12, "ZwRed");
    private readonly TextBlock _noQrPin = Text(12, "ZwAmber");
    private readonly TextBlock _homeHint = Text(12, "ZwMuted");

    // the last visit
    private readonly Border _lastCard;
    private readonly TextBlock _lastTitle = NewLabel();
    private readonly TextBlock _last = Text(13, "ZwText");

    /// <summary>The switch was moved (true = the remote is wanted).</summary>
    public event Action<bool>? EnabledChanged;

    public RemotePage()
    {
        _scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        _scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        _page.Padding = new Thickness(20, 4, 20, 16);
        _page.Spacing = 16;
        _scroller.Content = _page;
        Content = _scroller;

        _page.Children.Add(Card(BuildHeader()));
        _certCard = Card(BuildCertificate());
        _pairCard = Card(BuildPairing());
        _steps.Children.Add(_certCard);
        _steps.Children.Add(_pairCard);
        _page.Children.Add(_steps);
        var last = new StackPanel { Spacing = 6 };
        last.Children.Add(_lastTitle);
        last.Children.Add(_last);
        _lastCard = Card(last);
        _page.Children.Add(_lastCard);

        _switch.Toggled += (_, _) =>
        {
            if (!_loading) EnabledChanged?.Invoke(_switch.IsOn);
        };
        _copyAddress.Click += (_, _) => CopyText(_address.Text, _copyAddress);
        _copyPin.Click += (_, _) => CopyText(_pin.Text, _copyPin);
        _change.Click += (_, _) => BeginEdit();
        _generate.Click += (_, _) =>
        {
            if (_remote == null) return;
            _remote.Pin.Regenerate();
            Refresh(_wanted);
        };
        _save.Click += (_, _) => SaveEdit();
        _cancel.Click += (_, _) => EndEdit();
        _pinBox.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter) SaveEdit();
            else if (e.Key == Windows.System.VirtualKey.Escape) EndEdit();
        };
        _pinError.Visibility = Visibility.Collapsed;
        _noQrPin.Visibility = Visibility.Collapsed;
        _detail.Visibility = Visibility.Collapsed;
        _steps.Visibility = Visibility.Collapsed;
        _lastCard.Visibility = Visibility.Collapsed;

        _page.SizeChanged += (_, _) => ArrangeRows();
        ArrangeRows();
        ApplyTexts();
    }

    /// <summary>The controller whose state this tab shows (given once, right after the tab is made).</summary>
    public void Attach(RemoteController remote)
    {
        _remote = remote;
    }

    // ---- small helpers

    private static TextBlock Text(double size, string brush, bool semiBold = false)
    {
        var t = new TextBlock { FontSize = size, Foreground = Palette.Brush(brush), TextWrapping = TextWrapping.Wrap };
        if (semiBold) t.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        return t;
    }

    private static TextBlock NewLabel()
    {
        return new TextBlock { Style = (Style)Application.Current.Resources["ZwTitleStyle"] };
    }

    private static Button SmallButton()
    {
        return new Button { Padding = new Thickness(12, 5, 12, 6), FontSize = 12.5, MinWidth = 0 };
    }

    private static Border Card(UIElement content)
    {
        return new Border { Style = (Style)Application.Current.Resources["ZwCardStyle"], Child = content };
    }

    /// <summary>A small round number, then the text (and whatever goes under it).</summary>
    private static Grid Numbered(int number, FrameworkElement content)
    {
        var row = new Grid { ColumnSpacing = 10 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var digit = new TextBlock
        {
            Text = number.ToString(CultureInfo.InvariantCulture),
            FontSize = 11,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = Palette.Brush("ZwText"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var badge = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            Background = Palette.Brush("ZwTrack"),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 1, 0, 0),
            Child = digit,
        };
        Grid.SetColumn(content, 1);
        row.Children.Add(badge);
        row.Children.Add(content);
        return row;
    }

    // ---- the cards

    private UIElement BuildHeader()
    {
        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel { Spacing = 8 };
        left.Children.Add(_title);
        left.Children.Add(_sub);
        var state = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 6, 0, 0) };
        state.Children.Add(_dot);
        state.Children.Add(_status);
        left.Children.Add(state);
        left.Children.Add(_detail);

        Grid.SetColumn(_switch, 1);
        grid.Children.Add(left);
        grid.Children.Add(_switch);
        return grid;
    }

    private UIElement BuildCertificate()
    {
        var stack = new StackPanel { Spacing = 12 };
        stack.Children.Add(_certTitle);
        stack.Children.Add(_certSub);

        var body = new Grid { ColumnSpacing = 18, Margin = new Thickness(0, 4, 0, 0) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var code = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Top };
        code.Children.Add(_certQr);
        code.Children.Add(_certAddress);

        var steps = new StackPanel { Spacing = 10 };
        steps.Children.Add(Numbered(1, _cert1));
        steps.Children.Add(Numbered(2, _cert2));
        steps.Children.Add(Numbered(3, _cert3));
        var check = new StackPanel { Spacing = 4 };
        check.Children.Add(_cert4);
        check.Children.Add(_fingerprint);
        steps.Children.Add(Numbered(4, check));

        Grid.SetColumn(steps, 1);
        body.Children.Add(code);
        body.Children.Add(steps);
        stack.Children.Add(body);
        return stack;
    }

    private UIElement BuildPairing()
    {
        var stack = new StackPanel { Spacing = 12 };
        stack.Children.Add(_pairTitle);
        stack.Children.Add(_pairSub);

        var body = new Grid { ColumnSpacing = 18, Margin = new Thickness(0, 4, 0, 0) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var code = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Top };
        code.Children.Add(_pairQr);

        var right = new StackPanel { Spacing = 6 };
        right.Children.Add(_addressLabel);
        right.Children.Add(_address);
        _copyAddress.HorizontalAlignment = HorizontalAlignment.Left;
        right.Children.Add(_copyAddress);

        _pinLabel.Margin = new Thickness(0, 10, 0, 0);
        right.Children.Add(_pinLabel);

        // the password and its buttons ...
        _pinRow.Children.Add(_pin);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(_copyPin);
        buttons.Children.Add(_change);
        buttons.Children.Add(_generate);
        _pinRow.Children.Add(buttons);
        right.Children.Add(_pinRow);

        // ... or the box where a new one is typed
        _pinEditor.Children.Add(_pinBox);
        var editButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        editButtons.Children.Add(_save);
        editButtons.Children.Add(_cancel);
        _pinEditor.Children.Add(editButtons);
        _pinEditor.Children.Add(_pinHint);
        _pinEditor.Children.Add(_pinError);
        right.Children.Add(_pinEditor);

        right.Children.Add(_noQrPin);
        _homeHint.Margin = new Thickness(0, 10, 0, 0);
        right.Children.Add(_homeHint);

        Grid.SetColumn(right, 1);
        body.Children.Add(code);
        body.Children.Add(right);
        stack.Children.Add(body);
        return stack;
    }

    // ---- two columns when the window is wide enough, one below the other when it is narrow

    private void ArrangeRows()
    {
        bool narrow = _page.ActualWidth > 0 && _page.ActualWidth < 960;
        if (_arranged && narrow == _narrow) return;
        _arranged = true;
        _narrow = narrow;
        _steps.ColumnDefinitions.Clear();
        _steps.RowDefinitions.Clear();
        if (narrow)
        {
            _steps.ColumnSpacing = 0;
            _steps.RowSpacing = 16;
            _steps.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _steps.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _steps.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(_certCard, 0);
            Grid.SetColumn(_certCard, 0);
            Grid.SetRow(_pairCard, 1);
            Grid.SetColumn(_pairCard, 0);
        }
        else
        {
            _steps.ColumnSpacing = 16;
            _steps.RowSpacing = 0;
            _steps.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _steps.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _steps.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(_certCard, 0);
            Grid.SetColumn(_certCard, 0);
            Grid.SetRow(_pairCard, 0);
            Grid.SetColumn(_pairCard, 1);
        }
    }

    // ---- texts and state

    public void ApplyTexts()
    {
        _title.Text = Lang.T("set.remote");
        _sub.Text = Lang.T("rem.sub");
        _certTitle.Text = Lang.T("rem.step1");
        _certSub.Text = Lang.T("rem.step1_sub");
        _cert1.Text = Lang.T("rem.cert1");
        _cert2.Text = Lang.T("rem.cert2");
        _cert3.Text = Lang.T("rem.cert3");
        _cert4.Text = Lang.T("rem.cert4");
        _pairTitle.Text = Lang.T("rem.step2");
        _pairSub.Text = Lang.T("rem.step2_sub");
        _addressLabel.Text = Lang.T("rem.address");
        _pinLabel.Text = Lang.T("rem.code");
        _copyAddress.Content = Lang.T("rem.copy");
        _copyPin.Content = Lang.T("rem.copy");
        _change.Content = Lang.T("rem.change");
        _generate.Content = Lang.T("rem.new");
        _save.Content = Lang.T("pin.save");
        _cancel.Content = Lang.T("pin.cancel");
        _pinHint.Text = Lang.T("rem.pin_hint");
        _pinError.Text = Lang.T("rem.pin_bad");
        _noQrPin.Text = Lang.T("rem.no_qr_pin");
        _homeHint.Text = Lang.T("rem.home_hint");
        _lastTitle.Text = Lang.T("rem.last");
        ShowLast();
    }

    /// <summary>Shows how the remote is doing now. <paramref name="wanted"/> is the switch (the choice of the person, kept in config.txt).</summary>
    public void Refresh(bool wanted)
    {
        _wanted = wanted;
        _loading = true;
        try { _switch.IsOn = wanted; }
        finally { _loading = false; }
        if (_remote == null) return;

        RemoteState state = _remote.State;
        string? url = _remote.Url;
        RemoteStatus status = RemoteStatusText.Describe(wanted, state, url, _remote.ErrorKey, _remote.ErrorArgs, _remote.ErrorText, _remote.WarningKey, Lang.Db);
        _dot.Fill = Palette.ToneBrush(status.Tone);
        _status.Text = status.Text;
        _detail.Text = status.Detail ?? "";
        _detail.Visibility = string.IsNullOrEmpty(status.Detail) ? Visibility.Collapsed : Visibility.Visible;
        _detail.Foreground = Palette.ToneBrush(status.Tone == Tone.Bad || status.Tone == Tone.Warn ? status.Tone : Tone.Muted);

        bool ready = wanted && state == RemoteState.On && url != null;
        _steps.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        _lastCard.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        if (ready)
        {
            ShowCodes(url!);
            ShowLast();
        }
        else
        {
            EndEdit();
        }
    }

    /// <summary>The two QR codes and what goes with them (made again only when the text of a code changed).</summary>
    private void ShowCodes(string url)
    {
        if (_remote == null) return;
        string pin = _remote.Pin.Get();
        string certLink = RemotePairing.CertificateLink(url);
        string pageLink = RemotePairing.PageLink(url, pin, out bool inside);

        if (certLink != _certText)
        {
            _certText = certLink;
            _certQr.Show(QrCode.Encode(certLink), QrSize);
            _certAddress.Text = certLink;
            _fingerprint.Text = Fingerprint();
        }
        if (pageLink != _pageText)
        {
            _pageText = pageLink;
            _pairQr.Show(QrCode.Encode(pageLink), QrSize);
        }
        _address.Text = url;
        _pin.Text = pin;
        _noQrPin.Visibility = inside ? Visibility.Collapsed : Visibility.Visible;
    }

    private string Fingerprint()
    {
        try { return _remote?.Ca.AuthorityFingerprint() ?? ""; }
        catch (Exception ex)
        {
            AppLog.Error("fingerprint", ex);
            return "";
        }
    }

    /// <summary>The last device that came in with the right password, and when (looked at again every second while the tab is shown).</summary>
    public void ShowLast()
    {
        if (_remote == null) return;
        IPAddress? who = _remote.Api.LastClient;
        DateTime? at = _remote.Api.LastSeenUtc;
        if (who == null || at == null)
        {
            _last.Text = Lang.T("rem.last_none");
            return;
        }
        if (who.IsIPv4MappedToIPv6) who = who.MapToIPv4();
        _last.Text = Lang.Tf("rem.last_at", who.ToString(), at.Value.ToLocalTime().ToString("T", Lang.Culture));
    }

    // ---- copy, change the password

    private void CopyText(string text, Button button)
    {
        try
        {
            var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
            package.SetText(text);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
        }
        catch (Exception ex)
        {
            AppLog.Error("copy", ex);
            return;
        }
        // "Copied" for a moment, then the usual word again (one timer for both buttons, kept in a field so that nothing collects it)
        button.Content = Lang.T("rem.copied");
        if (!_flashing.Contains(button)) _flashing.Add(button);
        if (_flashTimer == null)
        {
            _flashTimer = DispatcherQueue.CreateTimer();
            _flashTimer.Interval = TimeSpan.FromMilliseconds(1500);
            _flashTimer.IsRepeating = false;
            _flashTimer.Tick += (_, _) =>
            {
                foreach (Button flashed in _flashing) flashed.Content = Lang.T("rem.copy");
                _flashing.Clear();
            };
        }
        _flashTimer.Stop();
        _flashTimer.Start();
    }

    private void BeginEdit()
    {
        if (_remote == null) return;
        _pinBox.Text = _remote.Pin.Get();
        _pinError.Visibility = Visibility.Collapsed;
        _pinRow.Visibility = Visibility.Collapsed;
        _pinEditor.Visibility = Visibility.Visible;
        _pinBox.Focus(FocusState.Programmatic);
        _pinBox.SelectAll();
    }

    private void EndEdit()
    {
        _pinEditor.Visibility = Visibility.Collapsed;
        _pinRow.Visibility = Visibility.Visible;
    }

    private void SaveEdit()
    {
        if (_remote == null) return;
        if (!_remote.Pin.Set(_pinBox.Text))
        {
            _pinError.Visibility = Visibility.Visible;
            return;
        }
        EndEdit();
        Refresh(_wanted);
    }
}
