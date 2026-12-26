using AlxorCore.Api.Comun;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Api.Endpoints;

/// <summary>Las solicitudes de compra: quién necesita qué, su aprobación y los pedidos que salen de ellas. Quien solo solicita trabaja con las suyas.</summary>
public static class EndpointsSolicitudesCompra
{
    /// <param name="Motivo">Por qué se rechaza o se anula.</param>
    public sealed record MotivoSolicitudComando(string? Motivo = null);

    private sealed record OpcionDto(Guid Id, string Codigo, string Nombre);

    public static IEndpointRouteBuilder MapearSolicitudesCompra(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var g = rutas.MapGroup("/compras/solicitudes").WithTags("Compras · Solicitudes");
        MapearConsulta(g);
        MapearCambios(g);
        return rutas;
    }

    private static void MapearConsulta(RouteGroupBuilder g)
    {
        g.MapGet("", async (IContextoEmpresa c, ConsultarSolicitudes caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : Results.Ok(await caso.ListarAsync(e, ct).ConfigureAwait(false)))
            .WithSummary("Lista las solicitudes de compra con sus líneas.").RequiereAlgunPermiso(Permisos.CompraLeer, Permisos.CompraSolicitar);
        g.MapGet("/lista", async (IContextoEmpresa c, ConsultarSolicitudes caso, DateOnly? desde, DateOnly? hasta, SituacionSolicitud? situacion, Guid? centroCosteId, string? texto, CancellationToken ct,
                bool pendientes = false, bool urgentes = false, bool mias = false) =>
                c.EmpresaId is not { } e ? SinEmpresa()
                    : Results.Ok(await caso.BuscarAsync(e, new FiltroSolicitudesCompra(desde, hasta, situacion, pendientes, urgentes, centroCosteId, texto), mias, ct).ConfigureAwait(false)))
            .WithSummary("Busca solicitudes de compra por fecha, situación, centro de coste o texto: su número, el solicitante, la justificación, los artículos y el proveedor sugerido.")
            .RequiereAlgunPermiso(Permisos.CompraLeer, Permisos.CompraSolicitar);
        g.MapGet("/opciones", async (IContextoEmpresa c, IConsultaCentrosCoste centros, AlxorCore.Inventario.Aplicacion.GestionAlmacenes almacenes, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : Results.Ok(new
                {
                    Centros = (await centros.ListarAsync(e, ct).ConfigureAwait(false)).Where(x => x.Activo).Select(x => new OpcionDto(x.Id, x.Codigo, x.Nombre)),
                    Almacenes = (await almacenes.ListarAsync(e, ct).ConfigureAwait(false)).Where(x => x.Activo).Select(x => new OpcionDto(x.Id, x.Codigo, x.Nombre)),
                }))
            .WithSummary("Los centros de coste y los almacenes que admite una solicitud.").RequiereAlgunPermiso(Permisos.CompraLeer, Permisos.CompraSolicitar);
        g.MapGet("/por-pedir", async (IContextoEmpresa c, ConsultarSolicitudes caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : Results.Ok(await caso.PorPedirAsync(e, ct).ConfigureAwait(false)))
            .WithSummary("Las líneas aprobadas que faltan por pedir a un proveedor.").RequierePermiso(Permisos.CompraLeer);
        g.MapGet("/{id:guid}", async (Guid id, IContextoEmpresa c, ConsultarSolicitudes caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.ObtenerAsync(e, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Una solicitud de compra, con lo pedido de cada línea.").RequiereAlgunPermiso(Permisos.CompraLeer, Permisos.CompraSolicitar);
        g.MapGet("/{id:guid}/pdf", async (Guid id, IContextoEmpresa c, ConsultarSolicitudes caso, GenerarPdfFicha pdf, IReloj reloj, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var solicitud = await caso.ObtenerAsync(e, id, ct).ConfigureAwait(false);
                if (solicitud.EsFallo)
                {
                    return ResultadosHttp.AProblema(solicitud.Error);
                }

                var documento = await pdf.EjecutarAsync(e, ImpresoSolicitudCompra.Ficha(solicitud.Valor, reloj), ct).ConfigureAwait(false);
                return documento.EsCorrecto ? Results.File(documento.Valor.Contenido, "application/pdf", documento.Valor.NombreArchivo) : ResultadosHttp.AProblema(documento.Error);
            })
            .WithSummary("La solicitud de compra en PDF.").RequiereAlgunPermiso(Permisos.CompraLeer, Permisos.CompraSolicitar);
    }

    private static void MapearCambios(RouteGroupBuilder g)
    {
        g.MapPost("", async (CrearSolicitudComando d, IContextoEmpresa c, PrepararSolicitud caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var r = await caso.CrearAsync(e, d, ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/compras/solicitudes/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Crea una solicitud de compra y, si se indica, la envía para su aprobación.").RequiereAlgunPermiso(Permisos.CompraGestionar, Permisos.CompraSolicitar);
        g.MapPut("/{id:guid}", async (Guid id, CrearSolicitudComando d, IContextoEmpresa c, PrepararSolicitud caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.CambiarAsync(e, id, d, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Modifica una solicitud en borrador o rechazada.").RequiereAlgunPermiso(Permisos.CompraGestionar, Permisos.CompraSolicitar);
        g.MapPost("/{id:guid}/enviar", async (Guid id, IContextoEmpresa c, DecidirSolicitud caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EnviarAsync(e, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Envía una solicitud para su aprobación. Si no requiere firmas y la envía quien gestiona las compras, queda aprobada.").RequiereAlgunPermiso(Permisos.CompraGestionar, Permisos.CompraSolicitar);
        g.MapPost("/{id:guid}/aprobar", async (Guid id, IContextoEmpresa c, DecidirSolicitud caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.AprobarAsync(e, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Aprueba una solicitud que no requiere firmas.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPost("/{id:guid}/rechazar", async (Guid id, MotivoSolicitudComando? d, IContextoEmpresa c, DecidirSolicitud caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.RechazarAsync(e, id, d?.Motivo, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Rechaza una solicitud. El solicitante la puede corregir y volver a enviar.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPost("/{id:guid}/borrador", async (Guid id, IContextoEmpresa c, DecidirSolicitud caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.VolverABorradorAsync(e, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Devuelve una solicitud a borrador para modificarla, mientras no tenga pedidos.").RequiereAlgunPermiso(Permisos.CompraGestionar, Permisos.CompraSolicitar);
        g.MapPost("/{id:guid}/anular", async (Guid id, MotivoSolicitudComando? d, IContextoEmpresa c, DecidirSolicitud caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.AnularAsync(e, id, d?.Motivo, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Anula una solicitud sin pedidos.").RequiereAlgunPermiso(Permisos.CompraGestionar, Permisos.CompraSolicitar);
        g.MapPost("/{id:guid}/cerrar", async (Guid id, PendienteDeSolicitudComando? d, IContextoEmpresa c, DecidirSolicitud caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.CerrarPendienteAsync(e, id, d, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Da por cerrado lo que falta por pedir de una solicitud, o de algunas de sus líneas.").RequiereAlgunPermiso(Permisos.CompraGestionar, Permisos.CompraSolicitar);
        g.MapPost("/{id:guid}/reabrir", async (Guid id, PendienteDeSolicitudComando? d, IContextoEmpresa c, DecidirSolicitud caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.ReabrirPendienteAsync(e, id, d, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Vuelve a dejar por pedir lo que se cerró de una solicitud.").RequiereAlgunPermiso(Permisos.CompraGestionar, Permisos.CompraSolicitar);
        g.MapPost("/pedidos", async (PedirSolicitudesComando d, IContextoEmpresa c, PedirSolicitudes caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EjecutarAsync(e, d, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Crea los pedidos de las líneas aprobadas que se indiquen: uno por proveedor y centro de coste.").RequierePermiso(Permisos.CompraGestionar);
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
