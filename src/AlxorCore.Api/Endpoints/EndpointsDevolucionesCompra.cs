using AlxorCore.Api.Comun;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Las devoluciones a proveedor: la salida de la mercancía, su abono y su reposición.</summary>
public static class EndpointsDevolucionesCompra
{
    /// <param name="Motivo">Por qué se anula o se cierra.</param>
    public sealed record MotivoDevolucionComando(string? Motivo = null);

    public static IEndpointRouteBuilder MapearDevolucionesCompra(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var g = rutas.MapGroup("/compras/devoluciones").WithTags("Compras · Devoluciones");
        g.MapearAdjuntos(DocumentoDeCompra.Devolucion);
        g.MapGet("", async (IContextoEmpresa c, IRepositorioDevolucionesCompra devoluciones, DateOnly? desde, DateOnly? hasta, Guid? proveedorId, EstadoDevolucionCompra? estado, string? texto, CancellationToken ct,
                bool pendientes = false) =>
                c.EmpresaId is not { } e ? SinEmpresa()
                    : Results.Ok(await devoluciones.BuscarAsync(e, new FiltroDevolucionesCompra(desde, hasta, proveedorId, estado, texto, pendientes), ct).ConfigureAwait(false)))
            .WithSummary("Busca devoluciones a proveedor por fecha, proveedor, estado o texto: su número, el del albarán, la autorización, los artículos y los lotes.").RequierePermiso(Permisos.CompraLeer);
        g.MapGet("/por-devolver", async (IContextoEmpresa c, ConsultarPorDevolver caso, Guid? proveedorId, [Microsoft.AspNetCore.Mvc.FromQuery(Name = "albaran")] Guid[]? albaranes, Guid? facturaId, string? texto,
                Guid? devolucionId, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : Results.Ok(await caso.EjecutarAsync(e, new FiltroPorDevolver(proveedorId, albaranes, facturaId, texto, devolucionId), ct).ConfigureAwait(false)))
            .WithSummary("Los albaranes con mercancía que se puede devolver: lo que queda de cada línea, sus lotes y sus existencias.").RequierePermiso(Permisos.CompraLeer);
        g.MapGet("/{id:guid}", async (Guid id, IContextoEmpresa c, ObtenerDevolucionCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EjecutarAsync(e, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Una devolución a proveedor.").RequierePermiso(Permisos.CompraLeer);
        g.MapPost("", async (DevolucionCompraComando d, IContextoEmpresa c, GestionDevolucionesCompra caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var r = await caso.CrearAsync(e, d, ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/compras/devoluciones/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Prepara una devolución a proveedor y, si se indica, da ya salida a la mercancía.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPut("/{id:guid}", async (Guid id, DevolucionCompraComando d, IContextoEmpresa c, GestionDevolucionesCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.ModificarAsync(e, id, d, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Modifica una devolución: su cabecera y, mientras no haya salido, su mercancía.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPost("/{id:guid}/salida", async (Guid id, EnviarDevolucionComando? d, IContextoEmpresa c, GestionDevolucionesCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EnviarAsync(e, id, d?.Fecha, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Da salida del almacén a la mercancía de una devolución y descuenta de sus albaranes lo pendiente de facturar.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPost("/{id:guid}/anular", async (Guid id, MotivoDevolucionComando? d, IContextoEmpresa c, GestionDevolucionesCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.AnularAsync(e, id, d?.Motivo, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Anula una devolución: su mercancía vuelve al almacén.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPost("/{id:guid}/compensacion", async (Guid id, CompensacionDevolucionComando d, IContextoEmpresa c, GestionDevolucionesCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.CambiarCompensacionAsync(e, id, d.Compensacion, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Cambia la compensación que se solicita al proveedor: abono o reposición.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPost("/{id:guid}/cerrar", async (Guid id, MotivoDevolucionComando? d, IContextoEmpresa c, GestionDevolucionesCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.CerrarAsync(e, id, d?.Motivo, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Cierra una devolución sin la compensación que falta.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPost("/{id:guid}/reabrir", async (Guid id, IContextoEmpresa c, GestionDevolucionesCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.ReabrirAsync(e, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Vuelve a dejar pendiente de compensar una devolución cerrada.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPost("/{id:guid}/reposicion", async (Guid id, ReposicionCompraComando? d, IContextoEmpresa c, ReponerDevolucionCompra caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var r = await caso.EjecutarAsync(e, id, d ?? new ReposicionCompraComando(), ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/compras/albaranes/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Registra el albarán, sin cargo, de la mercancía con la que el proveedor repone una devolución.").RequierePermiso(Permisos.CompraGestionar);
        g.MapGet("/{id:guid}/abono", async (Guid id, IContextoEmpresa c, AbonosDeDevolucion caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.ProponerAsync(e, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Las líneas de la factura rectificativa que abona una devolución, a partir de las facturas en las que se cobró.").RequierePermiso(Permisos.GastoLeer);
        g.MapPost("/{id:guid}/abonos", async (Guid id, VincularAbonoComando d, IContextoEmpresa c, AbonosDeDevolucion caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.VincularAsync(e, id, d, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Vincula a una devolución una factura rectificativa ya registrada.").RequierePermiso(Permisos.GastoGestionar);
        g.MapDelete("/{id:guid}/abonos/{facturaId:guid}", async (Guid id, Guid facturaId, IContextoEmpresa c, AbonosDeDevolucion caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.DesvincularAsync(e, id, facturaId, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Desvincula de una devolución una factura rectificativa.").RequierePermiso(Permisos.GastoGestionar);
        return rutas;
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
