using AlxorCore.Api.Comun;
using AlxorCore.Contabilidad.Aplicacion;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Api.Endpoints;

/// <summary>
/// La cartera pendiente y los cobros, los pagos, los traspasos y los movimientos directos. Los cobros los gestiona quien puede cobrar; el resto, quien puede pagar. Quien tiene permiso para los informes los consulta.
/// </summary>
public static class EndpointsOperaciones
{
    public static IEndpointRouteBuilder MapearOperaciones(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        rutas.MapGet("/tesoreria/cartera", async (SentidoMovimiento sentido, Guid? tercero, DateOnly? hasta, string? texto, IContextoEmpresa c, IPermisosUsuario permisos, ConsultarCartera caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa()
                    : NoLosVe(permisos, sentido == SentidoMovimiento.Cobro) ?? Results.Ok(await caso.EjecutarAsync(e, new FiltroCartera(sentido, tercero, hasta, texto), ct).ConfigureAwait(false)))
            .WithTags("Tesorería").WithSummary("Los vencimientos pendientes de cobro o de pago, con los saldos a favor.")
            .RequiereAlgunPermiso(Permisos.CobroRegistrar, Permisos.PagoRegistrar, Permisos.InformeLeer);

        var g = rutas.MapGroup("/tesoreria/operaciones").WithTags("Tesorería").RequiereAlgunPermiso(Permisos.CobroRegistrar, Permisos.PagoRegistrar, Permisos.InformeLeer);

        g.MapGet("/", async (TipoOperacion? tipo, DateOnly? desde, DateOnly? hasta, Guid? cuenta, Guid? caja, Guid? tercero, string? texto, EstadoOperacion? estado, OrigenOperacion? origen, IContextoEmpresa c,
                IPermisosUsuario permisos, GestionOperaciones caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                // Sin pedir un tipo, los que puede ver.
                var suyo = tipo ?? (permisos.Tiene(Permisos.PagoRegistrar) || permisos.Tiene(Permisos.InformeLeer) ? null : TipoOperacion.Cobro);
                return suyo is not null && NoLosVe(permisos, suyo == TipoOperacion.Cobro) is { } no ? no
                    : Results.Ok(await caso.ListarAsync(e, new FiltroOperaciones(suyo, desde, hasta, cuenta, caja, tercero, texto, estado, origen), ct).ConfigureAwait(false));
            })
            .WithSummary("Lista los cobros, los pagos, los traspasos y los movimientos directos.");

        g.MapGet("/conceptos", () => Results.Ok(ConceptosDeOperacion.Todos)).WithSummary("Los conceptos que se pueden incluir en una operación, con su cuenta contable.");

        g.MapGet("/{id:guid}", (Guid id, IContextoEmpresa c, IPermisosUsuario permisos, GestionOperaciones caso, CancellationToken ct) =>
                ConEllaAsync(id, c, permisos, caso, (_, o) => Task.FromResult(Results.Ok(o)), ct, consulta: true))
            .WithSummary("Un cobro, un pago, un traspaso o un movimiento directo.");

        g.MapPost("/", async (RegistrarOperacionComando comando, IContextoEmpresa c, IPermisosUsuario permisos, GestionOperaciones caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                if (SinPermiso(permisos, comando.Tipo == TipoOperacion.Cobro) is { } no)
                {
                    return no;
                }

                var hecha = await caso.RegistrarAsync(e, comando, ct).ConfigureAwait(false);
                return hecha.EsCorrecto ? hecha.ACreado($"/tesoreria/operaciones/{hecha.Valor.Id}") : ResultadosHttp.AProblema(hecha.Error);
            })
            .WithSummary("Registra un cobro o un pago de uno o varios vencimientos, un traspaso entre cuentas o un movimiento directo.");

        g.MapPut("/{id:guid}", (Guid id, CorregirOperacionComando comando, IContextoEmpresa c, IPermisosUsuario permisos, GestionOperaciones caso, CancellationToken ct) =>
                ConEllaAsync(id, c, permisos, caso, async (e, _) => (await caso.CorregirAsync(e, id, comando, ct).ConfigureAwait(false)).AOk(), ct))
            .WithSummary("Corrige la cuenta bancaria, el medio de pago, la referencia o las notas.");

        g.MapPost("/{id:guid}/anular", (Guid id, AnularOperacionComando comando, IContextoEmpresa c, IPermisosUsuario permisos, GestionOperaciones caso, CancellationToken ct) =>
                ConEllaAsync(id, c, permisos, caso, async (e, _) => (await caso.AnularAsync(e, id, comando.Motivo, ct).ConfigureAwait(false)).AOk(), ct))
            .WithSummary("Anula la operación: sus documentos vuelven a estar pendientes y su asiento se revierte.");

        g.MapGet("/{id:guid}/asiento", (Guid id, IContextoEmpresa c, IPermisosUsuario permisos, GestionOperaciones caso, ObtenerAsientoDeDocumento asientos, CancellationToken ct) =>
                ConEllaAsync(id, c, permisos, caso, async (e, _) =>
                {
                    var origen = await caso.AsientoAsync(e, id, ct).ConfigureAwait(false);
                    return origen.EsFallo ? ResultadosHttp.AProblema(origen.Error)
                        : Results.Ok(origen.Valor is { } suyo ? await asientos.EjecutarAsync(e, suyo.OrigenTipo, suyo.OrigenId, ct).ConfigureAwait(false) : AsientoDeDocumentoDto.Ninguno);
                }, ct, consulta: true))
            .WithSummary("Su asiento, o el del cierre de la caja en la que se hizo.");

        g.MapGet("/{id:guid}/pdf", (Guid id, IContextoEmpresa c, IPermisosUsuario permisos, GestionOperaciones caso, GenerarPdfFicha pdf, CancellationToken ct) =>
                ConEllaAsync(id, c, permisos, caso, async (e, o) =>
                {
                    var documento = await pdf.EjecutarAsync(e, ImpresoOperacion.Ficha(o), ct).ConfigureAwait(false);
                    return documento.EsCorrecto ? Results.File(documento.Valor.Contenido, "application/pdf", documento.Valor.NombreArchivo) : ResultadosHttp.AProblema(documento.Error);
                }, ct, consulta: true))
            .WithSummary("Su justificante en PDF.");

        rutas.MapGet("/tesoreria/cuentas-bancarias/{id:guid}/movimientos", async (Guid id, DateOnly? desde, DateOnly? hasta, IContextoEmpresa c, GestionOperaciones caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.ExtractoAsync(e, id, desde, hasta, ct).ConfigureAwait(false)).AOk())
            .WithTags("Tesorería").WithSummary("Lo que ha entrado y salido por una cuenta bancaria, con el saldo que deja cada movimiento.")
            .RequiereAlgunPermiso(Permisos.EmpresaAjustes, Permisos.PagoRegistrar, Permisos.InformeLeer);

        return rutas;
    }

    private static async Task<IResult> ConEllaAsync(Guid id, IContextoEmpresa c, IPermisosUsuario permisos, GestionOperaciones caso, Func<Guid, OperacionDto, Task<IResult>> hacer, CancellationToken ct, bool consulta = false)
    {
        if (c.EmpresaId is not { } e)
        {
            return SinEmpresa();
        }

        var suya = await caso.ObtenerAsync(e, id, ct).ConfigureAwait(false);
        if (suya.EsFallo)
        {
            return ResultadosHttp.AProblema(suya.Error);
        }

        var cobro = suya.Valor.Tipo == TipoOperacion.Cobro;
        return (consulta ? NoLosVe(permisos, cobro) : SinPermiso(permisos, cobro)) ?? await hacer(e, suya.Valor).ConfigureAwait(false);
    }

    private static IResult? NoLosVe(IPermisosUsuario permisos, bool cobro) => permisos.Tiene(Permisos.InformeLeer) ? null : SinPermiso(permisos, cobro);

    private static IResult? SinPermiso(IPermisosUsuario permisos, bool cobro) => permisos.Tiene(cobro ? Permisos.CobroRegistrar : Permisos.PagoRegistrar) ? null
        : ResultadosHttp.AProblema(Error.Prohibido("tesoreria.sin_permiso", cobro ? "No tienes permiso para gestionar cobros." : "No tienes permiso para gestionar pagos."));

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
