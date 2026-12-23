namespace AlxorCore.Compras.Dominio;

/// <summary>Por qué hay que reponer.</summary>
public enum MotivoReposicion
{
    /// <summary>No hay bastante para lo que piden los clientes, las órdenes de fabricación y las reservas.</summary>
    SinCubrir = 1,

    /// <summary>No hay bastante para lo que otro almacén va a traer de este.</summary>
    ParaTraspasar = 2,

    /// <summary>Se queda en su stock mínimo o por debajo.</summary>
    BajoMinimo = 3,

    /// <summary>Ha llegado a su punto de pedido.</summary>
    PuntoPedido = 4,
}

/// <summary>Lo que hay de un artículo en un almacén o en toda la empresa, lo que ya tiene destino y lo que va a llegar, en unidades base.</summary>
public sealed record SituacionStock
{
    public static readonly SituacionStock Vacia = new();

    public decimal Fisico { get; init; }

    /// <summary>Lo que hay en lotes que hoy no se pueden servir.</summary>
    public decimal NoServible { get; init; }

    /// <summary>Pendiente de servir de los pedidos de venta.</summary>
    public decimal Ventas { get; init; }

    /// <summary>Lo que consumirán las órdenes de fabricación abiertas.</summary>
    public decimal Produccion { get; init; }

    /// <summary>Lo reservado a mano.</summary>
    public decimal Reservado { get; init; }

    /// <summary>Lo que otros almacenes necesitan traer de este.</summary>
    public decimal ParaTraspasar { get; init; }

    /// <summary>Lo pedido a proveedores que no ha llegado.</summary>
    public decimal PorRecibir { get; init; }

    /// <summary>Lo que darán las órdenes de fabricación abiertas.</summary>
    public decimal EnFabricacion { get; init; }

    /// <summary>Lo que viene de otro almacén y aún no ha llegado. No está en el físico de ninguno.</summary>
    public decimal EnTraspaso { get; init; }

    /// <summary>De toda la empresa: lo que ya se propone comprar para alguno de sus almacenes.</summary>
    public decimal YaPropuesto { get; init; }

    /// <summary>Lo de pedidos de compra sin confirmar. No cuenta como si fuera a llegar, pero no se vuelve a pedir.</summary>
    public decimal EnBorrador { get; init; }

    /// <summary>Lo de traspasos en borrador que lo traen a este almacén. Para la empresa no cuenta: ya es suyo.</summary>
    public decimal TraspasoEnBorrador { get; init; }

    /// <summary>Lo que sale al día, de media.</summary>
    public decimal ConsumoDiario { get; init; }

    public decimal Servible => Fisico - NoServible;

    public decimal Comprometido => Ventas + Produccion + Reservado + ParaTraspasar;

    public decimal EnCamino => PorRecibir + EnFabricacion + EnTraspaso;

    /// <summary>Lo que quedará cuando salga lo comprometido y llegue lo que está en camino.</summary>
    public decimal Previsto => ReglaReposicion.Redondear(Servible + EnCamino + YaPropuesto - Comprometido);

    /// <summary>Lo que hoy se puede llevar a otro almacén sin dejar nada sin servir.</summary>
    public decimal Libre => ReglaReposicion.Redondear(Math.Max(0m, Servible - Ventas - Produccion - Reservado));

    /// <summary>Para cuántos días hay con lo que sale al día. Null = no sale.</summary>
    public decimal? CoberturaDias => ConsumoDiario > 0m ? Math.Round(Servible / ConsumoDiario, 1, MidpointRounding.AwayFromZero) : null;

    /// <summary>La de varios almacenes juntos. El consumo no se suma: lo que uno lleva a otro no sale de la empresa.</summary>
    public static SituacionStock Juntar(IEnumerable<SituacionStock> situaciones, decimal consumoDiario) =>
        situaciones.Aggregate(new SituacionStock { ConsumoDiario = consumoDiario }, (a, b) => a with
        {
            Fisico = a.Fisico + b.Fisico,
            NoServible = a.NoServible + b.NoServible,
            Ventas = a.Ventas + b.Ventas,
            Produccion = a.Produccion + b.Produccion,
            Reservado = a.Reservado + b.Reservado,
            PorRecibir = a.PorRecibir + b.PorRecibir,
            EnFabricacion = a.EnFabricacion + b.EnFabricacion,
            EnTraspaso = a.EnTraspaso + b.EnTraspaso,
            EnBorrador = a.EnBorrador + b.EnBorrador,
        });
}

/// <summary>Cuánto debe haber en un almacén o en toda la empresa y cómo se repone.</summary>
/// <param name="Maximo">Hasta dónde se repone. 0 = sin máximo: hasta el punto de pedido o el mínimo.</param>
/// <param name="PuntoPedido">Con esto o menos se repone. Null = consumo diario × plazo + seguridad.</param>
/// <param name="Multiplo">Se repone en múltiplos de esto. 0 = lo que falte.</param>
/// <param name="AlmacenOrigenId">Se trae de ese almacén. Null = se compra.</param>
/// <param name="ProveedorId">A quién se compra. Null = al habitual.</param>
public sealed record ReglaReposicion(decimal Minimo = 0m, decimal Maximo = 0m, decimal StockSeguridad = 0m, decimal? PuntoPedido = null, int PlazoDias = 0, decimal Multiplo = 0m,
    Guid? AlmacenOrigenId = null, Guid? ProveedorId = null)
{
    /// <summary>Sin niveles: solo se repone lo que no se pueda servir.</summary>
    public static readonly ReglaReposicion Ninguna = new();

    public bool TieneNiveles => Minimo > 0m || Maximo > 0m || StockSeguridad > 0m || PuntoPedido is not null || PlazoDias > 0;

    public decimal PuntoCon(decimal consumoDiario) => PuntoPedido ?? Redondear((consumoDiario * PlazoDias) + StockSeguridad);

    internal static decimal Redondear(decimal v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);
}

/// <summary>Cuándo y cuánto reponer, en unidades base.</summary>
/// <param name="PuntoPedido">El de la regla o, si no lo dice, el que sale del consumo, el plazo y la seguridad.</param>
/// <param name="Umbral">Con esto o menos hay que reponer: el mayor entre el punto de pedido y el mínimo.</param>
/// <param name="Cantidad">Lo que falta para llegar al máximo o, sin él, al umbral. 0 = no hay que reponer.</param>
/// <param name="Motivo">Null = no hay que reponer.</param>
public readonly record struct PropuestaReposicion(decimal PuntoPedido, decimal Umbral, decimal Cantidad, MotivoReposicion? Motivo)
{
    public bool HayQueReponer => Motivo is not null;

    public static PropuestaReposicion Calcular(SituacionStock situacion, ReglaReposicion regla)
    {
        ArgumentNullException.ThrowIfNull(situacion);
        ArgumentNullException.ThrowIfNull(regla);
        var punto = regla.PuntoCon(situacion.ConsumoDiario);
        var umbral = Math.Max(punto, regla.Minimo);
        var previsto = situacion.Previsto;
        MotivoReposicion? motivo = null;
        if (previsto < 0m && situacion.Comprometido > 0m)
        {
            motivo = previsto + situacion.ParaTraspasar >= 0m ? MotivoReposicion.ParaTraspasar : MotivoReposicion.SinCubrir;
        }
        else if (umbral > 0m && previsto <= umbral)
        {
            motivo = previsto <= regla.Minimo ? MotivoReposicion.BajoMinimo : MotivoReposicion.PuntoPedido;
        }

        var falta = motivo is null ? 0m : ReglaReposicion.Redondear(Math.Max(regla.Maximo, umbral) - previsto);
        return falta > 0m
            ? new PropuestaReposicion(punto, umbral, EnMultiplos(falta, previsto, umbral, regla), motivo)
            : new PropuestaReposicion(punto, umbral, 0m, null);
    }

    /// <summary>Al múltiplo de encima; si con él se pasa del máximo, al de debajo, siempre que con ese baste.</summary>
    private static decimal EnMultiplos(decimal falta, decimal previsto, decimal umbral, ReglaReposicion regla)
    {
        if (regla.Multiplo <= 0m)
        {
            return falta;
        }

        var arriba = Math.Ceiling(falta / regla.Multiplo) * regla.Multiplo;
        var abajo = arriba - regla.Multiplo;
        return regla.Maximo > 0m && previsto + arriba > regla.Maximo && abajo > 0m && previsto + abajo > umbral ? abajo : arriba;
    }
}

/// <summary>Cómo está un artículo en un almacén o en toda la empresa, y lo que hay que reponer.</summary>
/// <param name="AlmacenId">Null = toda la empresa.</param>
/// <param name="AlmacenEntregaId">Dónde hace falta lo que se compre. Null = da igual.</param>
public sealed record SitioReposicion(Guid? AlmacenId, SituacionStock Situacion, ReglaReposicion Regla, PropuestaReposicion Propuesta, Guid? AlmacenEntregaId)
{
    private decimal Preparado => Situacion.EnBorrador + Situacion.TraspasoEnBorrador;

    /// <summary>¿Hay ya pedidos o traspasos en borrador con todo lo que falta?</summary>
    public bool EnBorrador => Propuesta.HayQueReponer && Preparado >= Propuesta.Cantidad;

    /// <summary>Lo que falta quitando lo que ya está en pedidos o traspasos en borrador. Si lo está todo, lo que falta: por si no se van a confirmar.</summary>
    public decimal PorPedir
    {
        get
        {
            var queda = Propuesta.Cantidad - Preparado;
            return EnBorrador || queda >= Propuesta.Cantidad ? Propuesta.Cantidad : Regla.Multiplo > 0m ? Math.Ceiling(queda / Regla.Multiplo) * Regla.Multiplo : queda;
        }
    }
}

/// <summary>
/// Reparte lo que hay que reponer de un artículo entre sus almacenes con niveles propios y el conjunto de la empresa, sin pedir dos
/// veces lo mismo: lo que un almacén trae de otro lo tiene que tener ese otro, y lo que se compra para un almacén ya cuenta en el total.
/// </summary>
public static class PlanReposicion
{
    /// <param name="almacenes">Cómo está el artículo en cada almacén.</param>
    /// <param name="reglas">Las de los almacenes que tienen niveles propios.</param>
    /// <param name="empresa">La de toda la empresa. <see cref="ReglaReposicion.Ninguna"/> si no tiene niveles.</param>
    /// <param name="consumoEmpresa">Lo que sale al día de la empresa.</param>
    /// <returns>Un sitio por almacén con niveles y el de toda la empresa, haya o no que reponer, y los que se quedan cortos por lo que otros traen de ellos.</returns>
    public static IReadOnlyList<SitioReposicion> Calcular(IReadOnlyDictionary<Guid, SituacionStock> almacenes, IReadOnlyDictionary<Guid, ReglaReposicion> reglas, ReglaReposicion empresa,
        decimal consumoEmpresa)
    {
        ArgumentNullException.ThrowIfNull(almacenes);
        ArgumentNullException.ThrowIfNull(reglas);
        ArgumentNullException.ThrowIfNull(empresa);
        var sitios = new List<SitioReposicion>();
        var paraTraspasar = new Dictionary<Guid, decimal>();
        SitioReposicion Evaluar(Guid almacen, ReglaReposicion regla)
        {
            var situacion = (almacenes.GetValueOrDefault(almacen) ?? SituacionStock.Vacia) with { ParaTraspasar = paraTraspasar.GetValueOrDefault(almacen) };
            return new SitioReposicion(almacen, situacion, regla, PropuestaReposicion.Calcular(situacion, regla), almacen);
        }

        foreach (var almacen in PrimeroLosQueTraen(reglas))
        {
            var sitio = Evaluar(almacen, reglas[almacen]);
            sitios.Add(sitio);
            if (sitio.Regla.AlmacenOrigenId is { } origen && sitio.Propuesta.HayQueReponer)
            {
                paraTraspasar[origen] = paraTraspasar.GetValueOrDefault(origen) + sitio.Propuesta.Cantidad;
            }
        }

        // Los que dan a otros y no tienen niveles propios: si no les llega, hay que comprarlo para ellos.
        var cortos = paraTraspasar.Keys.Where(a => !reglas.ContainsKey(a)).Select(a => Evaluar(a, ReglaReposicion.Ninguna)).Where(s => s.Propuesta.HayQueReponer).ToList();

        // Lo que se compra para un almacén cuenta en el total una vez, esté o no en un borrador.
        var juntos = SituacionStock.Juntar(almacenes.Values, consumoEmpresa);
        SituacionStock Con(IReadOnlyCollection<SitioReposicion> compras) => juntos with
        {
            YaPropuesto = compras.Sum(s => s.Propuesta.Cantidad),
            EnBorrador = juntos.EnBorrador - compras.Sum(s => Math.Min(s.Situacion.EnBorrador, s.Propuesta.Cantidad)),
        };
        var compras = sitios.Where(s => s.Regla.AlmacenOrigenId is null).ToList();
        var total = Con(compras);
        var deEmpresa = new SitioReposicion(null, total, empresa, PropuestaReposicion.Calcular(total, empresa), null);
        if (cortos.Count == 1 && deEmpresa.Propuesta.HayQueReponer)
        {
            // Una sola compra que cubra las dos cosas, entregada donde hace falta.
            deEmpresa = deEmpresa with
            {
                AlmacenEntregaId = cortos[0].AlmacenId,
                Propuesta = deEmpresa.Propuesta with { Cantidad = Math.Max(deEmpresa.Propuesta.Cantidad, cortos[0].Propuesta.Cantidad) },
            };
        }
        else if (cortos.Count > 0)
        {
            sitios.AddRange(cortos);
            total = Con([.. compras, .. cortos]);
            deEmpresa = deEmpresa with { Situacion = total, Propuesta = PropuestaReposicion.Calcular(total, empresa) };
        }

        sitios.Add(deEmpresa);
        return sitios;
    }

    /// <summary>Los almacenes ordenados para que cada uno salga después de los que traen de él: así ya se sabe lo que le van a pedir.</summary>
    private static List<Guid> PrimeroLosQueTraen(IReadOnlyDictionary<Guid, ReglaReposicion> reglas)
    {
        var faltan = reglas.Keys.ToList();
        var orden = new List<Guid>(faltan.Count);
        while (faltan.Count > 0)
        {
            // Los niveles no se guardan si se reponen en círculo; si aun así lo hubiera, se rompe por el primero.
            var origenes = faltan.Select(a => reglas[a].AlmacenOrigenId).ToHashSet();
            var siguientes = faltan.Where(a => !origenes.Contains(a)).ToList();
            if (siguientes.Count == 0)
            {
                siguientes = [faltan[0]];
            }

            orden.AddRange(siguientes);
            faltan.RemoveAll(siguientes.Contains);
        }

        return orden;
    }
}
