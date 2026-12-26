using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PhoneMirror.Services;

/// <summary>
/// El certificado del acceso web, propio de este equipo: cifra lo que va por la red (la pantalla del
/// movil y la contraseña). Como no lo firma ninguna autoridad, el navegador avisa la primera vez.
/// </summary>
public static class WebCertificate
{
    internal static string FilePath => Path.Combine(Path.GetDirectoryName(WebAccessSettings.FilePath)!, "web.pfx");

    public static X509Certificate2 LoadOrCreate()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var saved = Open(ProtectedData.Unprotect(File.ReadAllBytes(FilePath), null, DataProtectionScope.CurrentUser));
                if (saved.NotAfter > DateTime.Now.AddDays(7))
                    return saved;
                saved.Dispose();
            }
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            // De otra cuenta de Windows o estropeado: se hace otro.
        }

        var pfx = Create();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllBytes(FilePath, ProtectedData.Protect(pfx, null, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Sin guardar: el navegador volvera a avisar la proxima vez.
        }

        return Open(pfx);
    }

    private static X509Certificate2 Open(byte[] pfx) => X509CertificateLoader.LoadPkcs12(pfx, null);

    private static byte[] Create()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=sOC Phone Mirror", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        // Los navegadores no admiten certificados de mas de 825 dias.
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(800));
        return certificate.Export(X509ContentType.Pkcs12);
    }
}
