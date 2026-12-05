using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Sensei.Host.ModelConnections;

namespace Sensei.Api.IntegrationTests;

public sealed class ModelCredentialProtectionTests
{
    private sealed class EnvironmentStub : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "Test";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
    private static IConfiguration Config(Dictionary<string, string?> values) => new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    private static string Certificate(string root, string name)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=model-protection-test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        var path = Path.Combine(root, name + ".pfx"); File.WriteAllBytes(path, cert.Export(X509ContentType.Pfx, "test-password")); return path;
    }
    [Fact]
    public void Production_requires_explicit_persistent_certificate_protection()
    {
        Assert.Throws<InvalidOperationException>(() => new ModelCredentialProtection(Config([]), new EnvironmentStub()));
        Assert.Throws<InvalidOperationException>(() => new ModelCredentialProtection(Config(new() { ["ModelCredentials:KeyRingPath"] = Path.GetTempPath() }), new EnvironmentStub()));
    }
    [Fact]
    public void Dedicated_ring_restores_after_restart_backup_and_certificate_renewal()
    {
        var root = Path.Combine(Path.GetTempPath(), "sensei-model-protection-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var cert = Certificate(root, "active"); var ring = Path.Combine(root, "ring");
            var values = new Dictionary<string, string?> { ["ModelCredentials:KeyRingPath"] = ring, ["ModelCredentials:CertificatePath"] = cert, ["ModelCredentials:CertificatePassword"] = "test-password" };
            var company = Guid.NewGuid(); const string secret = "fixture-model-secret"; string cipher;
            var global = new EphemeralDataProtectionProvider().CreateProtector("existing-gitlab"); var existing = global.Protect("existing-client-secret");
            using (var first = new ModelCredentialProtection(Config(values), new EnvironmentStub())) cipher = first.Protect(company, secret);
            var files = Directory.GetFiles(ring, "*.xml"); Assert.NotEmpty(files);
            foreach (var file in files) { var xml = File.ReadAllText(file); Assert.Contains("encryptedSecret", xml); Assert.DoesNotContain(secret, xml); }
            using (var restart = new ModelCredentialProtection(Config(values), new EnvironmentStub())) { Assert.True(restart.Readable(company, cipher)); Assert.False(restart.Readable(Guid.NewGuid(), cipher)); }
            var restored = Path.Combine(root, "restored"); Directory.CreateDirectory(restored);
            foreach (var file in files) File.Copy(file, Path.Combine(restored, Path.GetFileName(file)));
            values["ModelCredentials:KeyRingPath"] = restored;
            values["ModelCredentials:CertificatePath"] = Certificate(root, "replacement");
            values["ModelCredentials:DecryptionCertificates:0:Path"] = cert;
            values["ModelCredentials:DecryptionCertificates:0:Password"] = "test-password";
            using (var recovery = new ModelCredentialProtection(Config(values), new EnvironmentStub())) Assert.True(recovery.Readable(company, cipher));
            Assert.Equal("existing-client-secret", global.Unprotect(existing));
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
