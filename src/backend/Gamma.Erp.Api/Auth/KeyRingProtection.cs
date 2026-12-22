using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gamma.Erp.Api.Auth;

/// <summary>
/// The key ring in the keys folder (DataProtection:KeysFolder) seals the sign-in cookies and every company's stored bank, card, e-invoicing and
/// fiscal secrets. With a certificate from the host (DataProtection:Certificate, a PFX with DataProtection:CertificatePassword, kept outside the
/// keys volume, e.g. in /certs) every key is encrypted with it on disk: someone who copies the volume gets keys they cannot open.
///
/// Keys written before the certificate was set are encrypted in place at the start, so the secrets already sealed with them stay readable and stop
/// being readable from the files alone. A certificate that is replaced is named in DataProtection:PreviousCertificate (and its password), so the keys
/// it encrypted are still opened while new ones use the new certificate. Without a certificate nothing changes, and the start says so.
/// </summary>
internal static class KeyRingProtection
{
    // The names the key ring itself writes and reads (an encrypted master key is an encryptedSecret element naming its decryptor).
    private static readonly XNamespace Markers = "http://schemas.asp.net/2015/03/dataProtection";
    private static readonly XName RequiresEncryption = Markers + "requiresEncryption";
    private static readonly XName EncryptedSecret = Markers + "encryptedSecret";
    private const string DecryptorType = "decryptorType";

    public static void Configure(IDataProtectionBuilder builder, IConfiguration configuration, string keysFolder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);
        var section = configuration.GetSection("DataProtection");
        if (section["Certificate"] is not { Length: > 0 } path)
        {
            Console.WriteLine("The key ring in the keys folder is not encrypted (no DataProtection:Certificate): whoever copies the folder can open the "
                + "stored bank, card and e-invoicing secrets. Give the server a certificate (deploy/README.md, DATA_PROTECTION_CERTIFICATE).");
            return;
        }

        var certificate = X509CertificateLoader.LoadPkcs12FromFile(path, section["CertificatePassword"], X509KeyStorageFlags.EphemeralKeySet);
        if (!certificate.HasPrivateKey)
        {
            throw new InvalidOperationException($"DataProtection:Certificate {path} has no private key: the key ring could not be opened again.");
        }

        var readable = new List<X509Certificate2> { certificate };
        if (section["PreviousCertificate"] is { Length: > 0 } previous)
        {
            readable.Add(X509CertificateLoader.LoadPkcs12FromFile(previous, section["PreviousCertificatePassword"], X509KeyStorageFlags.EphemeralKeySet));
        }

        var encrypted = EncryptPlainKeys(keysFolder, certificate);
        if (encrypted > 0)
        {
            Console.WriteLine($"Encrypted {encrypted} key(s) of the key ring that were written before the certificate was set.");
        }

        builder.ProtectKeysWithCertificate(certificate).UnprotectKeysWithAnyCertificate([.. readable]);
    }

    /// <summary>Encrypts, file by file, the master keys still written in clear; each file is replaced whole, so a key is never half written.</summary>
    private static int EncryptPlainKeys(string keysFolder, X509Certificate2 certificate)
    {
        if (!Directory.Exists(keysFolder))
        {
            return 0;
        }

        var encryptor = new CertificateXmlEncryptor(certificate, NullLoggerFactory.Instance);
        var count = 0;
        foreach (var file in Directory.EnumerateFiles(keysFolder, "key-*.xml"))
        {
            var key = XDocument.Load(file, LoadOptions.PreserveWhitespace);
            var plain = key.Descendants().Where(e => (bool?)e.Attribute(RequiresEncryption) == true).ToList();
            if (plain.Count == 0)
            {
                continue;
            }

            foreach (var element in plain)
            {
                var info = encryptor.Encrypt(new XElement(element));
                element.ReplaceWith(new XElement(EncryptedSecret, new XAttribute(DecryptorType, info.DecryptorType.AssemblyQualifiedName!), info.EncryptedElement));
            }

            var temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            key.Save(temporary, SaveOptions.DisableFormatting);
            File.Move(temporary, file, overwrite: true);
            count++;
        }

        return count;
    }
}
