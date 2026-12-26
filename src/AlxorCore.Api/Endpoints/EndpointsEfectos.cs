using AlxorCore.Api.Comun;
using AlxorCore.Contabilidad.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Api.Endpoints;

/// <summary>Los pagarés, los cheques y las letras. Los recibidos los gestiona quien puede cobrar y los emitidos, quien puede pagar. Quien tiene permiso para los informes los consulta.</summary>
public static class EndpointsEfectos
{
    public static IEndpointRouteBuilder MapearEfectos(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var g = rutas.MapGroup("/tesoreria/efectos").WithTags("Tesorería").RequiereAlgunPermiso(Permisos.CobroRegistrar, Permisos.PagoRegistrar, Permisos.InformeLeer);

        g.MapGet("/", async (SentidoMovimiento sentido, EstadoEfecto? estado, bool? vivos, DateOnly? desde, DateOnly? hasta, Guid? cuenta, Guid? tercero, string? texto, IContextoEmpresa c, IPermisosUsuario permisos,
                    GestionEfectos caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa()
                    : NoLosVe(permisos, sentido) ?? Results.Ok(await caso.ListarAsync(e, new FiltroEfectos(sentido, estado, vivos ?? false, desde, hasta, cuenta, tercero, texto), ct).ConfigureAwait(false)))
            .WithSummary("Efectos recibidos (?sentido=Cobro) o emitidos (?sentido=Pago), por vencimiento (?estado=, ?vivos=true, ?desde=, ?hasta=, ?cuenta=, ?tercero=, ?texto=).");

        g.MapPost("/", async (RegistrarEfectosComando comando, IContextoEmpresa c, GestionEfectos caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.RegistrarAsync(e, comando, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Registra los pagarés, los cheques o las letras con los que se documentan unos vencimientos. Los vencimientos quedan pendientes hasta que se cobran o se cargan.");

        g.MapPost("/liquidar", async (LiquidarEfectosComando comando, IContextoEmpresa c, LiquidacionEfectos caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.LiquidarAsync(e, comando, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Registra el cobro de unos efectos recibidos o el cargo de unos emitidos, con las comisiones del banco.");

        g.MapPost("/devolver", async (DevolverEfectosComando comando, IContextoEmpresa c, LiquidacionEfectos caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.DevolverAsync(e, comando, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Registra los efectos impagados o devueltos, con su motivo y sus gastos. Sus vencimientos vuelven a estar pendientes.");

        g.MapPost("/renovar", async (RenovarEfectosComando comando, IContextoEmpresa c, GestionEfectos caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.RenovarAsync(e, comando, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Sustituye unos efectos en cartera o devueltos por otros con vencimientos nuevos y, si se cobran, los intereses del aplazamiento.");

        g.MapGet("/{id:guid}", (Guid id, IContextoEmpresa c, IPermisosUsuario permisos, GestionEfectos caso, CancellationToken ct) => ConElAsync(id, c, permisos, caso, (_, efecto) => Task.FromResult(Results.Ok(efecto)), ct))
            .WithSummary("Un efecto con los vencimientos que documenta.");

        g.MapGet("/{id:guid}/asiento", (Guid id, IContextoEmpresa c, IPermisosUsuario permisos, GestionEfectos caso, ObtenerAsientoDeDocumento asientos, CancellationToken ct) =>
                ConElAsync(id, c, permisos, caso, async (e, _) => Results.Ok(await caso.AsientoAsync(e, id, ct).ConfigureAwait(false) is { } suyo
                    ? await asientos.EjecutarAsync(e, OrigenesContabilizacion.Efecto, suyo, ct).ConfigureAwait(false) : AsientoDeDocumentoDto.Ninguno), ct))
            .WithSummary("El asiento de su registro. Un cheque no lo tiene: se contabiliza al cobrarlo o al cargarse.");

        g.MapPut("/{id:guid}", async (Guid id, ModificarEfectoComando comando, IContextoEmpresa c, GestionEfectos caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.ModificarAsync(e, id, comando, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Corrige el número, las fechas, la domiciliación, la cuenta o las observaciones. Fuera de la cartera solo cambian las observaciones.");

        g.MapPost("/{id:guid}/entregar", async (Guid id, EntregarEfectoComando comando, IContextoEmpresa c, GestionEfectos caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EntregarAsync(e, id, comando, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Anota la entrega al proveedor de un efecto emitido, o la quita.");

        g.MapPost("/{id:guid}/anular", async (Guid id, AnularEfectoComando comando, IContextoEmpresa c, GestionEfectos caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.AnularAsync(e, id, comando, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Anula un efecto en cartera: sus vencimientos se pueden cobrar o pagar por otro medio.");

        g.MapPost("/{id:guid}/restituir", async (Guid id, IContextoEmpresa c, GestionEfectos caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.RestituirAsync(e, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Vuelve a la cartera un efecto devuelto cuya devolución no pasó por la cuenta.");

        return rutas;
    }

    private static async Task<IResult> ConElAsync(Guid id, IContextoEmpresa c, IPermisosUsuario permisos, GestionEfectos caso, Func<Guid, EfectoDto, Task<IResult>> hacer, CancellationToken ct)
    {
        if (c.EmpresaId is not { } e)
        {
            return SinEmpresa();
        }

        var suyo = await caso.ObtenerAsync(e, id, ct).ConfigureAwait(false);
        return suyo.EsFallo ? ResultadosHttp.AProblema(suyo.Error) : NoLosVe(permisos, suyo.Valor.Sentido) ?? await hacer(e, suyo.Valor).ConfigureAwait(false);
    }

    private static IResult? NoLosVe(IPermisosUsuario permisos, SentidoMovimiento sentido) =>
        permisos.Tiene(Permisos.InformeLeer) || permisos.Tiene(sentido == SentidoMovimiento.Pago ? Permisos.PagoRegistrar : Permisos.CobroRegistrar) ? null
            : ResultadosHttp.AProblema(Error.Prohibido("tesoreria.sin_permiso", sentido == SentidoMovimiento.Pago ? "No tienes permiso para gestionar pagos." : "No tienes permiso para gestionar cobros."));

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
