using System.Security.Claims;
using AlxorCore.Api.Comun;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Api.Endpoints;

/// <summary>Las tarifas de venta: sus datos, sus precios por artículo, familia o todos, quién las tiene y su histórico.</summary>
public static class EndpointsTarifas
{
    /// <summary>Un cliente que tiene asignada la tarifa.</summary>
    public sealed record ClienteDeTarifaDto(Guid Id, string? Codigo, string Nombre, string? Nif, string? Tipo, string? Poblacion, bool Activo);

    /// <summary>El precio de venta de un artículo. <c>Precio</c> es el neto de una unidad base, sin IVA y en euros.</summary>
    public sealed record PrecioResueltoDto(Guid ProductoId, decimal Precio, string Origen, Guid? TarifaId, string? TarifaNombre, decimal PrecioSinDescuento, decimal DescuentoPorcentaje, decimal PrecioConIva,
        AmbitoPrecio? Ambito, decimal CantidadDesde, DateOnly? Hasta, bool PermiteCambiar, string? FaltaCambio);

    public static IEndpointRouteBuilder MapearTarifas(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var tarifas = rutas.MapGroup("/tarifas").WithTags("Tarifas");

        tarifas.MapGet("", async (bool? soloActivas, IContextoEmpresa contexto, MaestroTarifas caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? Results.Ok(await caso.ListarAsync(empresaId, soloActivas ?? false, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Las tarifas de venta que usa la empresa: las del grupo y las suyas.")
            .Produces<IReadOnlyList<TarifaDto>>()
            .RequierePermiso(Permisos.ProductoLeer);

        tarifas.MapGet("/clientes", async (IContextoEmpresa contexto, IConsultaClientes clientes, CancellationToken ct) =>
                contexto.GrupoId is { } grupoId
                    ? Results.Ok((await clientes.ListarAsync(grupoId, incluirInactivos: true, ct: ct).ConfigureAwait(false)).Where(c => c.TarifaId is not null)
                        .GroupBy(c => c.TarifaId!.Value).ToDictionary(g => g.Key, g => g.Count()))
                    : SinEmpresa())
            .WithSummary("Cuántos clientes tienen asignada cada tarifa.")
            .Produces<IReadOnlyDictionary<Guid, int>>()
            .RequierePermiso(Permisos.ClienteLeer);

        tarifas.MapPost("", async (DatosTarifa datos, IContextoEmpresa contexto, MaestroTarifas caso, CancellationToken ct) =>
                contexto.GrupoId is { } grupoId && contexto.EmpresaId is { } empresaId ? (await caso.CrearAsync(grupoId, empresaId, datos, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Crea una tarifa de venta.")
            .Produces<TarifaDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        tarifas.MapGet("/{id:guid}", async (Guid id, MaestroTarifas caso, CancellationToken ct) => (await caso.ObtenerAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Los datos de una tarifa.")
            .Produces<TarifaDto>()
            .RequierePermiso(Permisos.ProductoLeer);

        tarifas.MapPut("/{id:guid}", async (Guid id, DatosTarifa datos, IContextoEmpresa contexto, MaestroTarifas caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await caso.ActualizarAsync(id, empresaId, datos, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Cambia los datos de una tarifa. Con activa=false deja de aplicarse y conserva sus precios.")
            .Produces<TarifaDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        tarifas.MapDelete("/{id:guid}", async (Guid id, MaestroTarifas caso, CancellationToken ct) => (await caso.EliminarAsync(id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina una tarifa con sus precios y su histórico, si no la tiene ningún cliente.")
            .RequierePermiso(Permisos.ProductoGestionar);

        tarifas.MapPost("/{id:guid}/copia", async (Guid id, CopiarTarifaComando comando, ClaimsPrincipal usuario, IContextoEmpresa contexto, MaestroTarifas caso, CancellationToken ct) =>
                (await caso.CopiarAsync(id, comando, Autor(usuario, contexto), ct).ConfigureAwait(false)).AOk())
            .WithSummary("Crea otra tarifa con los mismos datos y los precios que aún valen.")
            .Produces<TarifaDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        tarifas.MapGet("/{id:guid}/precios", async (Guid id, IContextoEmpresa contexto, PreciosDeTarifa caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await caso.LineasAsync(empresaId, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Los precios de una tarifa —de artículos, de familias y de todos—, con sus fechas y sus tramos, lo que cuesta hoy cada artículo y su margen.")
            .Produces<IReadOnlyList<PreciosEnTarifaDto>>()
            .RequierePermiso(Permisos.ProductoLeer);

        tarifas.MapPut("/{id:guid}/precios", async (Guid id, DatosLineaTarifa datos, ClaimsPrincipal usuario, IContextoEmpresa contexto, PreciosDeTarifa caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await caso.FijarAsync(empresaId, id, datos, Autor(usuario, contexto), ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Pone los precios de un artículo (productoId), de una familia (familiaId) o de todos: fijos, o un descuento, un recargo o un importe sobre el precio de la ficha.")
            .Produces<PreciosEnTarifaDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        tarifas.MapDelete("/precios/{lineaId:guid}", async (Guid lineaId, ClaimsPrincipal usuario, IContextoEmpresa contexto, PreciosDeTarifa caso, CancellationToken ct) =>
                (await caso.QuitarAsync(lineaId, Autor(usuario, contexto), ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Quita de una tarifa los precios de un artículo, de una familia o de todos.")
            .RequierePermiso(Permisos.ProductoGestionar);

        tarifas.MapGet("/{id:guid}/historico", async (Guid id, [AsParameters] FiltroHistoricoTarifaConsulta filtro, PreciosDeTarifa caso, CancellationToken ct) =>
                (await caso.HistoricoAsync(id, new FiltroHistoricoTarifa(filtro.ProductoId, filtro.FamiliaId, filtro.Desde, filtro.Hasta, filtro.Limite ?? 200), ct).ConfigureAwait(false)).AOk())
            .WithSummary("Los cambios de precio de una tarifa: qué precio había, cuál se puso, quién, cuándo y con qué proceso.")
            .Produces<HistoricoTarifaDto>()
            .RequierePermiso(Permisos.ProductoLeer);

        tarifas.MapGet("/{id:guid}/clientes", ClientesAsync)
            .WithSummary("Los clientes que tienen asignada una tarifa.")
            .Produces<IReadOnlyList<ClienteDeTarifaDto>>()
            .RequierePermiso(Permisos.ClienteLeer);

        tarifas.MapGet("/resolver-precio", ResolverAsync)
            .WithSummary("El precio de venta de un artículo un día al vender una cantidad: el de la tarifa indicada, el de la tarifa por defecto o el de su ficha.")
            .Produces<PrecioResueltoDto>()
            .RequierePermiso(Permisos.ProductoLeer);

        rutas.MapGet("/productos/{id:guid}/tarifas", async (Guid id, IContextoEmpresa contexto, PreciosDeTarifa caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await caso.DeArticuloAsync(empresaId, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithTags("Tarifas")
            .WithSummary("Los precios de un artículo en cada tarifa activa: los suyos y, si no tiene, los que le tocan por su familia.")
            .Produces<IReadOnlyList<ArticuloEnTarifaDto>>()
            .RequierePermiso(Permisos.ProductoLeer);

        return rutas;
    }

    /// <summary>Filtros del histórico tal como llegan en la consulta.</summary>
    internal sealed record FiltroHistoricoTarifaConsulta(Guid? ProductoId, Guid? FamiliaId, DateOnly? Desde, DateOnly? Hasta, int? Limite);

    private static async Task<IResult> ClientesAsync(Guid id, IContextoEmpresa contexto, MaestroTarifas tarifas, IConsultaClientes clientes, CancellationToken ct)
    {
        if (contexto.GrupoId is not { } grupoId)
        {
            return SinEmpresa();
        }

        var tarifa = await tarifas.ObtenerAsync(id, ct).ConfigureAwait(false);
        return tarifa.EsFallo
            ? ResultadosHttp.AProblema(tarifa.Error)
            : Results.Ok((await clientes.ListarAsync(grupoId, incluirInactivos: true, ct: ct).ConfigureAwait(false)).Where(c => c.TarifaId == id)
                .OrderBy(c => c.Nombre, StringComparer.OrdinalIgnoreCase)
                .Select(c => new ClienteDeTarifaDto(c.Id, c.Codigo, c.Nombre, c.NifFiscal, c.Tipo, c.Poblacion, c.Activo)).ToList());
    }

    private static async Task<IResult> ResolverAsync(Guid productoId, Guid? tarifaId, DateOnly? fecha, decimal? cantidad, IContextoEmpresa contexto, IConsultaProductos productos, PreciosDeVenta precios,
        CancellationToken ct)
    {
        if (contexto.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        if (await productos.ObtenerAsync(productoId, ct).ConfigureAwait(false) is not { } articulo)
        {
            return ResultadosHttp.AProblema(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
        }

        var p = await precios.ResolverAsync(empresaId, articulo, tarifaId, cantidad ?? 1m, fecha, ct).ConfigureAwait(false);
        return Results.Ok(new PrecioResueltoDto(p.ProductoId, p.Neto, p.Origen.ToString(), p.TarifaId, p.TarifaNombre, p.Precio, p.Descuento, p.NetoConIva, p.Ambito, p.CantidadDesde, p.Hasta, p.PermiteCambiar,
            p.FaltaCambio));
    }

    private static AutorCambio Autor(ClaimsPrincipal usuario, IContextoEmpresa contexto) => new(contexto.UsuarioId, usuario.NombreVisible());

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
