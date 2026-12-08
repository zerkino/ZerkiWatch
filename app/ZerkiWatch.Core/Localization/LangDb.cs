using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace ZerkiWatch.Core.Localization;

/// <summary>
/// Texts of the application in several languages (same files and same format as the PowerShell version: lang\xx.txt, "key=text",
/// {0} {1} = values, \n = line break, \uXXXX = character). The files of the repository are embedded in the assembly;
/// a file xx.txt dropped in "lang" next to the program or in %APPDATA%\ZerkiWatch\lang is added on top.
/// </summary>
public sealed class LangDb
{
    private static readonly Regex SectionLine = new(@"^\[([A-Za-z\-]{2,10})\]$", RegexOptions.Compiled);

    private readonly Dictionary<string, Dictionary<string, string>> _db = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Active language code (lower case), for example "fr".</summary>
    public string Code { get; private set; } = "en";

    /// <summary>Culture matching the active language (number and date formats).</summary>
    public CultureInfo Culture { get; private set; } = CultureInfo.InvariantCulture;

    public IReadOnlyCollection<string> Codes => _db.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();

    public bool Has(string code) => _db.ContainsKey(code);

    /// <summary>Name of a language in itself ("Français"), or its code when unknown.</summary>
    public string NameOf(string code) => _db.TryGetValue(code, out var d) && d.TryGetValue("lang.name", out var n) ? n : code;

    public IReadOnlyCollection<string> KeysOf(string code) => _db.TryGetValue(code, out var d) ? d.Keys.ToList() : new List<string>();

    public string? Raw(string code, string key) => _db.TryGetValue(code, out var d) && d.TryGetValue(key, out var v) ? v : null;

    /// <summary>"\n" becomes a line break and "\uXXXX" a character; any other backslash stays as it is.</summary>
    public static string Unescape(string s)
    {
        if (s.IndexOf('\\') < 0) return s;
        var sb = new StringBuilder(s.Length);
        int n = s.Length;
        int i = 0;
        while (i < n)
        {
            char c = s[i];
            if (c == '\\' && i + 1 < n)
            {
                char d = s[i + 1];
                if (d == 'n') { sb.Append('\n'); i += 2; continue; }
                if (d == 'u' && i + 5 < n && int.TryParse(s.AsSpan(i + 2, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int v))
                {
                    sb.Append((char)v);
                    i += 6;
                    continue;
                }
            }
            sb.Append(c);
            i++;
        }
        return sb.ToString();
    }

    /// <summary>Adds the lines of a language text. <paramref name="defaultCode"/> is used until a [xx] line is met (file without header).</summary>
    public void AddText(string text, string defaultCode = "")
    {
        string code = defaultCode.ToLowerInvariant();
        foreach (string line in text.Split('\n'))
        {
            string t = line.Trim();
            if (t.Length < 2) continue;
            if (t[0] == '#') continue;
            if (t[0] == '[')
            {
                Match m = SectionLine.Match(t);
                if (m.Success)
                {
                    code = m.Groups[1].Value.ToLowerInvariant();
                    if (!_db.ContainsKey(code)) _db[code] = new Dictionary<string, string>(StringComparer.Ordinal);
                    continue;
                }
            }
            int i = t.IndexOf('=');
            if (i < 1 || code.Length == 0) continue;
            if (!_db.TryGetValue(code, out var d)) { d = new Dictionary<string, string>(StringComparer.Ordinal); _db[code] = d; }
            d[t.Substring(0, i).Trim()] = Unescape(t.Substring(i + 1));
        }
    }

    /// <summary>Loads every embedded language file (resource names "lang.xx.txt" = repository files, "strings.xx.txt" = texts of the C# version).</summary>
    public static LangDb LoadEmbedded(Assembly? assembly = null)
    {
        assembly ??= typeof(LangDb).Assembly;
        var db = new LangDb();
        string[] names = assembly.GetManifestResourceNames();
        foreach (string prefix in new[] { "lang.", "strings." })
        {
            foreach (string res in names.Where(n => n.StartsWith(prefix, StringComparison.Ordinal) && n.EndsWith(".txt", StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal))
            {
                using Stream? s = assembly.GetManifestResourceStream(res);
                if (s == null) continue;
                using var rd = new StreamReader(s, Encoding.UTF8);
                string code = res.Substring(prefix.Length, res.Length - prefix.Length - 4);
                db.AddText(rd.ReadToEnd(), code);
            }
        }
        return db;
    }

    /// <summary>Adds the *.txt files of a folder (optional, ignored when it does not exist).</summary>
    public void AddDirectory(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return;
            foreach (string f in Directory.GetFiles(dir, "*.txt"))
            {
                try { AddText(File.ReadAllText(f, Encoding.UTF8), Path.GetFileNameWithoutExtension(f)); } catch { }
            }
        }
        catch { }
    }

    /// <summary>Chooses the language: the wanted code if it exists, else the Windows language, else English.</summary>
    public void Select(string? wanted, CultureInfo? windows = null)
    {
        string code = "en";
        if (!string.IsNullOrWhiteSpace(wanted) && _db.ContainsKey(wanted.Trim())) code = wanted.Trim().ToLowerInvariant();
        else
        {
            windows ??= CultureInfo.CurrentUICulture;
            foreach (string cand in new[] { windows.Name.ToLowerInvariant(), windows.TwoLetterISOLanguageName.ToLowerInvariant() })
            {
                if (_db.ContainsKey(cand)) { code = cand; break; }
            }
        }
        if (!_db.ContainsKey(code)) code = _db.ContainsKey("fr") ? "fr" : (_db.Keys.FirstOrDefault() ?? "en");
        Code = code;
        try { Culture = new CultureInfo(code); } catch { Culture = CultureInfo.InvariantCulture; }
    }

    /// <summary>The text for a key: active language, then English, then French, then the key itself.</summary>
    public string T(string key)
    {
        foreach (string c in new[] { Code, "en", "fr" })
        {
            if (_db.TryGetValue(c, out var d) && d.TryGetValue(key, out var v)) return v;
        }
        return key;
    }

    /// <summary>Same with {0} {1} values (never throws: a bad format returns the text as it is).</summary>
    public string Tf(string key, params object?[] args)
    {
        string t = T(key);
        try { return string.Format(Culture, t, args); } catch (FormatException) { return t; }
    }
}

/// <summary>Application-wide access to the texts: <c>Lang.T("ui.apps")</c>.</summary>
public static class Lang
{
    private static LangDb? _db;

    public static LangDb Db => _db ??= Create();

    private static LangDb Create()
    {
        LangDb db = LangDb.LoadEmbedded();
        try { db.AddDirectory(Path.Combine(AppContext.BaseDirectory, "lang")); } catch { }
        db.AddDirectory(Path.Combine(AppInfo.ConfigDir, "lang"));
        db.Select(null);
        return db;
    }

    public static string Code => Db.Code;

    public static CultureInfo Culture => Db.Culture;

    public static void Select(string? code) => Db.Select(code);

    public static string T(string key) => Db.T(key);

    public static string Tf(string key, params object?[] args) => Db.Tf(key, args);
}
