using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Una línea de una factura como está hoy, con lo que ya le han corregido sus rectificativas por diferencias.</summary>
/// <param name="Id">La línea de la factura o, si la añadió una rectificativa, la de esta.</param>
/// <param name="Cantidad">La que queda. Cero si ya se ha quitado entera.</param>
/// <param name="Linea">La que manda en el precio, el descuento y el IVA: la original o la última que los cambió.</param>
public sealed record LineaVigente(Guid Id, decimal Cantidad, LineaFactura Linea)
{
    /// <summary>Lo que suma hoy, en la moneda de la factura.</summary>
    public decimal Base => Redondeo.Dos(Cantidad * Linea.PrecioDocumento * (1m - (Linea.PorcentajeDescuento / 100m)));
}

/// <summary>
/// Una factura con las rectificativas por diferencias que ya la corrigen: cómo está hoy y qué hay que escribir en otra para que quede como debe. Lo que solo
/// cambia de cantidad va en una línea con la diferencia; si cambian el precio, el descuento o el IVA, se quita entera la que había y se pone la buena.
/// </summary>
public sealed class FacturaVigente
{
    /// <param name="correcciones">Sus rectificativas por diferencias que valen, en cualquier orden.</param>
    public FacturaVigente(Factura factura, IEnumerable<Factura> correcciones)
    {
        ArgumentNullException.ThrowIfNull(factura);
        ArgumentNullException.ThrowIfNull(correcciones);
        Factura = factura;
        var suyas = correcciones.Where(c => c.MetodoRectificacion == MetodoRectificacion.Diferencias && c.Estado == EstadoFactura.Emitida && c.Rectificadas.Any(r => r.Id == factura.Id))
            .OrderBy(c => c.CreadoEn).ToLookup(c => c.EsDeImpago);
        Correcciones = suyas[false].ToList();
        DeImpago = suyas[true].ToList();
        var cambios = Correcciones.SelectMany(c => c.Lineas).Where(l => l.RectificaFacturaId == factura.Id && !l.EsImpuestoPlastico).ToList();
        var porLinea = cambios.Where(l => l.RectificaLineaId is not null).ToLookup(l => l.RectificaLineaId!.Value);
        Lineas = factura.Lineas.Where(l => !l.EsImpuestoPlastico).Concat(cambios.Where(l => l.RectificaLineaId is null)).Select(l => Hoy(l, porLinea[l.Id])).ToList();
        var deSuplidos = Correcciones.SelectMany(c => c.Suplidos).Where(s => s.RectificaSuplidoId is not null).ToLookup(s => s.RectificaSuplidoId!.Value);
        Suplidos = factura.Suplidos.Select(s => new SuplidoVigente(s, s.ImporteDocumento + deSuplidos[s.Id].Sum(c => c.ImporteDocumento))).ToList();
    }

    public Factura Factura { get; }

    /// <summary>Las rectificativas por diferencias que la corrigen, de la primera a la última.</summary>
    public IReadOnlyList<Factura> Correcciones { get; }

    /// <summary>Las que recuperan su IVA porque el cliente no la paga, y las que lo vuelven a repercutir. No cambian lo que se vendió.</summary>
    public IReadOnlyList<Factura> DeImpago { get; }

    /// <summary>La base cuyo IVA se ha recuperado por impago, en la moneda de la factura y en positivo.</summary>
    public decimal BaseRecuperada => -DeImpago.Sum(r => EnSuMoneda(r).Base);

    /// <summary>Sus líneas y las que le han añadido, sin la del impuesto de los envases de plástico, que sale de ellas.</summary>
    public IReadOnlyList<LineaVigente> Lineas { get; }

    /// <summary>Lo que se pagó por cuenta del cliente, como está hoy.</summary>
    public IReadOnlyList<SuplidoVigente> Suplidos { get; }

    /// <summary>Su precio lleva el IVA dentro.</summary>
    public bool ConIvaIncluido => Factura.PreciosConIvaIncluido;

    /// <summary>Lo que suma hoy, con lo que le han cambiado, en euros.</summary>
    public ImportesFactura Importes => Correcciones.Aggregate(Factura.Importes, (suma, c) => suma.Mas(Suyo(c).Cambia ?? ImportesFactura.Cero));

    /// <summary>Lo mismo en su moneda.</summary>
    public ImportesFactura ImportesDocumento => Correcciones.Aggregate(Factura.ImportesDivisa ?? Factura.Importes, (suma, c) => suma.Mas(EnSuMoneda(c)));

    /// <summary>Lo que hay que escribir para que una línea quede como debe. Vacío si no cambia.</summary>
    /// <param name="cantidad">La que ha de quedar.</param>
    /// <param name="corregida">Si cambian su precio, su descuento o su IVA, la línea con los buenos. Null si siguen como estaban.</param>
    public IReadOnlyList<NuevaLinea> Diferencia(LineaVigente linea, decimal cantidad, NuevaLinea? corregida = null)
    {
        ArgumentNullException.ThrowIfNull(linea);
        var suya = new LineaRectificada(Factura.Id, linea.Id);
        NuevaLinea Copia(decimal unidades) => linea.Linea.Copia(unidades, Factura.Moneda, ConIvaIncluido, suya);
        if (corregida is null)
        {
            return cantidad == linea.Cantidad ? [] : [Copia(cantidad - linea.Cantidad)];
        }

        var quita = linea.Cantidad == 0m ? null : Copia(-linea.Cantidad);
        var pone = cantidad == 0m ? null : corregida with { Cantidad = cantidad, Rectifica = suya };
        return new[] { quita, pone }.OfType<NuevaLinea>().ToList();
    }

    /// <summary>Lo que queda facturado con un IVA, en su moneda, si además se le quita o se le añade lo que lleva esta rectificativa para ella.</summary>
    internal decimal QuedaCon(string codigoIva, Factura rectificativa) => HoyCon(codigoIva)
        + rectificativa.Lineas.Where(l => l.RectificaFacturaId == Factura.Id && !l.EsImpuestoPlastico && l.CodigoIva == codigoIva).Sum(l => l.BaseDocumento);

    internal decimal HoyCon(string codigoIva) => Lineas.Where(l => l.Linea.CodigoIva == codigoIva).Sum(l => l.Base);

    /// <summary>
    /// La base de cada tipo de IVA como está hoy, en su moneda. Lo que le toca de un descuento hecho a varias facturas a la vez se reparte entre los tipos que
    /// llevaba ese descuento.
    /// </summary>
    internal IReadOnlyList<BaseDeIva> Bases()
    {
        var suyas = Factura.Lineas.Concat(Correcciones.SelectMany(c => c.Lineas).Where(l => l.RectificaFacturaId == Factura.Id)).ToList();
        var comunes = Correcciones.SelectMany(c => c.Lineas).Where(l => l.RectificaFacturaId is null).Select(l => l.CodigoIva).ToHashSet();
        var bases = suyas.GroupBy(l => (l.CodigoIva, l.PorcentajeIva, l.PorcentajeRecargo))
            .Select(g => new BaseDeIva(g.Key.CodigoIva, g.Key.PorcentajeIva, g.Key.PorcentajeRecargo, g.Sum(l => l.BaseDocumento))).ToList();
        var falta = ImportesDocumento.Base - bases.Sum(b => b.Base);
        var reparten = bases.Where(b => b.Base > 0m && (comunes.Count == 0 || comunes.Contains(b.CodigoIva))).ToList();
        var total = reparten.Sum(b => b.Base);
        return falta == 0m || total == 0m ? bases : bases.ConvertAll(b => reparten.Contains(b) ? b with { Base = Redondeo.Dos(b.Base + (falta * b.Base / total)) } : b);
    }

    private ImportesFactura EnSuMoneda(Factura correccion) => (Factura.Moneda.EsEuro ? Suyo(correccion).Cambia : Suyo(correccion).CambiaEnDivisa) ?? ImportesFactura.Cero;

    private FacturaRectificada Suyo(Factura correccion) => correccion.Rectificadas.First(r => r.Id == Factura.Id);

    private static LineaVigente Hoy(LineaFactura linea, IEnumerable<LineaFactura> cambios)
    {
        var precios = cambios.Prepend(linea).GroupBy(l => (l.PrecioDocumento, l.PorcentajeDescuento, l.CodigoIva, l.PorcentajeIva, l.PorcentajeRecargo))
            .Select(g => new LineaVigente(linea.Id, g.Sum(l => l.Cantidad), g.Last())).ToList();
        return precios.FindLast(p => p.Cantidad != 0m) ?? precios[^1];
    }
}

/// <summary>Lo que suma una factura con un tipo de IVA.</summary>
internal sealed record BaseDeIva(string CodigoIva, decimal PorcentajeIva, decimal PorcentajeRecargo, decimal Base)
{
    /// <summary>¿Es IVA que se puede recuperar? El IGIC tiene sus propias reglas.</summary>
    public bool ConIva => PorcentajeIva > 0m && Base > 0m && !Impuesto.EsIgic(CodigoIva);
}

/// <summary>Lo que una rectificativa por diferencias le cambia a cada una de las facturas que corrige.</summary>
internal static class RepartoRectificacion
{
    /// <summary>
    /// Lo de sus líneas y, de lo que es de todas, la parte que le toca por lo que queda en cada una con ese IVA. La última se queda con los céntimos, para que entre
    /// todas sumen lo que la rectificativa.
    /// </summary>
    public static IReadOnlyList<FacturaRectificada> Repartir(Factura rectificativa, IReadOnlyList<FacturaVigente> corrige)
    {
        var enEuros = Cambios(rectificativa, corrige, rectificativa.Importes, l => (l.Base, l.CuotaIva, l.CuotaRecargo), s => s.Importe);
        var enDivisa = rectificativa.ImportesDivisa is { } suyos ? Cambios(rectificativa, corrige, suyos, l => (l.BaseDocumento, l.CuotaIvaDocumento, l.CuotaRecargoDocumento), s => s.ImporteDocumento) : null;
        return corrige.Select((f, i) => FacturaRectificada.De(f.Factura) with { Cambia = enEuros[i], CambiaEnDivisa = enDivisa?[i] }).ToList();
    }

    /// <summary>
    /// Por qué no puede quitar lo que quita: ninguna factura se queda en negativo, ni en total ni con un tipo de IVA, que sería devolver un impuesto que no se cobró.
    /// Null si puede.
    /// </summary>
    public static Error? QuitaDeMas(Factura rectificativa, IReadOnlyList<FacturaVigente> corrige)
    {
        const decimal Centimos = -0.02m;
        var moneda = rectificativa.Moneda;
        Error De(string cual, decimal quita, string conIva, decimal queda) =>
            Error.Validacion("rectificativa.quita_de_mas", $"{cual} descuentan {moneda.Formatear(quita)}{conIva} y solo quedan {moneda.Formatear(queda)} facturados, sin impuestos.");

        foreach (var iva in rectificativa.Lineas.Where(l => !l.EsImpuestoPlastico).GroupBy(l => l.CodigoIva))
        {
            var conIva = $" con un IVA del {iva.First().PorcentajeIva.EnEspanol()} %";
            if (corrige.FirstOrDefault(f => f.HoyCon(iva.Key) >= 0m && f.QuedaCon(iva.Key, rectificativa) < Centimos) is { } corta)
            {
                return De($"De la {corta.Factura.NumeroCompleto} se", corta.HoyCon(iva.Key) - corta.QuedaCon(iva.Key, rectificativa), conIva, corta.HoyCon(iva.Key));
            }

            var deTodas = iva.Where(l => l.RectificaFacturaId is null).Sum(l => l.BaseDocumento);
            var queda = corrige.Sum(f => Math.Max(0m, f.QuedaCon(iva.Key, rectificativa)));
            if (deTodas < 0m && queda + deTodas < Centimos)
            {
                return De("Se", -deTodas, conIva, queda);
            }
        }

        return corrige.Zip(rectificativa.Rectificadas, (f, r) => (Factura: f, Antes: f.ImportesDocumento.Base, Cambia: ((moneda.EsEuro ? r.Cambia : r.CambiaEnDivisa) ?? ImportesFactura.Cero).Base))
            .Where(x => x.Antes >= 0m && x.Antes + x.Cambia < Centimos)
            .Select(x => De($"De la {x.Factura.Factura.NumeroCompleto} se", -x.Cambia, "", x.Antes)).FirstOrDefault();
    }

    private static ImportesFactura[] Cambios(Factura rectificativa, IReadOnlyList<FacturaVigente> corrige, ImportesFactura suma, Func<LineaFactura, (decimal Base, decimal Iva, decimal Recargo)> importes,
        Func<SuplidoFactura, decimal> deSuplido)
    {
        if (corrige.Count == 1)
        {
            return [suma];
        }

        var cambian = new (decimal Base, decimal Iva, decimal Recargo)[corrige.Count];
        foreach (var linea in rectificativa.Lineas)
        {
            var (baseLinea, iva, recargo) = importes(linea);
            var pesos = corrige.Select(f => linea.RectificaFacturaId is { } id ? f.Factura.Id == id ? 1m : 0m : Math.Max(0m, f.QuedaCon(linea.CodigoIva, rectificativa))).ToArray();
            var total = pesos.Sum();
            var ultima = Array.FindLastIndex(pesos, p => p > 0m);
            var (quedaBase, quedaIva, quedaRecargo) = (baseLinea, iva, recargo);
            for (var i = 0; i < pesos.Length; i++)
            {
                var parte = i == ultima || (ultima < 0 && i == pesos.Length - 1) ? (quedaBase, quedaIva, quedaRecargo)
                    : total == 0m ? (0m, 0m, 0m)
                    : (Redondeo.Dos(baseLinea * pesos[i] / total), Redondeo.Dos(iva * pesos[i] / total), Redondeo.Dos(recargo * pesos[i] / total));
                (quedaBase, quedaIva, quedaRecargo) = (quedaBase - parte.Item1, quedaIva - parte.Item2, quedaRecargo - parte.Item3);
                cambian[i] = (cambian[i].Base + parte.Item1, cambian[i].Iva + parte.Item2, cambian[i].Recargo + parte.Item3);
            }
        }

        var retencion = suma.Retencion;
        return cambian.Select((c, i) =>
        {
            var suya = i == cambian.Length - 1 ? retencion : Redondeo.Dos(c.Base * rectificativa.PorcentajeIrpf / 100m);
            retencion -= suya;
            var suplidos = rectificativa.Suplidos.Where(s => s.RectificaFacturaId == corrige[i].Factura.Id).Sum(deSuplido);
            return new ImportesFactura(c.Base, c.Iva, c.Recargo, suya, c.Base + c.Iva + c.Recargo - suya + suplidos) { Suplidos = suplidos };
        }).ToArray();
    }
}
