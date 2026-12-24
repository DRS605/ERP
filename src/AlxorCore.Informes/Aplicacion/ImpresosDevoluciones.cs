using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>La lista de devoluciones de venta, en papel y en hoja de cálculo.</summary>
public static class ImpresosDevoluciones
{
    /// <summary>El estado de una devolución, como se lee.</summary>
    public static string Estado(EstadoDevolucionVenta estado) => estado switch
    {
        EstadoDevolucionVenta.PorRecibir => "Por recibir",
        EstadoDevolucionVenta.PorAbonar => "Pendiente de abonar",
        EstadoDevolucionVenta.Abonada => "Abonada",
        EstadoDevolucionVenta.Descontada => "Descontada antes de facturar",
        EstadoDevolucionVenta.SinAbono => "Cerrada sin abono",
        EstadoDevolucionVenta.Anulada => "Anulada",
        _ => estado.ToString(),
    };

    public static InformePdf Lista(ListaDevolucionesVenta lista, string? subtitulo)
    {
        ArgumentNullException.ThrowIfNull(lista);
        var vigentes = lista.Devoluciones.Where(d => d.Estado != EstadoDevolucionVenta.Anulada).ToList();
        return new InformePdf("Devoluciones de venta", subtitulo,
            [Col("Fecha", 1.25f), Col("Número", 1.5f), Col("Cliente", 2.2f), Col("Artículos", 2.2f), Col("Motivo", 1.6f), Col("Documento", 1.65f), Col("Estado", 1.4f), Col("Abonada en", 1.5f), Cifra("Base"), Cifra("Pendiente de abonar", 1.25f)],
            lista.Devoluciones.Select(d => Celdas(Fecha(d.Fecha), d.NumeroCompleto, d.FacturarANombre is { } paga ? $"{d.ClienteNombre} (se abona a {paga})" : d.ClienteNombre, d.Articulos, d.MotivoNombre,
                Numeros([.. d.Albaranes, .. d.Facturas]), Estado(d.Estado), Numeros(d.Abonos), Redondeo.Formatear(d.Base), Redondeo.Formatear(d.BasePorAbonar))).ToList(),
            ["Total", "", "", "", "", "", "", "", Redondeo.Formatear(vigentes.Sum(d => d.Base)), Redondeo.Formatear(vigentes.Sum(d => d.BasePorAbonar))]);
    }

    public static string CsvLista(ListaDevolucionesVenta lista)
    {
        ArgumentNullException.ThrowIfNull(lista);
        return Csv(["Fecha", "Número", "Recibida", "Cliente", "Cliente de facturación", "Referencia", "Estado", "Motivo", "Artículos", "Albaranes", "Facturas", "Abonada en", "Almacén", "Transportista", "Líneas", "Base", "Pendiente de abonar"],
            lista.Devoluciones.Select(d => new string?[] { Fecha(d.Fecha), d.NumeroCompleto, d.FechaRecepcion is { } dia ? Fecha(dia) : null, d.ClienteNombre, d.FacturarANombre ?? d.ClienteNombre, d.Referencia, Estado(d.Estado),
                d.MotivoNombre, d.Articulos, Numeros(d.Albaranes), Numeros(d.Facturas), Numeros(d.Abonos), d.AlmacenNombre, d.TransportistaNombre, Num(d.Lineas), Num(d.Base), Num(d.BasePorAbonar) }));
    }

    private static string Numeros(IReadOnlyList<DocumentoVinculado> documentos) => string.Join(", ", documentos.Select(d => d.Numero));
}
