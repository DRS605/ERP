using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>El justificante de un cobro, un pago, un traspaso o un movimiento directo.</summary>
public static class ImpresoOperacion
{
    public static string Titulo(OperacionDto o)
    {
        ArgumentNullException.ThrowIfNull(o);
        return o.Tipo switch
        {
            TipoOperacion.Cobro => o.Importe < 0m ? "Justificante de devolución" : "Justificante de cobro",
            TipoOperacion.Pago => o.Importe < 0m ? "Justificante de reembolso" : "Justificante de pago",
            TipoOperacion.Traspaso => "Traspaso entre cuentas",
            _ => "Movimiento de tesorería",
        };
    }

    public static FichaPdf Ficha(OperacionDto o)
    {
        ArgumentNullException.ThrowIfNull(o);
        var datos = new List<FichaPdfDato> { new("Fecha", Fecha(o.Fecha)) };
        void Dato(string etiqueta, string? valor)
        {
            if (!string.IsNullOrWhiteSpace(valor))
            {
                datos.Add(new FichaPdfDato(etiqueta, valor));
            }
        }

        var traspaso = o.Tipo == TipoOperacion.Traspaso;
        Dato(o.Tipo == TipoOperacion.Pago ? "Proveedor" : "Cliente", o.Tercero);
        Dato(traspaso ? "Cuenta de origen" : "Cuenta bancaria", o.Cuenta?.Nombre);
        Dato(traspaso ? "Caja de origen" : "Caja", o.Caja?.Nombre);
        Dato("Cuenta de destino", o.DestinoCuenta?.Nombre);
        Dato("Caja de destino", o.DestinoCaja?.Nombre);
        Dato("Medio de pago", MediosDePago.Nombre(o.Medio));
        Dato("Referencia", o.Referencia);
        Dato("Registrado por", o.RegistradoPor);
        Dato("Motivo de la anulación", o.MotivoAnulacion);

        List<FichaPdfSeccion> secciones = [];
        if (o.Partidas.Count > 0)
        {
            secciones.Add(Vencimientos(o));
        }

        if (o.Conceptos.Count > 0)
        {
            secciones.Add(new FichaPdfSeccion(o.Tipo == TipoOperacion.Apunte ? "Conceptos" : "Gastos y ajustes", [Col("Concepto", 5f), Importe("Cargo (€)"), Importe("Abono (€)")],
                o.Conceptos.Select(c => (IReadOnlyList<string>)[c.Descripcion, c.Cargo ? Redondeo.Formatear(c.Importe) : "", c.Cargo ? "" : Redondeo.Formatear(c.Importe)]).ToList()));
        }

        // En un traspaso, lo que llega: sus gastos salen aparte.
        var total = traspaso ? o.ImporteDestino : o.Tipo == TipoOperacion.Apunte ? o.Importe : Math.Abs(o.Importe);
        return new FichaPdf(Titulo(o), o.Numero, datos, [new FichaPdfCifra(o.Tipo switch { TipoOperacion.Cobro => "Importe cobrado", TipoOperacion.Pago => "Importe pagado", _ => "Importe" }, $"{Redondeo.Formatear(total)} €")],
            secciones, o.Estado == EstadoOperacion.Anulada ? [new FichaPdfAviso("ANULADO", TonoFichaPdf.Alerta)] : [], $"{GenerarPdfFicha.Slug(o.Numero.Replace('/', '-'))}.pdf")
        {
            Texto = o.Notas,
        };
    }

    private static FichaPdfSeccion Vencimientos(OperacionDto o)
    {
        var varios = o.Partidas.Select(p => p.TerceroId).Distinct().Count() > 1;
        var divisa = o.Partidas.Any(p => p.ImporteDivisa is not null);
        List<InformePdfColumna> columnas = [Col("Documento", 2f), Col("Vencimiento", 1.2f)];
        if (varios)
        {
            columnas.Add(Col(o.Tipo == TipoOperacion.Pago ? "Proveedor" : "Cliente", 3f));
        }

        if (divisa)
        {
            columnas.Add(Importe("Importe en divisa"));
        }

        columnas.Add(Importe("Importe (€)"));
        string[] Fila(PartidaDto p)
        {
            List<string> celdas = [p.Numero, p.Vencimiento is { } n ? $"Plazo {n}" : ""];
            if (varios)
            {
                celdas.Add(p.Tercero ?? "");
            }

            if (divisa)
            {
                celdas.Add(p.ImporteDivisa is { } suyo ? $"{Redondeo.Formatear(suyo)} {p.Divisa}" : "");
            }

            celdas.Add(Redondeo.Formatear(p.Importe + p.DiferenciaCambio));
            return [.. celdas];
        }

        var totales = Enumerable.Repeat("", columnas.Count).ToArray();
        (totales[0], totales[^1]) = ("Total", Redondeo.Formatear(o.Partidas.Sum(p => p.Importe + p.DiferenciaCambio)));
        return new FichaPdfSeccion("Documentos", columnas, o.Partidas.Select(p => (IReadOnlyList<string>)Fila(p)).ToList(), totales);
    }

    private static InformePdfColumna Col(string titulo, float peso) => new(titulo, false, peso);

    private static InformePdfColumna Importe(string titulo) => new(titulo, true, 1.4f);
}

/// <summary>Cómo se llama cada medio de pago en papel.</summary>
public static class MediosDePago
{
    public static string? Nombre(string? medio) => medio switch
    {
        "Domiciliacion" => "Domiciliación",
        "Pagare" => "Pagaré o cheque",
        "Confirming" => "Confirming",
        _ => medio,
    };
}
