using System.Security.Cryptography;
using System.Text;
using Xunit;
using ZerkiWatch.Core.Localization;
using ZerkiWatch.Core.Modes;
using ZerkiWatch.Core.Remote;

namespace ZerkiWatch.Tests;

public class QrCodeTests
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~:/#=?&%";

    /// <summary>A text of n bytes that uses many different characters (the same one is made by the reference program that the expected values come from).</summary>
    private static string Sample(int n) => new string(Enumerable.Range(0, n).Select(i => Alphabet[(i * 7 + 3) % Alphabet.Length]).ToArray());

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(text))).ToLowerInvariant();

    [Fact]
    public void ZerkiWatchGivesTheExpectedVersionOneCode()
    {
        QrMatrix? code = QrCode.Encode("ZerkiWatch");
        Assert.NotNull(code);
        Assert.Equal(1, code!.Version);
        Assert.Equal(3, code.Mask);
        string expected = string.Join("\n", new[]
        {
            "#######.##..#.#######",
            "#.....#..#..#.#.....#",
            "#.###.#.#.#.#.#.###.#",
            "#.###.#.#..#..#.###.#",
            "#.###.#.###...#.###.#",
            "#.....#.......#.....#",
            "#######.#.#.#.#######",
            ".........##..........",
            "####..#.#.#..#..###.#",
            ".#.###.#.##.##..###.#",
            ".######..##.#.##...##",
            "##.#.#.#..#.#..###.##",
            "#...####..##..##.#..#",
            "........#.....#.##.##",
            "#######..#....###.#..",
            "#.....#...####..###.#",
            "#.###.#....#...#.##..",
            "#.###.#.##...####.##.",
            "#.###.#.##.#.....#...",
            "#.....#.##.##.##....#",
            "#######.#.####....#..",
        });
        Assert.Equal(expected, code.ToText());
    }

    // Expected values: made by a separate program (same method written again) whose codes were read back by an independent reader (ZXing), 580 codes, none wrong.
    [Theory]
    [InlineData(0, 1, 0, "c1c2eeec4196e74291c989282047b827cfbdb25b9b44f6e8b32f26b18dc63155")]
    [InlineData(1, 1, 0, "64c070b8e613e2298df7b48663ce40aface9b97a54b680504fc6c3c1bf631cac")]
    [InlineData(17, 1, 3, "6b98cf92a78a8b9fbaf87d54a1d6bdec72095d775cbd8ec4b98174448c64ce60")]
    [InlineData(18, 2, 7, "c54bb3a9233c40ea2ebca9ecc4a399e20a8f2b9b163c56c0cc2983ce5df38dc2")]
    [InlineData(32, 2, 3, "12ce288539c147029ce8dd6066cd08217299eb7b9e3bad4204784f80b4bf6981")]
    [InlineData(33, 3, 2, "0f3b08c7264eb88aacd6effef4e90a3562cfee275a820012f6fae3444a1ba550")]
    [InlineData(53, 3, 5, "90f3a4890558871e7a0e4b5f1a567314e0c4b3afe4b88a27648203e17d3f65af")]
    [InlineData(54, 4, 2, "b1812d8736b3fae190fbf18a0065623a7f45ef8e710c000d1c8062867580ef7f")]
    [InlineData(78, 4, 5, "952fa849f2c44d7f5ff4d687e49a55a5240ab5f3bde48862d7ec96c2858db79f")]
    [InlineData(79, 5, 2, "ac71e5442b410673ccd0df4d3e6df7d9fb002d719611b97e6360375105c2fb6c")]
    [InlineData(106, 5, 3, "b22de6ede6c38751bffbea1f0db81301f4a12d94334d701339b1759a0c8326b7")]
    public void CodesOfEveryVersionAreTheExpectedOnes(int length, int version, int mask, string hash)
    {
        QrMatrix? code = QrCode.Encode(Sample(length));
        Assert.NotNull(code);
        Assert.Equal(version, code!.Version);
        Assert.Equal(mask, code.Mask);
        Assert.True(hash == Hash(code.ToText()), "version " + code.Version + ", mask " + code.Mask + "\n" + code.ToText());
    }

    [Theory]
    [InlineData("https://192.168.1.20:8765/#pin=123456", 3, 3, "084dc800661d1501bc2f0f1b3ca3b688151127301162b6e842bb13b132da3f53")]
    [InlineData("https://10.0.0.5:8765/ca.cer", 2, 3, "af972cbb7e1a8f2b40addb586a39ca9e33b8063a96135d5c39713281dbaafe4a")]
    public void TheAddressesOfTheRemoteGiveTheExpectedCodes(string text, int version, int mask, string hash)
    {
        QrMatrix? code = QrCode.Encode(text);
        Assert.NotNull(code);
        Assert.Equal(version, code!.Version);
        Assert.Equal(mask, code.Mask);
        Assert.True(hash == Hash(code.ToText()), code.ToText());
    }

    [Fact]
    public void ATextThatIsTooLongGivesNothing()
    {
        Assert.NotNull(QrCode.Encode(Sample(QrCode.MaxBytes)));
        Assert.Null(QrCode.Encode(Sample(QrCode.MaxBytes + 1)));
        Assert.Null(QrCode.Encode(new string('é', 54)));   // 108 bytes once written in UTF-8
        Assert.NotNull(QrCode.Encode(new string('é', 53)));   // 106 bytes
    }

    [Theory]
    [InlineData(17, 21)]
    [InlineData(32, 25)]
    [InlineData(53, 29)]
    [InlineData(78, 33)]
    [InlineData(106, 37)]
    public void TheSideFollowsTheVersion(int length, int side)
    {
        QrMatrix code = QrCode.Encode(Sample(length))!;
        Assert.Equal(side, code.Size);
        string[] lines = code.ToText().Split('\n');
        Assert.Equal(side, lines.Length);
        Assert.All(lines, line => Assert.Equal(side, line.Length));
        Assert.All(lines, line => Assert.True(line.All(ch => ch == '#' || ch == '.')));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(30)]
    [InlineData(40)]
    [InlineData(70)]
    [InlineData(100)]
    public void TheFixedPatternsAreInPlace(int length)
    {
        QrMatrix code = QrCode.Encode(Sample(length))!;
        int n = code.Size;

        // the three big squares: dark frame, light ring, dark middle, and the light line around them
        foreach ((int row0, int col0) in new[] { (0, 0), (0, n - 7), (n - 7, 0) })
        {
            for (int r = 0; r < 7; r++)
            {
                for (int c = 0; c < 7; c++)
                {
                    bool frame = r == 0 || r == 6 || c == 0 || c == 6;
                    bool middle = r >= 2 && r <= 4 && c >= 2 && c <= 4;
                    Assert.Equal(frame || middle, code[row0 + r, col0 + c]);
                }
            }
        }
        for (int i = 0; i < 8; i++)
        {
            Assert.False(code[7, i]);
            Assert.False(code[i, 7]);
            Assert.False(code[7, n - 1 - i]);
            Assert.False(code[i, n - 8]);
            Assert.False(code[n - 8, i]);
            Assert.False(code[n - 1 - i, 7]);
        }

        // the dotted lines
        for (int i = 8; i < n - 8; i++)
        {
            Assert.Equal(i % 2 == 0, code[6, i]);
            Assert.Equal(i % 2 == 0, code[i, 6]);
        }

        // the lone dark module
        Assert.True(code[n - 8, 8]);

        // the small square (from version 2)
        if (code.Version >= 2)
        {
            int center = n - 7;
            for (int r = -2; r <= 2; r++)
            {
                for (int c = -2; c <= 2; c++)
                {
                    Assert.Equal(Math.Max(Math.Abs(r), Math.Abs(c)) != 1, code[center + r, center + c]);
                }
            }
        }
    }

    [Fact]
    public void OutsideTheCodeEverythingIsLight()
    {
        QrMatrix code = QrCode.Encode("ZerkiWatch")!;
        Assert.False(code[-1, 0]);
        Assert.False(code[0, -1]);
        Assert.False(code[code.Size, 0]);
        Assert.False(code[0, code.Size]);
        Assert.True(code[0, 0]);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(37)]
    [InlineData(70)]
    [InlineData(106)]
    public void TheRunsRebuildTheCodeExactly(int length)
    {
        QrMatrix code = QrCode.Encode(Sample(length))!;
        var seen = new bool[code.Size, code.Size];
        int modules = 0;
        int runs = 0;
        foreach ((int row, int column, int count) in code.Runs())
        {
            Assert.True(count >= 1);
            Assert.True(column + count <= code.Size);
            for (int i = 0; i < count; i++)
            {
                Assert.False(seen[row, column + i], "a module is in two runs");
                seen[row, column + i] = true;
            }
            modules += count;
            runs++;
        }
        int dark = 0;
        for (int r = 0; r < code.Size; r++)
        {
            for (int c = 0; c < code.Size; c++)
            {
                Assert.Equal(code[r, c], seen[r, c]);
                if (code[r, c]) dark++;
            }
        }
        Assert.Equal(dark, modules);
        Assert.True(runs < dark);   // neighbours are joined
    }

    [Fact]
    public void TheSameTextAlwaysGivesTheSameCodeAndAnotherTextAnotherCode()
    {
        string a = QrCode.Encode("https://192.168.1.20:8765/#pin=123456")!.ToText();
        string b = QrCode.Encode("https://192.168.1.20:8765/#pin=123456")!.ToText();
        string c = QrCode.Encode("https://192.168.1.20:8765/#pin=123457")!.ToText();
        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
    }

    // ---- a small reader, written here to check the code from the other side: format, text and Reed-Solomon

    private static bool IsFixed(int r, int c, int size, int version)
    {
        if (r <= 8 && c <= 8) return true;
        if (r <= 8 && c >= size - 8) return true;
        if (r >= size - 8 && c <= 8) return true;
        if (r == 6 || c == 6) return true;
        return version >= 2 && Math.Abs(r - (size - 7)) <= 2 && Math.Abs(c - (size - 7)) <= 2;
    }

    private static bool Flips(int mask, int r, int c) => mask switch
    {
        0 => (r + c) % 2 == 0,
        1 => r % 2 == 0,
        2 => c % 3 == 0,
        3 => (r + c) % 3 == 0,
        4 => (r / 2 + c / 3) % 2 == 0,
        5 => (r * c) % 2 + (r * c) % 3 == 0,
        6 => ((r * c) % 2 + (r * c) % 3) % 2 == 0,
        _ => (((r + c) % 2) + ((r * c) % 3)) % 2 == 0,
    };

    private static int FormatRemainder(int data5)
    {
        int rem = data5 << 10;
        for (int i = 14; i >= 10; i--)
        {
            if (((rem >> i) & 1) != 0) rem ^= 0x537 << (i - 10);
        }
        return rem;
    }

    private static int Bit(QrMatrix code, int r, int c) => code[r, c] ? 1 : 0;

    [Theory]
    [InlineData("ZerkiWatch")]
    [InlineData("https://192.168.1.20:8765/#pin=123456")]
    [InlineData("https://10.0.0.5:8765/ca.cer")]
    [InlineData("https://192.168.100.100:8765/#pin=%2B%21%40%2B%21%40")]
    [InlineData("0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ-._~:/#=?&%0123456789abcdefghijklmnopq")]
    public void ReadingTheCodeBackGivesTheTextWithAValidFormatAndCorrection(string text)
    {
        QrMatrix code = QrCode.Encode(text)!;
        int n = code.Size;

        // the format, read at both places
        int first = 0;
        for (int i = 0; i < 15; i++)
        {
            int b = i < 6 ? Bit(code, i, 8) : i == 6 ? Bit(code, 7, 8) : i == 7 ? Bit(code, 8, 8) : i == 8 ? Bit(code, 8, 7) : Bit(code, 8, 14 - i);
            first |= b << i;
        }
        int second = 0;
        for (int i = 0; i < 15; i++)
        {
            int b = i < 8 ? Bit(code, 8, n - 1 - i) : Bit(code, n - 15 + i, 8);
            second |= b << i;
        }
        Assert.Equal(first, second);
        int format = first ^ 0x5412;
        int data5 = format >> 10;
        Assert.Equal(1, data5 >> 3);   // level L
        Assert.Equal(code.Mask, data5 & 7);
        Assert.Equal(FormatRemainder(data5), format & 0x3FF);

        // the bits of the data, from the bottom right, two columns at a time
        var bits = new List<int>();
        bool up = true;
        for (int col = n - 1; col >= 1; col -= 2)
        {
            if (col == 6) col = 5;
            for (int k = 0; k < n; k++)
            {
                int r = up ? n - 1 - k : k;
                for (int dc = 0; dc < 2; dc++)
                {
                    int c = col - dc;
                    if (IsFixed(r, c, n, code.Version)) continue;
                    int v = Bit(code, r, c);
                    if (Flips(code.Mask, r, c)) v = 1 - v;
                    bits.Add(v);
                }
            }
            up = !up;
        }
        int[] totals = { 0, 26, 44, 70, 100, 134 };
        int[] corrections = { 0, 7, 10, 15, 20, 26 };
        int total = totals[code.Version];
        var words = new List<int>();
        for (int i = 0; i < total; i++)
        {
            int w = 0;
            for (int j = 0; j < 8; j++) w = (w << 1) | bits[i * 8 + j];
            words.Add(w);
        }

        // the text: mode 0100, length, bytes
        Assert.Equal(0x4, words[0] >> 4);
        int length = ((words[0] & 0xF) << 4) | (words[1] >> 4);
        var bytes = new byte[length];
        for (int i = 0; i < length; i++) bytes[i] = (byte)(((words[1 + i] & 0xF) << 4) | (words[2 + i] >> 4));
        Assert.Equal(text, Encoding.UTF8.GetString(bytes));

        // Reed-Solomon: the whole message (text and correction) has no remainder for a^0, a^1, ... a^(c-1)
        int[] exp = new int[512];
        int[] log = new int[256];
        int x = 1;
        for (int i = 0; i < 255; i++)
        {
            exp[i] = x;
            log[x] = i;
            x <<= 1;
            if ((x & 0x100) != 0) x ^= 0x11D;
        }
        for (int i = 255; i < 512; i++) exp[i] = exp[i - 255];
        for (int j = 0; j < corrections[code.Version]; j++)
        {
            int value = 0;
            foreach (int w in words)
            {
                value = (value == 0 ? 0 : exp[log[value] + j]) ^ w;
            }
            Assert.Equal(0, value);
        }
    }

    // ---- what the two codes of the tab say

    [Fact]
    public void ThePageLinkCarriesTheCodeAfterAHash()
    {
        string link = RemotePairing.PageLink("https://192.168.1.20:8765/", "123456", out bool inside);
        Assert.True(inside);
        Assert.Equal("https://192.168.1.20:8765/#pin=123456", link);
        Assert.Equal(3, QrCode.Encode(link)!.Version);
    }

    [Fact]
    public void SignsOfTheCodeAreWrittenTheWayTheAddressBarReadsThem()
    {
        string link = RemotePairing.PageLink("https://10.0.0.5:8765/", "a+b%c&d=e", out bool inside);
        Assert.True(inside);
        Assert.Equal("https://10.0.0.5:8765/#pin=a%2Bb%25c%26d%3De", link);
    }

    [Fact]
    public void ACodeThatDoesNotFitLeavesOnlyTheAddress()
    {
        string pin = new string('!', 64);   // each sign takes three characters once written for an address
        string link = RemotePairing.PageLink("https://192.168.100.100:8765/", pin, out bool inside);
        Assert.False(inside);
        Assert.Equal("https://192.168.100.100:8765/", link);
        Assert.NotNull(QrCode.Encode(link));
    }

    [Fact]
    public void TheCertificateLinkAddsTheFileName()
    {
        Assert.Equal("https://192.168.1.20:8765/ca.cer", RemotePairing.CertificateLink("https://192.168.1.20:8765/"));
        Assert.NotNull(QrCode.Encode(RemotePairing.CertificateLink("https://192.168.100.100:8765/")));
    }

    private static LangDb English()
    {
        LangDb db = LangDb.LoadEmbedded();
        db.Select("en");
        return db;
    }

    [Fact]
    public void TheStatusLineFollowsTheStateOfTheRemote()
    {
        LangDb db = English();
        object?[] none = Array.Empty<object?>();

        RemoteStatus off = RemoteStatusText.Describe(false, RemoteState.Off, null, null, none, null, null, db);
        Assert.Equal(Tone.Muted, off.Tone);
        Assert.Equal(db.T("rem.st_off"), off.Text);
        Assert.Equal(db.T("rem.off_hint"), off.Detail);

        // the switch is on but the remote is not running yet: it is about to start
        RemoteStatus pending = RemoteStatusText.Describe(true, RemoteState.Off, null, null, none, null, null, db);
        Assert.Equal(Tone.Warn, pending.Tone);
        Assert.Equal(db.T("rem.st_starting"), pending.Text);
        // the switch is off whatever the controller says
        Assert.Equal(Tone.Muted, RemoteStatusText.Describe(false, RemoteState.On, "https://10.0.0.5:8765/", null, none, null, null, db).Tone);

        RemoteStatus starting = RemoteStatusText.Describe(true, RemoteState.Starting, null, null, none, null, null, db);
        Assert.Equal(Tone.Warn, starting.Tone);
        Assert.Equal(db.T("rem.st_starting"), starting.Text);
        Assert.Null(starting.Detail);

        RemoteStatus on = RemoteStatusText.Describe(true, RemoteState.On, "https://10.0.0.5:8765/", null, none, null, null, db);
        Assert.Equal(Tone.Good, on.Tone);
        Assert.Equal(db.T("rem.st_on"), on.Text);
        Assert.Null(on.Detail);

        RemoteStatus noAddress = RemoteStatusText.Describe(true, RemoteState.On, null, null, none, null, null, db);
        Assert.Equal(Tone.Warn, noAddress.Tone);
        Assert.Equal(db.T("rem.st_noaddr"), noAddress.Text);
        Assert.Equal(db.T("rem.noaddr_hint"), noAddress.Detail);
    }

    [Fact]
    public void AWarningKeepsTheRemoteRunningButIsShown()
    {
        LangDb db = English();
        RemoteStatus s = RemoteStatusText.Describe(true, RemoteState.On, "https://10.0.0.5:8765/", null, Array.Empty<object?>(), null, "err.rule_not_created", db);
        Assert.Equal(Tone.Warn, s.Tone);
        Assert.Equal(db.T("rem.st_on"), s.Text);
        Assert.Equal(db.Tf("rem.warning", "Firewall rule not created"), s.Detail);
    }

    [Fact]
    public void AFailureShowsItsReason()
    {
        LangDb db = English();
        RemoteStatus port = RemoteStatusText.Describe(true, RemoteState.Failed, null, "err.port", new object?[] { 8765 }, null, null, db);
        Assert.Equal(Tone.Bad, port.Tone);
        Assert.Equal(db.T("rem.st_failed"), port.Text);
        Assert.Equal(db.Tf("err.port", 8765), port.Detail);

        RemoteStatus plain = RemoteStatusText.Describe(true, RemoteState.Failed, null, null, Array.Empty<object?>(), "the reason", null, db);
        Assert.Equal("the reason", plain.Detail);

        RemoteStatus unknown = RemoteStatusText.Describe(true, RemoteState.Failed, null, null, Array.Empty<object?>(), null, null, db);
        Assert.Null(unknown.Detail);
    }

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("it")]
    [InlineData("pt")]
    public void EveryLanguageHasWordsForEveryLineOfTheTab(string code)
    {
        LangDb db = LangDb.LoadEmbedded();
        db.Select(code);
        string[] keys =
        {
            "ui.tab_iphone", "rem.sub", "rem.st_off", "rem.st_starting", "rem.st_on", "rem.st_failed", "rem.st_noaddr", "rem.off_hint", "rem.noaddr_hint", "rem.warning",
            "rem.step1", "rem.step1_sub", "rem.cert1", "rem.cert2", "rem.cert3", "rem.cert4", "rem.step2", "rem.step2_sub", "rem.address", "rem.code",
            "rem.copy", "rem.copied", "rem.change", "rem.new", "rem.pin_hint", "rem.pin_bad", "rem.no_qr_pin", "rem.home_hint", "rem.last", "rem.last_none", "rem.last_at",
        };
        foreach (string key in keys)
        {
            string text = db.T(key);
            Assert.False(string.IsNullOrWhiteSpace(text), code + ": " + key);
            Assert.False(text.StartsWith("rem.", StringComparison.Ordinal) || text.StartsWith("ui.", StringComparison.Ordinal), code + ": " + key + " is missing");
        }
        // a failure and a warning read well in every language
        RemoteStatus s = RemoteStatusText.Describe(true, RemoteState.On, "https://10.0.0.5:8765/", null, Array.Empty<object?>(), null, "err.rule_not_created", db);
        Assert.False(string.IsNullOrWhiteSpace(s.Detail));
        RemoteStatus f = RemoteStatusText.Describe(true, RemoteState.Failed, null, "err.cert", new object?[] { "boom" }, null, null, db);
        Assert.Contains("boom", f.Detail);
    }
}
