using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>A qué artículos se aplica una línea de precios de venta.</summary>
public enum AmbitoPrecio
{
    Articulo = 1,

    /// <summary>Los de una familia y sus subfamilias.</summary>
    Familia = 2,

    Todos = 3,
}

/// <summary>Cómo se ha puesto un precio de venta.</summary>
public enum ProcesoPrecio
{
    /// <summary>Escrito en la ficha de la tarifa.</summary>
    Manual = 1,

    /// <summary>Al copiar otra tarifa.</summary>
    Copia = 2,

    /// <summary>De una modificación de precios de varios artículos a la vez.</summary>
    Modificacion = 3,

    /// <summary>De un fichero.</summary>
    Importacion = 4,

    /// <summary>Al recibir una compra: el coste de la ficha.</summary>
    Compra = 5,

    /// <summary>Porque han cambiado los de sus componentes.</summary>
    Componentes = 6,
}

/// <summary>
/// Un precio de venta al darlo de alta o cambiarlo: el precio, con su descuento, o lo que se quita o se añade al de la ficha.
/// Los que empiezan el mismo día forman una lista con sus tramos por cantidad.
/// </summary>
/// <param name="Precio">Null = el de la ficha del artículo, con la variación y el descuento.</param>
/// <param name="Descuento">En %. Sobre el precio de la ficha puede ser negativo: un recargo.</param>
/// <param name="Variacion">Lo que se suma (o se resta) al precio de la ficha. Solo sin <paramref name="Precio"/>.</param>
/// <param name="Desde">Primer día en que vale. Null = desde siempre.</param>
/// <param name="Hasta">Último día. Null = hasta que empiece otra lista.</param>
public sealed record DatosPrecioVenta(decimal? Precio = null, decimal Descuento = 0m, decimal Variacion = 0m, DateOnly? Desde = null, DateOnly? Hasta = null, decimal CantidadDesde = 0m);

/// <summary>Un precio de venta entre dos fechas y desde una cantidad.</summary>
public sealed class PrecioVenta : IPrecioPorFechas
{
    private PrecioVenta()
    {
    }

    internal PrecioVenta(DatosPrecioVenta datos, ProcesoPrecio proceso, DateTimeOffset ahora)
    {
        Id = Guid.NewGuid();
        Desde = datos.Desde ?? DateOnly.MinValue;
        CantidadDesde = datos.CantidadDesde;
        Cambiar(datos, proceso, ahora);
    }

    public Guid Id { get; private set; }

    public DateOnly Desde { get; private set; }

    public DateOnly? Hasta { get; private set; }

    /// <summary>Desde qué cantidad se aplica, en la unidad de la línea. 0 = desde la primera.</summary>
    public decimal CantidadDesde { get; private set; }

    /// <summary>Precio en la divisa, la unidad y la cantidad de la línea. Null = el de la ficha del artículo.</summary>
    public decimal? Precio { get; private set; }

    /// <summary>Lo que se suma al precio de la ficha, si no tiene uno propio.</summary>
    public decimal Variacion { get; private set; }

    /// <summary>Descuento en %. Negativo = recargo.</summary>
    public decimal Descuento { get; private set; }

    public ProcesoPrecio Proceso { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public DatosPrecioVenta Datos => new(Precio, Descuento, Variacion, Desde == DateOnly.MinValue ? null : Desde, Hasta, CantidadDesde);

    /// <summary>
    /// El precio y el descuento que se aplican a un artículo cuyo precio de partida es <paramref name="partida"/> (en la divisa, la
    /// unidad y la cantidad de la línea). Un recargo va dentro del precio: en un documento no se ve un descuento negativo.
    /// </summary>
    public (decimal Precio, decimal Descuento) Aplicar(decimal partida)
    {
        var precio = Math.Max(0m, Precio ?? partida + Variacion);
        return Descuento < 0m ? (precio * (1m - (Descuento / 100m)), 0m) : (precio, Descuento);
    }

    internal void Cambiar(DatosPrecioVenta datos, ProcesoPrecio proceso, DateTimeOffset ahora)
    {
        Hasta = datos.Hasta;
        Precio = datos.Precio;
        Variacion = datos.Variacion;
        Descuento = datos.Descuento;
        Proceso = proceso;
        ActualizadoEn = ahora;
    }

    internal void CambiarCantidad(decimal cantidadDesde) => CantidadDesde = cantidadDesde;

    internal void Multiplicar(decimal veces)
    {
        Precio = Precio is { } p ? Redondeo.Precio(p * veces) : null;
        Variacion = Redondeo.Precio(Variacion * veces);
    }
}

/// <summary>
/// Precios de venta de un artículo, de una familia o de todos en una tarifa: por fechas y por cantidad, en la unidad que se elija.
/// La de una familia o la de todos va en la unidad de cada artículo.
/// </summary>
public sealed class LineaPrecioVenta : RaizAgregadoGrupo<Guid>
{
    public const decimal RecargoMaximo = 999m;

    private readonly List<PrecioVenta> _precios = [];

    private LineaPrecioVenta(Guid id)
        : base(id, Guid.Empty)
    {
    }

    private LineaPrecioVenta(Guid grupoId, Guid tarifaId, Guid? productoId, Guid? familiaId, DateTimeOffset ahora)
        : base(Guid.NewGuid(), grupoId)
    {
        TarifaId = tarifaId;
        ProductoId = productoId;
        FamiliaId = familiaId;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public Guid TarifaId { get; private set; }

    public Guid? ProductoId { get; private set; }

    public Guid? FamiliaId { get; private set; }

    /// <summary>Unidad del artículo a la que se refieren sus precios y sus tramos. Vacía en las de familia o de todos: la base de cada uno.</summary>
    public string Unidad { get; private set; } = "";

    /// <summary>Cuántas de esas unidades cuestan el precio: 1, 100, 1.000…</summary>
    public decimal PrecioPor { get; private set; } = 1m;

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public IReadOnlyList<PrecioVenta> Precios => _precios;

    public AmbitoPrecio Ambito => ProductoId is not null ? AmbitoPrecio.Articulo : FamiliaId is not null ? AmbitoPrecio.Familia : AmbitoPrecio.Todos;

    /// <summary>Línea de un artículo, en su unidad base.</summary>
    public static LineaPrecioVenta DeArticulo(Tarifa tarifa, Producto articulo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(articulo);
        return DeArticulo(tarifa, articulo.Id, articulo.Unidad, 1m, reloj);
    }

    /// <summary>Línea de un artículo con sus precios en una de sus unidades y por una cantidad que ya se sabe que valen.</summary>
    internal static LineaPrecioVenta DeArticulo(Tarifa tarifa, Guid articuloId, string unidad, decimal precioPor, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(tarifa);
        ArgumentNullException.ThrowIfNull(reloj);
        return new LineaPrecioVenta(tarifa.GrupoId, tarifa.Id, articuloId, null, reloj.AhoraUtc) { Unidad = unidad, PrecioPor = precioPor };
    }

    /// <summary>Línea de una familia o, sin decirla, de todos los artículos.</summary>
    public static LineaPrecioVenta DeFamilia(Tarifa tarifa, Guid? familiaId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(tarifa);
        ArgumentNullException.ThrowIfNull(reloj);
        return new LineaPrecioVenta(tarifa.GrupoId, tarifa.Id, null, familiaId, reloj.AhoraUtc);
    }

    /// <summary>Pone la unidad y la cantidad a las que se refieren los precios de un artículo. Sin decir la unidad, la base.</summary>
    public Resultado EstablecerUnidad(Producto articulo, string? unidad, decimal precioPor, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(articulo);
        ArgumentNullException.ThrowIfNull(reloj);
        if (articulo.UnidadPropia(unidad) is not { } suya)
        {
            return Fallo("precio_venta.unidad_desconocida", $"«{articulo.Nombre}» no se maneja en «{unidad?.Trim()}»: añádela a sus unidades o selecciona otra.");
        }

        var por = Math.Round(precioPor, 6, MidpointRounding.AwayFromZero);
        if (por <= 0m)
        {
            return Fallo("precio_venta.precio_por_no_valido", "El precio tiene que ser por una cantidad mayor que cero (1, 100, 1.000…).");
        }

        Unidad = suya;
        PrecioPor = por;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Deja estos precios y ninguno más. Los que no cambian conservan de dónde salieron.</summary>
    public Resultado EstablecerPrecios(IReadOnlyList<DatosPrecioVenta> precios, ProcesoPrecio proceso, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(precios);
        ArgumentNullException.ThrowIfNull(reloj);
        if (precios.Count == 0)
        {
            return Fallo("precio_venta.sin_precio", "Falta el precio o el descuento.");
        }

        var leidos = new List<DatosPrecioVenta>();
        foreach (var p in precios)
        {
            var leido = Leer(p);
            if (leido.EsFallo)
            {
                return Resultado.Fallo(leido.Error);
            }

            leidos.Add(leido.Valor);
        }

        if (leidos.GroupBy(p => (p.Desde, p.CantidadDesde)).FirstOrDefault(g => g.Count() > 1) is { } repetido)
        {
            return Fallo("precio_venta.precio_repetido", $"Hay dos precios {DesdeEl(repetido.Key.Desde)} para la misma cantidad.");
        }

        if (leidos.GroupBy(p => p.Desde).FirstOrDefault(g => g.Select(p => p.Hasta).Distinct().Count() > 1) is { } desigual)
        {
            return Fallo("precio_venta.vigencia_distinta", $"Los precios vigentes {DesdeEl(desigual.Key)} deben terminar todos el mismo día.");
        }

        static bool Mismo(PrecioVenta a, DatosPrecioVenta n) => a.Desde == (n.Desde ?? DateOnly.MinValue) && a.CantidadDesde == n.CantidadDesde;
        _precios.RemoveAll(a => !leidos.Exists(n => Mismo(a, n)));
        foreach (var n in leidos)
        {
            var actual = _precios.Find(a => Mismo(a, n));
            if (actual is null)
            {
                _precios.Add(new PrecioVenta(n, proceso, reloj.AhoraUtc));
            }
            else if (actual.Datos != n)
            {
                actual.Cambiar(n, proceso, reloj.AhoraUtc);
            }
        }

        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>
    /// Los precios de los que se parte para poner otros que empiezan <paramref name="desde"/>, y el día en que esos pueden empezar: una
    /// oferta en curso se respeta y los nuevos empiezan al acabar, salvo que sean también una oferta. Sin anteriores, vacía.
    /// </summary>
    public (DateOnly Desde, IReadOnlyList<PrecioVenta> Precios) ListaAnterior(DateOnly desde, DateOnly? hasta) => ListasPorFechas.Anterior(_precios, desde, hasta);

    /// <summary>El primer día posterior a ese en el que empiezan otros precios ya puestos. Null = ninguno.</summary>
    public DateOnly? SiguienteLista(DateOnly dia) => ListasPorFechas.Siguiente(_precios, dia);

    /// <summary>
    /// Pone unos precios que empiezan un día, con sus tramos por cantidad, y deja los demás: los que valían quedan hasta entonces y,
    /// si los nuevos son una oferta (con fecha de fin), vuelven al acabar. Devuelve el día en que empiezan (<see cref="ListaAnterior"/>)
    /// o null si ya valían esos mismos.
    /// </summary>
    public Resultado<DateOnly?> PonerLista(DateOnly desde, DateOnly? hasta, IReadOnlyList<DatosPrecioVenta> tramos, ProcesoPrecio proceso, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(tramos);
        if (tramos.Count == 0)
        {
            return Resultado.Fallo<DateOnly?>(Error.Validacion("precio_venta.sin_precio", "Falta el precio o el descuento."));
        }

        var (inicio, _) = ListaAnterior(desde, hasta);
        var nuevos = new List<DatosPrecioVenta>();
        foreach (var t in tramos)
        {
            var leido = Leer(t with { Desde = inicio, Hasta = hasta });
            if (leido.EsFallo)
            {
                return Resultado.Fallo<DateOnly?>(leido.Error);
            }

            nuevos.Add(leido.Valor);
        }

        nuevos.Sort((a, b) => a.CantidadDesde.CompareTo(b.CantidadDesde));
        var valen = ListaDe(inicio);
        if (valen.Count > 0 && (valen[0].Hasta is null || valen[0].Hasta >= hasta)
            && valen.Select(p => p.Datos with { Desde = null, Hasta = null }).SequenceEqual(nuevos.Select(n => n with { Desde = null, Hasta = null })))
        {
            return Resultado.Ok<DateOnly?>(null);
        }

        if (hasta is not null && _precios.Exists(p => p.Desde == inicio && p.Hasta is null))
        {
            // La oferta ocuparía el sitio del precio de siempre, que ya no volvería al acabar.
            return Resultado.Fallo<DateOnly?>(Error.Validacion("precio_venta.oferta_sobre_precio", $"Su precio empieza el mismo día, el {inicio:dd/MM/yyyy}: indica otra fecha de inicio para la oferta."));
        }

        var r = EstablecerPrecios([.. _precios.Where(p => p.Desde != inicio).Select(p => p.Datos), .. nuevos], proceso, reloj);
        return r.EsCorrecto ? Resultado.Ok<DateOnly?>(inicio) : Resultado.Fallo<DateOnly?>(r.Error);
    }

    /// <summary>
    /// Pasa sus precios a otra unidad y cantidad sin cambiar lo que cuestan: 0,012 € la unidad son 12 € cada 1.000. Solo si es una
    /// cantidad mayor, para no perder decimales. <paramref name="factorActual"/> y <paramref name="factor"/> dicen las unidades base que
    /// contienen la unidad de ahora y la nueva.
    /// </summary>
    internal void AmpliarUnidad(string unidad, decimal factor, decimal por, decimal factorActual, IReloj reloj)
    {
        var veces = por * factor / (PrecioPor * factorActual);
        if (veces < 1m || (PrecioPor == por && string.Equals(Unidad, unidad, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        _precios.ForEach(p =>
        {
            p.Multiplicar(veces);
            p.CambiarCantidad(Cantidad(p.CantidadDesde * factorActual / factor));
        });
        Unidad = unidad;
        PrecioPor = por;
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>
    /// El precio que se aplica un día a una cantidad, en la unidad de la línea: el del mayor tramo que alcanza. Null si ese día no
    /// tiene precio o la cantidad no llega al primer tramo.
    /// </summary>
    public PrecioVenta? PrecioPara(DateOnly dia, decimal cantidad) => ListaDe(dia).FindLast(p => p.CantidadDesde <= cantidad);

    /// <summary>Los precios que valen un día, por tramos de menor a mayor cantidad. Vacía si ese día no tiene.</summary>
    public List<PrecioVenta> ListaDe(DateOnly dia) => ListasPorFechas.DelDia(_precios, dia);

    /// <summary>Al cambiar de nombre una unidad en su maestro.</summary>
    public void SustituirUnidad(string de, string a) => Unidad = string.Equals(Unidad, de, StringComparison.OrdinalIgnoreCase) ? a : Unidad;

    /// <summary>
    /// Cuando el artículo deja de manejarse en la unidad de la línea, pasa a la base sin cambiar lo que cuesta: 10 € la caja de 12 son
    /// 10 € cada 12 unidades. <paramref name="factorAnterior"/> dice lo que contenía cada unidad.
    /// </summary>
    public void AdaptarUnidad(Producto articulo, Func<string, decimal?> factorAnterior, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(articulo);
        ArgumentNullException.ThrowIfNull(factorAnterior);
        ArgumentNullException.ThrowIfNull(reloj);
        if (articulo.Id != ProductoId || articulo.FactorDe(Unidad) is not null)
        {
            return;
        }

        var factor = factorAnterior(Unidad) ?? 1m;
        PrecioPor = Math.Round(PrecioPor * factor, 6, MidpointRounding.AwayFromZero);
        _precios.ForEach(p => p.CambiarCantidad(Cantidad(p.CantidadDesde * factor)));
        Unidad = articulo.Unidad;
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>La misma línea en otra tarifa, con los precios que aún valen o están por empezar. Null si no queda ninguno.</summary>
    public LineaPrecioVenta? ParaTarifa(Tarifa otra, DateOnly hoy, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(otra);
        ArgumentNullException.ThrowIfNull(reloj);
        var copia = new LineaPrecioVenta(otra.GrupoId, otra.Id, ProductoId, FamiliaId, reloj.AhoraUtc) { Unidad = Unidad, PrecioPor = PrecioPor };
        copia._precios.AddRange(_precios.Where(p => (p.Hasta is null || p.Hasta >= hoy) && !_precios.Exists(o => o.Desde > p.Desde && o.Desde <= hoy && o.Hasta is null))
            .Select(p => new PrecioVenta(p.Datos, ProcesoPrecio.Copia, reloj.AhoraUtc)));
        return copia._precios.Count == 0 ? null : copia;
    }

    private static Resultado<DatosPrecioVenta> Leer(DatosPrecioVenta p)
    {
        var precio = p.Precio is { } v ? Redondeo.Precio(v) : (decimal?)null;
        var variacion = Redondeo.Precio(p.Variacion);
        var descuento = Redondeo.Dos(p.Descuento);
        var desde = p.Desde == DateOnly.MinValue ? null : p.Desde;
        return precio < 0m ? No("precio_venta.precio_no_valido", "El precio no puede ser negativo.")
            : precio is not null && variacion != 0m ? No("precio_venta.precio_y_variacion", "Un precio fijo no admite incrementos ni descuentos.")
            : precio is not null && descuento is < 0m or > 100m ? No("precio_venta.descuento_no_valido", "El descuento va de 0 a 100.")
            : descuento < -RecargoMaximo ? No("precio_venta.recargo_no_valido", $"El recargo no puede pasar del {RecargoMaximo:0} %.")
            : precio is null && variacion == 0m && descuento == 0m ? No("precio_venta.sin_precio", "Falta el precio o el descuento.")
            : p.CantidadDesde < 0m ? No("precio_venta.cantidad_negativa", "La cantidad de un tramo no puede ser negativa.")
            : p.Hasta < desde ? No("precio_venta.vigencia_no_valida", $"El precio que empieza el {desde:dd/MM/yyyy} no puede terminar antes.")
            : Resultado.Ok(new DatosPrecioVenta(precio, descuento, variacion, desde, p.Hasta, Cantidad(p.CantidadDesde)));
    }

    private static Resultado<DatosPrecioVenta> No(string codigo, string mensaje) => Resultado.Fallo<DatosPrecioVenta>(Error.Validacion(codigo, mensaje));

    private static Resultado Fallo(string codigo, string mensaje) => Resultado.Fallo(Error.Validacion(codigo, mensaje));

    private static string DesdeEl(DateOnly? dia) => dia is { } d ? $"desde el {d:dd/MM/yyyy}" : "desde siempre";

    private static decimal Cantidad(decimal valor) => Math.Round(valor, 3, MidpointRounding.AwayFromZero);
}
