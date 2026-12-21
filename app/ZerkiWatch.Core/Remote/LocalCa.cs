using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ZerkiWatch.Core.Diagnostics;

#pragma warning disable SYSLIB0057 // the constructors that read a certificate are still the shortest way to do it

namespace ZerkiWatch.Core.Remote;

/// <summary>Where the authority (the certificate that the iPhone is asked to trust once) is kept.</summary>
public interface ICaKeeper
{
    /// <summary>The authority with its private key when it is still valid for 60 days at least, else null.</summary>
    X509Certificate2? Find(DateTime nowUtc);

    /// <summary>Makes a new authority and keeps it.</summary>
    X509Certificate2 Create(DateTime nowUtc);
}

/// <summary>
/// The authority of the PowerShell version: "CN=ZerkiWatch Local CA" in the certificate store of the computer, its key cannot be copied out.
/// The authority that the iPhone already trusts is therefore found again and nothing has to be installed on the phone a second time.
/// </summary>
public sealed class MachineStoreCa : ICaKeeper
{
    private readonly string _subject;

    public MachineStoreCa(string subject = LocalCa.CaSubject)
    {
        _subject = subject;
    }

    public X509Certificate2? Find(DateTime nowUtc)
    {
        using var store = new X509Store(StoreName.My, StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        X509Certificate2? best = null;
        foreach (X509Certificate2 c in store.Certificates)
        {
            bool keep = false;
            try
            {
                keep = string.Equals(c.Subject, _subject, StringComparison.OrdinalIgnoreCase)
                    && c.HasPrivateKey
                    && c.NotAfter.ToUniversalTime() > nowUtc.AddDays(60)
                    && (best == null || c.NotAfter > best.NotAfter);
            }
            catch
            {
                // a certificate whose key cannot be read is not ours
            }
            if (keep)
            {
                best?.Dispose();
                best = c;
            }
            else
            {
                c.Dispose();
            }
        }
        return best;
    }

    public X509Certificate2 Create(DateTime nowUtc)
    {
        var creation = new CngKeyCreationParameters
        {
            Provider = CngProvider.MicrosoftSoftwareKeyStorageProvider,
            KeyCreationOptions = CngKeyCreationOptions.MachineKey,
            ExportPolicy = CngExportPolicies.None,
        };
        creation.Parameters.Add(new CngProperty("Length", BitConverter.GetBytes(2048), CngPropertyOptions.None));
        using CngKey key = CngKey.Create(CngAlgorithm.Rsa, "ZerkiWatch-CA-" + Guid.NewGuid().ToString("N"), creation);
        using var rsa = new RSACng(key);
        using X509Certificate2 selfSigned = LocalCa.BuildAuthority(rsa, nowUtc, _subject);
        using var publicOnly = new X509Certificate2(selfSigned.RawData);
        X509Certificate2 withKey = publicOnly.CopyWithPrivateKey(rsa);
        using var store = new X509Store(StoreName.My, StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadWrite);
        store.Add(withKey);
        return withKey;
    }

    /// <summary>Takes the authority out of the store and deletes its key (the tests clean up after themselves).</summary>
    public void Remove(X509Certificate2 authority)
    {
        try
        {
            using RSA? rsa = authority.GetRSAPrivateKey();
            if (rsa is RSACng cng) cng.Key.Delete();
        }
        catch (Exception ex)
        {
            AppLog.Error("remove authority key", ex);
        }
        using var store = new X509Store(StoreName.My, StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadWrite);
        store.Remove(authority);
    }
}

/// <summary>An authority kept in a file (the demo and the tests: nothing is added to the certificate store of Windows).</summary>
public sealed class FileCa : ICaKeeper
{
    private const string Password = "zerkiwatch";
    private readonly string _file;

    public FileCa(string directory)
    {
        _file = Path.Combine(directory, "ca-demo.pfx");
    }

    public X509Certificate2? Find(DateTime nowUtc)
    {
        try
        {
            if (!File.Exists(_file)) return null;
            var c = new X509Certificate2(File.ReadAllBytes(_file), Password, X509KeyStorageFlags.Exportable);
            if (c.HasPrivateKey && c.NotAfter.ToUniversalTime() > nowUtc.AddDays(60)) return c;
            c.Dispose();
        }
        catch (Exception ex)
        {
            AppLog.Error("read demo authority", ex);
        }
        return null;
    }

    public X509Certificate2 Create(DateTime nowUtc)
    {
        using RSA rsa = RSA.Create(2048);
        using X509Certificate2 selfSigned = LocalCa.BuildAuthority(rsa, nowUtc, LocalCa.CaSubject);
        byte[] pfx = selfSigned.Export(X509ContentType.Pfx, Password);
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        File.WriteAllBytes(_file, pfx);
        return new X509Certificate2(pfx, Password, X509KeyStorageFlags.Exportable);
    }
}

/// <summary>The certificate that the web server shows, and what it was made for.</summary>
public sealed class LeafCertificate : IDisposable
{
    public LeafCertificate(X509Certificate2 certificate, IReadOnlyList<IPAddress> addresses, DateTime expiresUtc)
    {
        Certificate = certificate;
        Addresses = addresses;
        ExpiresUtc = expiresUtc;
    }

    public X509Certificate2 Certificate { get; }

    /// <summary>The addresses written in the certificate: the browser refuses a certificate that does not name the address it was asked for.</summary>
    public IReadOnlyList<IPAddress> Addresses { get; }

    public DateTime ExpiresUtc { get; }

    /// <summary>True when every address is in the certificate and it is still valid for 30 days.</summary>
    public bool IsGoodFor(IEnumerable<IPAddress> wanted, DateTime nowUtc)
    {
        if (ExpiresUtc < nowUtc.AddDays(30)) return false;
        foreach (IPAddress ip in wanted)
        {
            if (!Addresses.Contains(ip)) return false;
        }
        return true;
    }

    public void Dispose() => Certificate.Dispose();
}

/// <summary>
/// The small private authority and the certificates it signs for the web server of the iPhone remote (port of Initialize-RemoteCert).
/// The iPhone trusts the authority once; the certificate of the server is made again each time the program starts or the addresses of the PC change,
/// so nothing wears out and nothing is left in the certificate store except the authority. No check is ever turned off.
/// </summary>
public sealed class LocalCa
{
    public const string CaSubject = "CN=ZerkiWatch Local CA";
    public const string LeafSubject = "CN=ZerkiWatch iPhone remote";
    public const int LeafDays = 390;

    private readonly ICaKeeper _keeper;
    private readonly Func<DateTime> _utcNow;
    private readonly object _lock = new();
    private X509Certificate2? _authority;

    public LocalCa(ICaKeeper keeper, Func<DateTime>? utcNow = null)
    {
        _keeper = keeper;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    /// <summary>True when this run had to make a new authority: the iPhone has to install it (the old one does not match any more).</summary>
    public bool CreatedNow { get; private set; }

    /// <summary>The authority with its private key: found, or made the first time.</summary>
    public X509Certificate2 Authority()
    {
        lock (_lock)
        {
            if (_authority != null) return _authority;
            DateTime now = _utcNow();
            X509Certificate2? found = _keeper.Find(now);
            if (found == null)
            {
                found = _keeper.Create(now);
                CreatedNow = true;
                AppLog.Info("remote: local certificate authority created");
            }
            return _authority = found;
        }
    }

    /// <summary>The public part of the authority (what the iPhone downloads and installs).</summary>
    public byte[] AuthorityBytes() => Authority().Export(X509ContentType.Cert);

    /// <summary>SHA-256 fingerprint in pairs ("AB 12 ..."), to compare with the one that the iPhone shows when it installs the profile.</summary>
    public string AuthorityFingerprint()
    {
        byte[] hash = Authority().GetCertHash(HashAlgorithmName.SHA256);
        return string.Join(" ", hash.Select(b => b.ToString("X2", System.Globalization.CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// A certificate for the web server, signed by the authority, that names the given addresses, the name of this PC and "localhost".
    /// The key stays in memory only; it is handed to Windows in the shape that the secure channel can use.
    /// </summary>
    public LeafCertificate IssueLeaf(IEnumerable<IPAddress> addresses)
    {
        X509Certificate2 ca = Authority();
        DateTime nowUtc = _utcNow();

        var ips = new List<IPAddress>();
        foreach (IPAddress ip in addresses)
        {
            if (!ips.Contains(ip)) ips.Add(ip);
        }

        using RSA rsa = RSA.Create(2048);
        var request = new CertificateRequest(LeafSubject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));
        var names = new SubjectAlternativeNameBuilder();
        foreach (IPAddress ip in ips) names.AddIpAddress(ip);
        names.AddIpAddress(IPAddress.Loopback);
        names.AddIpAddress(IPAddress.IPv6Loopback);
        if (IsDnsLabel(Environment.MachineName)) names.AddDnsName(Environment.MachineName);
        names.AddDnsName("localhost");
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        X509Extension? authorityKey = AuthorityKeyIdentifier(ca);
        if (authorityKey != null) request.CertificateExtensions.Add(authorityKey);

        // the certificate cannot outlive the authority that signs it, nor start before it
        DateTimeOffset notBefore = new DateTimeOffset(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc)).AddDays(-1);
        DateTimeOffset notAfter = notBefore.AddDays(LeafDays + 1);
        var caFrom = new DateTimeOffset(ca.NotBefore);
        var caTo = new DateTimeOffset(ca.NotAfter);
        if (notBefore < caFrom) notBefore = caFrom;
        if (notAfter > caTo) notAfter = caTo;

        byte[] serial = new byte[16];
        RandomNumberGenerator.Fill(serial);
        serial[0] = (byte)((serial[0] & 0x7F) | 0x10);   // positive, never zero

        using X509Certificate2 signed = request.Create(ca, notBefore, notAfter, serial);
        using X509Certificate2 withKey = signed.CopyWithPrivateKey(rsa);
        // Windows' secure channel cannot use a key that only lives in memory: a round trip through a PFX gives it a key it can use
        string password = Guid.NewGuid().ToString("N");
        var usable = new X509Certificate2(withKey.Export(X509ContentType.Pfx, password), password, X509KeyStorageFlags.Exportable);
        AppLog.Info("remote: server certificate issued for " + string.Join(", ", ips.Select(i => i.ToString())));
        return new LeafCertificate(usable, ips, notAfter.UtcDateTime);
    }

    /// <summary>A name that can go in a certificate as it is (letters, digits, hyphens): an exotic computer name is simply left out.</summary>
    private static bool IsDnsLabel(string name)
    {
        if (name.Length == 0 || name.Length > 63) return false;
        foreach (char c in name)
        {
            bool ok = c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '.';
            if (!ok) return false;
        }
        return true;
    }

    /// <summary>Authority key identifier extension (the key id of the authority), or null when the authority has none.</summary>
    private static X509Extension? AuthorityKeyIdentifier(X509Certificate2 ca)
    {
        foreach (X509Extension ext in ca.Extensions)
        {
            if (ext.Oid?.Value != "2.5.29.14") continue;
            X509SubjectKeyIdentifierExtension ski = ext as X509SubjectKeyIdentifierExtension ?? new X509SubjectKeyIdentifierExtension(ext, ext.Critical);
            byte[] id = Convert.FromHexString(ski.SubjectKeyIdentifier ?? "");
            if (id.Length == 0 || id.Length > 100) return null;
            // SEQUENCE { [0] keyIdentifier }
            var raw = new byte[id.Length + 4];
            raw[0] = 0x30;
            raw[1] = (byte)(id.Length + 2);
            raw[2] = 0x80;
            raw[3] = (byte)id.Length;
            Array.Copy(id, 0, raw, 4, id.Length);
            return new X509Extension(new Oid("2.5.29.35"), raw, false);
        }
        return null;
    }

    /// <summary>A new authority (self-signed, valid 5 years, able to sign certificates and nothing else).</summary>
    internal static X509Certificate2 BuildAuthority(RSA rsa, DateTime nowUtc, string subject)
    {
        var request = new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign | X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        DateTimeOffset from = new DateTimeOffset(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc)).AddDays(-1);
        return request.CreateSelfSigned(from, from.AddYears(5));
    }
}
