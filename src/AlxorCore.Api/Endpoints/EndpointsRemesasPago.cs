using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Api.Endpoints;

/// <summary>Las remesas de pagos: transferencias y confirming. Las gestiona quien puede pagar; quien tiene permiso para los informes puede consultarlas.</summary>
public static class EndpointsRemesasPago
{
    /// <summary>Datos para pagar facturas enteras y descargar su fichero de una vez.</summary>
    public sealed record GenerarPagosComando(IReadOnlyList<Guid>? GastoIds, DateOnly? FechaPago = null, Guid? CuentaBancariaId = null);

    public static IEndpointRouteBuilder MapearRemesasPago(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var g = rutas.MapGroup("/tesoreria/remesas-pago").WithTags("Tesorería").RequiereAlgunPermiso(Permisos.PagoRegistrar, Permisos.InformeLeer);

        g.MapGet("/", async (DateOnly? desde, DateOnly? hasta, Guid? cuenta, string? texto, IContextoEmpresa c, GestionRemesasPago caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : Results.Ok(await caso.ListarAsync(e, new FiltroRemesas(desde, hasta, cuenta, texto), ct).ConfigureAwait(false)))
            .WithSummary("Remesas de pagos, de la más reciente a la más antigua (?desde=, ?hasta=, ?cuenta=, ?texto=).");

        g.MapGet("/vencimientos", (FormatoRemesaPago? formato, Guid? cuenta, DateOnly? hasta, IContextoEmpresa c, CarteraDePagos caso, CancellationToken ct) =>
                ConEmpresaAsync(c, e => caso.VencimientosAsync(e, formato ?? FormatoRemesaPago.Transferencia, cuenta, hasta, ct)))
            .WithSummary("Vencimientos por pagar y abonos por descontar (?formato=Transferencia|Confirming, ?cuenta= banco propio de cargo, ?hasta=): a qué cuenta se paga cada uno y si puede ir en la remesa.")
            .RequierePermiso(Permisos.PagoRegistrar);

        g.MapPost("/", (GenerarRemesaPagoComando comando, IContextoEmpresa c, GenerarRemesaPago caso, CancellationToken ct) => ConEmpresaAsync(c, e => caso.EjecutarAsync(e, comando, ct)))
            .WithSummary("Genera una remesa de transferencias o de confirming con los vencimientos indicados. Devuelve la remesa y lo que se ha quedado fuera, con su motivo.").RequierePermiso(Permisos.PagoRegistrar);

        g.MapGet("/motivos-rechazo", () => Results.Ok(MotivosRechazoPago.Todos.Select(m => new { Codigo = m.Key, Nombre = m.Value, RevisarCuenta = MotivosRechazoPago.RevisarCuenta(m.Key) })))
            .WithSummary("Los motivos por los que un banco rechaza o devuelve una transferencia.");

        g.MapPost("/rechazos", (RechazarPagosComando comando, IContextoEmpresa c, LiquidacionRemesasPago caso, CancellationToken ct) => ConEmpresaAsync(c, e => caso.RechazarAsync(e, comando, ct)))
            .WithSummary("Registra las transferencias que rechaza o devuelve el banco, de una o varias remesas, con su motivo y sus gastos.").RequierePermiso(Permisos.PagoRegistrar);

        g.MapPost("/rechazos/leer", (LeerDevolucionesComando comando, IContextoEmpresa c, LiquidacionRemesasPago caso, CancellationToken ct) => ConEmpresaAsync(c, e => caso.LeerAsync(e, comando.Contenido, ct)))
            .WithSummary("Lee el fichero de rechazos del banco (pain.002) y busca a qué pagos corresponden, sin registrar nada.").RequierePermiso(Permisos.PagoRegistrar);

        g.MapGet("/{id:guid}", (Guid id, IContextoEmpresa c, GestionRemesasPago caso, CancellationToken ct) => ConEmpresaAsync(c, e => caso.ObtenerAsync(e, id, ct)))
            .WithSummary("Una remesa de pagos con sus vencimientos y sus liquidaciones.");

        g.MapGet("/{id:guid}/fichero", (Guid id, IContextoEmpresa c, GestionRemesasPago caso, CancellationToken ct) => ConEmpresaAsync(c, e => caso.FicheroAsync(e, id, ct)))
            .WithSummary("El fichero para el banco. No está disponible mientras la remesa esté pendiente de aprobación.").RequierePermiso(Permisos.PagoRegistrar);

        g.MapGet("/{id:guid}/pdf", async (Guid id, IContextoEmpresa c, GestionRemesasPago caso, GenerarPdfFicha pdf, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var remesa = await caso.ObtenerAsync(e, id, ct).ConfigureAwait(false);
                return remesa.EsFallo ? ResultadosHttp.AProblema(remesa.Error) : EnPdf(await pdf.EjecutarAsync(e, ImpresoRemesaPago.Ficha(remesa.Valor), ct).ConfigureAwait(false));
            })
            .WithSummary("La relación de los pagos de una remesa en PDF.");

        g.MapPut("/{id:guid}", (Guid id, ModificarRemesaPagoComando comando, IContextoEmpresa c, GestionRemesasPago caso, CancellationToken ct) => ConEmpresaAsync(c, e => caso.ModificarAsync(e, id, comando, ct)))
            .WithSummary("Cambia las observaciones y, antes de presentarla, la fecha de ejecución, el cargo único y si es inmediata.").RequierePermiso(Permisos.PagoRegistrar);

        g.MapPost("/{id:guid}/presentar", (Guid id, PresentarRemesaComando? comando, IContextoEmpresa c, GestionRemesasPago caso, CancellationToken ct) =>
                ConEmpresaAsync(c, e => caso.PresentarAsync(e, id, comando ?? new PresentarRemesaComando(), ct)))
            .WithSummary("Anota el día en que se entrega al banco, o lo quita.").RequierePermiso(Permisos.PagoRegistrar);

        g.MapPost("/{id:guid}/quitar", (Guid id, QuitarPagosComando comando, IContextoEmpresa c, GestionRemesasPago caso, CancellationToken ct) => ConEmpresaAsync(c, e => caso.QuitarAsync(e, id, comando, ct)))
            .WithSummary("Quita vencimientos de una remesa sin presentar y rehace su fichero.").RequierePermiso(Permisos.PagoRegistrar);

        g.MapGet("/{id:guid}/propuesta", (Guid id, DateOnly? hasta, IContextoEmpresa c, LiquidacionRemesasPago caso, CancellationToken ct) => ConEmpresaAsync(c, e => caso.ProponerAsync(e, id, hasta, ct)))
            .WithSummary("Los pagos que se cargan hasta un día y la comisión del banco según las condiciones de la cuenta (?hasta=).").RequierePermiso(Permisos.PagoRegistrar);

        g.MapPost("/{id:guid}/pagar", (Guid id, PagarRemesaComando? comando, IContextoEmpresa c, LiquidacionRemesasPago caso, CancellationToken ct) =>
                ConEmpresaAsync(c, e => caso.PagarAsync(e, id, comando ?? new PagarRemesaComando(), ct)))
            .WithSummary("Registra los pagos, todos o los cargados hasta un día, con las comisiones del banco.").RequierePermiso(Permisos.PagoRegistrar);

        g.MapPost("/{id:guid}/lineas/{lineaId:guid}/restituir", (Guid id, Guid lineaId, IContextoEmpresa c, GestionRemesasPago caso, CancellationToken ct) => ConEmpresaAsync(c, e => caso.RestituirAsync(e, id, lineaId, ct)))
            .WithSummary("Deshace el rechazo de una transferencia que no pasó por la cuenta: vuelve a estar en la remesa.").RequierePermiso(Permisos.PagoRegistrar);

        g.MapPost("/{id:guid}/anular", (Guid id, MotivoRemesaComando? comando, IContextoEmpresa c, GestionRemesasPago caso, CancellationToken ct) =>
                ConEmpresaAsync(c, e => caso.AnularAsync(e, id, comando ?? new MotivoRemesaComando(), ct)))
            .WithSummary("Anula una remesa sin pagar: sus vencimientos vuelven a estar libres.").RequierePermiso(Permisos.PagoRegistrar);

        g.MapGet("/{id:guid}/avisos", (Guid id, IContextoEmpresa c, AvisosDePago caso, CancellationToken ct) => ConEmpresaAsync(c, e => caso.ListarAsync(e, id, ct)))
            .WithSummary("Los avisos de pago a los proveedores, uno por transferencia, con sus direcciones y cuándo se enviaron.").RequierePermiso(Permisos.PagoRegistrar);

        g.MapPost("/{id:guid}/avisos", (Guid id, EnviarAvisosPagoComando comando, IContextoEmpresa c, AvisosDePago caso, CancellationToken ct) => ConEmpresaAsync(c, e => caso.EnviarAsync(e, id, comando, ct)))
            .WithSummary("Envía a los proveedores el aviso de sus pagos por correo.").RequierePermiso(Permisos.PagoRegistrar);

        g.MapGet("/{id:guid}/avisos/pdf", async (Guid id, string transferencia, string? idioma, IContextoEmpresa c, AvisosDePago caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : EnPdf(await caso.PdfAsync(e, id, transferencia, idioma, ct).ConfigureAwait(false)))
            .WithSummary("El aviso de pago de una transferencia en PDF, en el idioma del proveedor (?transferencia=, ?idioma=).");

        rutas.MapGet("/tesoreria/pagos/pendientes", (Guid? cuenta, DateOnly? hasta, IContextoEmpresa c, CarteraDePagos caso, CancellationToken ct) => ConEmpresaAsync(c, e => caso.GastosAsync(e, cuenta, hasta, ct)))
            .WithTags("Tesorería").WithSummary("Gastos pendientes de pago (?cuenta= banco propio de cargo, ?hasta= primer vencimiento): a qué cuenta se paga a cada proveedor y si pueden ir en una remesa.")
            .RequierePermiso(Permisos.PagoRegistrar);

        rutas.MapPost("/tesoreria/transferencias", async (GenerarPagosComando comando, IContextoEmpresa c, GenerarRemesaPago caso, GestionRemesasPago remesas, CancellationToken ct) =>
                await ConFicheroAsync(comando, FormatoRemesaPago.Transferencia, c, caso, remesas, (r, fichero, omitidos) =>
                    new { Fichero = fichero.Contenido, fichero.NombreArchivo, NumeroPagos = r.Transferencias, r.Total, Omitidos = omitidos, r.IbanCargo, RemesaId = r.Id, RemesaNumero = r.Numero }, ct).ConfigureAwait(false))
            .WithTags("Tesorería").WithSummary("Genera una remesa de transferencias SEPA (pain.001) con las facturas indicadas y devuelve su fichero.")
            .RequierePermiso(Permisos.PagoRegistrar);

        rutas.MapPost("/tesoreria/confirming", async (GenerarPagosComando comando, IContextoEmpresa c, GenerarRemesaPago caso, GestionRemesasPago remesas, CancellationToken ct) =>
                await ConFicheroAsync(comando, FormatoRemesaPago.Confirming, c, caso, remesas, (r, fichero, omitidos) =>
                    new FicheroCsbDto(fichero.Contenido, fichero.NombreArchivo, r.Transferencias, r.Total, omitidos, r.Id, r.Numero, r.IbanCargo), ct).ConfigureAwait(false))
            .WithTags("Tesorería").WithSummary("Genera una remesa de confirming con las facturas indicadas y devuelve su fichero.")
            .RequierePermiso(Permisos.PagoRegistrar);

        return rutas;
    }

    private static async Task<IResult> ConFicheroAsync(GenerarPagosComando comando, FormatoRemesaPago formato, IContextoEmpresa c, GenerarRemesaPago caso, GestionRemesasPago remesas,
        Func<RemesaDePagoDto, FicheroRemesaDto, IReadOnlyList<string>, object> respuesta, CancellationToken ct)
    {
        if (c.EmpresaId is not { } e)
        {
            return SinEmpresa();
        }

        var generada = await caso.EjecutarAsync(e, new GenerarRemesaPagoComando(formato, GastoIds: comando.GastoIds, Fecha: comando.FechaPago, CuentaBancariaId: comando.CuentaBancariaId), ct).ConfigureAwait(false);
        if (generada.EsFallo)
        {
            return ResultadosHttp.AProblema(generada.Error);
        }

        var remesa = generada.Valor.Remesa;
        var fichero = await remesas.FicheroAsync(e, remesa.Id, ct).ConfigureAwait(false);
        return fichero.EsCorrecto ? Results.Ok(respuesta(remesa, fichero.Valor, generada.Valor.Omitidos))
            : remesa.Situacion == SituacionRemesaPago.PendienteAprobacion ? ResultadosHttp.AProblema(Error.Conflicto("remesa_pago.pendiente_aprobacion",
                $"La remesa de pagos nº {remesa.Numero} se ha generado y está pendiente de aprobación: cuando se apruebe, su fichero se descarga en Remesas de pago."))
            : ResultadosHttp.AProblema(fichero.Error);
    }

    private static async Task<IResult> ConEmpresaAsync<T>(IContextoEmpresa contexto, Func<Guid, Task<Resultado<T>>> caso) =>
        contexto.EmpresaId is { } empresaId ? (await caso(empresaId).ConfigureAwait(false)).AOk() : SinEmpresa();

    private static IResult EnPdf(Resultado<DocumentoPdf> pdf) => pdf.EsCorrecto ? Results.File(pdf.Valor.Contenido, "application/pdf", pdf.Valor.NombreArchivo) : ResultadosHttp.AProblema(pdf.Error);

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
