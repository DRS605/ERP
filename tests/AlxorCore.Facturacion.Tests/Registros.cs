using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Dominio;
using RegimenEmpresa = AlxorCore.Organizacion.Dominio.RegimenIva;

namespace AlxorCore.Facturacion.Tests;

/// <summary>Registros de facturación para las pruebas: los hace lo mismo que en el programa, sin base de datos.</summary>
internal static class Registros
{
    public static readonly SistemaInformatico Sistema = new("Map Technology", "B98765431", "Core Evolution", "CE", "1.0", "0001", true, true, false);

    /// <summary>La empresa remite sus registros con efectos.</summary>
    public static readonly DestinoRegistro Remite = new(ModalidadFacturacion.Verifactu, EntornoAeat.Produccion);

    public static EmpresaDto Emisor(string nif = "B44531218", string cp = "46001", RegimenEmpresa regimen = RegimenEmpresa.General, string pais = "ES") =>
        new(Guid.NewGuid(), nif, "Frutas del Turia, S.L.", regimen, "EUR", pais, null, null, default, default, "Calle Mayor 1", cp, "València", "Valencia", null, null, null, null, null, null,
            ModalidadFacturacion: ModalidadFacturacion.Verifactu);

    public static IvaResuelto Iva(string codigo, decimal tipo, ClaseIva clase, string? clave = null, string? calificacion = null) =>
        new(codigo, tipo, 0m, clase, clase.Repercute() ? tipo : 0m, null) { ClaveRegimen = clave, Calificacion = calificacion };

    public static AltaRegistro Contenido(this Factura f, EmpresaDto? emisor = null, params IvaResuelto[] tipos) =>
        ContenidoRegistro.De(f, emisor ?? Emisor(), tipos.ToDictionary(t => t.Codigo, StringComparer.OrdinalIgnoreCase));

    public static string Xml(this AltaRegistro alta, UltimoRegistro? anterior = null)
    {
        var ahora = new DateTimeOffset(2026, 2, 1, 10, 0, 0, TimeSpan.FromHours(1));
        var r = RegistroFacturacion.DeAlta(Guid.NewGuid(), Guid.NewGuid(), alta, anterior, ahora, Remite);
        return XmlRegistro.Alta(alta with { Referencia = r.Id.ToString("N") }, new CierreRegistro(r.Anterior, r.HuellaAnterior, Sistema, r.Generacion, r.Huella));
    }

    public static void RegistrarVerifactu(this Factura f, string nif, string? huellaAnterior, DateTimeOffset ahora) =>
        f.Registrar(RegistroFacturacion.DeAlta(f.EmpresaId, f.Id, f.Contenido(Emisor(nif)), Ultimo(huellaAnterior, ahora), ahora, Remite));

    public static Resultado Anular(this Factura f, string? motivo, string nif, string? huellaAnterior, DateTimeOffset ahora) =>
        f.Anular(motivo, RegistroFacturacion.DeAnulacion(f.EmpresaId, f.Id, new AnulacionRegistro(new IdFactura(nif, f.NumeroCompleto, f.FechaEmision)), Ultimo(huellaAnterior, ahora), ahora, Remite));

    private static UltimoRegistro? Ultimo(string? huella, DateTimeOffset en) => huella is null ? null : new UltimoRegistro(1, null, huella, en);
}
