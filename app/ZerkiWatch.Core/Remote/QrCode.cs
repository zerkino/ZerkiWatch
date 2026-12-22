using System.Text;

namespace ZerkiWatch.Core.Remote;

/// <summary>A QR code: a square of dark and light modules, counted by row then by column (the quiet border around it is not part of it).</summary>
public sealed class QrMatrix
{
    private readonly bool[,] _dark;

    internal QrMatrix(bool[,] dark, int version, int mask)
    {
        _dark = dark;
        Size = dark.GetLength(0);
        Version = version;
        Mask = mask;
    }

    /// <summary>Modules on one side: 21 for version 1, 4 more for each next version (37 for version 5).</summary>
    public int Size { get; }

    public int Version { get; }

    /// <summary>The pattern (0 to 7) that gave the code the fewest big blocks and lines.</summary>
    public int Mask { get; }

    /// <summary>True for a dark module. Anything outside the square is light.</summary>
    public bool this[int row, int column] => row >= 0 && row < Size && column >= 0 && column < Size && _dark[row, column];

    /// <summary>The dark modules as horizontal runs (row, first column, number of modules): a drawing needs far fewer rectangles than dark modules.</summary>
    public IEnumerable<(int Row, int Column, int Length)> Runs()
    {
        for (int r = 0; r < Size; r++)
        {
            int c = 0;
            while (c < Size)
            {
                if (!_dark[r, c])
                {
                    c++;
                    continue;
                }
                int start = c;
                while (c < Size && _dark[r, c]) c++;
                yield return (r, start, c - start);
            }
        }
    }

    /// <summary>One line per row, '#' for a dark module and '.' for a light one (for tests and logs).</summary>
    public string ToText()
    {
        var text = new StringBuilder(Size * (Size + 1));
        for (int r = 0; r < Size; r++)
        {
            if (r > 0) text.Append('\n');
            for (int c = 0; c < Size; c++) text.Append(_dark[r, c] ? '#' : '.');
        }
        return text.ToString();
    }
}

/// <summary>
/// Draws a QR code from a short text: bytes mode, correction level L, versions 1 to 5 (up to 106 bytes, enough for an address and a code).
/// This is the encoder of the PowerShell version, which scans fine on iPhones, with one more rule when choosing the pattern (the one that avoids
/// shapes looking like the three big squares of the corners). No library: it is small and it is all done here.
/// </summary>
public static class QrCode
{
    /// <summary>The most bytes a code can hold here.</summary>
    public const int MaxBytes = 106;

    private static readonly int[] Capacity = { 0, 17, 32, 53, 78, 106 };
    private static readonly int[] CorrectionWords = { 0, 7, 10, 15, 20, 26 };
    private static readonly int[] TotalWords = { 0, 26, 44, 70, 100, 134 };
    private static readonly int[] FinderLike1 = { 1, 0, 1, 1, 1, 0, 1, 0, 0, 0, 0 };
    private static readonly int[] FinderLike2 = { 0, 0, 0, 0, 1, 0, 1, 1, 1, 0, 1 };

    /// <summary>The code for <paramref name="text"/> (read as UTF-8), or null when it does not fit in <see cref="MaxBytes"/> bytes.</summary>
    public static QrMatrix? Encode(string text)
    {
        byte[] data = Encoding.UTF8.GetBytes(text ?? "");
        int version = 0;
        for (int v = 1; v < Capacity.Length; v++)
        {
            if (data.Length <= Capacity[v])
            {
                version = v;
                break;
            }
        }
        if (version == 0) return null;

        int size = 17 + 4 * version;
        int ecLen = CorrectionWords[version];
        int dataWords = TotalWords[version] - ecLen;
        List<int> words = DataWords(data, dataWords);
        int[] correction = CorrectionOf(words, ecLen);

        var stream = new List<int>(TotalWords[version] * 8);
        foreach (int w in words) AddBits(stream, w, 8);
        foreach (int w in correction) AddBits(stream, w, 8);

        int[,] module = new int[size, size];   // 1 = dark
        bool[,] pattern = new bool[size, size];   // true = belongs to a fixed pattern, not to the data
        PlaceFixedPatterns(module, pattern, size, version);
        PlaceData(module, pattern, size, stream);

        int[,]? best = null;
        int bestPenalty = int.MaxValue;
        int bestMask = 0;
        for (int mask = 0; mask < 8; mask++)
        {
            int[,] t = Masked(module, pattern, size, mask);
            WriteFormat(t, size, mask);
            int penalty = Penalty(t, size);
            if (penalty < bestPenalty)
            {
                bestPenalty = penalty;
                best = t;
                bestMask = mask;
            }
        }

        var dark = new bool[size, size];
        for (int r = 0; r < size; r++)
        {
            for (int c = 0; c < size; c++) dark[r, c] = best![r, c] == 1;
        }
        return new QrMatrix(dark, version, bestMask);
    }

    private static void AddBits(List<int> bits, int value, int length)
    {
        for (int i = length - 1; i >= 0; i--) bits.Add((value >> i) & 1);
    }

    /// <summary>The bytes mode: 0100, the length on 8 bits, the bytes, a short end mark, then the padding bytes 0xEC and 0x11 one after the other.</summary>
    private static List<int> DataWords(byte[] data, int dataWords)
    {
        var bits = new List<int>();
        AddBits(bits, 4, 4);
        AddBits(bits, data.Length, 8);
        foreach (byte b in data) AddBits(bits, b, 8);
        AddBits(bits, 0, Math.Min(4, dataWords * 8 - bits.Count));
        while (bits.Count % 8 != 0) bits.Add(0);

        var words = new List<int>();
        for (int i = 0; i < bits.Count; i += 8)
        {
            int word = 0;
            for (int j = 0; j < 8; j++) word = (word << 1) | bits[i + j];
            words.Add(word);
        }
        int pad = 0xEC;
        while (words.Count < dataWords)
        {
            words.Add(pad);
            pad = pad == 0xEC ? 0x11 : 0xEC;
        }
        return words;
    }

    /// <summary>Reed-Solomon over the field of 256 values (polynomial 0x11D): the words that let a reader repair a damaged code.</summary>
    private static int[] CorrectionOf(IReadOnlyList<int> data, int ecLen)
    {
        int[] exp = new int[512];
        int[] log = new int[256];
        int value = 1;
        for (int i = 0; i < 255; i++)
        {
            exp[i] = value;
            log[value] = i;
            value <<= 1;
            if ((value & 0x100) != 0) value ^= 0x11D;
        }
        for (int i = 255; i < 512; i++) exp[i] = exp[i - 255];

        // generator = (x - a^0)(x - a^1)...: gen[k] is the coefficient of x^k
        int[] gen = new int[ecLen + 1];
        gen[0] = 1;
        for (int i = 0; i < ecLen; i++)
        {
            for (int j = i + 1; j >= 0; j--)
            {
                int t = gen[j] != 0 ? exp[(log[gen[j]] + i) % 255] : 0;
                int before = j > 0 ? gen[j - 1] : 0;
                gen[j] = before ^ t;
            }
        }

        int[] rem = new int[ecLen];
        foreach (int d in data)
        {
            int f = d ^ rem[0];
            for (int i = 0; i < ecLen - 1; i++) rem[i] = rem[i + 1];
            rem[ecLen - 1] = 0;
            if (f == 0) continue;
            for (int i = 0; i < ecLen; i++)
            {
                int g = gen[ecLen - 1 - i];
                if (g != 0) rem[i] ^= exp[(log[f] + log[g]) % 255];
            }
        }
        return rem;
    }

    private static void Put(int[,] module, bool[,] pattern, int r, int c, int v)
    {
        module[r, c] = v;
        pattern[r, c] = true;
    }

    /// <summary>The three big squares of the corners (with their light border), the two dotted lines, the small square of versions 2 and more, the lone dark module, and the places kept for the format.</summary>
    private static void PlaceFixedPatterns(int[,] module, bool[,] pattern, int size, int version)
    {
        PlaceFinder(module, pattern, size, 0, 0);
        PlaceFinder(module, pattern, size, 0, size - 7);
        PlaceFinder(module, pattern, size, size - 7, 0);
        for (int i = 8; i < size - 8; i++)
        {
            int v = 1 - (i % 2);
            Put(module, pattern, 6, i, v);
            Put(module, pattern, i, 6, v);
        }
        if (version >= 2)
        {
            int center = size - 7;
            for (int r = -2; r <= 2; r++)
            {
                for (int c = -2; c <= 2; c++)
                {
                    int v = Math.Max(Math.Abs(r), Math.Abs(c)) != 1 ? 1 : 0;
                    Put(module, pattern, center + r, center + c, v);
                }
            }
        }
        Put(module, pattern, size - 8, 8, 1);
        for (int i = 0; i < 9; i++)
        {
            pattern[8, i] = true;
            pattern[i, 8] = true;
        }
        for (int i = 0; i < 8; i++)
        {
            int q = size - 1 - i;
            pattern[8, q] = true;
            pattern[q, 8] = true;
        }
    }

    private static void PlaceFinder(int[,] module, bool[,] pattern, int size, int row0, int col0)
    {
        for (int r = -1; r <= 7; r++)
        {
            for (int c = -1; c <= 7; c++)
            {
                int rr = row0 + r;
                int cc = col0 + c;
                if (rr < 0 || rr >= size || cc < 0 || cc >= size) continue;
                bool dark = (r >= 0 && r <= 6 && (c == 0 || c == 6))
                    || (c >= 0 && c <= 6 && (r == 0 || r == 6))
                    || (r >= 2 && r <= 4 && c >= 2 && c <= 4);
                Put(module, pattern, rr, cc, dark ? 1 : 0);
            }
        }
    }

    /// <summary>The bits go two columns at a time, from the bottom right, going up then down (the column of the dotted line is skipped).</summary>
    private static void PlaceData(int[,] module, bool[,] pattern, int size, List<int> stream)
    {
        int pos = 0;
        bool up = true;
        for (int col = size - 1; col >= 1; col -= 2)
        {
            if (col == 6) col = 5;
            for (int k = 0; k < size; k++)
            {
                int r = up ? size - 1 - k : k;
                for (int dc = 0; dc < 2; dc++)
                {
                    int c = col - dc;
                    if (pattern[r, c]) continue;
                    int v = 0;
                    if (pos < stream.Count)
                    {
                        v = stream[pos];
                        pos++;
                    }
                    module[r, c] = v;
                }
            }
            up = !up;
        }
    }

    private static bool Flips(int mask, int r, int c)
    {
        switch (mask)
        {
            case 0: return (r + c) % 2 == 0;
            case 1: return r % 2 == 0;
            case 2: return c % 3 == 0;
            case 3: return (r + c) % 3 == 0;
            case 4: return (r / 2 + c / 3) % 2 == 0;
            case 5: return (r * c) % 2 + (r * c) % 3 == 0;
            case 6: return ((r * c) % 2 + (r * c) % 3) % 2 == 0;
            default: return (((r + c) % 2) + ((r * c) % 3)) % 2 == 0;
        }
    }

    private static int[,] Masked(int[,] module, bool[,] pattern, int size, int mask)
    {
        int[,] t = new int[size, size];
        for (int r = 0; r < size; r++)
        {
            for (int c = 0; c < size; c++)
            {
                int v = module[r, c];
                if (!pattern[r, c] && Flips(mask, r, c)) v = 1 - v;
                t[r, c] = v;
            }
        }
        return t;
    }

    /// <summary>Level L and the pattern number, protected by a BCH code and mixed with 0x5412, written twice (around the top left square and along the two others).</summary>
    private static void WriteFormat(int[,] t, int size, int mask)
    {
        int format = (1 << 3) | mask;
        int rem = format << 10;
        for (int i = 14; i >= 10; i--)
        {
            if (((rem >> i) & 1) != 0) rem ^= 0x537 << (i - 10);
        }
        int bits = ((format << 10) | rem) ^ 0x5412;
        for (int i = 0; i < 15; i++)
        {
            int b = (bits >> i) & 1;
            if (i < 6) t[i, 8] = b;
            else if (i == 6) t[7, 8] = b;
            else if (i == 7) t[8, 8] = b;
            else if (i == 8) t[8, 7] = b;
            else t[8, 14 - i] = b;

            if (i < 8) t[8, size - 1 - i] = b;
            else t[size - 15 + i, 8] = b;
        }
        t[size - 8, 8] = 1;
    }

    /// <summary>The standard's four rules: long runs of one color, blocks of 2 x 2, shapes like the big corner squares, and a balance of dark and light.</summary>
    private static int Penalty(int[,] t, int size)
    {
        int penalty = 0;
        for (int r = 0; r < size; r++)
        {
            int run = 1;
            for (int c = 1; c < size; c++)
            {
                if (t[r, c] == t[r, c - 1])
                {
                    run++;
                }
                else
                {
                    if (run >= 5) penalty += run - 2;
                    run = 1;
                }
            }
            if (run >= 5) penalty += run - 2;
        }
        for (int c = 0; c < size; c++)
        {
            int run = 1;
            for (int r = 1; r < size; r++)
            {
                if (t[r, c] == t[r - 1, c])
                {
                    run++;
                }
                else
                {
                    if (run >= 5) penalty += run - 2;
                    run = 1;
                }
            }
            if (run >= 5) penalty += run - 2;
        }
        for (int r = 0; r < size - 1; r++)
        {
            for (int c = 0; c < size - 1; c++)
            {
                int s = t[r, c] + t[r + 1, c] + t[r, c + 1] + t[r + 1, c + 1];
                if (s == 0 || s == 4) penalty += 3;
            }
        }
        for (int r = 0; r < size; r++)
        {
            for (int c = 0; c <= size - 11; c++)
            {
                if (Matches(t, r, c, true, FinderLike1) || Matches(t, r, c, true, FinderLike2)) penalty += 40;
            }
        }
        for (int c = 0; c < size; c++)
        {
            for (int r = 0; r <= size - 11; r++)
            {
                if (Matches(t, r, c, false, FinderLike1) || Matches(t, r, c, false, FinderLike2)) penalty += 40;
            }
        }
        int dark = 0;
        for (int r = 0; r < size; r++)
        {
            for (int c = 0; c < size; c++) dark += t[r, c];
        }
        penalty += 10 * (int)Math.Floor(Math.Abs(dark * 100.0 / (size * size) - 50) / 5);
        return penalty;
    }

    private static bool Matches(int[,] t, int r, int c, bool along, int[] shape)
    {
        for (int i = 0; i < shape.Length; i++)
        {
            int v = along ? t[r, c + i] : t[r + i, c];
            if (v != shape[i]) return false;
        }
        return true;
    }
}

/// <summary>What the two QR codes of the iPhone tab say, and the status line above them.</summary>
public static class RemotePairing
{
    /// <summary>
    /// The address of the remote page with the code after a "#" (the page keeps it and removes it from the address bar; a "#" part never travels over the network).
    /// When that makes the text too long for a QR code, the address alone: the code is typed on the iPhone.
    /// </summary>
    public static string PageLink(string baseUrl, string pin, out bool withCode)
    {
        string full = baseUrl + "#pin=" + Uri.EscapeDataString(pin);
        withCode = Encoding.UTF8.GetByteCount(full) <= QrCode.MaxBytes;
        return withCode ? full : baseUrl;
    }

    /// <summary>The address where the iPhone downloads the certificate of the PC.</summary>
    public static string CertificateLink(string baseUrl) => baseUrl + "ca.cer";
}
