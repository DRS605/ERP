using AlxorCore.Api.Comun;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Los albaranes de compra: de uno o varios pedidos, o sin pedido.</summary>
public static class EndpointsAlbaranesCompra
{
    public static IEndpointRouteBuilder MapearAlbaranesCompra(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var g = rutas.MapGroup("/compras/albaranes").WithTags("Compras · Albaranes");
        g.MapearAdjuntos(DocumentoDeCompra.Albaran);
        g.MapGet("", async (IContextoEmpresa c, IRepositorioAlbaranes albaranes, DateOnly? desde, DateOnly? hasta, Guid? proveedorId, EstadoAlbaranCompra? estado, Guid? almacenId, string? texto, CancellationToken ct,
                bool porFacturar = false) =>
                c.EmpresaId is not { } e ? SinEmpresa()
                    : Results.Ok(await albaranes.BuscarAsync(e, new FiltroAlbaranesCompra(desde, hasta, proveedorId, estado, porFacturar, almacenId, texto), ct).ConfigureAwait(false)))
            .WithSummary("Busca albaranes de compra por fecha, proveedor, estado, almacén o texto: su número, el del proveedor, el del pedido, los artículos y los lotes.").RequierePermiso(Permisos.CompraLeer);
        g.MapGet("/nuevo", async (Guid proveedorId, DateOnly? fecha, IContextoEmpresa c, EmpezarAlbaranCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EjecutarAsync(e, proveedorId, fecha, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Datos iniciales de un albarán de un proveedor: sus condiciones habituales y sus pedidos con mercancía por recibir.").RequierePermiso(Permisos.CompraLeer);
        g.MapPost("/calcular", async (PreverAlbaranCompraComando d, IContextoEmpresa c, PreverAlbaranCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EjecutarAsync(e, d, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Calcula un albarán de compra sin guardarlo: precios, conceptos adicionales y totales.").RequierePermiso(Permisos.CompraLeer);
        g.MapGet("/{id:guid}", async (Guid id, IContextoEmpresa c, ObtenerAlbaranCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EjecutarAsync(e, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Un albarán de compra.").RequierePermiso(Permisos.CompraLeer);
        g.MapPost("", async (CrearAlbaranCompraComando d, IContextoEmpresa c, CrearAlbaranCompra caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var r = await caso.EjecutarAsync(e, d, ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/compras/albaranes/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Registra un albarán de compra: con líneas de uno o varios pedidos del mismo proveedor, sin pedido, o de las dos clases.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPut("/{id:guid}", async (Guid id, ModificarAlbaranCompraComando d, IContextoEmpresa c, GestionAlbaranesCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.ModificarAsync(e, id, d, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Modifica un albarán de compra: su cabecera, sus precios y, mientras no esté en una factura, su mercancía, que se corrige también en el almacén.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPost("/{id:guid}/cerrar", async (Guid id, MotivoAlbaranCompraComando? d, IContextoEmpresa c, GestionAlbaranesCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.CerrarAsync(e, id, d?.Motivo, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Cierra sin factura lo que queda por facturar de un albarán de compra.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPost("/{id:guid}/reabrir", async (Guid id, IContextoEmpresa c, GestionAlbaranesCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.ReabrirAsync(e, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Vuelve a dejar pendiente de facturar un albarán de compra cerrado sin factura.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPost("/{id:guid}/anular", async (Guid id, MotivoAlbaranCompraComando? d, IContextoEmpresa c, GestionAlbaranesCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.AnularAsync(e, id, d?.Motivo, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Anula un albarán de compra sin facturar: su mercancía sale del almacén y sus pedidos vuelven a esperarla.").RequierePermiso(Permisos.CompraGestionar);
        return rutas;
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
