using System.Text;
using Xunit;
using ZerkiWatch.Core.Config;

namespace ZerkiWatch.Tests;

public class ConfigFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zw-cfg-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    [Fact]
    public void ParsesKeyValueLinesAndIgnoresJunk()
    {
        var c = new ConfigFile("x");
        c.Parse("Lang=fr\r\n# comment without equal\r\n\r\n=novalue\r\nTheme = dark \r\nBar=1\nEmpty=\n");
        Assert.Equal("fr", c.Get("Lang"));
        Assert.Equal("dark", c.Get("Theme"));
        Assert.Equal("1", c.Get("Bar"));
        Assert.True(c.Has("Empty"));
        Assert.Equal("", c.Get("Empty", "x"));
        Assert.Equal(4, c.Count);
    }

    [Fact]
    public void TypedGettersUseTheFallbackWhenMissingOrInvalid()
    {
        var c = new ConfigFile("x");
        c.Parse("On=1\nOff=0\nNum=42\nBad=abc\nBig=999");
        Assert.True(c.GetBool("On", false));
        Assert.False(c.GetBool("Off", true));
        Assert.True(c.GetBool("Missing", true));
        Assert.Equal(42, c.GetInt("Num", 7));
        Assert.Equal(7, c.GetInt("Bad", 7));
        Assert.Equal(7, c.GetInt("Missing", 7));
        Assert.Equal(100, c.GetInt("Big", 7, 0, 100));
    }

    [Fact]
    public void SaveThenLoadKeepsUnknownKeysAndTheirOrder()
    {
        string path = Path.Combine(_dir, "sub", "config.txt");
        var c = new ConfigFile(path);
        c.Set("Lang", "de");
        c.Set("SomethingFromTheOtherVersion", "keep me");
        c.SetBool("Bar", true);
        c.Set("Lang", "it");   // changing a value keeps its place
        Assert.True(c.Save());

        ConfigFile back = ConfigFile.Load(path);
        Assert.Equal("it", back.Get("Lang"));
        Assert.Equal("keep me", back.Get("SomethingFromTheOtherVersion"));
        Assert.True(back.GetBool("Bar", false));
        Assert.Equal("Lang=it\r\nSomethingFromTheOtherVersion=keep me\r\nBar=1\r\n", back.ToText());
    }

    [Fact]
    public void FileIsUtf8WithoutBomAndCrLf()
    {
        string path = Path.Combine(_dir, "config.txt");
        var c = new ConfigFile(path);
        c.Set("Name", "Zerki é");
        Assert.True(c.Save());
        byte[] bytes = File.ReadAllBytes(path);
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        Assert.Equal("Name=Zerki é\r\n", Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public void RemoveForgetsTheKey()
    {
        var c = new ConfigFile("x");
        c.Set("A", "1");
        c.Set("B", "2");
        c.Remove("A");
        Assert.False(c.Has("A"));
        Assert.Equal("B=2\r\n", c.ToText());
    }

    [Fact]
    public void MissingOrUnreadableFileGivesAnEmptyConfig()
    {
        Assert.Equal(0, ConfigFile.Load(Path.Combine(_dir, "nothing.txt")).Count);
        Assert.Equal("", new ConfigFile("x").ToText());
    }

    [Fact]
    public void SaveReturnsFalseInsteadOfThrowing()
    {
        Directory.CreateDirectory(_dir);
        // a folder where the file should be: cannot be written
        string path = Path.Combine(_dir, "config.txt");
        Directory.CreateDirectory(path);
        var c = new ConfigFile(path);
        c.Set("A", "1");
        Assert.False(c.Save());
    }
}
