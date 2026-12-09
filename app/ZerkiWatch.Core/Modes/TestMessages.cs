namespace ZerkiWatch.Core.Modes;

public enum Tone { Muted, Good, Warn, Bad }

/// <summary>The three lines under the switch, from the mode and the two tests (port of Apply-TestResults).</summary>
public sealed record TestLines(string InternetKey, Tone InternetTone, string BoxKey, Tone BoxTone, string MessageKey, Tone MessageTone);

public static class TestMessages
{
    public static TestLines From(bool local, bool internetReachable, bool boxAnswers)
    {
        string netKey;
        Tone netTone;
        if (local)
        {
            if (internetReachable) { netKey = "ui.accessible_bang"; netTone = Tone.Warn; }
            else { netKey = "ui.blocked"; netTone = Tone.Good; }
        }
        else
        {
            if (internetReachable) { netKey = "ui.accessible"; netTone = Tone.Good; }
            else { netKey = "ui.unreachable"; netTone = Tone.Warn; }
        }
        string boxKey = boxAnswers ? "ui.box_ok" : "ui.box_noping";
        Tone boxTone = boxAnswers ? Tone.Good : Tone.Muted;

        string msgKey;
        Tone msgTone;
        if (local && internetReachable) { msgKey = "ui.warn_still"; msgTone = Tone.Warn; }
        else if (local && !boxAnswers) { msgKey = "ui.blocked_nobox"; msgTone = Tone.Muted; }
        else if (!local && !internetReachable) { msgKey = "ui.no_internet"; msgTone = Tone.Warn; }
        else { msgKey = "ui.all_ok"; msgTone = Tone.Good; }
        return new TestLines(netKey, netTone, boxKey, boxTone, msgKey, msgTone);
    }
}
