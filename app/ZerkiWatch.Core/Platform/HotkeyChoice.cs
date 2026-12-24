using ZerkiWatch.Core.Config;

namespace ZerkiWatch.Core.Platform;

/// <summary>
/// A keyboard shortcut that cuts or restores Internet from anywhere in Windows. The four of the PowerShell version, with the same names
/// in config.txt (HotkeyCombo=CtrlAltN...), so that the choice made there is kept.
/// </summary>
public sealed record HotkeyChoice(string Id, string Text, uint Modifiers, uint Vk)
{
    /// <summary>The values that RegisterHotKey expects.</summary>
    public const uint Alt = 0x1, Control = 0x2, Shift = 0x4, Win = 0x8;

    public static readonly IReadOnlyList<HotkeyChoice> All = new[]
    {
        new HotkeyChoice("CtrlAltN", "Ctrl+Alt+N", Control | Alt, 0x4E),
        new HotkeyChoice("CtrlAltI", "Ctrl+Alt+I", Control | Alt, 0x49),
        new HotkeyChoice("CtrlAltL", "Ctrl+Alt+L", Control | Alt, 0x4C),
        new HotkeyChoice("CtrlShiftF9", "Ctrl+Shift+F9", Control | Shift, 0x78),
    };

    public static HotkeyChoice Default => All[0];

    /// <summary>The choice with this name (any case); the usual one when the name is empty or unknown.</summary>
    public static HotkeyChoice Find(string? id)
    {
        foreach (HotkeyChoice h in All)
        {
            if (string.Equals(h.Id, id?.Trim(), StringComparison.OrdinalIgnoreCase)) return h;
        }
        return Default;
    }

    /// <summary>Is the shortcut on? Like the PowerShell version: on unless the file says Hotkey=0.</summary>
    public static bool IsOn(ConfigFile config) => config.Get("Hotkey", "1") != "0";
}
