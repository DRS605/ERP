using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Gastos.Dominio;

/// <summary>
/// Lo que una factura de compra suma con un mismo impuesto, en euros: una fila de los libros y de las declaraciones.
/// </summary>
/// <param name="Cuota">La que cobra el proveedor o, si la operación la autoliquida la empresa, la autoliquidada.</param>
/// <param name="Recargo">El recargo de equivalencia que cobra el proveedor. Nunca se deduce.</param>
/// <param name="CuotaDeducible">La parte de la cuota que se deduce, antes de la prorrata.</param>
public sealed record DesgloseGasto(string CodigoIva, decimal PorcentajeIva, decimal PorcentajeRecargo, OperacionCompra Operacion, decimal PorcentajeDeducible, decimal Base, decimal Cuota, decimal Recargo, decimal CuotaDeducible)
{
    /// <summary>La base en la moneda de la factura. Null = en euros.</summary>
    public decimal? BaseDivisa { get; init; }

    public decimal? CuotaDivisa { get; init; }

    public decimal? RecargoDivisa { get; init; }

    /// <summary>Lo que se quita de la factura a la que sustituye una rectificativa, en negativo. No está escrito en ella.</summary>
    public bool DeRectificada { get; init; }

    /// <summary>En una operación con otro país de la Unión, son servicios y no mercancía.</summary>
    public bool Servicio { get; init; }

    /// <summary>IVA a la importación que no se paga en la aduana: se ingresa con la autoliquidación.</summary>
    public bool Diferida { get; init; }

    public bool Autoliquidada => Diferida || ImpuestoDeLinea.EsAutoliquidada(Operacion);

    /// <summary>Lo que el proveedor cobra de impuestos.</summary>
    public decimal Cobrada => Autoliquidada ? 0m : Cuota + Recargo;

    /// <summary>Lo que es más gasto por no poder deducirse.</summary>
    public decimal NoDeducible => Cuota - CuotaDeducible + Recargo;
}

/// <summary>La cuota que trae escrita la factura del proveedor, cuando no coincide en unos céntimos con la calculada. En la moneda de la factura.</summary>
/// <param name="Recargo">Null = el calculado.</param>
public sealed record CuotaIndicada(string CodigoIva, decimal Cuota, decimal? Recargo = null);

/// <summary>Los importes de una factura de compra a partir de sus líneas.</summary>
/// <param name="TotalDivisa">Lo que cobra el proveedor, en la moneda de la factura.</param>
public sealed record ImportesGasto(IReadOnlyList<DesgloseGasto> Desglose, decimal Base, decimal CuotaCobrada, decimal CuotaAutoliquidada, decimal Recargo, decimal Retencion, decimal Suplidos, decimal Total, decimal TotalDivisa)
{
    /// <summary>Hasta cuánto puede diferir la cuota escrita en la factura de la calculada.</summary>
    public const decimal MaximoAjuste = 1m;

    /// <summary>
    /// Suma las líneas por impuesto: cada cuota se calcula sobre la suma de sus bases, como en la factura, y los céntimos que bailen los lleva la línea mayor.
    /// Deja en cada línea su base y lo que no se deduce, en euros.
    /// </summary>
    internal static Resultado<ImportesGasto> Calcular(IReadOnlyList<LineaGasto> lineas, MonedaDocumento moneda, decimal porcentajeIrpf, IReadOnlyList<CuotaIndicada> indicadas)
    {
        var grupos = lineas.Where(l => !l.Suplido)
            .GroupBy(l => (Codigo: l.CodigoIva.ToUpperInvariant(), l.PorcentajeIva, l.PorcentajeRecargo, l.Operacion, l.PorcentajeDeducible, l.Servicio))
            .Select(g => (Lineas: g.ToList(), Suma: g.Sum(l => l.Importe)))
            .ToList();
        if (indicadas.FirstOrDefault(c => !grupos.Exists(g => EsDe(c, g.Lineas[0]))) is { } sinLineas)
        {
            return Resultado.Fallo<ImportesGasto>(Error.Validacion("gasto.cuota_sin_base", $"No hay ninguna línea con el IVA «{sinLineas.CodigoIva}»."));
        }

        var desglose = new List<DesgloseGasto>();
        foreach (var delCodigo in grupos.GroupBy(g => g.Lineas[0].CodigoIva, StringComparer.OrdinalIgnoreCase))
        {
            // El ajuste de la cuota escrita en la factura va a la fila de mayor base de ese impuesto.
            var suyos = delCodigo.OrderByDescending(g => Math.Abs(g.Suma)).ToList();
            var cuotas = suyos.ConvertAll(g => Redondeo.Dos(g.Suma * g.Lineas[0].PorcentajeIva / 100m));
            var recargos = suyos.ConvertAll(g => Redondeo.Dos(g.Suma * g.Lineas[0].PorcentajeRecargo / 100m));
            if (indicadas.LastOrDefault(c => EsDe(c, suyos[0].Lineas[0])) is { } indicada)
            {
                var (falta, faltaRecargo) = (Redondeo.Dos(indicada.Cuota) - cuotas.Sum(), indicada.Recargo is { } r ? Redondeo.Dos(r) - recargos.Sum() : 0m);
                if (Math.Abs(falta) > MaximoAjuste || Math.Abs(faltaRecargo) > MaximoAjuste)
                {
                    return Resultado.Fallo<ImportesGasto>(Error.Validacion("gasto.cuota_no_cuadra",
                        $"La cuota indicada de {delCodigo.Key} ({indicada.Cuota:0.00}) no corresponde a su base: la calculada es {cuotas.Sum():0.00}. Revisa las líneas o el tipo de IVA."));
                }

                cuotas[0] += falta;
                recargos[0] += faltaRecargo;
            }

            for (var i = 0; i < suyos.Count; i++)
            {
                var (linea, suma) = (suyos[i].Lineas[0], suyos[i].Suma);
                var enEuros = moneda.AEuros(suma);
                var ajustada = cuotas[i] != Redondeo.Dos(suma * linea.PorcentajeIva / 100m);
                var recargoAjustado = recargos[i] != Redondeo.Dos(suma * linea.PorcentajeRecargo / 100m);
                var cuota = ajustada ? moneda.AEuros(cuotas[i]) : Redondeo.Dos(enEuros * linea.PorcentajeIva / 100m);
                var recargo = recargoAjustado ? moneda.AEuros(recargos[i]) : Redondeo.Dos(enEuros * linea.PorcentajeRecargo / 100m);
                var fila = new DesgloseGasto(linea.CodigoIva, linea.PorcentajeIva, linea.PorcentajeRecargo, linea.Operacion, linea.PorcentajeDeducible, enEuros, cuota, recargo,
                    Redondeo.Dos(cuota * linea.PorcentajeDeducible / 100m))
                {
                    BaseDivisa = moneda.EsEuro ? null : suma, CuotaDivisa = moneda.EsEuro ? null : cuotas[i], RecargoDivisa = moneda.EsEuro ? null : recargos[i],
                    Servicio = linea.Servicio,
                };
                Repartir(suyos[i].Lineas, moneda, fila);
                desglose.Add(fila);
            }
        }

        var suplidos = lineas.Where(l => l.Suplido).ToList();
        foreach (var s in suplidos)
        {
            s.EnEuros(moneda.AEuros(s.Importe), 0m);
        }

        var baseTotal = desglose.Sum(d => d.Base);
        var retencion = Redondeo.Dos(baseTotal * porcentajeIrpf / 100m);
        var (cobrada, recargoTotal, deSuplidos) = (desglose.Where(d => !d.Autoliquidada).Sum(d => d.Cuota), desglose.Sum(d => d.Recargo), suplidos.Sum(s => s.Base));
        var total = baseTotal + cobrada + recargoTotal - retencion + deSuplidos;
        var enDivisa = moneda.EsEuro ? total
            : desglose.Sum(d => d.BaseDivisa!.Value + (d.Autoliquidada ? 0m : d.CuotaDivisa!.Value) + d.RecargoDivisa!.Value) + suplidos.Sum(s => s.Importe)
                - Redondeo.Dos(desglose.Sum(d => d.BaseDivisa!.Value) * porcentajeIrpf / 100m);
        return Resultado.Ok(new ImportesGasto([.. desglose.OrderByDescending(d => d.PorcentajeIva).ThenBy(d => d.CodigoIva, StringComparer.Ordinal).ThenByDescending(d => d.PorcentajeDeducible)],
            baseTotal, cobrada, desglose.Where(d => d.Autoliquidada).Sum(d => d.Cuota), recargoTotal, retencion, deSuplidos, total, enDivisa));
    }

    /// <summary>
    /// Los de una declaración de importación: las líneas son los aranceles, y las bases del impuesto —que ya los incluyen— no se pagan. Lo que ha pagado el representante aduanero no se le debe
    /// a la aduana: sale como un suplido en negativo, que se salda con la factura de él.
    /// </summary>
    internal static Resultado<ImportesGasto> DeDua(IReadOnlyList<LineaGasto> lineas, DatosDua dua, IReadOnlyList<ImpuestoDua> impuestos)
    {
        var desglose = new List<DesgloseGasto>();
        foreach (var i in impuestos)
        {
            var suma = Redondeo.Dos(i.Base);
            var (cuota, recargo) = (Redondeo.Dos(suma * i.PorcentajeIva / 100m), Redondeo.Dos(suma * i.PorcentajeRecargo / 100m));
            var (suya, suyo) = (Redondeo.Dos(i.Cuota ?? cuota), Redondeo.Dos(i.Recargo ?? recargo));
            if (Math.Abs(suya - cuota) > MaximoAjuste || Math.Abs(suyo - recargo) > MaximoAjuste)
            {
                return Resultado.Fallo<ImportesGasto>(Error.Validacion("gasto.cuota_no_cuadra",
                    $"La cuota de {i.CodigoIva} ({suya:0.00}) no corresponde a su base: la calculada es {cuota:0.00}. Revisa la base o el tipo de IVA."));
            }

            desglose.Add(new DesgloseGasto(i.CodigoIva, i.PorcentajeIva, i.PorcentajeRecargo, OperacionCompra.Importacion, i.PorcentajeDeducible, suma, suya, suyo, Redondeo.Dos(suya * i.PorcentajeDeducible / 100m))
                { Diferida = dua.Diferido });
        }

        // Lo que no se deduce es más coste de la mercancía: se reparte entre los aranceles.
        var bases = lineas.Select(l => l.Importe).ToList();
        var (aranceles, noDeducible) = (bases.Sum(), desglose.Sum(d => d.NoDeducible));
        for (var i = 0; i < lineas.Count; i++)
        {
            lineas[i].EnEuros(bases[i], Redondeo.Parte(noDeducible, bases.Exists(b => b != 0m) ? bases : bases.ConvertAll(_ => 1m), i));
        }

        var (cuotas, recargos) = (desglose.Sum(d => d.Cuota), desglose.Sum(d => d.Recargo));
        var enAduana = dua.Diferido ? 0m : cuotas;
        var liquidado = aranceles + enAduana + (dua.Diferido ? 0m : recargos);
        var anticipado = dua.Pago == PagoDua.Representante ? -liquidado : 0m;
        return Resultado.Ok(new ImportesGasto([.. desglose.OrderByDescending(d => d.PorcentajeIva).ThenBy(d => d.CodigoIva, StringComparer.Ordinal)],
            aranceles, enAduana, dua.Diferido ? cuotas : 0m, dua.Diferido ? 0m : recargos, 0m, anticipado, liquidado + anticipado, liquidado + anticipado));
    }

    /// <summary>Lo que cambia al sustituir unas facturas por esta: lo suyo menos lo que decían ellas, con el cambio de moneda que tuvo cada una.</summary>
    internal ImportesGasto Menos(IReadOnlyList<Gasto> sustituidas)
    {
        var quitan = sustituidas.SelectMany(g => g.Desglose.Where(d => !d.DeRectificada))
            .GroupBy(d => (Codigo: d.CodigoIva.ToUpperInvariant(), d.PorcentajeIva, d.PorcentajeRecargo, d.Operacion, d.PorcentajeDeducible, d.Servicio))
            .Select(g => g.First() with
            {
                Base = -g.Sum(d => d.Base), Cuota = -g.Sum(d => d.Cuota), Recargo = -g.Sum(d => d.Recargo), CuotaDeducible = -g.Sum(d => d.CuotaDeducible),
                BaseDivisa = -g.Sum(d => d.BaseDivisa), CuotaDivisa = -g.Sum(d => d.CuotaDivisa), RecargoDivisa = -g.Sum(d => d.RecargoDivisa), DeRectificada = true,
            }).ToList();
        if (sustituidas.All(g => g.Moneda.EsEuro))
        {
            quitan = quitan.ConvertAll(d => d with { BaseDivisa = null, CuotaDivisa = null, RecargoDivisa = null });
        }

        return new ImportesGasto([.. Desglose, .. quitan], Base + quitan.Sum(d => d.Base), CuotaCobrada + quitan.Where(d => !d.Autoliquidada).Sum(d => d.Cuota),
            CuotaAutoliquidada + quitan.Where(d => d.Autoliquidada).Sum(d => d.Cuota), Recargo + quitan.Sum(d => d.Recargo),
            Retencion - sustituidas.Sum(g => g.RetencionIrpf + (g.Rectificacion?.Sustituido?.Retencion ?? 0m)), Suplidos - sustituidas.Sum(g => g.Lineas.Where(l => l.Suplido).Sum(l => l.Base)),
            Total - sustituidas.Sum(g => g.TotalDocumento), TotalDivisa - sustituidas.Sum(g => g.TotalDocumentoDivisa));
    }

    private static bool EsDe(CuotaIndicada c, LineaGasto l) => string.Equals(c.CodigoIva?.Trim(), l.CodigoIva, StringComparison.OrdinalIgnoreCase);

    private static void Repartir(List<LineaGasto> lineas, MonedaDocumento moneda, DesgloseGasto fila)
    {
        var bases = lineas.ConvertAll(l => moneda.AEuros(l.Importe));
        var noDeducibles = bases.ConvertAll(b => fila.Base == 0m ? 0m : Redondeo.Dos(fila.NoDeducible * b / fila.Base));
        var mayor = bases.IndexOf(bases.MaxBy(Math.Abs));
        bases[mayor] += fila.Base - bases.Sum();
        noDeducibles[mayor] += fila.NoDeducible - noDeducibles.Sum();
        for (var i = 0; i < lineas.Count; i++)
        {
            lineas[i].EnEuros(bases[i], noDeducibles[i]);
        }
    }
}
