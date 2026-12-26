using AlxorCore.Api.Comun;
using AlxorCore.Aprobaciones.Aplicacion;
using AlxorCore.Aprobaciones.Dominio;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Endpoints REST del módulo Aprobaciones: reglas por niveles, sustituciones y solicitudes con segregación de funciones.</summary>
public static class EndpointsAprobaciones
{
    /// <summary>Cuerpo para aprobar una solicitud, opcional.</summary>
    public sealed record PeticionAprobacion(string? Comentario = null);

    /// <summary>Cuerpo para rechazar una solicitud.</summary>
    public sealed record PeticionRechazo(string? Motivo);

    public static IEndpointRouteBuilder MapearAprobaciones(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var g = rutas.MapGroup("/aprobaciones").WithTags("Aprobaciones");
        MapearReglas(g);

        g.MapGet("/requiere", async (IContextoEmpresa c, ReglasDeDocumento caso, string tipoDocumento, decimal importe, Guid? centroCosteId, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : Results.Ok(new { requiere = await caso.RequiereAsync(e, new DocumentoPorAprobar(tipoDocumento, importe, centroCosteId), ct).ConfigureAwait(false) }))
            .WithSummary("Indica si una operación de un tipo e importe requiere aprobación.").RequireAuthorization();

        g.MapGet("/solicitudes", async (IContextoEmpresa c, ConsultaSolicitudes caso, string? estado, string? tipo, string? texto, DateOnly? desde, DateOnly? hasta, bool? porFirmar, bool? mias, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : Results.Ok(await caso.ListarAsync(e, new FiltroSolicitudes(estado, tipo, texto, desde, hasta, porFirmar == true, mias == true), ct).ConfigureAwait(false)))
            .WithSummary("Lista las solicitudes de aprobación. Quien ni aprueba ni configura las aprobaciones solo ve las suyas.").RequireAuthorization();
        g.MapGet("/solicitudes/{id:guid}", async (Guid id, IContextoEmpresa c, ConsultaSolicitudes caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa()
                    : await caso.ObtenerAsync(e, id, ct).ConfigureAwait(false) is { } s ? Results.Ok(s) : ResultadosHttp.AProblema(Error.NoEncontrado("aprobacion.no_encontrada", "La solicitud no existe.")))
            .WithSummary("Una solicitud con sus firmas.").RequireAuthorization();
        g.MapGet("/solicitudes/{id:guid}/factura", async (Guid id, IContextoEmpresa c, ConsultaSolicitudes caso, ConsultaFacturaPorAprobar facturas, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa()
                    : await caso.ObtenerAsync(e, id, ct).ConfigureAwait(false) is { TipoDocumento: TiposAprobacion.Factura } s
                        ? (await facturas.ObtenerAsync(e, s.DocumentoId, ct).ConfigureAwait(false)).AOk() : ResultadosHttp.AProblema(Error.NoEncontrado("aprobacion.no_encontrada", "La solicitud no existe.")))
            .WithSummary("La factura de venta que espera la aprobación, con sus líneas y sus importes: hasta que se aprueba no existe como factura.").RequireAuthorization();
        g.MapGet("/documento", async (string tipo, Guid id, IContextoEmpresa c, ConsultaSolicitudes caso, IPermisosUsuario permisos, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa()
                    : permisos.Tiene(PermisoDe(tipo)) ? Results.Ok(await caso.DeDocumentoAsync(e, tipo, id, ct).ConfigureAwait(false))
                    : TiposAprobacion.Normalizar(tipo) is TiposAprobacion.SolicitudCompra && permisos.Tiene(Permisos.CompraSolicitar) ? Results.Ok(await caso.MiasDeDocumentoAsync(e, tipo, id, ct).ConfigureAwait(false))
                    : Results.Forbid())
            .WithSummary("Las solicitudes de un documento, de la más antigua a la más reciente.").RequireAuthorization();

        g.MapPost("/solicitudes/{id:guid}/aprobar", async (Guid id, PeticionAprobacion? d, IContextoEmpresa c, ResolverSolicitud caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.AprobarAsync(e, id, d?.Comentario, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Da la firma que toca (no puede ser el propio solicitante: segregación de funciones). La última aprueba el documento.").RequierePermiso(Permisos.AprobacionAprobar);
        g.MapPost("/solicitudes/{id:guid}/rechazar", async (Guid id, PeticionRechazo d, IContextoEmpresa c, ResolverSolicitud caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.RechazarAsync(e, id, d.Motivo, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Rechaza una solicitud con su motivo (no puede ser el propio solicitante).").RequierePermiso(Permisos.AprobacionAprobar);
        g.MapPost("/solicitudes/{id:guid}/reintentar", async (Guid id, IContextoEmpresa c, ResolverSolicitud caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.ReintentarAsync(e, id, descartar: false, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Vuelve a intentar que siga adelante un documento aprobado que no pudo hacerlo.").RequierePermiso(Permisos.AprobacionAprobar);
        g.MapPost("/solicitudes/{id:guid}/descartar", async (Guid id, IContextoEmpresa c, ResolverSolicitud caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.ReintentarAsync(e, id, descartar: true, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Descarta un documento aprobado que no pudo seguir adelante.").RequierePermiso(Permisos.AprobacionAprobar);

        return rutas;
    }

    private static void MapearReglas(RouteGroupBuilder g)
    {
        g.MapGet("/reglas", async (IContextoEmpresa c, GestionReglas caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : Results.Ok(await caso.ListarAsync(e, ct).ConfigureAwait(false)))
            .WithSummary("Lista las reglas de aprobación: por tipo de documento y, si la tiene, por centro de coste.").RequierePermiso(Permisos.AprobacionConfigurar);
        g.MapPut("/reglas", async (ConfigurarReglaComando d, IContextoEmpresa c, GestionReglas caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.ConfigurarAsync(e, d, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Crea o cambia la regla de un tipo de documento, en general o para un centro de coste, con sus niveles.").RequierePermiso(Permisos.AprobacionConfigurar);
        g.MapDelete("/reglas/{id:guid}", async (Guid id, IContextoEmpresa c, GestionReglas caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EliminarAsync(e, id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina una regla. Las solicitudes abiertas conservan sus firmas.").RequierePermiso(Permisos.AprobacionConfigurar);
        g.MapGet("/aprobadores", async (IContextoEmpresa c, IUsuariosDeEmpresa usuarios, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : Results.Ok(await usuarios.ConPermisoAsync(e, Permisos.AprobacionAprobar, ct).ConfigureAwait(false)))
            .WithSummary("Los usuarios que pueden aprobar documentos.").RequiereAlgunPermiso(Permisos.AprobacionConfigurar, Permisos.AprobacionAprobar);

        g.MapGet("/sustituciones", async (IContextoEmpresa c, GestionSustituciones caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : Results.Ok(await caso.ListarAsync(e, ct).ConfigureAwait(false)))
            .WithSummary("Las sustituciones de aprobadores vigentes y las que están por empezar.").RequiereAlgunPermiso(Permisos.AprobacionConfigurar, Permisos.AprobacionAprobar);
        g.MapPost("/sustituciones", async (SustitucionComando d, IContextoEmpresa c, GestionSustituciones caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var r = await caso.CrearAsync(e, d, ct).ConfigureAwait(false);
                return r.EsFallo ? ResultadosHttp.AProblema(r.Error) : r.ACreado($"/aprobaciones/sustituciones/{r.Valor.Id}");
            })
            .WithSummary("Registra quién firma por un aprobador entre dos fechas.").RequiereAlgunPermiso(Permisos.AprobacionConfigurar, Permisos.AprobacionAprobar);
        g.MapDelete("/sustituciones/{id:guid}", async (Guid id, IContextoEmpresa c, GestionSustituciones caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EliminarAsync(e, id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Quita una sustitución.").RequiereAlgunPermiso(Permisos.AprobacionConfigurar, Permisos.AprobacionAprobar);
    }

    /// <summary>El permiso con el que se ve cada documento.</summary>
    private static string PermisoDe(string tipo) => TiposAprobacion.Normalizar(tipo) switch
    {
        TiposAprobacion.Factura => Permisos.FacturaLeer,
        TiposAprobacion.Gasto => Permisos.GastoLeer,
        TiposAprobacion.RemesaPago => Permisos.PagoRegistrar,
        _ => Permisos.CompraLeer,
    };

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
