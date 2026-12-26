using System.Security.Claims;
using AlxorCore.Api.Comun;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Contabilidad.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Tesoreria.Aplicacion;

namespace AlxorCore.Api.Endpoints;

/// <summary>Las facturas de compra: las de los proveedores y acreedores, y los documentos que la empresa expide en su lugar.</summary>
public static class EndpointsFacturasCompra
{
    /// <param name="FacturaId">La que se corrige. Null = una nueva.</param>
    public sealed record PeticionCalcular(RegistrarGastoComando Factura, Guid? FacturaId = null);

    public sealed record PeticionAnular(string? Motivo);

    public sealed record PeticionAdjuntoFactura(string? Nombre, string? Contenido);

    public static IEndpointRouteBuilder MapearFacturasCompra(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var g = rutas.MapGroup("/compras/facturas").WithTags("Compras · Facturas");
        g.MapGet("", async (IContextoEmpresa c, IConsultaFacturasCompra consulta, IReloj reloj, DateOnly? desde, DateOnly? hasta, Guid? proveedorId, SituacionFacturaCompra? situacion, string? documento, string? texto,
                CancellationToken ct, bool sinFirmar = false, bool sinAdjunto = false, bool? rectificativas = null, bool sinDua = false) =>
                c.EmpresaId is not { } e ? SinEmpresa()
                    : Results.Ok(await consulta.ListarAsync(e, new FiltroFacturasCompra(desde, hasta, proveedorId, situacion, documento, sinFirmar, sinAdjunto, texto, rectificativas, sinDua), reloj.Hoy, ct).ConfigureAwait(false)))
            .WithSummary("Busca facturas de compra por fecha de registro, proveedor, situación, documento expedido por la empresa o texto, con lo pagado y lo pendiente de cada una.").RequierePermiso(Permisos.GastoLeer);
        g.MapGet("/nueva", async (Guid proveedorId, DateOnly? fecha, IContextoEmpresa c, EmpezarFacturaCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EjecutarAsync(e, proveedorId, fecha, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Datos iniciales de una factura de un proveedor: sus condiciones habituales y sus albaranes y pedidos por facturar.").RequierePermiso(Permisos.GastoLeer);
        g.MapPost("/lineas", async (PedirLineasDeFactura d, IContextoEmpresa c, PrepararLineasDeFactura caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EjecutarAsync(e, d, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Las líneas de factura de unos albaranes y pedidos, enteros o en parte, con los conceptos adicionales que les corresponden.").RequierePermiso(Permisos.GastoLeer);
        g.MapPost("/calcular", async (PeticionCalcular d, IContextoEmpresa c, PreverFacturaCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EjecutarAsync(e, d.FacturaId, d.Factura, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Calcula una factura de compra sin guardarla: impuestos, retención, vencimientos y avisos.").RequierePermiso(Permisos.GastoLeer);
        g.MapGet("/{id:guid}", async (Guid id, IContextoEmpresa c, ObtenerFacturaCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EjecutarAsync(e, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Una factura de compra con sus albaranes, sus pedidos y sus documentos adjuntos.").RequierePermiso(Permisos.GastoLeer);
        g.MapPost("", RegistrarAsync).WithSummary("Registra una factura de compra. Sus líneas pueden venir de varios albaranes y pedidos del mismo proveedor.").RequierePermiso(Permisos.GastoGestionar);
        g.MapPut("/{id:guid}", CorregirAsync)
            .WithSummary("Corrige una factura de compra registrada: conserva su número, y su asiento anterior se deshace con otro de la misma fecha.").RequierePermiso(Permisos.GastoGestionar);
        g.MapPost("/{id:guid}/anular", async (Guid id, PeticionAnular d, IContextoEmpresa c, AnularGasto caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa()
                    : string.IsNullOrWhiteSpace(d.Motivo) ? ResultadosHttp.AProblema(Error.Validacion("gasto.sin_motivo", "Indica el motivo de la anulación."))
                    : (await caso.EjecutarAsync(e, id, d.Motivo, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Anula una factura de compra sin pagos: sus albaranes y pedidos vuelven a quedar por facturar.").RequierePermiso(Permisos.GastoGestionar);
        g.MapGet("/{id:guid}/pagos", async (Guid id, IContextoEmpresa c, PagosDeFacturaCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EjecutarAsync(e, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Los vencimientos de una factura de compra con lo que falta de cada uno, y los pagos hechos.").RequierePermiso(Permisos.GastoLeer);
        g.MapPost("/{id:guid}/reembolso", async (Guid id, DevolverSaldoComando d, IContextoEmpresa c, SaldosDeProveedor caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.DevolverAsync(e, id, d, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Registra el dinero que devuelve el proveedor de una factura con saldo a favor de la empresa.").RequierePermiso(Permisos.PagoRegistrar);
        g.MapGet("/{id:guid}/compensables", async (Guid id, IContextoEmpresa c, SaldosDeProveedor caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.CompensablesAsync(e, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Las facturas del proveedor con las que se puede compensar una: si tiene saldo a favor, las pendientes de pago, y al revés.").RequierePermiso(Permisos.GastoLeer);
        g.MapPost("/{id:guid}/compensar", async (Guid id, CompensarFacturaComando d, IContextoEmpresa c, SaldosDeProveedor caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.CompensarAsync(e, id, d, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Descuenta de unas facturas el saldo a favor de la empresa en otra del mismo proveedor. No mueve dinero.").RequierePermiso(Permisos.PagoRegistrar);
        g.MapGet("/{id:guid}/asiento", AsientoAsync).WithSummary("El asiento de una factura de compra, o por qué no está contabilizada.").RequierePermiso(Permisos.GastoLeer);

        g.MapPost("/{id:guid}/adjuntos", async (Guid id, PeticionAdjuntoFactura d, IContextoEmpresa c, AdjuntosDeGasto caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.AdjuntarAsync(e, id, d.Nombre, d.Contenido, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Adjunta el documento original: un PDF, una imagen (JPG, PNG o WebP) o un XML de factura electrónica, de hasta 10 MB.").RequierePermiso(Permisos.GastoGestionar);
        g.MapGet("/{id:guid}/adjuntos/{adjuntoId:guid}", async (Guid id, Guid adjuntoId, IContextoEmpresa c, AdjuntosDeGasto caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var fichero = await caso.LeerAsync(e, id, adjuntoId, ct).ConfigureAwait(false);
                return fichero.EsCorrecto ? Results.File(fichero.Valor.Contenido, fichero.Valor.Tipo, fichero.Valor.Nombre) : ResultadosHttp.AProblema(fichero.Error);
            })
            .WithSummary("El contenido de un documento adjunto.").RequierePermiso(Permisos.GastoLeer);
        g.MapDelete("/{id:guid}/adjuntos/{adjuntoId:guid}", async (Guid id, Guid adjuntoId, IContextoEmpresa c, AdjuntosDeGasto caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.QuitarAsync(e, id, adjuntoId, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Quita un documento adjunto.").RequierePermiso(Permisos.GastoGestionar);
        return rutas;
    }

    /// <summary>La registra quien la envía: si supera lo que se puede registrar sin aprobación, queda pendiente de que la apruebe otra persona.</summary>
    internal static async Task<IResult> RegistrarAsync(RegistrarGastoComando comando, IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, RegistrarFacturaCompra caso, CancellationToken ct) =>
        await ConAccesoAsync(comando, contexto, usuario, visibilidad, async (empresaId, solicitante) =>
        {
            var r = await caso.EjecutarAsync(empresaId, comando, solicitante, ct).ConfigureAwait(false);
            return r.EsCorrecto ? r.ACreado($"/gastos/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
        }, ct).ConfigureAwait(false);

    private static async Task<IResult> CorregirAsync(Guid id, RegistrarGastoComando comando, IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, CorregirFacturaCompra caso,
        CancellationToken ct) =>
        await ConAccesoAsync(comando, contexto, usuario, visibilidad, async (empresaId, solicitante) => (await caso.EjecutarAsync(empresaId, id, comando, solicitante, ct).ConfigureAwait(false)).AOk(), ct).ConfigureAwait(false);

    internal static async Task<IResult> ConAccesoAsync(RegistrarGastoComando comando, IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, Func<Guid, Guid, Task<IResult>> hacer,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (contexto.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        // Si se elige una actividad, quien la registra ha de tener acceso a ella en el área de Compras.
        return await AccesoActividad.ValidarAsync(usuario, visibilidad, AreaVisibilidad.Compras, comando.ActividadNegocioId, ct).ConfigureAwait(false) is { } sinAcceso
            ? ResultadosHttp.AProblema(sinAcceso) : await hacer(empresaId, usuario.ObtenerUsuarioId() ?? Guid.Empty).ConfigureAwait(false);
    }

    private static async Task<IResult> AsientoAsync(Guid id, IContextoEmpresa c, IConsultaGastos gastos, ObtenerAsientoDeDocumento caso, CancellationToken ct) =>
        c.EmpresaId is not { } e ? SinEmpresa()
            : await gastos.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } factura ? ResultadosHttp.AProblema(Error.NoEncontrado("gasto.no_encontrado", "La factura de compra no existe."))
            : Results.Ok(await caso.EjecutarAsync(e, AnularGasto.TipoDocumentoContable, factura.ContableId, ct).ConfigureAwait(false));

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
