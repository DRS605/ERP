using AlxorCore.Api.Comun;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Tesoreria.Aplicacion;

namespace AlxorCore.Api.Endpoints;

/// <summary>
/// El IVA de las facturas que no se cobran: cuál se puede recuperar y hasta cuándo, las reclamaciones que hacen falta, las rectificativas con las que se recupera,
/// su comunicación a Hacienda y volver a repercutirlo.
/// </summary>
public static class EndpointsIvaImpagados
{
    /// <summary>Una reclamación que sirve para una o varias facturas.</summary>
    public sealed record ReclamarPeticion(IReadOnlyList<Guid> FacturaIds, DateOnly Fecha, Facturacion.Dominio.MedioReclamacion Medio, string? Referencia = null, string? Notas = null);

    /// <param name="Importe">En la moneda de la factura.</param>
    public sealed record GarantizadoPeticion(decimal Importe);

    public static IEndpointRouteBuilder MapearIvaImpagados(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var g = rutas.MapGroup("/iva-impagados").WithTags("IVA de impagados");

        g.MapGet("", async (IContextoEmpresa contexto, IvaDeImpagados caso, CancellationToken ct) =>
                contexto is { GrupoId: { } grupo, EmpresaId: { } empresa } ? Results.Ok(await caso.ListarAsync(grupo, empresa, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Las facturas vencidas sin cobrar y si se puede recuperar ya su IVA, desde cuándo o hasta cuándo.")
            .RequierePermiso(Permisos.FacturaLeer);

        g.MapGet("/{facturaId:guid}", async (Guid facturaId, IContextoEmpresa contexto, IvaDeImpagados caso, CancellationToken ct) =>
                contexto is not { GrupoId: { } grupo, EmpresaId: { } empresa } ? SinEmpresa()
                : await caso.ObtenerAsync(grupo, empresa, facturaId, ct).ConfigureAwait(false) is { } fila ? Results.Ok(fila) : Results.NoContent())
            .WithSummary("Qué se puede hacer con el IVA de una factura. 204 si no le falta nada por cobrar.")
            .RequierePermiso(Permisos.FacturaLeer);

        g.MapPost("/prever", async (RecuperarImpagadosComando comando, IContextoEmpresa contexto, IvaDeImpagados caso, CancellationToken ct) =>
                contexto is { GrupoId: { } grupo, EmpresaId: { } empresa } ? (await caso.PreverAsync(grupo, empresa, comando, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Las rectificativas que saldrían para recuperar el IVA de unas facturas, sin emitirlas.")
            .RequierePermiso(Permisos.FacturaEmitir);

        g.MapPost("", async (RecuperarImpagadosComando comando, IContextoEmpresa contexto, IvaDeImpagados caso, CancellationToken ct) =>
                contexto is { GrupoId: { } grupo, EmpresaId: { } empresa } ? (await caso.RecuperarAsync(grupo, empresa, comando, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Emite las rectificativas que recuperan el IVA de unas facturas: una por cliente.")
            .RequierePermiso(Permisos.FacturaEmitir);

        g.MapPost("/reclamaciones", async (ReclamarPeticion peticion, IContextoEmpresa contexto, SeguimientoDeImpagos caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresa
                    ? (await caso.ReclamarAsync(empresa, peticion.FacturaIds ?? [], new AnotarReclamacionComando(peticion.Fecha, peticion.Medio, peticion.Referencia, peticion.Notas), ct).ConfigureAwait(false)).ASinContenido()
                    : SinEmpresa())
            .WithSummary("Anota que se le ha reclamado el cobro al cliente: por vía judicial, notarial, con otro medio que deje constancia o con el certificado de un ente público.")
            .RequierePermiso(Permisos.FacturaEmitir);

        g.MapDelete("/{facturaId:guid}/reclamaciones/{reclamacionId:guid}", async (Guid facturaId, Guid reclamacionId, IContextoEmpresa contexto, SeguimientoDeImpagos caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresa ? (await caso.QuitarReclamacionAsync(empresa, facturaId, reclamacionId, ct).ConfigureAwait(false)).ASinContenido() : SinEmpresa())
            .WithSummary("Quita una reclamación anotada por error.")
            .RequierePermiso(Permisos.FacturaEmitir);

        g.MapPut("/{facturaId:guid}/garantizado", async (Guid facturaId, GarantizadoPeticion peticion, IContextoEmpresa contexto, SeguimientoDeImpagos caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresa ? (await caso.GarantizarAsync(empresa, facturaId, peticion.Importe, ct).ConfigureAwait(false)).ASinContenido() : SinEmpresa())
            .WithSummary("Dice qué parte de lo que se debe está avalada o asegurada: su IVA no se recupera.")
            .RequierePermiso(Permisos.FacturaEmitir);

        var hechas = g.MapGroup("/recuperaciones");

        hechas.MapGet("", async (IContextoEmpresa contexto, IvaDeImpagados caso, CancellationToken ct) =>
                contexto is { GrupoId: { } grupo, EmpresaId: { } empresa } ? Results.Ok(await caso.RecuperacionesAsync(grupo, empresa, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Las rectificativas con las que se ha recuperado IVA, y qué queda por hacer con ellas.")
            .RequierePermiso(Permisos.FacturaLeer);

        hechas.MapPut("/{id:guid}/comunicacion", async (Guid id, AnotarComunicacionComando comando, IContextoEmpresa contexto, SeguimientoDeImpagos caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresa ? (await caso.ComunicarAsync(empresa, id, comando, ct).ConfigureAwait(false)).ASinContenido() : SinEmpresa())
            .WithSummary("Anota cuándo se le comunicó a Hacienda (modelo 952). Sin fecha, la quita.")
            .RequierePermiso(Permisos.FacturaEmitir);

        hechas.MapPost("/{id:guid}/volver-a-repercutir/prever", async (Guid id, VolverARepercutirComando comando, IContextoEmpresa contexto, IvaDeImpagados caso, CancellationToken ct) =>
                contexto is { GrupoId: { } grupo, EmpresaId: { } empresa } ? (await caso.PreverVolverAsync(grupo, empresa, id, comando, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("La rectificativa que volvería a repercutir el IVA, sin emitirla.")
            .RequierePermiso(Permisos.FacturaEmitir);

        hechas.MapPost("/{id:guid}/volver-a-repercutir", async (Guid id, VolverARepercutirComando comando, IContextoEmpresa contexto, IvaDeImpagados caso, CancellationToken ct) =>
            {
                if (contexto is not { GrupoId: { } grupo, EmpresaId: { } empresa })
                {
                    return SinEmpresa();
                }

                var hecha = await caso.VolverARepercutirAsync(grupo, empresa, id, comando, ct).ConfigureAwait(false);
                return hecha.EsCorrecto ? hecha.ACreado($"/facturas/{hecha.Valor.Id}") : ResultadosHttp.AProblema(hecha.Error);
            })
            .WithSummary("Vuelve a repercutir el IVA que se recuperó: hay un acuerdo, se desiste, ha pagado un particular o se ha concluido el concurso.")
            .RequierePermiso(Permisos.FacturaEmitir);

        return rutas;
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
