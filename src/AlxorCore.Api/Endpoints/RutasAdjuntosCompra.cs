using AlxorCore.Api.Comun;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Los documentos adjuntos, iguales en los pedidos, los albaranes y las devoluciones de compra.</summary>
internal static class RutasAdjuntosCompra
{
    internal static void MapearAdjuntos(this RouteGroupBuilder g, DocumentoDeCompra documento)
    {
        g.MapGet("/{id:guid}/adjuntos", async (Guid id, IContextoEmpresa c, AdjuntosDeCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.ListarAsync(e, documento, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Los documentos adjuntos.").RequierePermiso(Permisos.CompraLeer);
        g.MapPost("/{id:guid}/adjuntos", async (Guid id, EndpointsFacturasCompra.PeticionAdjuntoFactura d, IContextoEmpresa c, AdjuntosDeCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.AdjuntarAsync(e, documento, id, d.Nombre, d.Contenido, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Adjunta un PDF, una imagen (JPG, PNG o WebP) o un XML, de hasta 10 MB.").RequierePermiso(Permisos.CompraGestionar);
        g.MapGet("/{id:guid}/adjuntos/{adjuntoId:guid}", async (Guid id, Guid adjuntoId, IContextoEmpresa c, AdjuntosDeCompra caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var fichero = await caso.LeerAsync(e, documento, id, adjuntoId, ct).ConfigureAwait(false);
                return fichero.EsCorrecto ? Results.File(fichero.Valor.Contenido, fichero.Valor.Tipo, fichero.Valor.Nombre) : ResultadosHttp.AProblema(fichero.Error);
            })
            .WithSummary("El contenido de un documento adjunto.").RequierePermiso(Permisos.CompraLeer);
        g.MapDelete("/{id:guid}/adjuntos/{adjuntoId:guid}", async (Guid id, Guid adjuntoId, IContextoEmpresa c, AdjuntosDeCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.QuitarAsync(e, documento, id, adjuntoId, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Quita un documento adjunto.").RequierePermiso(Permisos.CompraGestionar);
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
