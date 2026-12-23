using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>A qué proveedor se propone comprar cada artículo.</summary>
public enum CriterioEncargo
{
    /// <summary>Al del nivel de stock o, si no dice, al habitual; si no lo hay o no se le puede pedir, al más barato.</summary>
    Habitual = 1,

    /// <summary>Al más barato.</summary>
    Precio = 2,

    /// <summary>Al que antes lo sirve.</summary>
    Plazo = 3,
}

/// <summary>Lo que costaría pedir lo que falta de un artículo a uno de sus proveedores.</summary>
/// <param name="Cantidad">Lo que hay que pedirle, en <paramref name="Unidad"/>, con su mínimo y sus múltiplos.</param>
/// <param name="Factor">Unidades base que hay en la unidad.</param>
/// <param name="Precio">Por <paramref name="Unidad"/>, en euros y con descuentos. Sin precio del proveedor, el de la ficha.</param>
/// <param name="DeFicha">El precio es el de la ficha del artículo, porque el proveedor no tiene uno que valga hoy.</param>
/// <param name="PlazoEntregaDias">0 = sin dato.</param>
public sealed record OfertaEncargoDto(Guid ProveedorId, string Nombre, bool Habitual, string? Referencia, string Unidad, decimal Factor, decimal Cantidad, decimal Precio, bool DeFicha,
    int PlazoEntregaDias);

/// <summary>Un almacén del que se puede traer un artículo y lo que tiene libre, en unidades base.</summary>
public sealed record AlmacenConStockDto(Guid AlmacenId, string Nombre, decimal Libre);

/// <summary>
/// Un artículo que hay que reponer en un almacén o en toda la empresa. Las cantidades van en unidades base (<paramref name="Unidad"/>)
/// salvo las de compra, que van en la unidad del proveedor propuesto: 30 botellas son 3 cajas de 12.
/// </summary>
/// <param name="AlmacenId">Null = toda la empresa.</param>
/// <param name="Previsto">Lo que quedará: lo que hay servible más lo que viene menos lo comprometido.</param>
/// <param name="YaPropuesto">De toda la empresa: lo que ya se propone comprar para alguno de sus almacenes.</param>
/// <param name="Umbral">Con esto o menos se repone: el mayor entre el punto de pedido y el mínimo.</param>
/// <param name="CoberturaDias">Para cuántos días hay al ritmo de consumo. Null = no se consume.</param>
/// <param name="Cantidad">Lo que hay que reponer.</param>
/// <param name="EnBorrador">Lo que ya hay en pedidos de compra sin confirmar.</param>
/// <param name="PorPedir">Lo que falta quitando lo que ya está en pedidos o traspasos en borrador; si lo está todo, lo que falta.</param>
/// <param name="Reponer">Cómo se propone: comprando o con un traspaso desde <paramref name="AlmacenOrigenId"/>.</param>
/// <param name="CantidadTraspaso">Lo que hoy se puede traer del almacén de origen, hasta <paramref name="PorPedir"/>.</param>
/// <param name="OtrosAlmacenes">De dónde se puede traer. Vacío si es para toda la empresa.</param>
/// <param name="SePuedeFabricar">Tiene escandallo: también se puede fabricar.</param>
/// <param name="AlmacenFabricacionId">Dónde entraría lo fabricado: en su almacén o, si es para toda la empresa, en el de por defecto.</param>
/// <param name="AlmacenEntregaId">Dónde tiene que llegar lo que se compre. Null = da igual.</param>
/// <param name="ProveedorId">El propuesto según el criterio. Null = no hay a quién pedírselo.</param>
/// <param name="PrecioCompra">Lo que cuesta cada unidad base al propuesto, en euros y con descuentos.</param>
/// <param name="PrecioFicha">El de compra de la ficha, por unidad base: al que se pide a quien no tiene condiciones.</param>
/// <param name="Ofertas">Todos a los que se puede pedir, el propuesto el primero.</param>
/// <param name="Aviso">Por qué no se puede pedir al que tocaba, si está de baja o bloqueado.</param>
public sealed record ReposicionDto(
    Guid ProductoId, string? Referencia, string Nombre, string Unidad, Guid? AlmacenId, string? AlmacenNombre, MotivoReposicion Motivo,
    decimal Fisico, decimal NoServible, decimal Ventas, decimal Produccion, decimal Reservado, decimal ParaTraspasar, decimal PorRecibir, decimal EnFabricacion, decimal YaPropuesto, decimal Previsto,
    decimal Minimo, decimal Maximo, decimal PuntoPedido, decimal Umbral, int PlazoEntregaDias, decimal ConsumoDiario, decimal? CoberturaDias,
    decimal Cantidad, decimal EnBorrador, decimal PorPedir, FormaReposicion Reponer, Guid? AlmacenOrigenId, decimal CantidadTraspaso, IReadOnlyList<AlmacenConStockDto> OtrosAlmacenes, bool SePuedeFabricar, Guid? AlmacenFabricacionId,
    Guid? AlmacenEntregaId, string? AlmacenEntregaNombre, Guid? ProveedorHabitualId, Guid? ProveedorId, string? ProveedorNombre, int PlazoProveedorDias, string UnidadCompra, decimal FactorCompra, decimal CantidadCompra,
    decimal PrecioCompra, decimal PrecioUnidadCompra, decimal PrecioFicha, IReadOnlyList<OfertaEncargoDto> Ofertas, string? Aviso)
{
    /// <summary>Lo que viene de otro almacén y aún no ha llegado.</summary>
    public decimal EnTraspaso { get; init; }

    /// <summary>Lo de traspasos en borrador que lo traen a este almacén.</summary>
    public decimal TraspasoEnBorrador { get; init; }
}

/// <summary>Cómo se repone.</summary>
public enum FormaReposicion
{
    Compra = 1,
    Traspaso = 2,
}

/// <summary>Cómo está un artículo respecto a sus niveles.</summary>
public enum EstadoNivel
{
    /// <summary>Hay menos del mínimo.</summary>
    BajoMinimo = 1,

    /// <summary>Con lo que viene y lo que se va, ha llegado al punto de pedido o al mínimo.</summary>
    PorReponer = 2,

    /// <summary>Hay más del máximo.</summary>
    SobreMaximo = 3,

    /// <summary>Está entre sus niveles.</summary>
    Bien = 4,
}

/// <summary>Un artículo con niveles en un almacén o en toda la empresa y cómo está hoy, en unidades base.</summary>
/// <param name="Falta">Lo que hay que reponer.</param>
/// <param name="Exceso">Lo que pasa del máximo, sin contar lo que no se puede servir, y lo que vale al precio de compra de la ficha.</param>
/// <param name="SeTraeDe">El almacén del que se repone. Null = se compra.</param>
public sealed record SituacionNivelDto(
    Guid ProductoId, string? Referencia, string Nombre, string? Familia, string Unidad, Guid? AlmacenId, string? AlmacenNombre, EstadoNivel Estado,
    decimal Fisico, decimal NoServible, decimal Comprometido, decimal EnCamino, decimal Previsto, decimal Minimo, decimal PuntoPedido, decimal Maximo, decimal ConsumoDiario, decimal? CoberturaDias,
    decimal Falta, decimal Exceso, decimal ValorExceso, string? SeTraeDe);

/// <summary>Un artículo que se encarga: a quién y cuánto. Lo que no se diga, lo propuesto.</summary>
/// <param name="AlmacenId">Para qué almacén, como sale en la propuesta. Null = toda la empresa.</param>
/// <param name="Cantidad">En la unidad en la que lo sirve ese proveedor.</param>
public sealed record EncargoComando(Guid ProductoId, Guid? AlmacenId = null, Guid? ProveedorId = null, decimal? Cantidad = null);

/// <summary>Qué se encarga: los artículos de <paramref name="Encargos"/> o, sin ninguno, todo lo que se propone comprar y no está ya en un borrador.</summary>
public sealed record GenerarEncargosComando(IReadOnlyList<EncargoComando>? Encargos = null, CriterioEncargo Criterio = CriterioEncargo.Habitual);

/// <summary>Resultado de generar encargos: los pedidos creados, los artículos sin proveedor y los pedidos que no se pudieron crear, con su motivo.</summary>
public sealed record EncargosGeneradosDto(
    IReadOnlyList<PedidoDto> Pedidos, IReadOnlyList<ReposicionDto> SinProveedor, IReadOnlyList<string> Errores);

/// <summary>
/// Calcula qué hay que reponer en la empresa: lo que falta para servir los pedidos de venta y las órdenes de fabricación y lo que ha
/// llegado a sus niveles de stock, por almacén o en conjunto. Un solo cálculo para las dos cosas: lo que se pide por una cuenta para la otra.
/// </summary>
public sealed class CalcularReposicion
{
    /// <summary>Días sobre los que se mide el consumo medio.</summary>
    public const int VentanaConsumoDias = 90;

    private readonly IDemandaVentas _ventas;
    private readonly IDemandaProduccion _produccion;
    private readonly IStockParaReponer _stock;
    private readonly IRepositorioPedidos _pedidos;
    private readonly IConsultaProductos _productos;
    private readonly ProveedoresParaPedir _proveedores;
    private readonly CondicionesCompra _condiciones;
    private readonly MaestroUnidades _unidades;
    private readonly IContextoEmpresa _contexto;
    private readonly IReloj _reloj;

    public CalcularReposicion(IDemandaVentas ventas, IDemandaProduccion produccion, IStockParaReponer stock, IRepositorioPedidos pedidos, IConsultaProductos productos,
        ProveedoresParaPedir proveedores, CondicionesCompra condiciones, MaestroUnidades unidades, IContextoEmpresa contexto, IReloj reloj)
    {
        _ventas = ventas;
        _produccion = produccion;
        _stock = stock;
        _pedidos = pedidos;
        _productos = productos;
        _proveedores = proveedores;
        _condiciones = condiciones;
        _unidades = unidades;
        _contexto = contexto;
        _reloj = reloj;
    }

    private sealed record Plan(StockParaReponer Stock, ProveedoresPorDisponibilidad Proveedores, IReadOnlyList<(ProductoDto Articulo, IReadOnlyList<SitioReposicion> Sitios, Dictionary<Guid, SituacionStock> Almacenes)> Articulos)
    {
        public string? Almacen(Guid? id) => id is { } a ? Stock.Almacenes.GetValueOrDefault(a) : null;
    }

    /// <param name="actividades">Las actividades cuyos artículos puede ver el usuario. Null = todas.</param>
    private async Task<Plan?> PlanAsync(Guid empresaId, IReadOnlyCollection<Guid>? actividades, CancellationToken ct)
    {
        if (_contexto.GrupoId is not { } grupoId)
        {
            return null;
        }

        var stock = await _stock.LeerAsync(empresaId, _reloj.Hoy, VentanaConsumoDias, ct).ConfigureAwait(false);
        var proveedores = await _proveedores.ListarAsync(grupoId, ct).ConfigureAwait(false);
        var plazos = proveedores.Plazos;

        // Un documento sin almacén se entiende que es del almacén por defecto; si no hay ninguno, todo va junto.
        var sinAlmacen = stock.AlmacenPorDefecto ?? Guid.Empty;
        var situaciones = stock.Stock.ToDictionary(s => (s.ProductoId, s.AlmacenId), s => new SituacionStock
        {
            Fisico = s.Fisico, NoServible = s.NoServible, Reservado = s.Reservado, ConsumoDiario = AlDia(s.Consumo + s.Traspasado),
        });
        void Sumar(Guid productoId, Guid? almacenId, Func<SituacionStock, SituacionStock> cambio)
        {
            var clave = (productoId, almacenId ?? sinAlmacen);
            situaciones[clave] = cambio(situaciones.GetValueOrDefault(clave) ?? SituacionStock.Vacia);
        }

        foreach (var d in await _ventas.PendientePorProductoAsync(empresaId, ct).ConfigureAwait(false))
        {
            Sumar(d.ProductoId, d.AlmacenId, s => s with { Ventas = s.Ventas + d.Cantidad });
        }

        foreach (var d in await _produccion.ComponentesPendientesAsync(empresaId, ct).ConfigureAwait(false))
        {
            Sumar(d.ProductoId, d.AlmacenId, s => s with { Produccion = s.Produccion + d.Cantidad });
        }

        foreach (var d in await _produccion.EnFabricacionAsync(empresaId, ct).ConfigureAwait(false))
        {
            Sumar(d.ProductoId, d.AlmacenId, s => s with { EnFabricacion = s.EnFabricacion + d.Cantidad });
        }

        foreach (var c in await _pedidos.PendienteRecibirAsync(empresaId, ct).ConfigureAwait(false))
        {
            Sumar(c.ProductoId, c.AlmacenId, s => s with { PorRecibir = s.PorRecibir + c.PorRecibir, EnBorrador = s.EnBorrador + c.EnBorrador });
        }

        foreach (var t in stock.Traspasos)
        {
            // Lo que viaja se cuenta donde va a llegar, y no en el almacén de tránsito, para no contarlo dos veces.
            if (t.AlmacenTransitoId is { } transito)
            {
                Sumar(t.ProductoId, transito, s => s with { Fisico = s.Fisico - t.Cantidad });
                Sumar(t.ProductoId, t.AlmacenDestinoId, s => s with { EnTraspaso = s.EnTraspaso + t.Cantidad });
            }
            else
            {
                Sumar(t.ProductoId, t.AlmacenDestinoId, s => s with { TraspasoEnBorrador = s.TraspasoEnBorrador + t.Cantidad });
            }
        }

        var porArticulo = situaciones.ToLookup(s => s.Key.ProductoId);
        var consumo = stock.Stock.GroupBy(s => s.ProductoId).ToDictionary(g => g.Key, g => AlDia(g.Sum(s => s.Consumo)));
        var niveles = stock.Niveles.ToLookup(n => n.ProductoId);
        var articulos = new List<(ProductoDto, IReadOnlyList<SitioReposicion>, Dictionary<Guid, SituacionStock>)>();
        foreach (var p in await _productos.ListarAsync(grupoId, true, actividades, ct).ConfigureAwait(false))
        {
            // Un servicio propio no se repone, solo el que se compra a un tercero. De una plantilla se venden sus variantes.
            if (p.EsPlantilla || (p.Tipo == TipoProducto.Servicio && p.ProveedorHabitualId is null && porArticulo[p.Id].All(s => s.Value.Fisico == 0m)))
            {
                continue;
            }

            // De lo que no lleva stock o está de baja solo se pide lo que falte para servir.
            var suyos = p is { ControlarStock: true, Activo: true } ? niveles[p.Id].ToList() : [];
            var deEmpresa = suyos.Find(n => n.AlmacenId is null) is { } n ? Regla(p, n, plazos)
                : p is { ControlarStock: true, Activo: true } ? ReglaDeFicha(p, plazos) : ReglaReposicion.Ninguna;
            var almacenes = porArticulo[p.Id].ToDictionary(s => s.Key.AlmacenId, s => s.Value);
            var reglas = suyos.Where(n => n.AlmacenId is not null).ToDictionary(n => n.AlmacenId!.Value, n => Regla(p, n, plazos));
            if (reglas.Count == 0 && !deEmpresa.TieneNiveles && almacenes.Values.All(s => s.Comprometido <= 0m))
            {
                continue;
            }

            articulos.Add((p, PlanReposicion.Calcular(almacenes, reglas, deEmpresa, consumo.GetValueOrDefault(p.Id)), almacenes));
        }

        return new Plan(stock, proveedores, articulos);
    }

    /// <summary>Lo que hay que reponer: primero lo que ya hace falta para servir y después lo que antes se acaba.</summary>
    /// <param name="actividades">Las actividades cuyos artículos puede ver el usuario. Null = todas.</param>
    public async Task<IReadOnlyList<ReposicionDto>> ProponerAsync(Guid empresaId, CriterioEncargo criterio = CriterioEncargo.Habitual, IReadOnlyCollection<Guid>? actividades = null, CancellationToken ct = default)
    {
        if (await PlanAsync(empresaId, actividades, ct).ConfigureAwait(false) is not { } plan || _contexto.GrupoId is not { } grupoId)
        {
            return [];
        }

        var unidades = await _unidades.UnidadesAsync(grupoId, ct).ConfigureAwait(false);
        var filas = plan.Articulos.SelectMany(a => a.Sitios.Where(s => s.Propuesta.HayQueReponer).Select((s, orden) => (a.Articulo, Sitio: s, a.Almacenes, Orden: orden))).ToList();
        var ofertas = new Dictionary<(Guid ProductoId, Guid? AlmacenId), List<OfertaProveedor>>();

        // Las ofertas van por artículo: el que hace falta en varios almacenes se pregunta una vez por cada uno.
        foreach (var tanda in filas.GroupBy(f => f.Orden))
        {
            var suyas = await _condiciones.OfertasAsync(grupoId, empresaId, tanda.Select(f => new NecesidadArticulo(f.Articulo, f.Sitio.PorPedir, f.Sitio.Regla.ProveedorId)).ToList(), _reloj.Hoy,
                plan.Proveedores.Plazos, ct).ConfigureAwait(false);
            foreach (var f in tanda)
            {
                ofertas[(f.Articulo.Id, f.Sitio.AlmacenId)] = suyas[f.Articulo.Id].ToList();
            }
        }

        // Lo que varios almacenes traen del mismo sitio se reparte entre ellos.
        var usado = new Dictionary<(Guid ProductoId, Guid AlmacenId), decimal>();
        return filas.Select(f =>
            {
                var libre = f.Almacenes.ToDictionary(a => a.Key, a => a.Value.Libre);
                var traspaso = 0m;
                if (f.Sitio.Regla.AlmacenOrigenId is { } origen)
                {
                    traspaso = Math.Min(f.Sitio.PorPedir, Math.Max(0m, libre.GetValueOrDefault(origen) - usado.GetValueOrDefault((f.Articulo.Id, origen))));
                    usado[(f.Articulo.Id, origen)] = usado.GetValueOrDefault((f.Articulo.Id, origen)) + traspaso;
                }

                return Fila(plan, f.Articulo, f.Sitio, libre, traspaso, ofertas[(f.Articulo.Id, f.Sitio.AlmacenId)], criterio, unidades);
            })
            .OrderBy(r => r.Motivo is MotivoReposicion.SinCubrir or MotivoReposicion.ParaTraspasar ? 0 : 1).ThenBy(r => r.CoberturaDias ?? decimal.MaxValue)
            .ThenBy(r => r.Nombre, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.AlmacenNombre, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Todos los artículos con niveles, almacén por almacén y en conjunto, y cómo están: bajo mínimo, por reponer, sobre máximo o bien.</summary>
    /// <param name="actividades">Las actividades cuyos artículos puede ver el usuario. Null = todas.</param>
    public async Task<IReadOnlyList<SituacionNivelDto>> NivelesAsync(Guid empresaId, IReadOnlyCollection<Guid>? actividades = null, CancellationToken ct = default)
    {
        if (await PlanAsync(empresaId, actividades, ct).ConfigureAwait(false) is not { } plan)
        {
            return [];
        }

        return plan.Articulos.SelectMany(a => a.Sitios.Where(s => s.Regla.TieneNiveles).Select(s =>
            {
                var (articulo, stock, regla) = (a.Articulo, s.Situacion, s.Regla);
                var exceso = regla.Maximo > 0m ? Math.Max(0m, stock.Servible - regla.Maximo) : 0m;
                var estado = regla.Minimo > 0m && stock.Servible < regla.Minimo ? EstadoNivel.BajoMinimo
                    : s.Propuesta.HayQueReponer ? EstadoNivel.PorReponer
                    : exceso > 0m ? EstadoNivel.SobreMaximo : EstadoNivel.Bien;
                return new SituacionNivelDto(articulo.Id, articulo.Referencia, articulo.Nombre, articulo.Familia, articulo.Unidad, s.AlmacenId, plan.Almacen(s.AlmacenId), estado,
                    stock.Fisico, stock.NoServible, stock.Comprometido, stock.EnCamino, stock.Previsto, regla.Minimo, s.Propuesta.PuntoPedido, regla.Maximo, Math.Round(stock.ConsumoDiario, 3), stock.CoberturaDias,
                    s.Propuesta.Cantidad, exceso, Math.Round(exceso * articulo.PrecioCompra, 2, MidpointRounding.AwayFromZero), plan.Almacen(regla.AlmacenOrigenId));
            }))
            .OrderBy(n => n.Estado).ThenBy(n => n.Nombre, StringComparer.CurrentCultureIgnoreCase).ThenBy(n => n.AlmacenNombre, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static ReposicionDto Fila(Plan plan, ProductoDto p, SitioReposicion sitio, Dictionary<Guid, decimal> libre, decimal traspaso, List<OfertaProveedor> suyas, CriterioEncargo criterio,
        IReadOnlyList<UnidadMedida> unidades)
    {
        var (s, regla, propuesta) = (sitio.Situacion, sitio.Regla, sitio.Propuesta);
        var preferido = regla.ProveedorId ?? p.ProveedorHabitualId;
        var elegida = (criterio == CriterioEncargo.Habitual ? suyas.Find(o => o.ProveedorId == preferido) ?? suyas.Find(o => o.Habitual) : null)
                      ?? CondicionesCompra.Mejor(suyas, criterio == CriterioEncargo.Plazo ? CriterioProveedor.Plazo : CriterioProveedor.Precio);
        var ofertas = suyas.Select(o => new OfertaEncargoDto(o.ProveedorId, plan.Proveedores.Disponibles[o.ProveedorId].Nombre, o.Habitual, o.Referencia, o.Unidad, o.Factor, o.Cantidad,
                Precio((o.PrecioBase ?? p.PrecioCompra) * o.Factor), o.DeFicha || o.PrecioBase is null, o.PlazoEntregaDias))
            .OrderByDescending(o => o.ProveedorId == elegida?.ProveedorId).ThenBy(o => o.Precio / o.Factor).ToList();
        var otros = sitio.AlmacenId is not { } aqui ? [] : libre.Where(a => a.Key != aqui && a.Value > 0m && plan.Stock.Almacenes.ContainsKey(a.Key))
            .Select(a => new AlmacenConStockDto(a.Key, plan.Stock.Almacenes[a.Key], a.Value)).OrderByDescending(a => a.AlmacenId == regla.AlmacenOrigenId).ThenByDescending(a => a.Libre).ToList();

        // Sin proveedor, lo que habría que pedir en la unidad de compra de la ficha y a su precio.
        var unidad = elegida?.Unidad ?? p.UnidadCompra ?? p.Unidad;
        var factor = elegida?.Factor ?? p.FactorCompra;
        var precioBase = elegida?.PrecioBase ?? p.PrecioCompra;
        return new ReposicionDto(p.Id, p.Referencia, p.Nombre, p.Unidad, sitio.AlmacenId, plan.Almacen(sitio.AlmacenId), propuesta.Motivo!.Value,
            s.Fisico, s.NoServible, s.Ventas, s.Produccion, s.Reservado, s.ParaTraspasar, s.PorRecibir, s.EnFabricacion, s.YaPropuesto, s.Previsto,
            regla.Minimo, regla.Maximo, propuesta.PuntoPedido, propuesta.Umbral, regla.PlazoDias, Math.Round(s.ConsumoDiario, 3), s.CoberturaDias,
            propuesta.Cantidad, s.EnBorrador, sitio.PorPedir, regla.AlmacenOrigenId is null ? FormaReposicion.Compra : FormaReposicion.Traspaso, regla.AlmacenOrigenId, traspaso, otros, p.EsCompuesto, sitio.AlmacenId ?? sitio.AlmacenEntregaId ?? plan.Stock.AlmacenPorDefecto,
            plan.Almacen(sitio.AlmacenEntregaId) is null ? null : sitio.AlmacenEntregaId, plan.Almacen(sitio.AlmacenEntregaId),
            p.ProveedorHabitualId, elegida?.ProveedorId, elegida is null ? null : plan.Proveedores.Disponibles[elegida.ProveedorId].Nombre, elegida?.PlazoEntregaDias ?? 0, unidad, factor,
            elegida?.Cantidad ?? UnidadMedida.AlAlza(unidades, unidad, sitio.PorPedir / factor), Precio(precioBase), Precio(precioBase * factor), p.PrecioCompra, ofertas,
            preferido is { } h ? plan.Proveedores.Vetados.GetValueOrDefault(h) : null)
        {
            EnTraspaso = s.EnTraspaso,
            TraspasoEnBorrador = s.TraspasoEnBorrador,
        };
    }

    private static ReglaReposicion Regla(ProductoDto p, NivelVigente n, IReadOnlyDictionary<Guid, int?> plazos) => new(
        n.Minimo, n.Maximo, n.StockSeguridad, n.PuntoPedido,
        n.PlazoEntregaDias ?? (n.AlmacenOrigenId is not null ? 1 : p.PlazoEntregaDias > 0 ? p.PlazoEntregaDias : PlazoDe(n.ProveedorId ?? p.ProveedorHabitualId, plazos)),
        n.Multiplo, n.AlmacenOrigenId, n.ProveedorId);

    /// <summary>La de los niveles de la ficha del artículo. Si no dice plazo, vale el de su proveedor, siempre que tenga algún nivel.</summary>
    private static ReglaReposicion ReglaDeFicha(ProductoDto p, IReadOnlyDictionary<Guid, int?> plazos)
    {
        var regla = new ReglaReposicion(p.StockMinimo, p.StockMaximo, p.StockSeguridad, PlazoDias: p.PlazoEntregaDias);
        return regla is { TieneNiveles: true, PlazoDias: 0 } ? regla with { PlazoDias = PlazoDe(p.ProveedorHabitualId, plazos) } : regla;
    }

    private static int PlazoDe(Guid? proveedorId, IReadOnlyDictionary<Guid, int?> plazos) => proveedorId is { } id ? plazos.GetValueOrDefault(id) ?? 0 : 0;

    private static decimal AlDia(decimal consumo) => Math.Round(consumo / VentanaConsumoDias, 6, MidpointRounding.AwayFromZero);

    private static decimal Precio(decimal v) => Math.Round(v, PedidoCompra.DecimalesPrecio, MidpointRounding.AwayFromZero);
}

/// <summary>
/// Genera encargos (pedidos de compra en borrador) a partir de lo que hay que reponer, uno por proveedor y almacén de entrega. Los
/// artículos sin proveedor se devuelven aparte para que el usuario decida. Los precios, los descuentos y las referencias los pone
/// <see cref="CrearPedido"/> con las condiciones de cada proveedor y la cantidad que se le pide.
/// </summary>
public sealed class GenerarEncargosCompra
{
    private readonly CalcularReposicion _reposicion;
    private readonly CrearPedido _crear;

    public GenerarEncargosCompra(CalcularReposicion reposicion, CrearPedido crear)
    {
        _reposicion = reposicion;
        _crear = crear;
    }

    /// <param name="actividades">Las actividades cuyos artículos puede ver el usuario. Null = todas.</param>
    public async Task<Resultado<EncargosGeneradosDto>> EjecutarAsync(Guid empresaId, GenerarEncargosComando comando, IReadOnlyCollection<Guid>? actividades = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var encargos = (comando.Encargos ?? []).ToLookup(e => (e.ProductoId, e.AlmacenId));
        if (encargos.Any(g => g.Count() > 1 || g.First().Cantidad <= 0m))
        {
            return Resultado.Fallo<EncargosGeneradosDto>(Error.Validacion("aprovisionamiento.encargo_no_valido", "Cada artículo se encarga una sola vez para cada almacén y con una cantidad mayor que cero."));
        }

        var filas = await _reposicion.ProponerAsync(empresaId, comando.Criterio, actividades, ct).ConfigureAwait(false);
        filas = encargos.Count > 0 ? filas.Where(n => encargos.Contains((n.ProductoId, n.AlmacenId))).ToList()
            : filas.Where(n => n.Reponer == FormaReposicion.Compra && n.EnBorrador + n.TraspasoEnBorrador < n.Cantidad).ToList();

        var sinProveedor = new List<ReposicionDto>();
        var lineas = new List<(Guid ProveedorId, Guid? AlmacenId, string? Almacen, LineaPedidoComando Linea)>();
        foreach (var n in filas)
        {
            var encargo = encargos[(n.ProductoId, n.AlmacenId)].FirstOrDefault();
            if ((encargo?.ProveedorId ?? n.ProveedorId) is not { } proveedorId)
            {
                sinProveedor.Add(n);
                continue;
            }

            // A otro proveedor se le pide en la unidad y la cantidad en que lo sirve él; si no tiene condiciones, lo mismo que al propuesto.
            var oferta = n.Ofertas.FirstOrDefault(o => o.ProveedorId == proveedorId);
            lineas.Add((proveedorId, n.AlmacenEntregaId, n.AlmacenEntregaNombre, new LineaPedidoComando(n.Nombre, encargo?.Cantidad ?? oferta?.Cantidad ?? n.CantidadCompra, null, n.ProductoId, oferta?.Unidad ?? n.UnidadCompra)));
        }

        var pedidos = new List<PedidoDto>();
        var errores = new List<Error>();
        foreach (var grupo in lineas.GroupBy(l => (l.ProveedorId, l.AlmacenId)))
        {
            var pedido = new CrearPedidoComando(null, grupo.Select(l => l.Linea).ToList(), grupo.Key.ProveedorId, AlmacenId: grupo.Key.AlmacenId, AlmacenNombre: grupo.First().Almacen);
            var creado = await _crear.EjecutarAsync(empresaId, pedido, ct).ConfigureAwait(false);
            if (creado.EsFallo)
            {
                errores.Add(creado.Error);
            }
            else
            {
                pedidos.Add(creado.Valor);
            }
        }

        return pedidos.Count == 0 && errores.Count > 0
            ? Resultado.Fallo<EncargosGeneradosDto>(errores[0])
            : Resultado.Ok(new EncargosGeneradosDto(pedidos, sinProveedor, errores.Select(e => e.Mensaje).ToList()));
    }
}
