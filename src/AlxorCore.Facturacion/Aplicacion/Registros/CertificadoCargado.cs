using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Un certificado electrónico leído de un fichero .pfx o .p12.</summary>
/// <param name="Contenido">El certificado, su clave privada y los de quien lo emite, sin contraseña: se guarda cifrado.</param>
/// <param name="Nif">El de la entidad si es suyo o de su representante; si no, el de la persona.</param>
/// <param name="DeSello">Sello electrónico de entidad, no de una persona.</param>
public sealed record CertificadoCargado(byte[] Contenido, string Titular, string? Nif, string Emisor, DateTimeOffset Desde, DateTimeOffset Hasta, bool DeSello, string Huella)
{
    private const string NombreComun = "2.5.4.3", NumeroDeSerie = "2.5.4.5", NombreDePila = "2.5.4.42", Organizacion = "2.5.4.10", IdentificadorOrganizacion = "2.5.4.97";

    /// <summary>La declaración de los certificados cualificados de sello electrónico (ETSI EN 319 412-5): id-etsi-qct-eseal.</summary>
    private static readonly byte[] TipoSello = [0x06, 0x07, 0x04, 0x00, 0x8E, 0x46, 0x01, 0x06, 0x02];

    /// <summary>Con el que se lee y se usa la clave privada. En Windows la conexión no admite una clave que solo esté en memoria.</summary>
    public static X509KeyStorageFlags Almacen => OperatingSystem.IsWindows() ? X509KeyStorageFlags.UserKeySet : X509KeyStorageFlags.EphemeralKeySet;

    public static Resultado<CertificadoCargado> Leer(byte[] fichero, string? clave, DateTimeOffset ahora)
    {
        var todos = new X509Certificate2Collection();
        try
        {
            try
            {
                todos.Import(fichero, clave, Almacen | X509KeyStorageFlags.Exportable);
            }
            catch (CryptographicException)
            {
                return No("verifactu.certificado_ilegible", "No se puede leer el certificado: la contraseña no es correcta o el fichero no es un .pfx o .p12.");
            }

            if (todos.FirstOrDefault(c => c.HasPrivateKey) is not { } suyo)
            {
                return No("verifactu.certificado_sin_clave", "El certificado no incluye la clave privada: debe exportarse con ella.");
            }

            if (suyo.NotAfter.ToUniversalTime() <= ahora.UtcDateTime)
            {
                return No("verifactu.certificado_caducado", $"El certificado caducó el {suyo.NotAfter:dd/MM/yyyy}.");
            }

            if (suyo.NotBefore.ToUniversalTime() > ahora.UtcDateTime.AddDays(1))
            {
                return No("verifactu.certificado_futuro", $"El certificado no es válido hasta el {suyo.NotBefore:dd/MM/yyyy}.");
            }

            var datos = suyo.SubjectName.EnumerateRelativeDistinguishedNames().Where(d => !d.HasMultipleElements)
                .GroupBy(d => d.GetSingleElementType().Value ?? string.Empty).ToDictionary(g => g.Key, g => g.First().GetSingleElementValue() ?? string.Empty);
            var emisor = suyo.IssuerName.EnumerateRelativeDistinguishedNames().Where(d => !d.HasMultipleElements)
                .GroupBy(d => d.GetSingleElementType().Value ?? string.Empty).ToDictionary(g => g.Key, g => g.First().GetSingleElementValue() ?? string.Empty);
            var deEntidad = datos.TryGetValue(IdentificadorOrganizacion, out var entidad);
            return Resultado.Ok(new CertificadoCargado(
                todos.Export(X509ContentType.Pfx)!,
                Recortar(datos.GetValueOrDefault(NombreComun) ?? suyo.Subject, 200),
                Identificacion(entidad) ?? Identificacion(datos.GetValueOrDefault(NumeroDeSerie)),
                Recortar(emisor.GetValueOrDefault(NombreComun) ?? emisor.GetValueOrDefault(Organizacion) ?? suyo.Issuer, 200),
                suyo.NotBefore.ToUniversalTime(), suyo.NotAfter.ToUniversalTime(),
                suyo.Extensions.Any(e => e.Oid?.Value == "1.3.6.1.5.5.7.1.3" && e.RawData.AsSpan().IndexOf(TipoSello) >= 0) || (deEntidad && !datos.ContainsKey(NombreDePila) && !datos.ContainsKey(NumeroDeSerie)),
                suyo.Thumbprint));
        }
        finally
        {
            foreach (var c in todos)
            {
                c.Dispose();
            }
        }
    }

    /// <summary>«VATES-B12345674» y «IDCES-12345678Z» son un NIF con quién lo da delante (ETSI EN 319 412-1).</summary>
    private static string? Identificacion(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var nif = Nucleo.Comun.Nif.Compactar(texto[(texto.IndexOf('-', StringComparison.Ordinal) + 1)..]);
        return Nucleo.Comun.Nif.Clasificar(nif) is null ? null : nif;
    }

    private static string Recortar(string texto, int maximo) => texto.Length > maximo ? texto[..maximo] : texto;

    private static Resultado<CertificadoCargado> No(string codigo, string mensaje) => Resultado.Fallo<CertificadoCargado>(Error.Validacion(codigo, mensaje));
}
