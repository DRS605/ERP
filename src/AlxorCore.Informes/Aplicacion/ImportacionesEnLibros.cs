using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Organizacion.Aplicacion.Modelos;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>
/// Las importaciones en el libro de facturas recibidas: se anota la declaración aduanera, con la propia empresa como emisor. La factura del proveedor extranjero no es necesaria, salvo que se
/// recibiera antes que ella.
/// </summary>
internal static class ImportacionesEnLibros
{
    /// <param name="gastos">Los que computan, de cualquier periodo.</param>
    public static List<GastoDto> Recibidas(IReadOnlyCollection<GastoDto> gastos, EmpresaDto? empresa)
    {
        var despachadas = gastos.Where(g => g.Dua is not null).SelectMany(g => g.Dua!.Facturas.Select(f => (f.FacturaId, g.Fecha))).ToLookup(x => x.FacturaId, x => x.Fecha);
        return gastos.Where(g => !despachadas[g.Id].Any(dua => (dua.Year, dua.Month).CompareTo((g.Fecha.Year, g.Fecha.Month)) <= 0))
            .Select(g => g.Dua is null || empresa is null ? g : g with { ProveedorTexto = empresa.RazonSocial, ProveedorNif = empresa.Nif }).ToList();
    }

    public static string Documento(DatosDua dua) => dua.Clase switch
    {
        ClaseDua.Complementaria => "Liquidación complementaria",
        ClaseDua.Rectificacion => "DUA rectificado",
        _ => "DUA",
    };

    /// <summary>Clave de tipo de factura (L2_RECI): F5, importaciones; LC, liquidación complementaria de aduanas; F6, la factura del proveedor extranjero.</summary>
    public static string? TipoFactura(GastoDto g) => g.Dua is { } dua ? dua.Clase == ClaseDua.Complementaria ? "LC" : "F5" : SinDeclaracion(g) ? "F6" : null;

    /// <summary>Una factura de importación anotada sin su declaración.</summary>
    public static bool SinDeclaracion(GastoDto g) => g is { Importacion: true, Rectificacion: null };

    /// <summary>Clave de régimen (L3.2) de una factura de importación sin asociar a un DUA.</summary>
    public const string ClaveSinDua = "13";
}
