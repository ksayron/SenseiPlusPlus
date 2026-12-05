using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;

namespace Sensei.Host.ModelConnections;

// This provider deliberately does not replace the host's IDataProtectionProvider.
public sealed class ModelCredentialProtection : IDisposable
{
    private readonly IDataProtectionProvider provider;
    private readonly X509Certificate2? certificate;
    private readonly List<X509Certificate2> previousCertificates = [];
    private const string ApplicationName = "Sensei.CompanyModelCredentials.v1";

    public ModelCredentialProtection(IConfiguration configuration, IHostEnvironment environment)
    {
        var generatingDocument = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";
        if (environment.IsEnvironment("Testing") || generatingDocument)
        {
            provider = new EphemeralDataProtectionProvider();
            return;
        }

        var directory = configuration["ModelCredentials:KeyRingPath"];
        if (string.IsNullOrWhiteSpace(directory) && environment.IsDevelopment() && OperatingSystem.IsWindows())
            directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sensei++", "ModelCredentialKeys");
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory))
            throw new InvalidOperationException("ModelCredentials requires an absolute persistent KeyRingPath.");

        var path = configuration["ModelCredentials:CertificatePath"];
        if (!string.IsNullOrWhiteSpace(path))
        {
            if (!Path.IsPathFullyQualified(path)) throw new InvalidOperationException("ModelCredentials requires an absolute CertificatePath.");
            certificate = X509CertificateLoader.LoadPkcs12FromFile(path, configuration["ModelCredentials:CertificatePassword"], X509KeyStorageFlags.EphemeralKeySet);
            if (!certificate.HasPrivateKey) throw new InvalidOperationException("ModelCredentials requires a certificate with its private key.");
            foreach (var item in configuration.GetSection("ModelCredentials:DecryptionCertificates").GetChildren())
            {
                var previousPath = item["Path"];
                if (string.IsNullOrWhiteSpace(previousPath) || !Path.IsPathFullyQualified(previousPath))
                    throw new InvalidOperationException("ModelCredentials requires absolute decryption certificate paths.");
                var previous = X509CertificateLoader.LoadPkcs12FromFile(previousPath, item["Password"], X509KeyStorageFlags.EphemeralKeySet);
                if (!previous.HasPrivateKey) { previous.Dispose(); throw new InvalidOperationException("A decryption certificate requires its private key."); }
                previousCertificates.Add(previous);
            }
        }
        else if (!environment.IsDevelopment() || !OperatingSystem.IsWindows())
            throw new InvalidOperationException("ModelCredentials requires CertificatePath outside Windows Development.");

        provider = DataProtectionProvider.Create(new DirectoryInfo(directory), options =>
        {
            options.SetApplicationName(ApplicationName);
            if (certificate is not null)
                options.ProtectKeysWithCertificate(certificate).UnprotectKeysWithAnyCertificate([certificate, .. previousCertificates]);
            else if (OperatingSystem.IsWindows()) options.ProtectKeysWithDpapi();
        });
    }

    private IDataProtector Protector(Guid company) => provider.CreateProtector(ApplicationName, company.ToString(), "api-key");
    public string Protect(Guid company, string key) => Protector(company).Protect(key);
    internal string Unprotect(Guid company, string value) => Protector(company).Unprotect(value);
    public bool Readable(Guid company, string value)
    {
        if (value.Length == 0) return false;
        try { return Unprotect(company, value).Length > 0; }
        catch (CryptographicException) { return false; }
    }
    public void Dispose()
    {
        (provider as IDisposable)?.Dispose(); certificate?.Dispose();
        foreach (var previous in previousCertificates) previous.Dispose();
    }
}
