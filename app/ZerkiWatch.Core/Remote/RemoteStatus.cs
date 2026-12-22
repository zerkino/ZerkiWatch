using System.Globalization;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Modes;

namespace ZerkiWatch.Core.Remote;

/// <summary>The line at the top of the iPhone tab: how the remote is doing (color, words) and, when there is something to add, what went wrong or what to do.</summary>
public sealed record RemoteStatus(Tone Tone, string Text, string? Detail);

public static class RemoteStatusText
{
    /// <summary>Words for the state of the remote. <paramref name="wanted"/> is the switch: off means the person turned the remote off; on with a remote that is not running yet means it is about to start.</summary>
    public static RemoteStatus Describe(
        bool wanted,
        RemoteState state,
        string? url,
        string? errorKey,
        object?[] errorArgs,
        string? errorText,
        string? warningKey,
        LangDb lang)
    {
        if (!wanted) return new RemoteStatus(Tone.Muted, lang.T("rem.st_off"), lang.T("rem.off_hint"));
        switch (state)
        {
            case RemoteState.Off:   // wanted, and the start is just about to begin
            case RemoteState.Starting:
                return new RemoteStatus(Tone.Warn, lang.T("rem.st_starting"), null);
            case RemoteState.Failed:
                string why = errorKey != null ? lang.Tf(errorKey, errorArgs) : (errorText ?? "");
                return new RemoteStatus(Tone.Bad, lang.T("rem.st_failed"), why.Length > 0 ? why : null);
            default:
                string? warning = warningKey != null ? lang.Tf("rem.warning", Capital(lang.T(warningKey), lang.Culture)) : null;
                if (url == null) return new RemoteStatus(Tone.Warn, lang.T("rem.st_noaddr"), lang.T("rem.noaddr_hint"));
                return new RemoteStatus(warning != null ? Tone.Warn : Tone.Good, lang.T("rem.st_on"), warning);
        }
    }

    private static string Capital(string text, CultureInfo culture)
    {
        if (text.Length == 0) return text;
        return char.ToUpper(text[0], culture) + text.Substring(1);
    }
}
