using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>De dónde sale un precio de compra.</summary>
public enum OrigenPrecioCompra
{
    /// <summary>Escrito en la ficha del artículo.</summary>
    Manual = 1,

    /// <summary>El de una mercancía recibida.</summary>
    Albaran = 2,

    /// <summary>De una modificación de precios de varios artículos a la vez.</summary>
    Modificacion = 3,

    /// <summary>De la tarifa del proveedor leída de un fichero.</summary>
    Importacion = 4,
}

/// <summary>Un precio del proveedor al darlo de alta o cambiarlo. Los de la misma fecha forman una lista con sus tramos por cantidad.</summary>
public sealed record DatosPrecioProveedor(DateOnly Desde, decimal Precio, decimal CantidadDesde = 0m, DateOnly? Hasta = null, decimal Descuento = 0m, decimal Descuento2 = 0m,
    decimal? PvpRecomendado = null);

/// <summary>
/// Condiciones con las que un proveedor sirve un artículo. Las unidades vacías toman las del artículo: la de compra para pedir
/// y la base para el precio.
/// </summary>
public sealed record CondicionesProveedor(string? Referencia = null, string? Descripcion = null, bool Activo = true, string? UnidadPedido = null, decimal CantidadMinima = 0m,
    decimal Multiplo = 0m, int PlazoEntregaDias = 0, string? UnidadPrecio = null, decimal PrecioPor = 1m, string? Divisa = null, string? Observaciones = null);

/// <summary>Precio de un proveedor en un artículo entre dos fechas y desde una cantidad por pedido.</summary>
public sealed class PrecioProveedor
{
    private PrecioProveedor()
    {
    }

    internal PrecioProveedor(DatosPrecioProveedor datos, OrigenPrecioCompra origen, string? documento, DateTimeOffset ahora)
    {
        Id = Guid.NewGuid();
        Desde = datos.Desde;
        CantidadDesde = datos.CantidadDesde;
        Cambiar(datos, origen, documento, ahora);
    }

    public Guid Id { get; private set; }

    /// <summary>Primer día en que vale.</summary>
    public DateOnly Desde { get; private set; }

    /// <summary>Último día en que vale. Null = hasta que empiece otra lista.</summary>
    public DateOnly? Hasta { get; private set; }

    /// <summary>Desde qué cantidad se aplica, en la unidad en la que se le pide. 0 = desde la primera.</summary>
    public decimal CantidadDesde { get; private set; }

    /// <summary>Precio de tarifa del proveedor, antes de sus descuentos, en la divisa, la unidad y la cantidad de sus condiciones.</summary>
    public decimal Precio { get; private set; }

    public decimal Descuento { get; private set; }

    /// <summary>Segundo descuento, sobre lo que queda tras el primero.</summary>
    public decimal Descuento2 { get; private set; }

    /// <summary>Precio de venta al público que recomienda el proveedor, por unidad base.</summary>
    public decimal? PvpRecomendado { get; private set; }

    public OrigenPrecioCompra Origen { get; private set; }

    /// <summary>Número del documento del que sale, si no es manual.</summary>
    public string? Documento { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>Lo que se paga con los descuentos, sin redondear.</summary>
    public decimal Neto => Precio * (1m - (Descuento / 100m)) * (1m - (Descuento2 / 100m));

    public DatosPrecioProveedor Datos => new(Desde, Precio, CantidadDesde, Hasta, Descuento, Descuento2, PvpRecomendado);

    internal bool Vale(DateOnly dia) => Desde <= dia && (Hasta is null || Hasta >= dia);

    internal void Cambiar(DatosPrecioProveedor datos, OrigenPrecioCompra origen, string? documento, DateTimeOffset ahora)
    {
        Hasta = datos.Hasta;
        Precio = datos.Precio;
        Descuento = datos.Descuento;
        Descuento2 = datos.Descuento2;
        PvpRecomendado = datos.PvpRecomendado;
        Origen = origen;
        Documento = documento;
        ActualizadoEn = ahora;
    }

    internal void CambiarCantidad(decimal cantidadDesde) => CantidadDesde = cantidadDesde;

    internal void Multiplicar(decimal veces) => Precio = Redondeo.Precio(Precio * veces);
}

/// <summary>
/// Cómo sirve un proveedor un artículo: la referencia y la descripción que usa él, la unidad y el mínimo en que se le pide, su
/// plazo y sus precios por fechas y por cantidad.
/// <para>
/// De las listas que valen un día manda la que ha empezado más tarde: una oferta con fecha de fin se antepone a la tarifa y,
/// cuando termina, la tarifa vuelve sola.
/// </para>
/// </summary>
public sealed class ProveedorArticulo : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaReferencia = 60;
    public const int LongitudMaximaDescripcion = 200;
    public const int LongitudMaximaObservaciones = 1000;

    private readonly List<PrecioProveedor> _precios = [];

    private ProveedorArticulo(Guid id)
        : base(id, Guid.Empty)
    {
    }

    private ProveedorArticulo(Guid grupoId, Guid productoId, Guid proveedorId, DateTimeOffset ahora)
        : base(Guid.NewGuid(), grupoId)
    {
        ProductoId = productoId;
        ProveedorId = proveedorId;
        CreadoEn = ahora;
    }

    public Guid ProductoId { get; private set; }

    public Guid ProveedorId { get; private set; }

    /// <summary>Código con el que el proveedor conoce el artículo.</summary>
    public string? Referencia { get; private set; }

    /// <summary>Cómo lo llama el proveedor.</summary>
    public string? Descripcion { get; private set; }

    /// <summary>Se le puede comprar. Sin marcar conserva sus precios, pero no se propone.</summary>
    public bool Activo { get; private set; } = true;

    /// <summary>Unidad en la que se le pide: una de las del artículo.</summary>
    public string UnidadPedido { get; private set; } = "";

    /// <summary>Lo mínimo que sirve, en la unidad de pedido. 0 = sin mínimo.</summary>
    public decimal CantidadMinima { get; private set; }

    /// <summary>Se le pide en múltiplos de esta cantidad. 0 = en la que sea.</summary>
    public decimal Multiplo { get; private set; }

    /// <summary>Días que tarda en servirlo. 0 = sin dato.</summary>
    public int PlazoEntregaDias { get; private set; }

    /// <summary>Unidad a la que se refieren sus precios: una de las del artículo.</summary>
    public string UnidadPrecio { get; private set; } = "";

    /// <summary>Cuántas de esas unidades cuestan el precio: 1, 100, 1.000…</summary>
    public decimal PrecioPor { get; private set; } = 1m;

    /// <summary>Divisa de sus precios (ISO 4217).</summary>
    public string Divisa { get; private set; } = "EUR";

    public string? Observaciones { get; private set; }

    /// <summary>Día de la última mercancía que ha servido de este artículo. Null = ninguna.</summary>
    public DateOnly? UltimaCompraFecha { get; private set; }

    /// <summary>Lo que costó entonces cada unidad base, en euros y con los descuentos.</summary>
    public decimal? UltimaCompraPrecio { get; private set; }

    /// <summary>Lo que se recibió entonces, en unidades base.</summary>
    public decimal? UltimaCompraCantidad { get; private set; }

    /// <summary>Número del albarán de esa recepción.</summary>
    public string? UltimaCompraDocumento { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public IReadOnlyList<PrecioProveedor> Precios => _precios;

    public static Resultado<ProveedorArticulo> Crear(Producto articulo, Guid proveedorId, CondicionesProveedor condiciones, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(articulo);
        ArgumentNullException.ThrowIfNull(reloj);
        if (proveedorId == Guid.Empty)
        {
            return Resultado.Fallo<ProveedorArticulo>(Error.Validacion("proveedores.proveedor_vacio", "Falta el proveedor en una de las líneas."));
        }

        var nuevo = new ProveedorArticulo(articulo.GrupoId, articulo.Id, proveedorId, reloj.AhoraUtc);
        var r = nuevo.Actualizar(articulo, condiciones, reloj);
        return r.EsFallo ? Resultado.Fallo<ProveedorArticulo>(r.Error) : Resultado.Ok(nuevo);
    }

    public Resultado Actualizar(Producto articulo, CondicionesProveedor condiciones, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(articulo);
        ArgumentNullException.ThrowIfNull(condiciones);
        ArgumentNullException.ThrowIfNull(reloj);
        var pedido = articulo.UnidadPropia(Limpio(condiciones.UnidadPedido) ?? articulo.UnidadCompraEfectiva);
        var precio = articulo.UnidadPropia(condiciones.UnidadPrecio);
        if (pedido is null || precio is null)
        {
            var unidad = (pedido is null ? condiciones.UnidadPedido : condiciones.UnidadPrecio)?.Trim();
            return Fallo("proveedores.unidad_desconocida", $"El artículo no se maneja en «{unidad}»: añádela a sus unidades o elige otra.");
        }

        if (condiciones.CantidadMinima < 0m || condiciones.Multiplo < 0m || condiciones.PlazoEntregaDias < 0)
        {
            return Fallo("proveedores.valores_negativos", "El plazo, el mínimo y el múltiplo de pedido no pueden ser negativos.");
        }

        var por = Math.Round(condiciones.PrecioPor, 6, MidpointRounding.AwayFromZero);
        if (por <= 0m)
        {
            return Fallo("proveedores.precio_por_no_valido", "El precio tiene que ser por una cantidad mayor que cero (1, 100, 1.000…).");
        }

        var divisa = Limpio(condiciones.Divisa)?.ToUpperInvariant() ?? "EUR";
        if (divisa.Length != 3 || !divisa.All(char.IsAsciiLetterUpper))
        {
            return Fallo("proveedores.divisa_no_valida", $"«{divisa}» no es el código de una divisa.");
        }

        foreach (var (texto, maximo, nombre) in new[]
                 {
                     (condiciones.Referencia, LongitudMaximaReferencia, "referencia"),
                     (condiciones.Descripcion, LongitudMaximaDescripcion, "descripción"),
                     (condiciones.Observaciones, LongitudMaximaObservaciones, "nota"),
                 })
        {
            if (Limpio(texto)?.Length > maximo)
            {
                return Fallo("proveedores.texto_largo", $"La {nombre} del proveedor no puede tener más de {maximo} caracteres.");
            }
        }

        Referencia = Limpio(condiciones.Referencia);
        Descripcion = Limpio(condiciones.Descripcion);
        Observaciones = Limpio(condiciones.Observaciones);
        Activo = condiciones.Activo;
        UnidadPedido = pedido;
        CantidadMinima = Cantidad(condiciones.CantidadMinima);
        Multiplo = Cantidad(condiciones.Multiplo);
        PlazoEntregaDias = condiciones.PlazoEntregaDias;
        UnidadPrecio = precio;
        PrecioPor = por;
        Divisa = divisa;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Deja estos precios y ninguno más. Los que no cambian conservan de dónde salieron.</summary>
    public Resultado EstablecerPrecios(IReadOnlyList<DatosPrecioProveedor> precios, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(precios);
        ArgumentNullException.ThrowIfNull(reloj);
        var leidos = new List<DatosPrecioProveedor>();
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
            return Fallo("proveedores.precio_repetido", $"Hay dos precios desde el {repetido.Key.Desde:dd/MM/yyyy} para la misma cantidad.");
        }

        if (leidos.GroupBy(p => p.Desde).FirstOrDefault(g => g.Select(p => p.Hasta).Distinct().Count() > 1) is { } desigual)
        {
            return Fallo("proveedores.vigencia_distinta", $"Los precios que empiezan el {desigual.Key:dd/MM/yyyy} tienen que terminar todos el mismo día.");
        }

        _precios.RemoveAll(a => !leidos.Exists(p => p.Desde == a.Desde && p.CantidadDesde == a.CantidadDesde));
        foreach (var p in leidos)
        {
            var actual = _precios.Find(a => a.Desde == p.Desde && a.CantidadDesde == p.CantidadDesde);
            if (actual is null)
            {
                _precios.Add(new PrecioProveedor(p, OrigenPrecioCompra.Manual, null, reloj.AhoraUtc));
            }
            else if (actual.Datos != p)
            {
                actual.Cambiar(p, OrigenPrecioCompra.Manual, null, reloj.AhoraUtc);
            }
        }

        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>
    /// Cambia desde un día el precio que corresponde a una cantidad de pedido. Lo que valía antes queda en su histórico, y los
    /// demás tramos y la fecha de fin de la lista de ese día se mantienen. Devuelve si había algo que cambiar.
    /// </summary>
    public Resultado<bool> FijarPrecio(DateOnly desde, decimal cantidadPedido, decimal precio, decimal descuento, decimal descuento2, OrigenPrecioCompra origen, string? documento, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var vigente = PrecioPara(desde, cantidadPedido);
        var leido = Leer(new DatosPrecioProveedor(desde, precio, vigente?.CantidadDesde ?? 0m, vigente?.Hasta, descuento, descuento2, vigente?.PvpRecomendado));
        if (leido.EsFallo)
        {
            return Resultado.Fallo<bool>(leido.Error);
        }

        var nuevo = leido.Valor;
        if (vigente is not null && vigente.Datos with { Desde = desde } == nuevo)
        {
            return Resultado.Ok(false);
        }

        if (vigente?.Desde == desde)
        {
            vigente.Cambiar(nuevo, origen, documento, reloj.AhoraUtc);
        }
        else
        {
            var demas = _precios.Where(p => vigente is not null && p.Desde == vigente.Desde && p != vigente).ToList();
            _precios.AddRange(demas.Select(p => new PrecioProveedor(p.Datos with { Desde = desde }, p.Origen, p.Documento, reloj.AhoraUtc)));
            _precios.Add(new PrecioProveedor(nuevo, origen, documento, reloj.AhoraUtc));
        }

        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok(true);
    }

    /// <summary>
    /// La lista de precios sobre la que se calcula una nueva que empieza <paramref name="desde"/>, y el día en que esa nueva puede
    /// empezar. Sin <paramref name="hasta"/> es la tarifa: una oferta que valga ese día se respeta y la tarifa nueva empieza al
    /// acabar. Si ese día no vale ninguna, la última que valió. Sin precios anteriores, vacía.
    /// </summary>
    public (DateOnly Desde, IReadOnlyList<PrecioProveedor> Precios) ListaAnterior(DateOnly desde, DateOnly? hasta)
    {
        var dia = desde;
        var lista = ListaDe(dia);
        while (hasta is null && lista.Count > 0 && lista[0].Hasta is { } fin)
        {
            dia = fin.AddDays(1);
            lista = ListaDe(dia);
        }

        return (dia, lista.Count > 0 ? lista : Tramos(_precios.Where(p => p.Desde < dia).GroupBy(p => p.Desde).MaxBy(g => g.Key)));
    }

    /// <summary>El primer día posterior a ese en el que empieza otra lista de precios ya puesta. Null = ninguna.</summary>
    public DateOnly? SiguienteLista(DateOnly dia) => _precios.Where(p => p.Desde > dia).Select(p => (DateOnly?)p.Desde).Min();

    /// <summary>
    /// Pone una lista de precios que empieza un día, con sus tramos por cantidad: la tarifa o, con fecha de fin, una oferta. Lo que
    /// valía antes queda en el histórico. Una tarifa espera a que acabe la oferta en curso (<see cref="ListaAnterior"/>). Devuelve
    /// el día en que empieza, o null si los precios son los que ya tenía.
    /// </summary>
    public Resultado<DateOnly?> PonerLista(DateOnly desde, DateOnly? hasta, IReadOnlyList<DatosPrecioProveedor> tramos, OrigenPrecioCompra origen, string? documento, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(tramos);
        ArgumentNullException.ThrowIfNull(reloj);
        var (inicio, anterior) = ListaAnterior(desde, hasta);
        var nuevos = new List<DatosPrecioProveedor>();
        foreach (var t in tramos)
        {
            var leido = Leer(t with { Desde = inicio, Hasta = hasta });
            if (leido.EsFallo)
            {
                return Resultado.Fallo<DateOnly?>(leido.Error);
            }

            nuevos.Add(leido.Valor);
        }

        if (nuevos.Count == 0)
        {
            return Resultado.Fallo<DateOnly?>(Error.Validacion("proveedores.precio_no_valido", "Falta el precio del proveedor."));
        }

        if (nuevos.GroupBy(p => p.CantidadDesde).FirstOrDefault(g => g.Count() > 1) is { } repetido)
        {
            return Resultado.Fallo<DateOnly?>(Error.Validacion("proveedores.precio_repetido", $"Hay dos precios desde {repetido.Key:0.###} unidades."));
        }

        nuevos.Sort((a, b) => a.CantidadDesde.CompareTo(b.CantidadDesde));
        if (anterior.Select(p => p.Datos with { Desde = inicio }).SequenceEqual(nuevos))
        {
            return Resultado.Ok<DateOnly?>(null);
        }

        var delDia = _precios.Where(p => p.Desde == inicio).ToList();
        if (hasta is not null && delDia.Exists(p => p.Hasta is null))
        {
            // La oferta ocuparía el sitio de la tarifa, que ya no volvería al acabar.
            return Resultado.Fallo<DateOnly?>(Error.Validacion("proveedores.oferta_sobre_tarifa", $"Su tarifa empieza el mismo día, el {inicio:dd/MM/yyyy}: pon la oferta desde otro."));
        }

        _precios.RemoveAll(p => p.Desde == inicio && !nuevos.Exists(n => n.CantidadDesde == p.CantidadDesde));
        foreach (var n in nuevos)
        {
            if (delDia.Find(p => p.CantidadDesde == n.CantidadDesde) is not { } actual)
            {
                _precios.Add(new PrecioProveedor(n, origen, documento, reloj.AhoraUtc));
            }
            else if (actual.Datos != n)
            {
                actual.Cambiar(n, origen, documento, reloj.AhoraUtc);
            }
        }

        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok<DateOnly?>(inicio);
    }

    /// <summary>
    /// Pasa sus precios a otra unidad y cantidad sin cambiar lo que cuestan: 0,012 € la unidad son 12 € cada 1.000. Solo si es una
    /// cantidad mayor, para no perder decimales. Devuelve si quedan en la pedida.
    /// </summary>
    public bool AmpliarUnidadPrecio(Producto articulo, string unidad, decimal por, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(articulo);
        ArgumentNullException.ThrowIfNull(reloj);
        var veces = por * (articulo.FactorDe(unidad) ?? 1m) / (PrecioPor * (articulo.FactorDe(UnidadPrecio) ?? 1m));
        if (veces < 1m)
        {
            return false;
        }

        if (!Igual(UnidadPrecio, unidad) || PrecioPor != por)
        {
            _precios.ForEach(p => p.Multiplicar(veces));
            UnidadPrecio = unidad;
            PrecioPor = por;
            ActualizadoEn = reloj.AhoraUtc;
        }

        return true;
    }

    /// <summary>Anota una mercancía recibida, si no es anterior a la última. La cantidad y el precio van por unidad base.</summary>
    public void AnotarCompra(DateOnly fecha, decimal cantidad, decimal precio, string? documento)
    {
        if (fecha < UltimaCompraFecha)
        {
            return;
        }

        UltimaCompraFecha = fecha;
        UltimaCompraCantidad = Cantidad(cantidad);
        UltimaCompraPrecio = Math.Round(precio, 6, MidpointRounding.AwayFromZero);
        UltimaCompraDocumento = documento;
    }

    /// <summary>
    /// El precio que se aplica un día a una cantidad, en la unidad de pedido: el del mayor tramo que alcanza o, si no llega a
    /// ninguno, el del primero. Null si ese día no tiene precio.
    /// </summary>
    public PrecioProveedor? PrecioPara(DateOnly dia, decimal cantidadPedido)
    {
        var tramos = ListaDe(dia);
        return tramos.FindLast(p => p.CantidadDesde <= cantidadPedido) ?? (tramos.Count > 0 ? tramos[0] : null);
    }

    /// <summary>Los precios que valen un día, por tramos de menor a mayor cantidad. Vacía si ese día no tiene.</summary>
    public List<PrecioProveedor> ListaDe(DateOnly dia) => Tramos(_precios.Where(p => p.Vale(dia)).GroupBy(p => p.Desde).MaxBy(g => g.Key));

    private static List<PrecioProveedor> Tramos(IEnumerable<PrecioProveedor>? lista) => lista?.OrderBy(p => p.CantidadDesde).ToList() ?? [];

    /// <summary>
    /// Lo que cuesta una unidad base con ese precio, con descuentos y sin redondear, en su divisa.
    /// <paramref name="factorUnidadPrecio"/> son las unidades base de la unidad a la que se refiere el precio.
    /// </summary>
    public decimal NetoPorBase(PrecioProveedor precio, decimal factorUnidadPrecio)
    {
        ArgumentNullException.ThrowIfNull(precio);
        return precio.Neto / PrecioPor / factorUnidadPrecio;
    }

    /// <summary>Lo que hay que pedirle para tener al menos <paramref name="necesaria"/>: su mínimo y sus múltiplos, en la unidad de pedido.</summary>
    public decimal CantidadAPedir(decimal necesaria)
    {
        var cantidad = Math.Max(necesaria, CantidadMinima);
        return Multiplo > 0m ? Cantidad(Math.Ceiling(cantidad / Multiplo) * Multiplo) : cantidad;
    }

    /// <summary>Al cambiar de nombre una unidad en su maestro.</summary>
    public void SustituirUnidad(string de, string a)
    {
        UnidadPedido = Igual(UnidadPedido, de) ? a : UnidadPedido;
        UnidadPrecio = Igual(UnidadPrecio, de) ? a : UnidadPrecio;
    }

    /// <summary>
    /// Cuando el artículo deja de manejarse en una de sus unidades, las condiciones pasan a la base sin cambiar lo que cuesta:
    /// 10 € la caja de 12 son 10 € cada 12 unidades. <paramref name="factorAnterior"/> dice lo que contenía cada unidad.
    /// </summary>
    public void AdaptarUnidades(Producto articulo, Func<string, decimal?> factorAnterior, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(articulo);
        ArgumentNullException.ThrowIfNull(factorAnterior);
        ArgumentNullException.ThrowIfNull(reloj);
        if (articulo.FactorDe(UnidadPrecio) is null)
        {
            PrecioPor = Math.Round(PrecioPor * (factorAnterior(UnidadPrecio) ?? 1m), 6, MidpointRounding.AwayFromZero);
            UnidadPrecio = articulo.Unidad;
            ActualizadoEn = reloj.AhoraUtc;
        }

        if (articulo.FactorDe(UnidadPedido) is null)
        {
            var factor = factorAnterior(UnidadPedido) ?? 1m;
            CantidadMinima = Cantidad(CantidadMinima * factor);
            Multiplo = Cantidad(Multiplo * factor);
            _precios.ForEach(p => p.CambiarCantidad(Cantidad(p.CantidadDesde * factor)));
            UnidadPedido = articulo.Unidad;
            ActualizadoEn = reloj.AhoraUtc;
        }
    }

    /// <summary>Las mismas condiciones y precios para una variante nueva del artículo. La referencia del proveedor es de cada una.</summary>
    public ProveedorArticulo ParaVariante(Producto variante, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(variante);
        ArgumentNullException.ThrowIfNull(reloj);
        var copia = new ProveedorArticulo(GrupoId, variante.Id, ProveedorId, reloj.AhoraUtc)
        {
            Descripcion = Descripcion,
            Observaciones = Observaciones,
            Activo = Activo,
            UnidadPedido = UnidadPedido,
            CantidadMinima = CantidadMinima,
            Multiplo = Multiplo,
            PlazoEntregaDias = PlazoEntregaDias,
            UnidadPrecio = UnidadPrecio,
            PrecioPor = PrecioPor,
            Divisa = Divisa,
            ActualizadoEn = reloj.AhoraUtc,
        };
        copia._precios.AddRange(_precios.Select(p => new PrecioProveedor(p.Datos, p.Origen, p.Documento, reloj.AhoraUtc)));
        return copia;
    }

    private static Resultado<DatosPrecioProveedor> Leer(DatosPrecioProveedor p)
    {
        var precio = Redondeo.Precio(p.Precio);
        var descuento = Redondeo.Dos(p.Descuento);
        var descuento2 = Redondeo.Dos(p.Descuento2);
        var pvp = p.PvpRecomendado is { } v ? Redondeo.Precio(v) : (decimal?)null;
        return p.Desde == default ? No("proveedores.precio_sin_fecha", "Falta desde qué día vale un precio del proveedor.")
            : precio <= 0m ? No("proveedores.precio_no_valido", "El precio del proveedor tiene que ser mayor que cero.")
            : descuento is < 0m or >= 100m || descuento2 is < 0m or >= 100m ? No("proveedores.descuento_no_valido", "Los descuentos del proveedor van de 0 a menos de 100.")
            : p.CantidadDesde < 0m || pvp < 0m ? No("proveedores.valores_negativos", "La cantidad y el PVP recomendado no pueden ser negativos.")
            : p.Hasta < p.Desde ? No("proveedores.vigencia_no_valida", $"El precio que empieza el {p.Desde:dd/MM/yyyy} no puede terminar antes.")
            : Resultado.Ok(new DatosPrecioProveedor(p.Desde, precio, Cantidad(p.CantidadDesde), p.Hasta, descuento, descuento2, pvp));

        static Resultado<DatosPrecioProveedor> No(string codigo, string mensaje) => Resultado.Fallo<DatosPrecioProveedor>(Error.Validacion(codigo, mensaje));
    }

    private static decimal Cantidad(decimal valor) => Math.Round(valor, 3, MidpointRounding.AwayFromZero);

    private static bool Igual(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static Resultado Fallo(string codigo, string mensaje) => Resultado.Fallo(Error.Validacion(codigo, mensaje));
}
