using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Gamma.Erp.Api.Auth;

/// <summary>
/// The sign-in's signing and encryption certificates when the host gives none (Auth:SigningCertificate / Auth:EncryptionCertificate): made once,
/// self-signed, and kept in the server's keys folder (DataProtection:KeysFolder, a volume in the container), so a restart or a new container
/// keeps everyone signed in, and replicas sharing the folder accept each other's tokens. Throwaway keys that die with the process are used only
/// when there is no keys folder at all (a local run).
/// </summary>
internal static class HostCertificates
{
    /// <summary>The certificate kept as <c>auth-{name}.pfx</c> in <paramref name="folder"/>, made there first when it is not.</summary>
    public static X509Certificate2 LoadOrCreate(string folder, string name, X509KeyUsageFlags usage)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"auth-{name}.pfx");
        if (!File.Exists(path))
        {
            using var key = RSA.Create(2048);
            var request = new CertificateRequest($"CN=Gamma ERP sign-in {name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509KeyUsageExtension(usage, critical: true));
            using var made = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(20));
            var temporary = Path.Combine(folder, $"auth-{name}.{Guid.NewGuid():N}.tmp");
            File.WriteAllBytes(temporary, made.Export(X509ContentType.Pfx));
            try
            {
                // Two replicas starting together: the first one's file is kept and both use it.
                File.Move(temporary, path, overwrite: false);
            }
            catch (IOException) when (File.Exists(path))
            {
                File.Delete(temporary);
            }
        }

        return X509CertificateLoader.LoadPkcs12FromFile(path, password: null, X509KeyStorageFlags.EphemeralKeySet);
    }
}
