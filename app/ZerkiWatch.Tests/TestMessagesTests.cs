using Xunit;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Modes;

namespace ZerkiWatch.Tests;

public class TestMessagesTests
{
    [Theory]
    // local, internet reachable, box answers  ->  net line, net tone, box line, box tone, message, message tone
    [InlineData(true, true, true, "ui.accessible_bang", Tone.Warn, "ui.box_ok", Tone.Good, "ui.warn_still", Tone.Warn)]
    [InlineData(true, true, false, "ui.accessible_bang", Tone.Warn, "ui.box_noping", Tone.Muted, "ui.warn_still", Tone.Warn)]
    [InlineData(true, false, true, "ui.blocked", Tone.Good, "ui.box_ok", Tone.Good, "ui.all_ok", Tone.Good)]
    [InlineData(true, false, false, "ui.blocked", Tone.Good, "ui.box_noping", Tone.Muted, "ui.blocked_nobox", Tone.Muted)]
    [InlineData(false, true, true, "ui.accessible", Tone.Good, "ui.box_ok", Tone.Good, "ui.all_ok", Tone.Good)]
    [InlineData(false, true, false, "ui.accessible", Tone.Good, "ui.box_noping", Tone.Muted, "ui.all_ok", Tone.Good)]
    [InlineData(false, false, true, "ui.unreachable", Tone.Warn, "ui.box_ok", Tone.Good, "ui.no_internet", Tone.Warn)]
    [InlineData(false, false, false, "ui.unreachable", Tone.Warn, "ui.box_noping", Tone.Muted, "ui.no_internet", Tone.Warn)]
    public void MirrorsTheMessagesOfThePowerShellVersion(bool local, bool net, bool box, string netKey, Tone netTone, string boxKey, Tone boxTone, string msgKey, Tone msgTone)
    {
        TestLines t = TestMessages.From(local, net, box);
        Assert.Equal(netKey, t.InternetKey);
        Assert.Equal(netTone, t.InternetTone);
        Assert.Equal(boxKey, t.BoxKey);
        Assert.Equal(boxTone, t.BoxTone);
        Assert.Equal(msgKey, t.MessageKey);
        Assert.Equal(msgTone, t.MessageTone);
    }

    [Fact]
    public void EveryKeyExistsInTheSixLanguages()
    {
        LangDb db = LangDb.LoadEmbedded();
        var keys = new HashSet<string>();
        foreach (bool local in new[] { true, false })
        foreach (bool net in new[] { true, false })
        foreach (bool box in new[] { true, false })
        {
            TestLines t = TestMessages.From(local, net, box);
            keys.Add(t.InternetKey);
            keys.Add(t.BoxKey);
            keys.Add(t.MessageKey);
        }
        foreach (string code in db.Codes)
        foreach (string key in keys)
            Assert.True(db.Raw(code, key) != null, code + ": missing key " + key);
    }
}
