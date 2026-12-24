using AlxorCore.Api.Comun;
using AlxorCore.Divisas.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Api.Endpoints;

/// <summary>Endpoints REST del módulo Divisas (tipos de cambio, conversión y diferencias de cambio).</summary>
public static class EndpointsDivisas
{
    public static IEndpointRouteBuilder MapearDivisas(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        rutas.MapGet("/divisas", () => Results.Ok(ListarDivisas.Ejecutar()))
            .WithTags("Divisas")
            .WithSummary("Catálogo de divisas admitidas (la lista ISO; la necesita quien pone la divisa de una tarifa o de un proveedor).")
            .RequireAuthorization();

        var tc = rutas.MapGroup("/tipos-cambio").WithTags("Divisas");

        tc.MapGet("", ListarAsync)
            .WithSummary("Los tipos de cambio de la empresa, el más reciente primero: de todas las divisas o de una (divisa=), y todos o los primeros (limite=).")
            .RequireAuthorization();

        tc.MapPost("", RegistrarAsync)
            .WithSummary("Registra o actualiza el tipo de cambio de una divisa en una fecha: los euros que vale una unidad (TasaEur) o las unidades por un euro (PorEuro).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        tc.MapPost("/bce", async (IContextoEmpresa contexto, TraerTiposBancoCentral caso, CancellationToken ct) => contexto.EmpresaId is { } empresa
                ? (await caso.EjecutarAsync(empresa, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Trae los tipos de cambio de los últimos noventa días del Banco Central Europeo. Los puestos a mano no se tocan.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        tc.MapDelete("/{id:guid}", async (Guid id, EliminarTipoCambio caso, CancellationToken ct) => (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Quita un tipo de cambio mal puesto. Los documentos guardan el suyo.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        rutas.MapGet("/divisas/cambios", async (IContextoEmpresa contexto, ListarTiposCambio caso, CancellationToken ct) => contexto.EmpresaId is { } empresa
                ? Results.Ok(await caso.UltimosAsync(empresa, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithTags("Divisas")
            .WithSummary("Las divisas con el último tipo de cambio de cada una.")
            .RequireAuthorization();

        rutas.MapGet("/divisas/{codigo}/cambio", CambioAsync)
            .WithTags("Divisas")
            .WithSummary("El tipo de cambio de una divisa vigente un día (hoy): el del propio día o el último anterior. Lo necesita quien hace un documento.")
            .RequireAuthorization();

        rutas.MapGet("/divisas/convertir", ConvertirAsync)
            .WithTags("Divisas")
            .WithSummary("Convierte un importe en divisa a euros a una fecha (tasa vigente).")
            .RequierePermiso(Permisos.ContabilidadLeer);

        rutas.MapPost("/divisas/diferencias-cambio", DiferenciasAsync)
            .WithTags("Divisas")
            .WithSummary("Calcula las diferencias de cambio de posiciones abiertas en divisa a una fecha.")
            .RequierePermiso(Permisos.InformeLeer);

        return rutas;
    }

    /// <summary>Cuerpo para registrar un tipo de cambio.</summary>
    /// <param name="TasaEur">Los euros que vale una unidad.</param>
    /// <param name="PorEuro">O, al revés, las unidades que se dan por un euro.</param>
    public sealed record PeticionTipoCambio(string Divisa, DateOnly Fecha, decimal? TasaEur, decimal? PorEuro = null);

    /// <summary>El tipo de cambio de una divisa un día.</summary>
    /// <param name="Fecha">De qué día es: puede ser anterior al que se pregunta.</param>
    public sealed record CambioDeDivisa(string Divisa, DateOnly Fecha, decimal TasaEur, decimal PorEuro);

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    private static async Task<IResult> CambioAsync(string codigo, DateOnly? fecha, IContextoEmpresa contexto, IReloj reloj, IConversorDivisa conversor, CancellationToken ct)
    {
        if (contexto.EmpresaId is not { } empresa)
        {
            return SinEmpresa();
        }

        var divisa = DivisasConocidas.Normalizar(codigo);
        return divisa is null ? ResultadosHttp.AProblema(Error.Validacion("divisa.desconocida", "La divisa no está en el catálogo admitido."))
            : await conversor.CambioVigenteAsync(empresa, divisa, fecha ?? reloj.Hoy, ct).ConfigureAwait(false) is { } cambio
                ? Results.Ok(new CambioDeDivisa(divisa, cambio.Fecha, cambio.Tasa, TasaDeCambio.PorEuro(cambio.Tasa)))
            : ResultadosHttp.AProblema(Error.NoEncontrado("divisa.sin_tasa", $"No hay tipo de cambio para {divisa} a esa fecha."));
    }

    private static async Task<IResult> ListarAsync(string? divisa, int? limite, IContextoEmpresa contexto, ListarTiposCambio caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, divisa, limite, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> RegistrarAsync(PeticionTipoCambio peticion, IContextoEmpresa contexto, RegistrarTipoCambio caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, peticion.Divisa, peticion.Fecha, peticion.TasaEur, peticion.PorEuro, ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado("/tipos-cambio") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ConvertirAsync(IContextoEmpresa contexto, IReloj reloj, ConvertirImporte caso, string divisa, decimal importe, DateOnly? fecha, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var f = fecha ?? reloj.Hoy;
        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, divisa, importe, f, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> DiferenciasAsync(DiferenciasCambioComando comando, IContextoEmpresa contexto, CalcularDiferenciasCambio caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false)).AOk();
    }
}
