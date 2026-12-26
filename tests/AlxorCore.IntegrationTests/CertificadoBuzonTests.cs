using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AlxorCore.Recepcion.Infraestructura;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Qué certificados del servidor de correo se admiten al leer el buzón de facturas.</summary>
public sealed class CertificadoBuzonTests
{
    [Fact]
    public void Se_admite_el_de_una_autoridad_de_confianza_aunque_no_se_pueda_consultar_si_esta_revocado()
    {
        var (autoridad, servidor) = Certificados(caducado: false);
        using var cadena = Cadena(servidor, autoridad);

        cadena.ChainStatus.Select(e => e.Status).Should().Contain(X509ChainStatusFlags.RevocationStatusUnknown);
        LectorCorreoImap.EsDeConfianza(cadena, SslPolicyErrors.RemoteCertificateChainErrors).Should().BeTrue();
        LectorCorreoImap.EsDeConfianza(cadena, SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNameMismatch).Should().BeFalse("es de otro servidor");
        LectorCorreoImap.EsDeConfianza(null, SslPolicyErrors.None).Should().BeTrue();
        LectorCorreoImap.EsDeConfianza(null, SslPolicyErrors.RemoteCertificateNotAvailable).Should().BeFalse();
        LectorCorreoImap.EsDeConfianza(null, SslPolicyErrors.RemoteCertificateChainErrors).Should().BeFalse();
    }

    [Fact]
    public void No_se_admite_el_caducado_ni_el_de_una_autoridad_desconocida()
    {
        var (autoridad, caducado) = Certificados(caducado: true);
        using var fueraDePlazo = Cadena(caducado, autoridad);
        LectorCorreoImap.EsDeConfianza(fueraDePlazo, SslPolicyErrors.RemoteCertificateChainErrors).Should().BeFalse();

        var (_, ajeno) = Certificados(caducado: false);
        using var desconocida = Cadena(ajeno, autoridad);
        LectorCorreoImap.EsDeConfianza(desconocida, SslPolicyErrors.RemoteCertificateChainErrors).Should().BeFalse();
    }

    private static X509Chain Cadena(X509Certificate2 certificado, X509Certificate2 deConfianza)
    {
        var cadena = new X509Chain { ChainPolicy = { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.Online, UrlRetrievalTimeout = TimeSpan.FromSeconds(1) } };
        cadena.ChainPolicy.CustomTrustStore.Add(deConfianza);
        cadena.Build(certificado).Should().BeFalse();
        return cadena;
    }

    private static (X509Certificate2 Autoridad, X509Certificate2 Servidor) Certificados(bool caducado)
    {
        var ahora = DateTimeOffset.UtcNow;
        var raiz = new CertificateRequest("CN=Autoridad de pruebas", ECDsa.Create(ECCurve.NamedCurves.nistP256), HashAlgorithmName.SHA256);
        raiz.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        var autoridad = raiz.CreateSelfSigned(ahora.AddYears(-1), ahora.AddYears(1));
        var peticion = new CertificateRequest("CN=imap.empresa.example", ECDsa.Create(ECCurve.NamedCurves.nistP256), HashAlgorithmName.SHA256);
        return (autoridad, peticion.Create(autoridad, ahora.AddMonths(-6), caducado ? ahora.AddDays(-1) : ahora.AddMonths(6), [1, 2, 3, 4]));
    }
}
