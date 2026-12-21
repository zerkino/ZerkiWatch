using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Xunit;
using ZerkiWatch.Core.Platform;
using ZerkiWatch.Core.Remote;

#pragma warning disable SYSLIB0057 // the constructors that read a certificate are still the shortest way to do it

namespace ZerkiWatch.Tests;

/// <summary>The private authority and the certificates it signs for the iPhone remote (an authority kept in a file: nothing touches the store of Windows).</summary>
public class LocalCaTests : IDisposable
{
    private static readonly IPAddress Ip1 = IPAddress.Parse("192.168.1.20");
    private static readonly IPAddress Ip2 = IPAddress.Parse("10.0.0.5");

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "zw-ca-" + Guid.NewGuid().ToString("N"));
    private readonly DateTime _now;

    public LocalCaTests()
    {
        Directory.CreateDirectory(_dir);
        DateTime real = DateTime.UtcNow;
        _now = new DateTime(real.Ticks - real.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private LocalCa Make(DateTime? at = null) => new(new FileCa(_dir), () => at ?? _now);

    private static string Problems(X509Chain chain) => string.Join("; ", chain.ChainStatus.Select(s => s.Status + " " + s.StatusInformation));

    private static X509Chain ChainTrusting(X509Certificate2 authority, DateTime at)
    {
        var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(new X509Certificate2(authority.RawData));
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1"));   // server authentication
        chain.ChainPolicy.VerificationTime = at;
        return chain;
    }

    [Fact]
    public void TheFirstRunMakesTheAuthorityAndTheNextRunFindsIt()
    {
        LocalCa first = Make();
        X509Certificate2 ca = first.Authority();

        Assert.True(first.CreatedNow);
        Assert.Equal(LocalCa.CaSubject, ca.Subject);
        Assert.True(ca.HasPrivateKey);

        LocalCa second = Make();
        Assert.Equal(ca.Thumbprint, second.Authority().Thumbprint);
        Assert.False(second.CreatedNow);
    }

    [Fact]
    public void TheAuthorityCanSignCertificatesAndLastsFiveYears()
    {
        X509Certificate2 ca = Make().Authority();

        X509BasicConstraintsExtension basic = ca.Extensions.OfType<X509BasicConstraintsExtension>().Single();
        X509KeyUsageExtension usage = ca.Extensions.OfType<X509KeyUsageExtension>().Single();

        Assert.True(basic.CertificateAuthority);
        Assert.True(usage.KeyUsages.HasFlag(X509KeyUsageFlags.KeyCertSign));
        double days = (ca.NotAfter - ca.NotBefore).TotalDays;
        Assert.InRange(days, 1825, 1830);
    }

    [Fact]
    public void AnAuthorityThatIsAboutToExpireIsReplaced()
    {
        X509Certificate2 first = Make().Authority();
        var later = new LocalCa(new FileCa(_dir), () => first.NotAfter.ToUniversalTime().AddDays(-30));

        X509Certificate2 renewed = later.Authority();

        Assert.True(later.CreatedNow);
        Assert.NotEqual(first.Thumbprint, renewed.Thumbprint);
    }

    [Fact]
    public void ThePublicPartIsWhatTheIPhoneDownloads()
    {
        LocalCa ca = Make();
        X509Certificate2 authority = ca.Authority();

        byte[] bytes = ca.AuthorityBytes();
        using var publicOnly = new X509Certificate2(bytes);

        Assert.Equal(authority.RawData, bytes);
        Assert.False(publicOnly.HasPrivateKey);
        Assert.Equal(authority.Thumbprint, publicOnly.Thumbprint);
    }

    [Fact]
    public void TheFingerprintIsTheSha256InPairs()
    {
        LocalCa ca = Make();
        string fingerprint = ca.AuthorityFingerprint();

        Assert.Matches("^([0-9A-F]{2} ){31}[0-9A-F]{2}$", fingerprint);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(ca.Authority().RawData)), fingerprint.Replace(" ", ""));
    }

    [Fact]
    public void TheServerCertificateNamesTheAddressesAndChainsToTheAuthority()
    {
        LocalCa ca = Make();
        using LeafCertificate leaf = ca.IssueLeaf(new[] { Ip1, Ip2, Ip1 });
        X509Certificate2 cert = leaf.Certificate;

        Assert.Equal(new[] { Ip1, Ip2 }, leaf.Addresses);   // a double is dropped
        Assert.Equal(LocalCa.LeafSubject, cert.Subject);
        Assert.True(cert.HasPrivateKey);

        string names = cert.Extensions["2.5.29.17"]!.Format(false);
        Assert.Contains("192.168.1.20", names);
        Assert.Contains("10.0.0.5", names);
        Assert.Contains("127.0.0.1", names);
        Assert.Contains("localhost", names);

        Assert.False(cert.Extensions.OfType<X509BasicConstraintsExtension>().Single().CertificateAuthority);
        X509EnhancedKeyUsageExtension eku = cert.Extensions.OfType<X509EnhancedKeyUsageExtension>().Single();
        Assert.Contains(eku.EnhancedKeyUsages.Cast<Oid>(), o => o.Value == "1.3.6.1.5.5.7.3.1");
        Assert.Single(cert.Extensions.Cast<X509Extension>(), e => e.Oid?.Value == "2.5.29.35");   // exactly one "authority key identifier"

        using X509Chain chain = ChainTrusting(ca.Authority(), _now);
        bool ok = chain.Build(cert);
        Assert.True(ok, Problems(chain));
        Assert.Equal(2, chain.ChainElements.Count);
    }

    [Fact]
    public void TheServerCertificateKeyCanSign()
    {
        using LeafCertificate leaf = Make().IssueLeaf(new[] { Ip1 });
        using RSA? rsa = leaf.Certificate.GetRSAPrivateKey();
        Assert.NotNull(rsa);
        byte[] data = { 1, 2, 3 };

        byte[] signature = rsa!.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        using RSA? pub = leaf.Certificate.GetRSAPublicKey();
        Assert.True(pub!.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    [Fact]
    public void AnotherAuthorityDoesNotTrustTheCertificate()
    {
        using LeafCertificate leaf = Make().IssueLeaf(new[] { Ip1 });
        string otherDir = Path.Combine(_dir, "other");
        X509Certificate2 stranger = new LocalCa(new FileCa(otherDir), () => _now).Authority();

        using X509Chain chain = ChainTrusting(stranger, _now);

        Assert.False(chain.Build(leaf.Certificate));
    }

    [Fact]
    public void TheCertificateStartsBeforeNowAndLastsAboutAYear()
    {
        using LeafCertificate leaf = Make().IssueLeaf(new[] { Ip1 });
        X509Certificate2 cert = leaf.Certificate;

        Assert.True(cert.NotBefore.ToUniversalTime() <= _now);
        double days = (cert.NotAfter.ToUniversalTime() - _now).TotalDays;
        Assert.InRange(days, 385, 391);
        Assert.True(Math.Abs((leaf.ExpiresUtc - cert.NotAfter.ToUniversalTime()).TotalSeconds) < 2);
    }

    [Fact]
    public void TheCertificateNeverOutlivesTheAuthority()
    {
        X509Certificate2 first = Make().Authority();
        DateTime lateClock = first.NotAfter.ToUniversalTime().AddDays(-90);   // the authority is still good for 90 days
        var late = new LocalCa(new FileCa(_dir), () => lateClock);

        using LeafCertificate leaf = late.IssueLeaf(new[] { Ip1 });

        Assert.False(late.CreatedNow);
        Assert.True(leaf.Certificate.NotAfter <= first.NotAfter);
        using X509Chain chain = ChainTrusting(first, lateClock);
        bool ok = chain.Build(leaf.Certificate);
        Assert.True(ok, Problems(chain));
    }

    [Fact]
    public void ACertificateIsGoodForItsAddressesAndLosesItsValueWhenOneIsMissingOrItGetsOld()
    {
        using LeafCertificate leaf = Make().IssueLeaf(new[] { Ip1 });

        Assert.True(leaf.IsGoodFor(new[] { Ip1 }, _now));
        Assert.True(leaf.IsGoodFor(Array.Empty<IPAddress>(), _now));
        Assert.False(leaf.IsGoodFor(new[] { Ip1, Ip2 }, _now));          // a new address on the PC: the certificate has to be made again
        Assert.False(leaf.IsGoodFor(new[] { Ip1 }, _now.AddDays(370)));  // twenty days left: made again
    }

    [Fact]
    public void TheDemoAuthorityIsKeptInAFileForTheNextRun()
    {
        LocalCa a = Make();
        _ = a.Authority();

        Assert.True(File.Exists(Path.Combine(_dir, "ca-demo.pfx")));
        Assert.Equal(a.AuthorityFingerprint(), Make().AuthorityFingerprint());
    }
}

/// <summary>The real stores of Windows: the certificate store of the computer, the firewall, shutdown.exe. Run on the CI runner (Windows, administrator).</summary>
[Collection("system")]
public class RemoteSystemTests
{
    private static bool IsAdministrator()
    {
        using WindowsIdentity id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    [Fact]
    public void TheMachineStoreKeepsAnAuthorityWhoseKeyCannotBeCopiedOut()
    {
        Assert.True(IsAdministrator(), "these tests need an administrator, like the CI runner");
        DateTime real = DateTime.UtcNow;
        DateTime now = new(real.Ticks - real.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
        string subject = "CN=ZerkiWatch Test CA " + Guid.NewGuid().ToString("N");
        var keeper = new MachineStoreCa(subject);
        X509Certificate2? created = null;
        try
        {
            Assert.Null(keeper.Find(now));

            created = keeper.Create(now);
            Assert.Equal(subject, created.Subject);
            Assert.True(created.HasPrivateKey);

            using X509Certificate2? found = keeper.Find(now);
            Assert.NotNull(found);
            Assert.Equal(created.Thumbprint, found!.Thumbprint);
            Assert.True(found.HasPrivateKey);
            Assert.ThrowsAny<CryptographicException>(() => found.Export(X509ContentType.Pfx, "not possible"));   // NonExportable, like the old authority

            // it signs a server certificate that chains to it
            var ca = new LocalCa(keeper, () => now);
            using LeafCertificate leaf = ca.IssueLeaf(new[] { IPAddress.Parse("192.168.1.20") });
            using var chain = new X509Chain();
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            chain.ChainPolicy.CustomTrustStore.Add(new X509Certificate2(found.RawData));
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            bool ok = chain.Build(leaf.Certificate);
            Assert.True(ok, string.Join("; ", chain.ChainStatus.Select(s => s.Status + " " + s.StatusInformation)));
            Assert.False(ca.CreatedNow);   // it was found, not made again
        }
        finally
        {
            if (created != null) keeper.Remove(created);
        }
        Assert.Null(keeper.Find(now));   // cleaned up
    }

    [Fact]
    public void TheFirewallRuleIsMadeReplacedAndRemoved()
    {
        Assert.True(IsAdministrator(), "these tests need an administrator, like the CI runner");
        string id = Guid.NewGuid().ToString("N").Substring(0, 8);
        string group = "ZerkiWatch-Test-" + id;
        string name = "ZerkiWatch test rule " + id;
        var fw = new WindowsRemoteFirewall(group, name);
        try
        {
            Assert.False(fw.Exists());

            fw.Allow(18765);
            Assert.True(fw.Exists());
            dynamic policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", true)!)!;
            dynamic rule = policy.Rules.Item(name);
            Assert.Equal("18765", (string)rule.LocalPorts);
            Assert.Equal("LocalSubnet", (string)rule.RemoteAddresses);   // the home network only
            Assert.Equal(6, (int)rule.Protocol);                         // TCP
            Assert.Equal(1, (int)rule.Action);                           // allow
            Assert.Equal(1, (int)rule.Direction);                        // inbound
            Assert.True((bool)rule.Enabled);
            Assert.Equal(group, (string)rule.Grouping);

            fw.Allow(18766);   // again: replaced, not doubled
            dynamic again = policy.Rules.Item(name);
            Assert.Equal("18766", (string)again.LocalPorts);
            int same = 0;
            foreach (object r in (System.Collections.IEnumerable)policy.Rules)
            {
                dynamic d = r;
                if ((string)d.Name == name) same++;
            }
            Assert.Equal(1, same);

            fw.Remove();
            Assert.False(fw.Exists());
        }
        finally
        {
            fw.Remove();
        }
    }

    [Fact]
    public void CancellingAShutdownThatWasNotAnnouncedIsNotAnError()
    {
        string? error = new WindowsPowerActions().CancelShutdown();

        Assert.Null(error);
    }
}
