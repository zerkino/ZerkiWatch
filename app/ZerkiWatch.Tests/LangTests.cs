using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;
using ZerkiWatch.Core.Localization;

namespace ZerkiWatch.Tests;

public class LangTests
{
    private static string Placeholders(string s) =>
        string.Concat(Regex.Matches(s, @"\{\d\}").Select(m => m.Value).OrderBy(x => x, StringComparer.Ordinal));

    [Fact]
    public void TheSixLanguagesAreEmbedded()
    {
        LangDb db = LangDb.LoadEmbedded();
        Assert.Equal(new[] { "de", "en", "es", "fr", "it", "pt" }, db.Codes.ToArray());
        Assert.Equal("Français", db.NameOf("fr"));
    }

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    [InlineData("es")]
    [InlineData("it")]
    [InlineData("pt")]
    public void EveryLanguageHasTheKeysAndPlaceholdersOfFrench(string code)
    {
        LangDb db = LangDb.LoadEmbedded();
        Assert.True(db.KeysOf("fr").Count > 250);
        foreach (string key in db.KeysOf("fr"))
        {
            string? other = db.Raw(code, key);
            Assert.True(other != null, code + ": missing key " + key);
            Assert.Equal(Placeholders(db.Raw("fr", key)!), Placeholders(other!));
        }
    }

    [Fact]
    public void UnescapeHandlesNewlineUnicodeAndLoneBackslash()
    {
        Assert.Equal("a\nb\u00e9\\x", LangDb.Unescape("a\\nb\\u00e9\\x"));
        Assert.Equal("plain", LangDb.Unescape("plain"));
        Assert.Equal("end\\", LangDb.Unescape("end\\"));
    }

    [Fact]
    public void SelectFallsBackToTheWindowsLanguageThenEnglish()
    {
        LangDb db = LangDb.LoadEmbedded();
        db.Select("fr");
        Assert.Equal("fr", db.Code);
        db.Select("zz", CultureInfo.GetCultureInfo("de-DE"));
        Assert.Equal("de", db.Code);
        db.Select(null, CultureInfo.GetCultureInfo("ja-JP"));
        Assert.Equal("en", db.Code);
    }

    [Fact]
    public void TextsAreFilledInAndUnknownKeysReturnTheKey()
    {
        LangDb db = LangDb.LoadEmbedded();
        db.Select("fr");
        Assert.Equal("8 cœurs logiques", db.Tf("ui.cores", 8));
        Assert.Equal("INTERNET ACTIF", db.T("ui.on"));
        Assert.Equal("no.such.key", db.T("no.such.key"));
        db.Select("en");
        Assert.NotEqual("ui.on", db.T("ui.on"));
    }

    [Fact]
    public void AFileWithoutHeaderUsesItsFileNameAndOverridesTheEmbeddedText()
    {
        LangDb db = LangDb.LoadEmbedded();
        db.AddText("# comment\nui.on=CONNECTED\nnew.key=Hello \\u00e9\n", "en");
        db.Select("en");
        Assert.Equal("CONNECTED", db.T("ui.on"));
        Assert.Equal("Hello é", db.T("new.key"));
    }
}
