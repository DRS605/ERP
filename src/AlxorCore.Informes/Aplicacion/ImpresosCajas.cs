using System.Globalization;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>El cierre de una caja y la lista de cierres, en papel y en hoja de cálculo.</summary>
public static class ImpresosCajas
{
    /// <summary>De qué es un apunte del cajón, como se lee.</summary>
    public static string Motivo(TipoApunteCaja tipo, MotivoApunteCaja motivo) => (motivo, tipo) switch
    {
        (MotivoApunteCaja.Cambio, _) => "Cambio",
        (MotivoApunteCaja.Banco, TipoApunteCaja.Entrada) => "Sacado del banco",
        (MotivoApunteCaja.Banco, _) => "Ingreso en el banco",
        (MotivoApunteCaja.CajaFuerte, TipoApunteCaja.Entrada) => "De la caja fuerte",
        (MotivoApunteCaja.CajaFuerte, _) => "A la caja fuerte",
        (MotivoApunteCaja.Compra, _) => "Compra",
        (MotivoApunteCaja.Anticipo, _) => "Anticipo",
        _ => "Otro",
    };

    /// <summary>El cierre, o cómo va la caja si sigue abierta.</summary>
    public static ParteImpreso Cierre(TurnoCajaDto t, ZonaHoraria zona)
    {
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(zona);
        var datos = new List<(string, string)> { ("Caja", t.Caja), ("Abierta", $"{Cuando(t.AbiertoEn, zona)} · {t.AbiertoPor}") };
        if (t.CerradoEn is { } cierre)
        {
            datos.Add(("Cerrada", $"{Cuando(cierre, zona)} · {t.CerradoPor}"));
        }

        if (!string.IsNullOrWhiteSpace(t.Nota))
        {
            datos.Add(("Nota", t.Nota));
        }

        var bloques = new List<BloqueParte>
        {
            new("Arqueo", ["Forma de pago", "Efectivo teórico", "Contado", "Diferencia"],
            [
                .. t.Formas.Select(f => new FilaParte([f.Metodo, Euros(f.Esperado), Euros(f.Contado), Euros(f.Diferencia)])),
                .. t.Formas.Count > 1 ? [new FilaParte(["Total", Euros(Suma(t.Formas.Select(f => f.Esperado))), Euros(Suma(t.Formas.Select(f => f.Contado))), Euros(t.Diferencia)], true)] : Array.Empty<FilaParte>(),
            ]),
        };

        var efectivo = t.Formas.FirstOrDefault(f => f.Metodo == TurnoCaja.Efectivo);
        var cajon = new List<FilaParte> { new(["Fondo inicial", Euros(t.Fondo)]) };
        if (t.DiferenciaAlAbrir != 0m)
        {
            cajon.Add(new FilaParte([$"Cierre anterior: {Euros(t.FondoAnterior)}", Euros(t.DiferenciaAlAbrir)]));
        }

        if (efectivo?.Cobrado is { } cobrado)
        {
            cajon.Add(new FilaParte(["Cobrado en efectivo", Euros(cobrado)]));
        }

        cajon.AddRange(t.Apuntes.Select(a => new FilaParte([$"{Motivo(a.Tipo, a.Motivo)}{(a.Concepto is null ? "" : $": {a.Concepto}")}", Euros(a.Tipo == TipoApunteCaja.Entrada ? a.Importe : -a.Importe)])));
        if (t.CerradoEn is not null)
        {
            cajon.Add(new FilaParte(["Retirada", Euros(t.Retirado)], true));
            cajon.Add(new FilaParte(["Efectivo en caja", Euros(t.FondoFinal)], true));
        }

        bloques.Add(new BloqueParte("Efectivo de caja", ["", ""], cajon));
        if (t.Desglose.Count > 0)
        {
            bloques.Add(new BloqueParte("Billetes y monedas", ["Valor", "Cantidad", "Importe"],
                t.Desglose.OrderByDescending(p => p.Valor).Select(p => new FilaParte([Euros(p.Valor), p.Cuantas.ToString(CultureInfo.InvariantCulture), Euros(p.Valor * p.Cuantas)])).ToList()));
        }

        if (t.Ventas is { } v)
        {
            Ventas(bloques, v);
        }

        if (t.Cobros.Count > 0)
        {
            bloques.Add(new BloqueParte("Cobros y pagos", ["Documento", "Hora", "Forma de pago", "Importe"],
                t.Cobros.Select(c => new FilaParte([c.Tercero is null ? c.Documento : $"{c.Documento} · {c.Tercero}", zona.Hora(c.En).ToString("HH:mm", CultureInfo.InvariantCulture), c.Metodo, Euros(c.Importe)])).ToList(), SoloEnHoja: true));
        }

        if (t.Anotaciones.Count > 0)
        {
            bloques.Add(new BloqueParte("Correcciones", [""], t.Anotaciones.Select(a => new FilaParte([$"{Cuando(a.En, zona)} · {a.Quien}: {a.Texto}"])).ToList()));
        }

        return new ParteImpreso(t.CerradoEn is null ? "Caja abierta" : "Cierre de caja", t.Numero.ToString(CultureInfo.InvariantCulture), datos, bloques)
        {
            Fichero = $"cierre-caja-{t.Numero}-{zona.Dia(t.AbiertoEn):yyyyMMdd}",
        };
    }

    public static InformePdf Lista(IReadOnlyList<TurnoResumenDto> turnos, string? subtitulo, ZonaHoraria zona)
    {
        ArgumentNullException.ThrowIfNull(turnos);
        ArgumentNullException.ThrowIfNull(zona);
        return new InformePdf("Cierres de caja", subtitulo,
            [Col("Caja", 1.6f), Col("Nº", 0.6f), Col("Abierta", 1.7f), Col("Cerrada", 1.7f), Col("Cerrada por", 1.7f), Cifra("Fondo inicial"), Cifra("Cobrado"), Cifra("Efectivo"), Cifra("Retirada"), Cifra("Fondo final"), Cifra("Diferencia")],
            turnos.Select(t => Celdas(t.Caja, t.Numero.ToString(CultureInfo.InvariantCulture), Cuando(t.AbiertoEn, zona), t.CerradoEn is { } c ? Cuando(c, zona) : "Abierta", t.CerradoPor ?? "", Cifras(t.Fondo), Cifras(t.Cobrado),
                Cifras(t.Efectivo), Cifras(t.Retirado), Cifras(t.FondoFinal), Cifras(t.Diferencia))).ToList(),
            ["Total", "", "", "", "", "", Cifras(turnos.Sum(t => t.Cobrado ?? 0m)), "", Cifras(turnos.Sum(t => t.Retirado ?? 0m)), "", Cifras(turnos.Sum(t => t.Diferencia ?? 0m))]);
    }

    public static string CsvLista(IReadOnlyList<TurnoResumenDto> turnos, ZonaHoraria zona)
    {
        ArgumentNullException.ThrowIfNull(turnos);
        ArgumentNullException.ThrowIfNull(zona);
        return Csv(["Caja", "Número", "Abierta", "Abierta por", "Cerrada", "Cerrada por", "Fondo inicial", "Diferencia de apertura", "Cobrado", "Efectivo contado", "Retirada", "Fondo final", "Diferencia", "Nota"],
            turnos.Select(t => new string?[] { t.Caja, Num(t.Numero), Cuando(t.AbiertoEn, zona), t.AbiertoPor, t.CerradoEn is { } c ? Cuando(c, zona) : null, t.CerradoPor, Num(t.Fondo), Num(t.DiferenciaAlAbrir),
                Num(t.Cobrado), Num(t.Efectivo), Num(t.Retirado), Num(t.FondoFinal), Num(t.Diferencia), t.Nota }));
    }

    private static void Ventas(List<BloqueParte> bloques, Facturacion.Aplicacion.VentasDeTurno v)
    {
        var filas = new List<FilaParte>();
        foreach (var (que, grupo) in new[] { ("Tickets", v.Tickets), ("Facturas", v.Facturas) })
        {
            if (grupo.Cuantas > 0)
            {
                filas.Add(new FilaParte([$"{que}: {grupo.Cuantas}, {(grupo.Cuantas == 1 ? grupo.Primera : $"de {grupo.Primera} a {grupo.Ultima}")}", Euros(grupo.Total)]));
            }
        }

        if (v.Pendiente != 0m)
        {
            filas.Add(new FilaParte(["De ellas, pendientes de cobro", Euros(v.Pendiente)]));
        }

        if (v.Anuladas.Count > 0)
        {
            filas.Add(new FilaParte([$"Anuladas: {string.Join(", ", v.Anuladas)}", ""]));
        }

        if (filas.Count == 0)
        {
            return;
        }

        bloques.Add(new BloqueParte("Ventas", ["", ""], filas));
        if (v.Impuestos.Count > 0)
        {
            bloques.Add(new BloqueParte("Impuestos", ["Tipo", "Base", "Cuota"], v.Impuestos.Select(i => new FilaParte([
                $"{(i.EsIgic ? "IGIC" : "IVA")} {Num(i.PorcentajeIva)} %{(i.PorcentajeRecargo == 0m ? "" : $" + {Num(i.PorcentajeRecargo)} %")}", Euros(i.Base), Euros(i.CuotaIva + i.CuotaRecargo)])).ToList()));
        }

        if (v.Personas.Count > 1)
        {
            bloques.Add(new BloqueParte("Por usuario", ["", "Ventas", "Importe"], v.Personas.Select(p => new FilaParte([p.Nombre ?? "Sin indicar", p.Cuantas.ToString(CultureInfo.InvariantCulture), Euros(p.Total)])).ToList()));
        }
    }

    private static decimal? Suma(IEnumerable<decimal?> importes) => importes.ToList() is var todos && todos.Exists(i => i is null) ? null : todos.Sum();

    private static string Euros(decimal? importe) => importe is { } i ? $"{Redondeo.Formatear(i)} €" : "";

    private static string Cifras(decimal? importe) => importe is { } i ? Redondeo.Formatear(i) : "";

    private static string Cuando(DateTimeOffset en, ZonaHoraria zona) => zona.Hora(en).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
}
