using AlxorCore.Api.Comun;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Endpoints REST del módulo Inventario (multi-almacén, ubicaciones, movimientos).</summary>
public static class EndpointsInventario
{
    public static IEndpointRouteBuilder MapearInventario(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var g = rutas.MapGroup("/inventario").WithTags("Inventario");

        g.MapGet("/almacenes", ListarAlmacenesAsync).WithSummary("Lista los almacenes visibles (propios de la empresa y compartidos del grupo).").RequierePermiso(Permisos.InventarioLeer);
        g.MapPost("/almacenes", CrearAlmacenAsync).WithSummary("Crea un almacén (privado o compartido con el grupo).").RequierePermiso(Permisos.InventarioGestionar);
        g.MapPut("/almacenes/{id:guid}/compartir", CompartirAlmacenAsync).WithSummary("Comparte o deja de compartir un almacén con el grupo.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapGet("/ubicaciones", ListarUbicacionesAsync).WithSummary("Lista las ubicaciones (opcional por almacén).").RequierePermiso(Permisos.InventarioLeer);
        g.MapPost("/ubicaciones", CrearUbicacionAsync).WithSummary("Crea una ubicación en un almacén.").RequierePermiso(Permisos.InventarioGestionar);

        g.MapGet("/stock/producto/{productoId:guid}", StockProductoAsync).WithSummary("Existencias de un artículo por almacén/ubicación.").RequierePermiso(Permisos.InventarioLeer);
        g.MapGet("/stock/almacen/{almacenId:guid}", StockAlmacenAsync).WithSummary("Existencias de un almacén.").RequierePermiso(Permisos.InventarioLeer);
        g.MapGet("/movimientos/producto/{productoId:guid}", MovimientosAsync).WithSummary("Movimientos (trazabilidad) de un artículo.").RequierePermiso(Permisos.InventarioLeer);
        g.MapGet("/trazabilidad/{productoId:guid}", TrazabilidadAsync).WithSummary("Trazabilidad de un lote o nº de serie: ficha (caducidad/origen), existencias e historial.").RequierePermiso(Permisos.InventarioLeer);
        g.MapPut("/lotes/{id:guid}", CorregirLoteAsync).WithSummary("Corrige la caducidad y los demás datos de un lote.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapGet("/caducidades", CaducidadesAsync).WithSummary("Lotes con stock que caducan en los próximos N días (incluye los ya caducados). Parámetro: dias (por defecto 30).").RequierePermiso(Permisos.InventarioLeer);
        g.MapGet("/fefo/{productoId:guid}", FefoAsync).WithSummary("Lotes con stock de un artículo ordenados por caducidad (FEFO): el primero es el que debe salir. Los caducados van marcados y al final, porque no se sirven.").RequierePermiso(Permisos.InventarioLeer);

        g.MapGet("/disponibilidad/{productoId:guid}", DisponibilidadAsync).WithSummary("Disponibilidad de un artículo (físico − reservado) por almacén.").RequierePermiso(Permisos.InventarioLeer);
        g.MapGet("/reservas", ReservasAsync).WithSummary("Reservas de stock (filtros opcionales: estado, productoId).").RequierePermiso(Permisos.InventarioLeer);
        g.MapPost("/reservas", ReservarAsync).WithSummary("Reserva stock de un artículo en un almacén (si hay disponible).").RequierePermiso(Permisos.InventarioGestionar);
        g.MapPost("/reservas/{id:guid}/liberar", LiberarReservaAsync).WithSummary("Libera (cancela) una reserva; el stock vuelve a estar disponible.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapPost("/reservas/{id:guid}/servir", ServirReservaAsync).WithSummary("Sirve una reserva: genera la salida de stock (picking).").RequierePermiso(Permisos.InventarioGestionar);

        // Agro: fincas y partidas de campo (trazabilidad de origen: palé → partida → finca).
        g.MapGet("/fincas", ListarFincasAsync).WithSummary("Lista las fincas (parcelas de cultivo).").RequierePermiso(Permisos.InventarioLeer);
        g.MapPost("/fincas", CrearFincaAsync).WithSummary("Crea una finca.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapGet("/partidas", ListarPartidasAsync).WithSummary("Lista las partidas de campo (opcional por finca).").RequierePermiso(Permisos.InventarioLeer);
        g.MapGet("/partidas/{id:guid}", ObtenerPartidaAsync).WithSummary("Detalle de una partida de campo.").RequierePermiso(Permisos.InventarioLeer);
        g.MapPost("/partidas", CrearPartidaAsync).WithSummary("Crea una partida de campo (recolección de un artículo en una finca).").RequierePermiso(Permisos.InventarioGestionar);
        g.MapPost("/clasificaciones", ClasificarAsync).WithSummary("Clasifica/calibra una partida: consume la materia bruta y da de alta las categorías comerciales (con merma), conservando la trazabilidad.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapGet("/clasificaciones/partida/{partidaId:guid}", ClasificacionesDePartidaAsync).WithSummary("Clasificaciones realizadas sobre una partida.").RequierePermiso(Permisos.InventarioLeer);
        g.MapGet("/valoracion", ValoracionAsync).WithSummary("Valoración de existencias, hoy o a una fecha (?fecha=), con el método de la empresa (estándar/última compra/PMP/FIFO).").RequierePermiso(Permisos.InventarioLeer);

        g.MapPost("/entrada", EntradaAsync).WithSummary("Registra una entrada de stock.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapPost("/salida", SalidaAsync).WithSummary("Registra una salida de stock.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapPost("/ajuste", AjusteAsync).WithSummary("Ajusta el stock por recuento.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapPost("/traspaso", TraspasoAsync).WithSummary("Traspasa stock entre almacenes/ubicaciones.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapPost("/consumo", ConsumoAsync).WithSummary("Consumo interno: descuenta stock, imputa el coste a un centro de coste y/o proyecto y lo contabiliza si el artículo o su familia tienen cuenta de consumo. Sin costeUnitario se valora con el método de la empresa.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapGet("/consumos", ConsumosAsync).WithSummary("Consumos internos con su coste y su destino (filtros: desde, hasta, centroCosteId, sinCentro, proyectoId, productoId, almacenId).").RequierePermiso(Permisos.InventarioLeer);
        g.MapPost("/consumos/{id:guid}/anular", AnularConsumoAsync).WithSummary("Anula un consumo: la mercancía vuelve al almacén, se quita del proyecto y se deshace su contabilización.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapGet("/consumos/destinos", DestinosConsumoAsync).WithSummary("Centros de coste activos y proyectos abiertos a los que se puede imputar un consumo.").RequierePermiso(Permisos.InventarioLeer);
        g.MapGet("/coste/{productoId:guid}", CosteAsync).WithSummary("Coste de sacar una cantidad (?cantidad=) de un artículo con el método de valoración de la empresa, y el centro de coste al que iría su consumo.").RequierePermiso(Permisos.InventarioLeer);
        g.MapPost("/montaje", MontajeAsync).WithSummary("Monta un artículo compuesto: consume componentes y produce el compuesto.").RequierePermiso(Permisos.InventarioGestionar);

        g.MapGet("/recuentos", ListarRecuentosAsync).WithSummary("Lista los recuentos de inventario (opcional por almacén).").RequierePermiso(Permisos.InventarioLeer);
        g.MapGet("/recuentos/{id:guid}", ObtenerRecuentoAsync).WithSummary("Detalle de un recuento con sus líneas.").RequierePermiso(Permisos.InventarioLeer);
        g.MapPost("/recuentos", AbrirRecuentoAsync).WithSummary("Abre un recuento: foto del stock teórico de un almacén para contar.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapPut("/recuentos/{id:guid}/conteo", ConteoRecuentoAsync).WithSummary("Registra las cantidades contadas de las líneas.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapPost("/recuentos/{id:guid}/aplicar", AplicarRecuentoAsync).WithSummary("Aplica las diferencias contadas al stock (ajustes).").RequierePermiso(Permisos.InventarioGestionar);
        g.MapPost("/recuentos/{id:guid}/anular", AnularRecuentoAsync).WithSummary("Anula un recuento abierto sin ajustar nada.").RequierePermiso(Permisos.InventarioGestionar);

        g.MapGet("/picking/plan", PlanPickingAsync).WithSummary("Plan de picking FEFO: de qué ubicación/lote coger (sin tocar el stock).").RequierePermiso(Permisos.InventarioLeer);
        g.MapPost("/picking", EjecutarPickingAsync).WithSummary("Ejecuta el picking FEFO: genera las salidas de stock del plan.").RequierePermiso(Permisos.InventarioGestionar);

        g.MapGet("/kardex/{productoId:guid}", KardexAsync).WithSummary("Kardex (cardex) de un artículo: movimientos con saldo acumulado (filtros: almacenId, lote, desde, hasta).").RequierePermiso(Permisos.InventarioLeer);

        g.MapGet("/ubicacion-defecto/producto/{productoId:guid}", ListarUbiDefAsync).WithSummary("Ubicaciones por defecto de un artículo.").RequierePermiso(Permisos.InventarioLeer);
        g.MapPost("/ubicacion-defecto", FijarUbiDefAsync).WithSummary("Fija la ubicación por defecto (por almacén o por proveedor+almacén).").RequierePermiso(Permisos.InventarioGestionar);

        g.MapGet("/niveles-stock/productos/{id:guid}", async (Guid id, IContextoEmpresa c, NivelesDeStock caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await caso.DeArticuloAsync(e, id, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Los niveles de stock de un artículo por almacén y temporada, y cómo se repone cada uno.").RequierePermiso(Permisos.InventarioLeer);
        g.MapPut("/niveles-stock/productos/{id:guid}", async (Guid id, PeticionNivelesStock p, IContextoEmpresa c, NivelesDeStock caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.GuardarAsync(e, id, p.Niveles ?? [], ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Deja como niveles de stock del artículo exactamente los indicados.").RequierePermiso(Permisos.InventarioGestionar);

        var porDefecto = g.MapGroup("/ubicaciones-defecto");
        porDefecto.MapGet("/productos/{id:guid}", async (Guid id, IContextoEmpresa c, UbicacionesPorDefecto caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await caso.DeArticuloAsync(e, id, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Dónde se guarda un artículo en cada almacén si la entrada no lo dice: sus reglas y las que hereda de su familia.").RequierePermiso(Permisos.InventarioLeer);
        porDefecto.MapGet("/familias/{id:guid}", async (Guid id, IContextoEmpresa c, UbicacionesPorDefecto caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await caso.DeFamiliaAsync(e, id, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Dónde se guardan los artículos de una familia en cada almacén, y lo que hereda de las de encima.").RequierePermiso(Permisos.InventarioLeer);
        porDefecto.MapPut("/productos/{id:guid}", async (Guid id, PeticionUbicaciones p, IContextoEmpresa c, UbicacionesPorDefecto caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.GuardarDeArticuloAsync(e, id, p.Reglas ?? [], ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Deja como ubicaciones por defecto del artículo exactamente las indicadas.").RequierePermiso(Permisos.InventarioGestionar);
        porDefecto.MapPut("/familias/{id:guid}", async (Guid id, PeticionUbicaciones p, IContextoEmpresa c, UbicacionesPorDefecto caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.GuardarDeFamiliaAsync(e, id, p.Reglas ?? [], ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Deja como ubicaciones por defecto de la familia exactamente las indicadas.").RequierePermiso(Permisos.InventarioGestionar);

        return rutas;
    }

    public sealed record PeticionNivelesStock(IReadOnlyList<DatosNivelStock>? Niveles);

    public sealed record PeticionUbicaciones(IReadOnlyList<ReglaUbicacion>? Reglas);

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    private static async Task<IResult> ListarAlmacenesAsync(IContextoEmpresa c, GestionAlmacenes caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.ListarAlmacenesAsync(ct).ConfigureAwait(false));

    private static async Task<IResult> CrearAlmacenAsync(CrearAlmacenComando cmd, IContextoEmpresa c, GestionAlmacenes caso, CancellationToken ct)
    {
        if (c.EmpresaId is null || c.GrupoId is null) return SinEmpresa();
        var r = await caso.CrearAlmacenAsync(c.EmpresaId.Value, c.GrupoId.Value, cmd, ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado("/inventario/almacenes") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> CompartirAlmacenAsync(Guid id, CompartirAlmacenComando cmd, IContextoEmpresa c, GestionAlmacenes caso, CancellationToken ct)
    {
        if (c.EmpresaId is null || c.GrupoId is null) return SinEmpresa();
        var r = await caso.FijarCompartidoAsync(id, cmd.Compartido, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok(r.Valor) : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ListarUbicacionesAsync(Guid? almacenId, IContextoEmpresa c, GestionAlmacenes caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.ListarUbicacionesAsync(almacenId, ct).ConfigureAwait(false));

    private static async Task<IResult> CrearUbicacionAsync(CrearUbicacionComando cmd, IContextoEmpresa c, GestionAlmacenes caso, CancellationToken ct)
    {
        if (c.EmpresaId is null) return SinEmpresa();
        var r = await caso.CrearUbicacionAsync(c.EmpresaId.Value, cmd, ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado("/inventario/ubicaciones") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> StockProductoAsync(Guid productoId, IContextoEmpresa c, ConsultasInventario caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.StockDeProductoAsync(c.EmpresaId.Value, productoId, ct).ConfigureAwait(false));

    private static async Task<IResult> StockAlmacenAsync(Guid almacenId, IContextoEmpresa c, ConsultasInventario caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.StockDeAlmacenAsync(c.EmpresaId.Value, almacenId, ct).ConfigureAwait(false));

    private static async Task<IResult> MovimientosAsync(Guid productoId, IContextoEmpresa c, ConsultasInventario caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.MovimientosDeProductoAsync(c.EmpresaId.Value, productoId, ct).ConfigureAwait(false));

    private static async Task<IResult> TrazabilidadAsync(Guid productoId, string lote, IContextoEmpresa c, TrazabilidadLote caso, CancellationToken ct)
    {
        if (c.EmpresaId is null) return SinEmpresa();
        if (string.IsNullOrWhiteSpace(lote)) return ResultadosHttp.AProblema(Error.Validacion("trazabilidad.lote_vacio", "Indica el lote o número de serie."));
        return Results.Ok(await caso.ConsultarAsync(c.EmpresaId.Value, productoId, lote.Trim(), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CorregirLoteAsync(Guid id, CorregirLoteComando comando, IContextoEmpresa c, GestionLotes caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : (await caso.CorregirAsync(c.EmpresaId.Value, id, comando, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> CaducidadesAsync(int? dias, IContextoEmpresa c, GestionLotes caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.CaducidadesAsync(c.EmpresaId.Value, dias ?? 30, ct).ConfigureAwait(false));

    private static async Task<IResult> FefoAsync(Guid productoId, Guid? almacenId, IContextoEmpresa c, GestionLotes caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.FefoAsync(c.EmpresaId.Value, productoId, almacenId, ct).ConfigureAwait(false));

    private static async Task<IResult> ListarFincasAsync(IContextoEmpresa c, GestionFincas caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.ListarAsync(c.EmpresaId.Value, ct).ConfigureAwait(false));

    private static async Task<IResult> CrearFincaAsync(CrearFincaComando cmd, IContextoEmpresa c, GestionFincas caso, CancellationToken ct)
    {
        if (c.EmpresaId is null) return SinEmpresa();
        var r = await caso.CrearAsync(c.EmpresaId.Value, cmd, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Created($"/inventario/fincas/{r.Valor.Id}", r.Valor) : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ListarPartidasAsync(Guid? fincaId, IContextoEmpresa c, GestionPartidas caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.ListarAsync(c.EmpresaId.Value, fincaId, ct).ConfigureAwait(false));

    private static async Task<IResult> ObtenerPartidaAsync(Guid id, IContextoEmpresa c, GestionPartidas caso, CancellationToken ct)
    {
        if (c.EmpresaId is null) return SinEmpresa();
        var p = await caso.ObtenerAsync(c.EmpresaId.Value, id, ct).ConfigureAwait(false);
        return p is null ? ResultadosHttp.AProblema(Error.NoEncontrado("partida.no_encontrada", "La partida no existe.")) : Results.Ok(p);
    }

    private static async Task<IResult> CrearPartidaAsync(CrearPartidaComando cmd, IContextoEmpresa c, GestionPartidas caso, CancellationToken ct)
    {
        if (c.EmpresaId is null) return SinEmpresa();
        var r = await caso.CrearAsync(c.EmpresaId.Value, cmd, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Created($"/inventario/partidas/{r.Valor.Id}", r.Valor) : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ClasificarAsync(ClasificarComando cmd, IContextoEmpresa c, ClasificarPartida caso, CancellationToken ct)
    {
        if (c.EmpresaId is null) return SinEmpresa();
        var r = await caso.EjecutarAsync(c.EmpresaId.Value, cmd, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok(r.Valor) : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ClasificacionesDePartidaAsync(Guid partidaId, IContextoEmpresa c, ClasificarPartida caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.ListarPorPartidaAsync(c.EmpresaId.Value, partidaId, ct).ConfigureAwait(false));

    private static async Task<IResult> EntradaAsync(MovimientoComando cmd, IContextoEmpresa c, MovimientosInventario caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : (await caso.EntradaAsync(c.EmpresaId.Value, cmd, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> SalidaAsync(MovimientoComando cmd, IContextoEmpresa c, MovimientosInventario caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : (await caso.SalidaAsync(c.EmpresaId.Value, cmd, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> ConsumoAsync(ConsumoComando cmd, IContextoEmpresa c, ConsumoInterno caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : (await caso.RegistrarAsync(c.EmpresaId.Value, cmd, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> AnularConsumoAsync(Guid id, IContextoEmpresa c, ConsumoInterno caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : (await caso.AnularAsync(c.EmpresaId.Value, id, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> ConsumosAsync([AsParameters] FiltroConsumosPeticion filtro, IContextoEmpresa c, ConsumoInterno caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.ListarAsync(c.EmpresaId.Value,
            new FiltroConsumos(filtro.Desde, filtro.Hasta, filtro.CentroCosteId, filtro.SinCentro ?? false, filtro.ProyectoId, filtro.ProductoId, filtro.AlmacenId), ct).ConfigureAwait(false));

    /// <summary>Filtros del listado de consumos.</summary>
    public sealed record FiltroConsumosPeticion(DateOnly? Desde, DateOnly? Hasta, Guid? CentroCosteId, bool? SinCentro, Guid? ProyectoId, Guid? ProductoId, Guid? AlmacenId);

    /// <summary>Un centro de coste o un proyecto para elegir.</summary>
    public sealed record DestinoConsumo(Guid Id, string Nombre);

    /// <summary>A qué se puede imputar un consumo. Con el permiso de almacén basta: no abre el resto de Analítica ni de Proyectos.</summary>
    public sealed record DestinosConsumoDto(IReadOnlyList<DestinoConsumo> Centros, IReadOnlyList<DestinoConsumo> Proyectos);

    private static async Task<IResult> DestinosConsumoAsync(IContextoEmpresa c, IConsultaCentrosCoste centros, IImputacionesProyecto proyectos, CancellationToken ct)
    {
        if (c.EmpresaId is not { } empresaId) return SinEmpresa();
        var activos = (await centros.ListarAsync(empresaId, ct).ConfigureAwait(false)).Where(x => x.Activo).Select(x => new DestinoConsumo(x.Id, x.Texto)).ToList();
        var abiertos = (await proyectos.AbiertosAsync(empresaId, ct).ConfigureAwait(false)).Select(x => new DestinoConsumo(x.Key, x.Value)).ToList();
        return Results.Ok(new DestinosConsumoDto(activos, abiertos));
    }

    private static async Task<IResult> CosteAsync(Guid productoId, decimal? cantidad, IContextoEmpresa c, ConsumoInterno caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.CosteAsync(c.EmpresaId.Value, productoId, cantidad ?? 1m, ct).ConfigureAwait(false));

    private static async Task<IResult> AjusteAsync(MovimientoComando cmd, IContextoEmpresa c, MovimientosInventario caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : (await caso.AjustarAsync(c.EmpresaId.Value, cmd, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> ListarRecuentosAsync(Guid? almacenId, IContextoEmpresa c, GestionRecuentos caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.ListarAsync(c.EmpresaId.Value, almacenId, ct).ConfigureAwait(false));

    private static async Task<IResult> ObtenerRecuentoAsync(Guid id, IContextoEmpresa c, GestionRecuentos caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : (await caso.ObtenerAsync(c.EmpresaId.Value, id, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> AbrirRecuentoAsync(AbrirRecuentoComando cmd, IContextoEmpresa c, GestionRecuentos caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : (await caso.AbrirAsync(c.EmpresaId.Value, cmd, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> ConteoRecuentoAsync(Guid id, RegistrarConteoComando cmd, IContextoEmpresa c, GestionRecuentos caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : (await caso.RegistrarConteoAsync(c.EmpresaId.Value, id, cmd, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> AplicarRecuentoAsync(Guid id, IContextoEmpresa c, GestionRecuentos caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : (await caso.AplicarAsync(c.EmpresaId.Value, id, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> AnularRecuentoAsync(Guid id, IContextoEmpresa c, GestionRecuentos caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : (await caso.AnularAsync(c.EmpresaId.Value, id, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> PlanPickingAsync(Guid productoId, Guid almacenId, decimal cantidad, IContextoEmpresa c, PlanificacionPicking caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : (await caso.PlanificarAsync(c.EmpresaId.Value, productoId, almacenId, cantidad, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> EjecutarPickingAsync(PickingComando cmd, IContextoEmpresa c, PlanificacionPicking caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : (await caso.EjecutarAsync(c.EmpresaId.Value, cmd, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> KardexAsync(Guid productoId, Guid? almacenId, string? lote, DateOnly? desde, DateOnly? hasta, IContextoEmpresa c, ConsultasInventario caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.KardexAsync(c.EmpresaId.Value, productoId, almacenId, lote, desde, hasta, ct).ConfigureAwait(false));

    private static async Task<IResult> TraspasoAsync(TraspasoComando cmd, IContextoEmpresa c, MovimientosInventario caso, CancellationToken ct)
    {
        if (c.EmpresaId is null) return SinEmpresa();
        var r = await caso.TraspasarAsync(c.EmpresaId.Value, cmd, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok() : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> DisponibilidadAsync(Guid productoId, IContextoEmpresa c, ConsultarDisponibilidad caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.EjecutarAsync(c.EmpresaId.Value, productoId, ct).ConfigureAwait(false));

    private static async Task<IResult> ReservasAsync(string? estado, Guid? productoId, IContextoEmpresa c, ListarReservas caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.EjecutarAsync(c.EmpresaId.Value, estado, productoId, ct).ConfigureAwait(false));

    private static async Task<IResult> ReservarAsync(ReservarComando cmd, IContextoEmpresa c, GestionReservas caso, CancellationToken ct)
    {
        if (c.EmpresaId is null) return SinEmpresa();
        var r = await caso.ReservarAsync(c.EmpresaId.Value, cmd, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok(r.Valor) : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> LiberarReservaAsync(Guid id, IContextoEmpresa c, GestionReservas caso, CancellationToken ct)
    {
        if (c.EmpresaId is null) return SinEmpresa();
        var r = await caso.LiberarAsync(c.EmpresaId.Value, id, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok() : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ServirReservaAsync(Guid id, IContextoEmpresa c, GestionReservas caso, CancellationToken ct)
    {
        if (c.EmpresaId is null) return SinEmpresa();
        var r = await caso.ServirAsync(c.EmpresaId.Value, id, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok() : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ValoracionAsync(DateOnly? fecha, IContextoEmpresa c, IInformeValoracion caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.EjecutarAsync(c.EmpresaId.Value, fecha, ct).ConfigureAwait(false));

    private static async Task<IResult> MontajeAsync(MontajeComando cmd, IContextoEmpresa c, MontajeArticulo caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : (await caso.EjecutarAsync(c.EmpresaId.Value, cmd, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> ListarUbiDefAsync(Guid productoId, IContextoEmpresa c, UbicacionesPorDefecto caso, CancellationToken ct)
        => c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.ListarAsync(c.EmpresaId.Value, productoId, ct).ConfigureAwait(false));

    private static async Task<IResult> FijarUbiDefAsync(UbicacionDefectoComando cmd, IContextoEmpresa c, UbicacionesPorDefecto caso, CancellationToken ct)
    {
        if (c.EmpresaId is null) return SinEmpresa();
        var r = await caso.FijarAsync(c.EmpresaId.Value, cmd, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok() : ResultadosHttp.AProblema(r.Error);
    }
}
