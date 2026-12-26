using System.Globalization;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>La relación de los pagos de una remesa, para revisarla y firmarla, con sus liquidaciones y sus rechazos.</summary>
public static class ImpresoRemesaPago
{
    private static readonly string[] Firmantes = ["Preparado por", "Autorizado por"];

    public static FichaPdf Ficha(RemesaDePagoDto r)
    {
        ArgumentNullException.ThrowIfNull(r);
        var datos = new List<FichaPdfDato> { new("Formato", NombreDe(r.Formato)) };
        void Dato(string etiqueta, string? valor)
        {
            if (!string.IsNullOrWhiteSpace(valor))
            {
                datos.Add(new FichaPdfDato(etiqueta, valor));
            }
        }

        Dato("Cuenta de cargo", string.Join(" · ", new[] { r.Cuenta, r.IbanCargo }.Where(x => !string.IsNullOrWhiteSpace(x))));
        Dato("Fecha de ejecución", Fecha(r.FechaEjecucion));
        Dato("Presentada", r.FechaPresentacion is { } p ? Fecha(p) : null);
        Dato("Preparada por", r.CreadoPor);
        Dato("Pagada", r.FechaPago is { } pagada ? Fecha(pagada) : null);
        Dato("Motivo de la anulación", r.MotivoAnulacion);

        var lineas = r.Lineas ?? [];
        var cifras = new List<FichaPdfCifra>
        {
            new(r.Formato == FormatoRemesaPago.Confirming ? "Órdenes de pago" : "Transferencias", r.Transferencias.ToString(CultureInfo.InvariantCulture)),
            new("Documentos", lineas.Count.ToString(CultureInfo.InvariantCulture)), new("Importe", $"{Redondeo.Formatear(r.Nominal)} €"),
        };
        if (r.Rechazado > 0m)
        {
            cifras.Add(new("Rechazado", $"{Redondeo.Formatear(r.Rechazado)} €", null, TonoFichaPdf.Alerta));
        }

        List<FichaPdfSeccion> secciones =
        [
            new("Pagos", [Col("Proveedor", 2.3f), Col("Cuenta de abono", 2.9f), Col("Documento", 1.7f), Col("Vence", 1.1f), Col("Cargo", 1.1f), Importe("Importe (€)")],
                lineas.Select((l, i) =>
                {
                    // El proveedor y su cuenta, solo en el primero de los que van en la misma transferencia.
                    var primera = i == 0 || lineas[i - 1].Transferencia != l.Transferencia;
                    return (IReadOnlyList<string>)[primera ? l.ProveedorNombre : "", primera ? l.Iban ?? "" : "", l.Descripcion, Fecha(l.FechaVencimiento), Fecha(l.FechaCargo), Redondeo.Formatear(l.Importe)];
                }).ToList(),
                ["Total", "", "", "", "", Redondeo.Formatear(r.Nominal)]),
        ];
        if (r.Liquidaciones.Count > 0)
        {
            secciones.Add(new("Liquidaciones", [Col("Fecha", 1.1f), Col("Concepto", 1.4f), Col("Movimiento", 1.6f), Importe("Nominal (€)"), Importe("Comisiones (€)"), Importe("Líquido (€)")],
                r.Liquidaciones.Select(l => (IReadOnlyList<string>)[Fecha(l.Fecha), l.Tipo == TipoLiquidacion.Pago ? "Pago" : "Rechazo", l.Operacion ?? "",
                    Redondeo.Formatear(l.Nominal), Redondeo.Formatear(l.Comisiones), Redondeo.Formatear(l.Liquido)]).ToList()));
        }

        var rechazados = lineas.Where(l => l.Estado == nameof(EstadoLineaPago.Rechazada)).OrderBy(l => l.FechaRechazo).ToList();
        if (rechazados.Count > 0)
        {
            secciones.Add(new("Rechazos", [Col("Fecha", 1.1f), Col("Documento", 1.7f), Col("Proveedor", 2.4f), Col("Motivo", 3f), Importe("Gastos (€)"), Importe("Importe (€)")],
                rechazados.Select(l => (IReadOnlyList<string>)[l.FechaRechazo is { } f ? Fecha(f) : "", l.Descripcion, l.ProveedorNombre,
                    l.CodigoRechazo is { } codigo ? $"{codigo} · {l.MotivoRechazo}" : l.MotivoRechazo ?? "", Redondeo.Formatear(l.GastosRechazo), Redondeo.Formatear(l.Importe)]).ToList(),
                ["Total", "", "", "", Redondeo.Formatear(rechazados.Sum(l => l.GastosRechazo)), Redondeo.Formatear(r.Rechazado)]));
        }

        List<FichaPdfAviso> avisos = r.Situacion switch
        {
            SituacionRemesaPago.Anulada => [new FichaPdfAviso("ANULADA", TonoFichaPdf.Alerta)],
            SituacionRemesaPago.PendienteAprobacion => [new FichaPdfAviso("Pendiente de aprobación", TonoFichaPdf.Alerta)],
            _ => [],
        };
        return new FichaPdf("Remesa de pagos", $"Nº {r.Numero}", datos, cifras, secciones, avisos, $"remesa-pagos-{r.Numero}.pdf") { Texto = r.Notas, Firmas = r.Situacion == SituacionRemesaPago.Anulada ? null : Firmantes };
    }

    internal static string NombreDe(FormatoRemesaPago formato) => formato == FormatoRemesaPago.Confirming ? "Confirming" : "Transferencia";

    private static InformePdfColumna Col(string titulo, float peso) => new(titulo, false, peso);

    private static InformePdfColumna Importe(string titulo) => new(titulo, true, 1.3f);
}
