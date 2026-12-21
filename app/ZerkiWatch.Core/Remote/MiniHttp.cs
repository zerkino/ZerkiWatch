using System.Net;
using System.Text;
using System.Text.Json;

namespace ZerkiWatch.Core.Remote;

/// <summary>A request of the iPhone, read from the connection (only what the remote needs: method, path, query and headers).</summary>
public sealed class HttpRequest
{
    private static readonly IReadOnlyDictionary<string, string> NoValues = new Dictionary<string, string>();

    public string Method { get; init; } = "GET";

    /// <summary>The path without the query ("/api/status").</summary>
    public string Path { get; init; } = "/";

    public IReadOnlyDictionary<string, string> Query { get; init; } = NoValues;

    /// <summary>The headers, with names in lower case.</summary>
    public IReadOnlyDictionary<string, string> Headers { get; init; } = NoValues;

    public IPAddress Remote { get; init; } = IPAddress.None;

    public bool KeepAlive { get; init; } = true;

    public string? Header(string lowerCaseName) => Headers.TryGetValue(lowerCaseName, out string? v) ? v : null;

    public string? QueryValue(string name) => Query.TryGetValue(name, out string? v) ? v : null;
}

/// <summary>The answer to a request.</summary>
public sealed class HttpResponse
{
    public int Status { get; init; } = 200;

    public string ContentType { get; init; } = "text/plain; charset=utf-8";

    public byte[] Body { get; init; } = Array.Empty<byte>();

    /// <summary>Other headers (Cache-Control, Retry-After...). Values may not contain a line break.</summary>
    public List<KeyValuePair<string, string>> Headers { get; } = new();

    /// <summary>True to close the connection after this answer.</summary>
    public bool CloseAfter { get; init; }

    public HttpResponse With(string name, string value)
    {
        Headers.Add(new KeyValuePair<string, string>(name, value));
        return this;
    }

    public static HttpResponse Text(int status, string text, string contentType = "text/plain; charset=utf-8") =>
        new() { Status = status, ContentType = contentType, Body = Encoding.UTF8.GetBytes(text) };

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    public static HttpResponse Json(int status, object value) =>
        new() { Status = status, ContentType = "application/json; charset=utf-8", Body = JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions) };

    public static HttpResponse Bytes(string contentType, byte[] data) =>
        new() { Status = 200, ContentType = contentType, Body = data };
}

/// <summary>A request that cannot be answered: the status and the short reason are sent back and the connection is closed.</summary>
public sealed class HttpException : Exception
{
    public HttpException(int status, string message) : base(message)
    {
        Status = status;
    }

    public int Status { get; }
}

/// <summary>Reads requests one after the other from a connection (keep-alive), with small limits so that a bad client cannot use up memory.</summary>
public sealed class HttpReader
{
    public const int MaxHeaderBytes = 16 * 1024;
    public const int MaxBodyBytes = 64 * 1024;
    private const int MaxHeaders = 80;

    private readonly Stream _stream;
    private readonly byte[] _buffer = new byte[MaxHeaderBytes + 2048];
    private int _start;
    private int _end;

    public HttpReader(Stream stream)
    {
        _stream = stream;
    }

    /// <summary>The next request, or null when the other side closed the connection between two requests.</summary>
    public async Task<HttpRequest?> ReadAsync(IPAddress remote, CancellationToken ct)
    {
        if (_start == _end) _start = _end = 0;
        int headerEnd;
        while (true)
        {
            headerEnd = IndexOfHeaderEnd();
            if (headerEnd >= 0) break;
            if (_end - _start >= MaxHeaderBytes) throw new HttpException(431, "header too large");
            if (_end == _buffer.Length)
            {
                Buffer.BlockCopy(_buffer, _start, _buffer, 0, _end - _start);
                _end -= _start;
                _start = 0;
            }
            int n = await _stream.ReadAsync(_buffer.AsMemory(_end, _buffer.Length - _end), ct).ConfigureAwait(false);
            if (n == 0)
            {
                if (_end == _start) return null;
                throw new HttpException(400, "connection closed");
            }
            _end += n;
        }

        string head = Encoding.Latin1.GetString(_buffer, _start, headerEnd - _start);
        _start = headerEnd + 4;
        string[] lines = head.Split("\r\n");
        string[] first = lines[0].Split(' ');
        if (first.Length != 3 || !first[2].StartsWith("HTTP/1.", StringComparison.Ordinal)) throw new HttpException(400, "bad request line");
        string method = first[0];
        if (method.Length == 0 || method.Length > 10 || !method.All(c => c >= 'A' && c <= 'Z')) throw new HttpException(400, "bad method");
        string target = first[1];
        if (target.Length == 0 || target[0] != '/' || target.Length > 2048) throw new HttpException(400, "bad target");
        foreach (char c in target)
        {
            if (c < '!' || c > '~') throw new HttpException(400, "bad target");
        }

        var headers = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 1; i < lines.Length; i++)
        {
            if (i > MaxHeaders) throw new HttpException(431, "too many headers");
            string line = lines[i];
            int colon = line.IndexOf(':');
            if (colon < 1) throw new HttpException(400, "bad header");
            string name = line.Substring(0, colon).Trim().ToLowerInvariant();
            headers[name] = line.Substring(colon + 1).Trim();
        }

        if (headers.ContainsKey("transfer-encoding")) throw new HttpException(501, "chunked bodies are not supported");
        if (headers.TryGetValue("content-length", out string? lengthText))
        {
            if (!int.TryParse(lengthText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int length) || length < 0)
                throw new HttpException(400, "bad content length");
            if (length > MaxBodyBytes) throw new HttpException(413, "body too large");
            await SkipAsync(length, ct).ConfigureAwait(false);
        }

        string path = target;
        string query = "";
        int q = target.IndexOf('?');
        if (q >= 0)
        {
            path = target.Substring(0, q);
            query = target.Substring(q + 1);
        }

        bool http10 = first[2] == "HTTP/1.0";
        headers.TryGetValue("connection", out string? connection);
        bool keep = http10
            ? string.Equals(connection, "keep-alive", StringComparison.OrdinalIgnoreCase)
            : !string.Equals(connection, "close", StringComparison.OrdinalIgnoreCase);

        return new HttpRequest
        {
            Method = method,
            Path = path,
            Query = ParseQuery(query),
            Headers = headers,
            Remote = remote,
            KeepAlive = keep,
        };
    }

    /// <summary>Throws away the body of a request (the remote never needs one).</summary>
    private async Task SkipAsync(int length, CancellationToken ct)
    {
        int left = length;
        int have = Math.Min(left, _end - _start);
        _start += have;
        left -= have;
        if (_start == _end) _start = _end = 0;
        var scratch = new byte[Math.Min(Math.Max(left, 1), 4096)];
        while (left > 0)
        {
            int n = await _stream.ReadAsync(scratch.AsMemory(0, Math.Min(left, scratch.Length)), ct).ConfigureAwait(false);
            if (n == 0) throw new HttpException(400, "connection closed");
            left -= n;
        }
    }

    private int IndexOfHeaderEnd()
    {
        for (int i = _start; i + 3 < _end; i++)
        {
            if (_buffer[i] == '\r' && _buffer[i + 1] == '\n' && _buffer[i + 2] == '\r' && _buffer[i + 3] == '\n') return i;
        }
        return -1;
    }

    /// <summary>"a=1&amp;b=x%20y" to a table. A wrong percent sequence keeps the text as it is.</summary>
    public static IReadOnlyDictionary<string, string> ParseQuery(string query)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (query.Length == 0) return map;
        foreach (string pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = pair.IndexOf('=');
            string key = eq < 0 ? pair : pair.Substring(0, eq);
            string value = eq < 0 ? "" : pair.Substring(eq + 1);
            map[Decode(key)] = Decode(value);
            if (map.Count >= 32) break;
        }
        return map;
    }

    private static string Decode(string s)
    {
        try { return Uri.UnescapeDataString(s.Replace('+', ' ')); }
        catch { return s; }
    }
}

/// <summary>Writes an answer.</summary>
public static class HttpWriter
{
    public static string Reason(int status) => status switch
    {
        200 => "OK",
        204 => "No Content",
        301 => "Moved Permanently",
        400 => "Bad Request",
        401 => "Unauthorized",
        403 => "Forbidden",
        404 => "Not Found",
        405 => "Method Not Allowed",
        408 => "Request Timeout",
        409 => "Conflict",
        413 => "Payload Too Large",
        429 => "Too Many Requests",
        431 => "Request Header Fields Too Large",
        500 => "Internal Server Error",
        501 => "Not Implemented",
        503 => "Service Unavailable",
        _ => "Status",
    };

    /// <summary>The bytes of the answer: the head and the body, ready to be sent in one go.</summary>
    public static byte[] Build(HttpResponse response, bool keepAlive, bool headOnly)
    {
        var sb = new StringBuilder(320);
        sb.Append("HTTP/1.1 ").Append(response.Status).Append(' ').Append(Reason(response.Status)).Append("\r\n");
        sb.Append("Content-Type: ").Append(Clean(response.ContentType)).Append("\r\n");
        sb.Append("Content-Length: ").Append(response.Body.Length).Append("\r\n");
        bool hasCache = false;
        foreach (KeyValuePair<string, string> h in response.Headers)
        {
            if (string.Equals(h.Key, "Cache-Control", StringComparison.OrdinalIgnoreCase)) hasCache = true;
            sb.Append(Clean(h.Key)).Append(": ").Append(Clean(h.Value)).Append("\r\n");
        }
        if (!hasCache) sb.Append("Cache-Control: no-store\r\n");
        sb.Append("X-Content-Type-Options: nosniff\r\n");
        sb.Append("Referrer-Policy: no-referrer\r\n");
        sb.Append("Connection: ").Append(keepAlive ? "keep-alive" : "close").Append("\r\n\r\n");
        byte[] head = Encoding.ASCII.GetBytes(sb.ToString());
        if (headOnly || response.Body.Length == 0) return head;
        var all = new byte[head.Length + response.Body.Length];
        Buffer.BlockCopy(head, 0, all, 0, head.Length);
        Buffer.BlockCopy(response.Body, 0, all, head.Length, response.Body.Length);
        return all;
    }

    public static async Task WriteAsync(Stream stream, HttpResponse response, bool keepAlive, bool headOnly, CancellationToken ct)
    {
        byte[] bytes = Build(response, keepAlive, headOnly);
        await stream.WriteAsync(bytes, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    private static string Clean(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            if (c != '\r' && c != '\n' && c < 128) sb.Append(c);
        }
        return sb.ToString();
    }
}

/// <summary>A stream that gives back one byte that was already read (to see whether the first byte is the start of a secure connection), then goes on with the real one.</summary>
internal sealed class PrefixedStream : Stream
{
    private readonly Stream _inner;
    private int _prefix;

    public PrefixedStream(Stream inner, byte prefix)
    {
        _inner = inner;
        _prefix = prefix;
    }

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Flush() => _inner.Flush();

    public override Task FlushAsync(CancellationToken cancellationToken) => _inner.FlushAsync(cancellationToken);

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        if (buffer.Length == 0) return 0;
        if (_prefix >= 0)
        {
            buffer[0] = (byte)_prefix;
            _prefix = -1;
            return 1;
        }
        return _inner.Read(buffer);
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.Length == 0) return new ValueTask<int>(0);
        if (_prefix >= 0)
        {
            buffer.Span[0] = (byte)_prefix;
            _prefix = -1;
            return new ValueTask<int>(1);
        }
        return _inner.ReadAsync(buffer, cancellationToken);
    }

    public override void Write(byte[] buffer, int offset, int count) => _inner.Write(buffer, offset, count);

    public override void Write(ReadOnlySpan<byte> buffer) => _inner.Write(buffer);

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        _inner.WriteAsync(buffer, offset, count, cancellationToken);

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
        _inner.WriteAsync(buffer, cancellationToken);

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();
}
