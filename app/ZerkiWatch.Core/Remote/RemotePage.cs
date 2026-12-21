using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using ZerkiWatch.Core.Localization;

namespace ZerkiWatch.Core.Remote;

/// <summary>The web page of the iPhone remote, its icons and its manifest (embedded in the program: nothing to install next to it).</summary>
public static class RemotePage
{
    private static string? _template;

    /// <summary>A file of the Remote\Assets folder ("page.html", "icon-180.png"...).</summary>
    public static byte[] Asset(string name)
    {
        Assembly assembly = typeof(RemotePage).Assembly;
        using Stream? s = assembly.GetManifestResourceStream("remote." + name);
        if (s == null) throw new FileNotFoundException("embedded file not found: remote." + name);
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    /// <summary>
    /// The page in the language of the program: every text of the page is a key "p.*" of the language files; the keys are given to the page
    /// as a table (English and French fill what a language does not have yet).
    /// </summary>
    public static string Html(LangDb db)
    {
        _template ??= Encoding.UTF8.GetString(Asset("page.html")).TrimStart('\uFEFF');
        return _template
            .Replace("__LANG__", WebUtility.HtmlEncode(db.Code))
            .Replace("/*LANGJSON*/{}", LanguageJson(db));
    }

    /// <summary>The texts of the page as a JSON object, safe to put inside a script (no "&lt;" and no "&amp;" survive).</summary>
    public static string LanguageJson(LangDb db)
    {
        var map = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string code in new[] { "fr", "en", db.Code })
        {
            foreach (string key in db.KeysOf(code))
            {
                if (!key.StartsWith("p.", StringComparison.Ordinal)) continue;
                string? value = db.Raw(code, key);
                if (value != null) map[key] = value;
            }
        }
        map["p.lang"] = db.Code;
        return JsonSerializer.Serialize(map);
    }
}
