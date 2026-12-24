using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace ZerkiWatch.Core.Update;

/// <summary>
/// A version number as it is written on GitHub or in the program: "v8.0.0", "8.0.0-preview.1", "6.1"...
/// Up to four numbers, then an optional label after a dash. A version with a label comes BEFORE the same numbers without label
/// (8.0.0-preview.1 is older than 8.0.0), like everywhere else.
/// </summary>
public sealed class AppVersion : IComparable<AppVersion>
{
    private readonly int[] _numbers;
    private readonly string[] _label;

    private AppVersion(string text, int[] numbers, string[] label)
    {
        Text = text;
        _numbers = numbers;
        _label = label;
    }

    /// <summary>The version as written, without the leading "v" and without what a build adds after "+".</summary>
    public string Text { get; }

    /// <summary>True for "8.0.0-preview.1" (a version that is not final).</summary>
    public bool IsPreRelease => _label.Length > 0;

    public static bool TryParse(string? text, [NotNullWhen(true)] out AppVersion? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string s = text.Trim();
        if (s[0] == 'v' || s[0] == 'V') s = s.Substring(1);
        int plus = s.IndexOf('+');
        if (plus >= 0) s = s.Substring(0, plus);
        string label = "";
        int dash = s.IndexOf('-');
        if (dash >= 0)
        {
            label = s.Substring(dash + 1);
            s = s.Substring(0, dash);
            if (label.Length == 0) return false;   // "8.0.0-" is no version
        }

        string[] parts = s.Split('.');
        if (parts.Length < 1 || parts.Length > 4) return false;
        var numbers = new int[4];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n > 1_000_000) return false;
            numbers[i] = n;
        }

        string[] ids = label.Length == 0 ? Array.Empty<string>() : label.Split('.');
        foreach (string id in ids)
        {
            if (id.Length == 0) return false;
        }

        version = new AppVersion(label.Length == 0 ? s : s + "-" + label, numbers, ids);
        return true;
    }

    public int CompareTo(AppVersion? other)
    {
        if (other is null) return 1;
        for (int i = 0; i < 4; i++)
        {
            int c = _numbers[i].CompareTo(other._numbers[i]);
            if (c != 0) return c;
        }

        // same numbers: the one without label is the final version, it comes last
        if (_label.Length == 0 && other._label.Length == 0) return 0;
        if (_label.Length == 0) return 1;
        if (other._label.Length == 0) return -1;

        int common = Math.Min(_label.Length, other._label.Length);
        for (int i = 0; i < common; i++)
        {
            string a = _label[i];
            string b = other._label[i];
            bool aNumber = IsNumber(a);
            bool bNumber = IsNumber(b);
            int c;
            if (aNumber && bNumber) c = CompareNumbers(a, b);
            else if (aNumber) c = -1;   // preview.1 comes before preview.beta
            else if (bNumber) c = 1;
            else c = string.CompareOrdinal(a, b);
            if (c != 0) return c;
        }
        return _label.Length.CompareTo(other._label.Length);
    }

    private static bool IsNumber(string s)
    {
        foreach (char c in s)
        {
            if (c < '0' || c > '9') return false;
        }
        return s.Length > 0;
    }

    /// <summary>Numbers of any length (no overflow): without the leading zeros, the longer one is the bigger.</summary>
    private static int CompareNumbers(string a, string b)
    {
        string x = a.TrimStart('0');
        string y = b.TrimStart('0');
        if (x.Length != y.Length) return x.Length.CompareTo(y.Length);
        return string.CompareOrdinal(x, y);
    }

    public override string ToString() => Text;
}

/// <summary>What GitHub says: the newest version that this one may be updated to ("" when GitHub has no release at all), its page, and whether it is newer than the program.</summary>
public sealed record UpdateInfo(string Tag, string Url, bool Newer);

/// <summary>
/// "Is there a newer version?" Reads the list of the releases of the project on GitHub. Nothing is downloaded or installed: the person is only shown the page of the release.
/// A program that is a stable version only hears about stable releases; a program that is itself a preview also hears about newer previews.
/// </summary>
public static class UpdateCheck
{
    public const string ReleasesPage = "https://github.com/zerkino/ZerkiWatch/releases";
    public const string ProjectPage = "https://github.com/zerkino/ZerkiWatch";
    public const string ReleasesApi = "https://api.github.com/repos/zerkino/ZerkiWatch/releases?per_page=10";

    /// <summary>
    /// Reads the answer of GitHub: the list of the releases, or one release. Null when the text is not what GitHub sends for a release
    /// (an error message such as "API rate limit exceeded", a broken text) or when <paramref name="current"/> is not a version.
    /// </summary>
    public static UpdateInfo? Parse(string json, string current)
    {
        if (!AppVersion.TryParse(current, out AppVersion? mine)) return null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            AppVersion? best = null;
            string bestUrl = ReleasesPage;
            bool previews = mine.IsPreRelease;
            if (root.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in root.EnumerateArray()) Consider(item, previews, ref best, ref bestUrl);
            }
            else if (root.ValueKind == JsonValueKind.Object)
            {
                // one release (the "latest" address); an object without tag_name is an error message
                if (!root.TryGetProperty("tag_name", out _)) return null;
                Consider(root, previews, ref best, ref bestUrl);
            }
            else
            {
                return null;
            }

            if (best == null) return new UpdateInfo("", ReleasesPage, false);
            return new UpdateInfo(best.Text, bestUrl, best.CompareTo(mine) > 0);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void Consider(JsonElement release, bool previews, ref AppVersion? best, ref string bestUrl)
    {
        if (release.ValueKind != JsonValueKind.Object) return;
        if (Flag(release, "draft")) return;
        if (Flag(release, "prerelease") && !previews) return;
        if (!release.TryGetProperty("tag_name", out JsonElement tag) || tag.ValueKind != JsonValueKind.String) return;
        if (!AppVersion.TryParse(tag.GetString(), out AppVersion? version)) return;
        if (best != null && version.CompareTo(best) <= 0) return;
        best = version;
        bestUrl = PageOf(release);
    }

    private static bool Flag(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.True;

    /// <summary>Only an address of github.com is ever opened (whatever the answer says).</summary>
    private static string PageOf(JsonElement release)
    {
        if (release.TryGetProperty("html_url", out JsonElement url) && url.ValueKind == JsonValueKind.String)
        {
            string? text = url.GetString();
            if (text != null && text.StartsWith("https://github.com/", StringComparison.Ordinal)) return text;
        }
        return ReleasesPage;
    }

    /// <summary>
    /// Asks GitHub. Null when there is no answer (offline, too slow, refused...). <paramref name="handler"/> and <paramref name="url"/> are for the tests.
    /// </summary>
    public static async Task<UpdateInfo?> CheckAsync(string current, HttpMessageHandler? handler = null, string? url = null, TimeSpan? timeout = null, CancellationToken cancel = default)
    {
        // a handler given by a test stays the test's: only the one made here is disposed
        SocketsHttpHandler? made = handler == null
            ? new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, ConnectTimeout = TimeSpan.FromSeconds(6) }
            : null;
        try
        {
            using var client = new HttpClient(handler ?? made!, disposeHandler: false) { Timeout = timeout ?? TimeSpan.FromSeconds(8) };
            client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ZerkiWatch", AppInfo.Version));
            client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            using HttpResponseMessage response = await client.GetAsync(url ?? ReleasesApi, cancel).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            string json = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
            return Parse(json, current);
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            made?.Dispose();
        }
    }
}
