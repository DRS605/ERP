using System.Security.Claims;
using AlxorCore.Api.Comun;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Recepcion.Aplicacion;

namespace AlxorCore.Api.Endpoints;

/// <summary>Endpoints REST del buzón de facturas: los documentos recibidos, su registro como facturas de compra y el correo del que se recogen.</summary>
public static class EndpointsRecepcion
{
    /// <summary>Lo que se devuelve en una consulta.</summary>
    private const int Limite = 500;

    public static IEndpointRouteBuilder MapearRecepcion(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var grupo = rutas.MapGroup("/recepcion/facturas").WithTags("Recepción de facturas");

        grupo.MapGet("", (string? estado, IContextoEmpresa c, ListarFacturasRecibidas caso, CancellationToken ct) =>
            EnEmpresaAsync(c, async e => Results.Ok(await caso.EjecutarAsync(e, estado, ct).ConfigureAwait(false))))
            .WithSummary("Lista las facturas recibidas de la empresa (opcionalmente por estado).").RequierePermiso(Permisos.RecepcionLeer);

        grupo.MapGet("/lista", (IContextoEmpresa c, IConsultaFacturasRecibidas consulta, SituacionRecibida? situacion, Guid? proveedorId, DateOnly? desde, DateOnly? hasta, string? texto, CancellationToken ct) =>
            EnEmpresaAsync(c, async e => Results.Ok(await consulta.BuscarAsync(e, new FiltroRecibidas(situacion, proveedorId, desde, hasta, texto), Limite, ct).ConfigureAwait(false))))
            .WithSummary("Busca en los documentos recibidos por situación, proveedor, fecha de recepción y texto, también el del propio documento.").RequierePermiso(Permisos.RecepcionLeer);

        grupo.MapGet("/{id:guid}", async (Guid id, ObtenerFacturaRecibida caso, CancellationToken ct) =>
            await caso.EjecutarAsync(id, ct).ConfigureAwait(false) is { } dto ? Results.Ok(dto) : ResultadosHttp.AProblema(ObtenerFacturaRecibida.NoExiste()))
            .WithSummary("Obtiene una factura recibida con lo que se ha leído de ella.").RequierePermiso(Permisos.RecepcionLeer);

        grupo.MapGet("/{id:guid}/documento", (Guid id, IConsultaFacturasRecibidas consulta, CancellationToken ct) => DescargarAsync(id, null, consulta, ct))
            .WithSummary("Descarga el documento de una factura recibida.").RequierePermiso(Permisos.RecepcionLeer);

        grupo.MapGet("/{id:guid}/archivos/{archivoId:guid}", (Guid id, Guid archivoId, IConsultaFacturasRecibidas consulta, CancellationToken ct) => DescargarAsync(id, archivoId, consulta, ct))
            .WithSummary("Descarga otro de los ficheros de una factura recibida.").RequierePermiso(Permisos.RecepcionLeer);

        grupo.MapPost("", (RecibirFacturaComando d, IContextoEmpresa c, RecibirFactura caso, CancellationToken ct) => EnEmpresaAsync(c, async e =>
            {
                var r = await caso.EjecutarAsync(e, d, ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/recepcion/facturas/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            }))
            .WithSummary("Da entrada a un documento (PDF, imagen o factura electrónica en base64): lee sus datos y reconoce al proveedor.").RequierePermiso(Permisos.RecepcionGestionar);

        grupo.MapGet("/{id:guid}/propuesta", (Guid id, Guid? proveedorId, IContextoEmpresa c, ProponerRecibida caso, CancellationToken ct) =>
            EnEmpresaAsync(c, async e => (await caso.EjecutarAsync(e, id, proveedorId, ct).ConfigureAwait(false)).AOk()))
            .WithSummary("Propone la factura de compra de un documento pendiente: proveedor, albaranes y pedidos que factura, líneas, impuestos y diferencias.").RequierePermiso(Permisos.RecepcionContabilizar);

        grupo.MapPost("/{id:guid}/registrar", (Guid id, RegistrarGastoComando d, IContextoEmpresa c, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, RegistrarRecibida caso, CancellationToken ct) =>
            EndpointsFacturasCompra.ConAccesoAsync(d, c, usuario, visibilidad, async (e, solicitante) =>
            {
                var r = await caso.EjecutarAsync(e, id, d, solicitante, ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/gastos/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            }, ct))
            .WithSummary("Registra la factura de compra de un documento pendiente y le adjunta sus ficheros.").RequierePermiso(Permisos.RecepcionContabilizar).RequierePermiso(Permisos.GastoGestionar);

        grupo.MapPost("/{id:guid}/vincular", (Guid id, VincularRecibidaComando d, IContextoEmpresa c, RegistrarRecibida caso, CancellationToken ct) =>
            EnEmpresaAsync(c, async e => (await caso.VincularAsync(e, id, d, ct).ConfigureAwait(false)).AOk()))
            .WithSummary("Vincula un documento pendiente a una factura de compra ya registrada y le adjunta sus ficheros.").RequierePermiso(Permisos.RecepcionContabilizar).RequierePermiso(Permisos.GastoGestionar);

        grupo.MapPost("/{id:guid}/validar", (Guid id, ValidarFacturaComando d, IContextoEmpresa c, ValidarFactura caso, CancellationToken ct) =>
            EnEmpresaAsync(c, async e => (await caso.EjecutarAsync(e, id, d, ct).ConfigureAwait(false)).AOk()))
            .WithSummary("Valida (confirma o corrige) los datos de una factura recibida.").RequierePermiso(Permisos.RecepcionGestionar);

        grupo.MapPost("/{id:guid}/contabilizar", ContabilizarAsync)
            .WithSummary("Contabiliza una factura validada con su base y un solo tipo de IVA.").RequierePermiso(Permisos.RecepcionContabilizar);

        grupo.MapPost("/{id:guid}/rechazar", (Guid id, RechazarFacturaComando d, IContextoEmpresa c, RechazarFactura caso, CancellationToken ct) =>
            EnEmpresaAsync(c, async e => (await caso.EjecutarAsync(e, id, d, ct).ConfigureAwait(false)).AOk()))
            .WithSummary("Rechaza una factura recibida, con su motivo.").RequierePermiso(Permisos.RecepcionGestionar);

        grupo.MapPost("/{id:guid}/recuperar", (Guid id, IContextoEmpresa c, RechazarFactura caso, CancellationToken ct) =>
            EnEmpresaAsync(c, async e => (await caso.RecuperarAsync(e, id, ct).ConfigureAwait(false)).AOk()))
            .WithSummary("Devuelve a pendiente una factura rechazada.").RequierePermiso(Permisos.RecepcionGestionar);

        var buzon = rutas.MapGroup("/recepcion/buzon").WithTags("Recepción de facturas");

        buzon.MapGet("", (IContextoEmpresa c, ConfiguracionBuzon caso, CancellationToken ct) =>
            EnEmpresaAsync(c, async e => Results.Ok(new { Buzon = await caso.ObtenerAsync(e, ct).ConfigureAwait(false) })))
            .WithSummary("La configuración del buzón de la empresa, sin su contraseña. Null si no tiene ninguno.").RequierePermiso(Permisos.RecepcionLeer);

        buzon.MapPut("", (BuzonComando d, IContextoEmpresa c, ConfiguracionBuzon caso, CancellationToken ct) =>
            EnEmpresaAsync(c, async e => (await caso.GuardarAsync(e, d, ct).ConfigureAwait(false)).AOk()))
            .WithSummary("Configura el buzón de la empresa.").RequierePermiso(Permisos.EmpresaAjustes);

        buzon.MapDelete("", (IContextoEmpresa c, ConfiguracionBuzon caso, CancellationToken ct) =>
            EnEmpresaAsync(c, async e => (await caso.QuitarAsync(e, ct).ConfigureAwait(false)).ASinContenido()))
            .WithSummary("Quita el buzón de la empresa y su contraseña. Las facturas recibidas se conservan.").RequierePermiso(Permisos.EmpresaAjustes);

        buzon.MapPost("/probar", (BuzonComando d, IContextoEmpresa c, ConfiguracionBuzon caso, CancellationToken ct) => EnEmpresaAsync(c, async e =>
            {
                var r = await caso.ProbarAsync(e, d, ct).ConfigureAwait(false);
                return r.EsCorrecto ? Results.Ok(new { Correos = r.Valor }) : ResultadosHttp.AProblema(r.Error);
            }))
            .WithSummary("Entra en un buzón con los datos indicados, sin guardarlos.").RequierePermiso(Permisos.EmpresaAjustes);

        buzon.MapGet("/responsables", (IContextoEmpresa c, ConfiguracionBuzon caso, CancellationToken ct) =>
            EnEmpresaAsync(c, async e => Results.Ok(await caso.ResponsablesAsync(e, ct).ConfigureAwait(false))))
            .WithSummary("Los usuarios que pueden recibir los avisos del buzón.").RequierePermiso(Permisos.EmpresaAjustes);

        buzon.MapPost("/procesar", (IContextoEmpresa c, RevisarBuzon caso, CancellationToken ct) =>
            EnEmpresaAsync(c, async e => (await caso.EjecutarAsync(e, ct).ConfigureAwait(false)).AOk()))
            .WithSummary("Revisa ahora el buzón y da entrada a las facturas nuevas.").RequierePermiso(Permisos.RecepcionGestionar);

        return rutas;
    }

    private static async Task<IResult> EnEmpresaAsync(IContextoEmpresa contexto, Func<Guid, Task<IResult>> hacer) =>
        contexto.EmpresaId is { } empresaId ? await hacer(empresaId).ConfigureAwait(false) : ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    private static async Task<IResult> DescargarAsync(Guid id, Guid? archivoId, IConsultaFacturasRecibidas consulta, CancellationToken ct) =>
        await consulta.ObtenerContenidoAsync(id, archivoId, ct).ConfigureAwait(false) is { } fichero ? Results.File(fichero.Contenido, fichero.TipoContenido, fichero.NombreArchivo)
            : ResultadosHttp.AProblema(ObtenerFacturaRecibida.NoExiste());

    private static Task<IResult> ContabilizarAsync(Guid id, ClaimsPrincipal usuario, IContextoEmpresa contexto, ContabilizarFactura caso, RegistrarRecibida registrar, IConsultaFacturasRecibidas consulta, CancellationToken ct) =>
        EnEmpresaAsync(contexto, async empresaId =>
        {
            // El usuario que contabiliza es el solicitante: si el gasto supera el umbral, quedará pendiente de aprobación y no podrá aprobárselo.
            var hecho = await caso.EjecutarAsync(empresaId, id, usuario.ObtenerUsuarioId() ?? Guid.Empty, ct).ConfigureAwait(false);
            if (hecho.EsFallo)
            {
                return ResultadosHttp.AProblema(hecho.Error);
            }

            await registrar.CompletarAsync(empresaId, id, CancellationToken.None).ConfigureAwait(false);
            return Results.Ok(await consulta.ObtenerAsync(id, ct).ConfigureAwait(false));
        });
}
