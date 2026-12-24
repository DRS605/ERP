using AlxorCore.Api.Comun;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Api.Endpoints;

/// <summary>
/// Endpoints REST de <b>parámetros</b> de la instalación. De momento, la <b>codificación</b> de los
/// maestros (longitud fija del código autonumerado). Los parámetros de codificación pertenecen al grupo.
/// </summary>
public static class EndpointsParametros
{
    public static IEndpointRouteBuilder MapearParametros(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var g = rutas.MapGroup("/parametros").WithTags("Parámetros");

        g.MapGet("/codificacion", ListarCodificacionAsync)
            .WithSummary("Longitud del código de cada maestro (cliente, proveedor, agricultor).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        g.MapPut("/codificacion", GuardarCodificacionAsync)
            .WithSummary("Fija la longitud del código (relleno con ceros) de los maestros.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        g.MapGet("/ajustes", ListarAjustesAsync)
            .WithSummary("Catálogo de ajustes con su valor efectivo (empresa → grupo → defecto).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        g.MapPut("/ajustes", GuardarAjustesAsync)
            .WithSummary("Fija el valor de uno o varios ajustes en su ámbito (grupo o empresa).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        g.MapDelete("/ajustes/{ambito}/{clave}", EliminarAjusteAsync)
            .WithSummary("Elimina el valor de un ajuste en un ámbito (revierte al valor de grupo o al defecto).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        g.MapGet("/bloqueos", ListarBloqueosAsync)
            .WithSummary("Fecha de bloqueo de periodo por tipo de documento (null = sin bloqueo).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        g.MapGet("/bloqueos/pendiente", AntesDeCerrarAsync)
            .WithSummary("Lo que queda a medias en un periodo antes de cerrarlo.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        g.MapPut("/bloqueos", GuardarBloqueosAsync)
            .WithSummary("Fija (o elimina con fecha nula) el bloqueo de periodo de cada tipo de documento.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        return rutas;
    }

    /// <summary>Un parámetro de codificación a guardar.</summary>
    public sealed record ParametroCodificacionPeticion(string Entidad, int Longitud, string? Prefijo = null);

    /// <summary>Un ajuste a guardar: clave, ámbito («grupo» o «empresa») y valor.</summary>
    public sealed record AjustePeticion(string Clave, string Ambito, string? Valor);

    /// <summary>Un bloqueo a guardar: tipo de documento y fecha de cierre (null = sin bloqueo).</summary>
    public sealed record BloqueoPeticion(string Tipo, DateOnly? Fecha);

    private static async Task<IResult> ListarCodificacionAsync(IContextoEmpresa contexto, GestionParametrosCodificacion caso, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.ListarAsync(contexto.GrupoId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> GuardarCodificacionAsync(IReadOnlyList<ParametroCodificacionPeticion> peticion, IContextoEmpresa contexto, GestionParametrosCodificacion caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        foreach (var p in peticion)
        {
            var r = await caso.GuardarAsync(contexto.GrupoId.Value, p.Entidad, p.Longitud, p.Prefijo, ct).ConfigureAwait(false);
            if (r.EsFallo)
            {
                return ResultadosHttp.AProblema(r.Error);
            }
        }

        return Results.NoContent();
    }

    private static async Task<IResult> ListarAjustesAsync(IContextoEmpresa contexto, GestionAjustes caso, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.ListarAsync(contexto.GrupoId.Value, contexto.EmpresaId, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> GuardarAjustesAsync(IReadOnlyList<AjustePeticion> peticion, IContextoEmpresa contexto, GestionAjustes caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        foreach (var p in peticion)
        {
            if (!TryParsearAmbito(p.Ambito, out var ambito))
            {
                return ResultadosHttp.AProblema(Error.Validacion("ajuste.ambito_invalido", "El ámbito debe ser «grupo» o «empresa»."));
            }

            var r = await caso.GuardarAsync(contexto.GrupoId.Value, contexto.EmpresaId, ambito, p.Clave, p.Valor, ct).ConfigureAwait(false);
            if (r.EsFallo)
            {
                return ResultadosHttp.AProblema(r.Error);
            }
        }

        return Results.NoContent();
    }

    private static async Task<IResult> EliminarAjusteAsync(string ambito, string clave, IContextoEmpresa contexto, GestionAjustes caso, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (!TryParsearAmbito(ambito, out var ambitoValor))
        {
            return ResultadosHttp.AProblema(Error.Validacion("ajuste.ambito_invalido", "El ámbito debe ser «grupo» o «empresa»."));
        }

        var r = await caso.EliminarAsync(contexto.GrupoId.Value, contexto.EmpresaId, ambitoValor, clave, ct).ConfigureAwait(false);
        return r.EsFallo ? ResultadosHttp.AProblema(r.Error) : Results.NoContent();
    }

    private static async Task<IResult> ListarBloqueosAsync(IContextoEmpresa contexto, GestionBloqueosDocumento caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.ListarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> AntesDeCerrarAsync(DateOnly hasta, IContextoEmpresa contexto, GestionBloqueosDocumento caso, CancellationToken ct) =>
        contexto.EmpresaId is { } empresa
            ? Results.Ok(await caso.AntesDeCerrarAsync(empresa, hasta, ct).ConfigureAwait(false))
            : ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    private static async Task<IResult> GuardarBloqueosAsync(IReadOnlyList<BloqueoPeticion> peticion, IContextoEmpresa contexto, GestionBloqueosDocumento caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var cambios = new List<CerrarPeriodoComando>();
        foreach (var p in peticion)
        {
            if (!Enum.TryParse<TipoDocumento>(p.Tipo, ignoreCase: true, out var tipo))
            {
                return ResultadosHttp.AProblema(Error.Validacion("bloqueo.tipo_invalido", "Tipo de documento no reconocido."));
            }

            cambios.Add(new CerrarPeriodoComando(tipo, p.Fecha));
        }

        return (await caso.GuardarAsync(contexto.EmpresaId.Value, cambios, ct).ConfigureAwait(false)).ASinContenido();
    }

    private static bool TryParsearAmbito(string? ambito, out AmbitoAjuste valor)
    {
        switch ((ambito ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "grupo":
                valor = AmbitoAjuste.Grupo;
                return true;
            case "empresa":
                valor = AmbitoAjuste.Empresa;
                return true;
            default:
                valor = AmbitoAjuste.Grupo;
                return false;
        }
    }
}
