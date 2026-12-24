using System;
using System.Threading.Tasks;
using ZerkiWatch.Core.Diagnostics;
using ZerkiWatch.Core.Firewall;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Modes;
using ZerkiWatch.Core.Platform;

namespace ZerkiWatch;

/// <summary>
/// The keyboard shortcut that cuts or restores Internet from anywhere in Windows: Ctrl+Alt+N, on unless the person turned it off, one of four combinations
/// (the same names in config.txt as in the PowerShell version, so the choice made there is kept). When another program already holds the combination the person is told
/// (a notice near the clock and a line in the Settings tab): a shortcut that silently does nothing is the worst kind.
/// </summary>
public sealed partial class MainWindow
{
    private HotkeyChoice _hotkey = HotkeyChoice.Default;
    private bool _hotkeyTaken;   // another program holds the combination: it could not be registered

    /// <summary>Registers (or removes) the shortcut as the settings say. <paramref name="warn"/>: tell the person when another program already uses the combination.</summary>
    private void ApplyHotkey(bool warn)
    {
        _hotkey = HotkeyChoice.Find(_config.Get("HotkeyCombo"));
        _hotkeyTaken = false;
        if (HotkeyChoice.IsOn(_config))
        {
            bool ok = _tray.SetHotkey(_hotkey.Modifiers, _hotkey.Vk);
            _hotkeyTaken = !ok;
            AppLog.Info("shortcut " + _hotkey.Text + (ok ? ": ready" : ": NOT registered, another program uses it"));
            if (!ok && warn) _tray.Balloon("ZerkiWatch", Lang.Tf("set.hotkey_taken", _hotkey.Text), true);
        }
        else
        {
            _tray.ClearHotkey();
            AppLog.Info("shortcut: off");
        }
        ShowHotkeySettings();
    }

    private void ShowHotkeySettings()
    {
        SettingsView.LoadHotkey(HotkeyChoice.IsOn(_config), _hotkey.Id, _hotkeyTaken ? _hotkey.Text : "");
    }

    /// <summary>The switch of the Settings tab.</summary>
    private void SetHotkeyOn(bool on)
    {
        SaveSetting("Hotkey", on ? "1" : "0");
        ApplyHotkey(true);
    }

    /// <summary>The combination chosen in the Settings tab (a name of <see cref="HotkeyChoice"/>).</summary>
    private void SetHotkeyCombo(string id)
    {
        SaveSetting("HotkeyCombo", HotkeyChoice.Find(id).Id);
        ApplyHotkey(true);
    }

    /// <summary>The shortcut was pressed: Internet is cut when it is on and restored when it is cut, and a notice near the clock tells which one.</summary>
    private void OnHotkey()
    {
        if (_closed) return;
        try
        {
            NetMode target = _mode.Mode == NetMode.Local ? NetMode.Internet : NetMode.Local;
            AppLog.Info("shortcut " + _hotkey.Text + ": " + (target == NetMode.Local ? "cut" : "restore"));
            _ = SwitchByShortcutAsync(target);
        }
        catch (Exception ex) { AppLog.Error("shortcut", ex); }
    }

    private async Task SwitchByShortcutAsync(NetMode target)
    {
        try
        {
            SwitchOutcome outcome = await _mode.SwitchAsync(target);   // answers as soon as the firewall is changed; the tests go on by themselves
            Post(() =>
            {
                switch (outcome)
                {
                    case SwitchOutcome.Done:
                        _tray.Balloon("ZerkiWatch", Lang.T(target == NetMode.Local ? "bal.cut" : "bal.restored"), false);
                        break;
                    case SwitchOutcome.Busy:
                        _tray.Balloon("ZerkiWatch", Lang.T("bal.busy"), true);
                        break;
                    default:
                        string error = _mode.ErrorKey != null ? Lang.Tf(_mode.ErrorKey, _mode.ErrorArgs) : _mode.ErrorText ?? "";
                        _tray.Balloon("ZerkiWatch", error, true);
                        break;
                }
            });
        }
        catch (Exception ex) { AppLog.Error("shortcut", ex); }
    }
}
