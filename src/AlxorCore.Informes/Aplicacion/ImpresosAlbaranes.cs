using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>La lista de albaranes de venta, en papel y en hoja de cálculo.</summary>
public static class ImpresosAlbaranes
{
    /// <summary>El estado de un albarán, como se lee.</summary>
    public static string Estado(string estado) => estado switch
    {
        nameof(EstadoAlbaranVenta.PendienteValorar) => "Sin precio",
        nameof(EstadoAlbaranVenta.PendienteFacturar) => "Sin facturar",
        nameof(EstadoAlbaranVenta.FacturadoParcial) => "Facturado en parte",
        nameof(EstadoAlbaranVenta.Facturado) => "Facturado",
        nameof(EstadoAlbaranVenta.SinFactura) => "Cerrado sin factura",
        nameof(EstadoAlbaranVenta.Anulado) => "Anulado",
        nameof(EstadoAlbaranVenta.Devuelto) => "Devuelto",
        _ => estado,
    };

    public static InformePdf Lista(ListaAlbaranesVenta lista, string? subtitulo)
    {
        ArgumentNullException.ThrowIfNull(lista);
        var vigentes = lista.Albaranes.Where(a => a.Estado != nameof(EstadoAlbaranVenta.Anulado)).ToList();
        return new InformePdf("Albaranes de venta", subtitulo,
            [Col("Fecha", 1.1f), Col("Número", 1.4f), Col("Cliente", 2.6f), Col("Pedido", 1.5f), Col("Referencia", 1.4f), Col("Estado", 1.4f), Col("Factura", 1.5f), Cifra("Base"), Cifra("Sin facturar")],
            lista.Albaranes.Select(a => Celdas(Fecha(a.Fecha), a.NumeroCompleto, a.FacturarANombre is { } paga ? $"{a.ClienteNombre} (se factura a {paga})" : a.ClienteNombre, Numeros(a.Pedidos), a.Referencia ?? "", Estado(a.Estado), Numeros(a.Facturas),
                Redondeo.Formatear(a.Base), Redondeo.Formatear(a.BasePendiente))).ToList(),
            ["Total", "", "", "", "", "", "", Redondeo.Formatear(vigentes.Sum(a => a.Base)), Redondeo.Formatear(vigentes.Sum(a => a.BasePendiente))]);
    }

    public static string CsvLista(ListaAlbaranesVenta lista)
    {
        ArgumentNullException.ThrowIfNull(lista);
        return Csv(["Fecha", "Número", "Cliente", "Cliente de facturación", "Referencia", "Estado", "Pedidos", "Facturas", "Comercial", "Almacén", "Transportista", "Dirección de envío", "Líneas", "Líneas sin precio", "Base", "Sin facturar"],
            lista.Albaranes.Select(a => new string?[] { Fecha(a.Fecha), a.NumeroCompleto, a.ClienteNombre, a.FacturarANombre ?? a.ClienteNombre, a.Referencia, Estado(a.Estado), Numeros(a.Pedidos), Numeros(a.Facturas),
                a.ComercialNombre, a.AlmacenNombre, a.TransportistaNombre, a.DireccionEnvio, Num(a.Lineas), Num(a.SinPrecio), Num(a.Base), Num(a.BasePendiente) }));
    }

    private static string Numeros(IReadOnlyList<DocumentoVinculado> documentos) => string.Join(", ", documentos.Select(d => d.Numero));
}
