using AlxorCore.Compras.Aplicacion;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;
using static AlxorCore.Informes.Aplicacion.ImpresoDocumentosPendientes;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Los documentos de compra pendientes en papel y en hoja de cálculo.</summary>
public static class ImpresoComprasPendientes
{
    /// <param name="filtros">Los que se han aplicado, ya escritos. Vacío = ninguno.</param>
    /// <param name="resumen">Solo los totales de cada grupo.</param>
    public static InformePdf Pedidos(InformePendientes<LineaPorRecibir> datos, string filtros, bool resumen = false) => Componer(datos, "PEDIDOS DE COMPRA PENDIENTES DE RECIBIR", filtros, resumen,
        [Col("Pedido", 1.6f), Col("Prevista", 1.35f), Cifra("Retraso", 0.85f), Col("Proveedor", 2.6f), Col("Artículo", 3.4f), Cifra("Pedida", 1f), Cifra("Recibida", 1.05f), Cifra("Pendiente", 1.25f), Cifra("Kg netos", 1.05f), Cifra("Importe", 1.35f)],
        l =>
        [
            l.Pedido, Fecha(l.FechaPrevista), l.DiasDeRetraso > 0 ? Entero(l.DiasDeRetraso) : "", l.Proveedor, l.Codigo is { Length: > 0 } codigo ? $"{codigo} · {l.Descripcion}" : l.Descripcion, Cantidad(l.Pedida), Cantidad(l.Recibida),
            ConUnidad(l.Pendiente, l.Unidad), Num(l.Kilos), Redondeo.Formatear(l.Importe),
        ],
        (nombre, t) => ["", "", "", nombre, ImpresoDocumentosPendientes.Documentos(t, "pedido", "pedidos"), "", "", Num(t.Cantidad), Num(t.Kilos), Redondeo.Formatear(t.Importe)]);

    public static InformePdf Albaranes(InformePendientes<AlbaranPorFacturar> datos, string filtros, bool resumen = false)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var conCuenta = SeContabilizan(datos);
        return Componer(datos, "ALBARANES DE COMPRA PENDIENTES DE FACTURAR", filtros, resumen,
            [Col("Albarán", 1.7f), Col("Fecha", 1.35f), Cifra("Días", 0.7f), Col("Proveedor", 3f), Col("Número del proveedor", 1.9f), Col("Pedido", 1.7f), Col("Situación", 1.5f), Col("Plazo", 1.35f), .. SoloSi(conCuenta, Cifra("Contabilizado", 1.5f)), Cifra("Pendiente", 1.4f)],
            a =>
            [
                a.Numero, Fecha(a.Fecha), Entero(a.Dias), a.Proveedor, a.Referencia ?? "", string.Join(", ", a.Pedidos.Select(p => p.NumeroCompleto)), NombrePendientes.De(a.Situacion), Fecha(a.Plazo),
                .. SoloSi(conCuenta, a.Contabilizado is true ? Redondeo.Formatear(a.EnCuenta) : ""), Redondeo.Formatear(a.Importe),
            ],
            (nombre, t) => ["", "", "", nombre, "", "", ImpresoDocumentosPendientes.Documentos(t, "albarán", "albaranes"), "", .. SoloSi(conCuenta, ""), Redondeo.Formatear(t.Importe)]);
    }

    public static InformePdf Devoluciones(InformePendientes<DevolucionSinCompensar> datos, string filtros, bool resumen = false) => Componer(datos, "DEVOLUCIONES A PROVEEDOR PENDIENTES", filtros, resumen,
        [Col("Devolución", 1.7f), Col("Salida", 1.35f), Cifra("Días", 0.7f), Col("Proveedor", 2.8f), Col("Artículos", 3f), Col("Causa", 2.2f), Col("Autorización", 1.4f), Col("Situación", 2f), Cifra("Pendiente", 1.4f)],
        d => [d.Numero, Fecha(d.FechaSalida), Entero(d.Dias), d.Proveedor, d.Articulos, GenerarPdfDevolucionCompra.NombreDe(d.Causa), d.Autorizacion ?? "", NombrePendientes.De(d.Situacion), Redondeo.Formatear(d.Importe)],
        (nombre, t) => ["", "", "", nombre, "", "", "", ImpresoDocumentosPendientes.Documentos(t, "devolución", "devoluciones"), Redondeo.Formatear(t.Importe)]);

    public static string CsvPedidos(InformePendientes<LineaPorRecibir> datos) => Hoja(datos,
        ["Pedido", "Fecha", "Fecha prevista", "Días de retraso", "Enviado", "Reclamado", "Proveedor", "Referencia", "Comprador", "Almacén", "Código", "Referencia del proveedor", "Artículo", "Familia", "Unidad", "Pedida", "Recibida", "Facturada", "Pendiente",
            "Pendiente en existencias", "Unidad de existencias", "Kilos netos", "Importe"],
        l =>
        [
            l.Pedido, Fecha(l.Fecha), Fecha(l.FechaPrevista), Entero(l.DiasDeRetraso), l.Enviado ? "Sí" : "No", Fecha(l.Reclamado), l.Proveedor, l.Referencia, l.Comprador, l.Almacen, l.Codigo, l.ReferenciaProveedor, l.Descripcion, l.Familia, l.Unidad,
            Num(l.Pedida), Num(l.Recibida), Num(l.Facturada), Num(l.Pendiente), Num(l.PendienteBase), l.UnidadBase, Num(l.Kilos), Num(l.Importe),
        ]);

    public static string CsvAlbaranes(InformePendientes<AlbaranPorFacturar> datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var conCuenta = SeContabilizan(datos);
        return Hoja(datos,
            [
                "Albarán", "Fecha", "Días", "Proveedor", "Número del proveedor", "Pedidos", "Almacén", "Situación", "Líneas sin precio", "Plazo de factura", .. SoloSi(conCuenta, "Contabilizado"), .. SoloSi(conCuenta, "Importe contabilizado"), "Base",
                "Pendiente",
            ],
            a =>
            [
                a.Numero, Fecha(a.Fecha), Entero(a.Dias), a.Proveedor, a.Referencia, string.Join(", ", a.Pedidos.Select(p => p.NumeroCompleto)), a.Almacen, NombrePendientes.De(a.Situacion), Entero(a.SinPrecio), Fecha(a.Plazo),
                .. SoloSi(conCuenta, a.Contabilizado is true ? "Sí" : "No"), .. SoloSi(conCuenta, Num(a.EnCuenta)), Num(a.Base), Num(a.Importe),
            ]);
    }

    public static string CsvDevoluciones(InformePendientes<DevolucionSinCompensar> datos) => Hoja(datos,
        ["Devolución", "Fecha", "Salida", "Días", "Proveedor", "Referencia", "Autorización", "Causa", "Artículos", "Albaranes", "Situación", "Total", "Pendiente"],
        d =>
        [
            d.Numero, Fecha(d.Fecha), Fecha(d.FechaSalida), Entero(d.Dias), d.Proveedor, d.Referencia, d.Autorizacion, GenerarPdfDevolucionCompra.NombreDe(d.Causa), d.Articulos, string.Join(", ", d.Albaranes.Select(a => a.NumeroCompleto)),
            NombrePendientes.De(d.Situacion), Num(d.Total), Num(d.Importe),
        ]);

    private static bool SeContabilizan(InformePendientes<AlbaranPorFacturar> datos) => datos.Grupos.SelectMany(g => g.Lineas).Any(a => a.Contabilizado is not null);

    private static T[] SoloSi<T>(bool sale, T uno) => sale ? [uno] : [];
}
