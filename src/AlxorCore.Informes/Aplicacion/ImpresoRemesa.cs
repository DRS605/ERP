using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>La relación de los adeudos de una remesa, con sus liquidaciones y sus devoluciones.</summary>
public static class ImpresoRemesa
{
    public static FichaPdf Ficha(RemesaDto r)
    {
        ArgumentNullException.ThrowIfNull(r);
        var datos = new List<FichaPdfDato> { new("Modalidad", r.Modalidad == ModalidadRemesa.Descuento ? "Al descuento" : "Al cobro"), new("Formato", $"{(r.Formato == nameof(FormatoRemesa.SepaXml) ? "SEPA" : "Cuaderno 19")} {r.Esquema}".Trim()) };
        void Dato(string etiqueta, string? valor)
        {
            if (!string.IsNullOrWhiteSpace(valor))
            {
                datos.Add(new FichaPdfDato(etiqueta, valor));
            }
        }

        Dato("Cuenta de abono", string.Join(" · ", new[] { r.Cuenta, r.IbanAbono }.Where(x => !string.IsNullOrWhiteSpace(x))));
        Dato("Presentada", r.FechaPresentacion is { } p ? Fecha(p) : null);
        Dato("Anticipada", r.FechaAnticipo is { } a ? Fecha(a) : null);
        Dato("Fecha de cargo", r.FechaCargo is not { } primero ? null : r.UltimoCargo is { } ultimo && ultimo != primero ? $"{Fecha(primero)} a {Fecha(ultimo)}" : Fecha(primero));
        Dato("Motivo de la anulación", r.MotivoAnulacion);

        var lineas = r.Lineas ?? [];
        var cifras = new List<FichaPdfCifra> { new("Adeudos", lineas.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)), new("Importe", $"{Redondeo.Formatear(r.Nominal)} €") };
        if (r.Devuelto > 0m)
        {
            cifras.Add(new("Devuelto", $"{Redondeo.Formatear(r.Devuelto)} €", null, TonoFichaPdf.Alerta));
        }

        List<FichaPdfSeccion> secciones =
        [
            new("Adeudos", [Col("Documento", 1.6f), Col("Cliente", 2.1f), Col("Cuenta de cargo", 3.1f), Col("Mandato", 1.9f), Col("Cargo", 1.2f), Importe("Importe (€)")],
                lineas.Select(l => (IReadOnlyList<string>)[l.Descripcion, l.ClienteNombre, l.Iban ?? "", l.MandatoReferencia ?? "", Fecha(l.FechaCargo), Redondeo.Formatear(l.Importe)]).ToList(),
                ["Total", "", "", "", "", Redondeo.Formatear(r.Nominal)]),
        ];
        if (r.Liquidaciones.Count > 0)
        {
            secciones.Add(new("Liquidaciones", [Col("Fecha", 1.1f), Col("Concepto", 1.4f), Col("Movimiento", 1.6f), Importe("Nominal (€)"), Importe("Intereses (€)"), Importe("Comisiones (€)"), Importe("Líquido (€)")],
                r.Liquidaciones.Select(l => (IReadOnlyList<string>)[Fecha(l.Fecha), l.Tipo switch { TipoLiquidacion.Anticipo => "Anticipo", TipoLiquidacion.Cobro => "Cobro", _ => "Devolución" }, l.Operacion ?? "",
                    Redondeo.Formatear(l.Nominal), Redondeo.Formatear(l.Intereses), Redondeo.Formatear(l.Comisiones), Redondeo.Formatear(l.Liquido)]).ToList()));
        }

        var devueltos = lineas.Where(l => l.Estado == nameof(EstadoLineaRemesa.Devuelta)).OrderBy(l => l.FechaDevolucion).ToList();
        if (devueltos.Count > 0)
        {
            secciones.Add(new("Devoluciones", [Col("Fecha", 1.1f), Col("Documento", 1.7f), Col("Cliente", 2.4f), Col("Motivo", 3f), Importe("Gastos (€)"), Importe("Importe (€)")],
                devueltos.Select(l => (IReadOnlyList<string>)[l.FechaDevolucion is { } f ? Fecha(f) : "", l.Descripcion, l.ClienteNombre,
                    l.CodigoDevolucion is { } codigo ? $"{codigo} · {l.MotivoDevolucion}" : l.MotivoDevolucion ?? "", Redondeo.Formatear(l.GastosDevolucion), Redondeo.Formatear(l.Importe)]).ToList(),
                ["Total", "", "", "", Redondeo.Formatear(devueltos.Sum(l => l.GastosDevolucion)), Redondeo.Formatear(r.Devuelto)]));
        }

        return new FichaPdf("Remesa de adeudos", $"Nº {r.Numero}", datos, cifras, secciones, r.Situacion == SituacionRemesa.Anulada ? [new FichaPdfAviso("ANULADA", TonoFichaPdf.Alerta)] : [], $"remesa-{r.Numero}.pdf") { Texto = r.Notas };
    }

    private static InformePdfColumna Col(string titulo, float peso) => new(titulo, false, peso);

    private static InformePdfColumna Importe(string titulo) => new(titulo, true, 1.3f);
}
