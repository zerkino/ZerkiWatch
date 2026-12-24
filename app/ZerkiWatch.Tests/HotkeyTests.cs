using Xunit;
using ZerkiWatch.Core.Config;
using ZerkiWatch.Core.History;
using ZerkiWatch.Core.Platform;

namespace ZerkiWatch.Tests;

public class HotkeyTests
{
    [Fact]
    public void TheFourShortcutsAreTheOnesOfThePowerShellVersion()
    {
        Assert.Equal(4, HotkeyChoice.All.Count);
        (string id, string text, uint mod, uint vk)[] expected =
        {
            ("CtrlAltN", "Ctrl+Alt+N", 3, 0x4E),
            ("CtrlAltI", "Ctrl+Alt+I", 3, 0x49),
            ("CtrlAltL", "Ctrl+Alt+L", 3, 0x4C),
            ("CtrlShiftF9", "Ctrl+Shift+F9", 6, 0x78),
        };
        for (int i = 0; i < expected.Length; i++)
        {
            HotkeyChoice h = HotkeyChoice.All[i];
            Assert.Equal(expected[i].id, h.Id);
            Assert.Equal(expected[i].text, h.Text);
            Assert.Equal(expected[i].mod, h.Modifiers);
            Assert.Equal(expected[i].vk, h.Vk);
        }
        Assert.Equal("CtrlAltN", HotkeyChoice.Default.Id);
    }

    [Theory]
    [InlineData("CtrlAltI", "CtrlAltI")]
    [InlineData("ctrlshiftf9", "CtrlShiftF9")]
    [InlineData(" CtrlAltL ", "CtrlAltL")]
    [InlineData("", "CtrlAltN")]
    [InlineData(null, "CtrlAltN")]
    [InlineData("WinZ", "CtrlAltN")]
    public void TheNameInTheFileGivesTheShortcut(string? name, string expected)
    {
        Assert.Equal(expected, HotkeyChoice.Find(name).Id);
    }

    [Fact]
    public void EveryShortcutNeedsAModifierAndTheKeysAreDifferent()
    {
        Assert.All(HotkeyChoice.All, h => Assert.NotEqual(0u, h.Modifiers & (HotkeyChoice.Control | HotkeyChoice.Alt | HotkeyChoice.Win)));
        Assert.Equal(HotkeyChoice.All.Count, HotkeyChoice.All.Select(h => h.Modifiers + ":" + h.Vk).Distinct().Count());
        Assert.Equal(HotkeyChoice.All.Count, HotkeyChoice.All.Select(h => h.Id).Distinct().Count());
    }

    [Theory]
    [InlineData("", true)]            // nothing in the file: on, like the PowerShell version
    [InlineData("Hotkey=1", true)]
    [InlineData("Hotkey=0", false)]
    [InlineData("Hotkey=", true)]     // anything but 0 is on there too
    [InlineData("Hotkey=yes", true)]
    public void TheShortcutIsOnUnlessTheFileSaysZero(string line, bool on)
    {
        var config = new ConfigFile("unused.txt");
        config.Parse(line);
        Assert.Equal(on, HotkeyChoice.IsOn(config));
    }
}

public class CumulTests
{
    [Fact]
    public void WhenTheSwitchIsOffNothingNewIsAddedButWhatWasRecordedStays()
    {
        string dir = Path.Combine(Path.GetTempPath(), "zw-cumul-" + Guid.NewGuid().ToString("N"));
        var totals = new AppTotals(dir);
        DateTime day = new(2026, 12, 20);
        Assert.True(totals.Recording);   // on at first

        totals.Add(day, false, "Steam", 1000, 200);
        Assert.Equal(1, totals.Count);

        totals.Recording = false;
        totals.Add(day, false, "Steam", 5000, 5000);
        totals.Add(day, false, "Chrome", 100, 100);
        totals.Add(day, true, "Windows Update", 100, 100);
        Assert.Equal(1, totals.Count);

        totals.Recording = true;
        totals.Add(day, false, "Chrome", 100, 100);
        Assert.Equal(2, totals.Count);
    }
}
