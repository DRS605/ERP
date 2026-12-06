using System.Security.Claims;
using AlxorCore.Api.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>
/// Endpoints de <b>sistema</b>: estado general y copias de seguridad de la base de datos. Pensado
/// para empresas serias: pueden ver de un vistazo que todo está sano y que sus datos se respaldan
/// solos, y descargar una copia cuando quieran. Como una copia es de TODA la base (todas las
/// empresas), sólo el administrador de la plataforma (<c>Plataforma:Administradores</c>) puede entrar.
/// </summary>
public static class EndpointsSistema
{
    public static IEndpointRouteBuilder MapearSistema(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var sis = rutas.MapGroup("/sistema").WithTags("Sistema").RequireAuthorization();

        sis.MapGet("/estado", async (ClaimsPrincipal usuario, IConfiguration cfg, ServicioCopias copias, CancellationToken ct) =>
                !EsAdmin(usuario, cfg) ? Prohibido() : Results.Ok(await copias.EstadoAsync(ct).ConfigureAwait(false)))
            .WithSummary("Estado del sistema: versión, salud de la base de datos, tamaño y última copia.");

        sis.MapGet("/copias", (ClaimsPrincipal usuario, IConfiguration cfg, ServicioCopias copias) =>
                !EsAdmin(usuario, cfg) ? Prohibido() : Results.Ok(copias.Listar()))
            .WithSummary("Lista las copias de seguridad disponibles.");

        sis.MapPost("/copias", async (ClaimsPrincipal usuario, IConfiguration cfg, ServicioCopias copias, CancellationToken ct) =>
            {
                if (!EsAdmin(usuario, cfg))
                {
                    return Prohibido();
                }

                try
                {
                    return Results.Ok(await copias.CrearAsync(ct).ConfigureAwait(false));
                }
                catch (InvalidOperationException ex)
                {
                    return ResultadosHttp.AProblema(Error.Validacion("sistema.copia_fallida", ex.Message));
                }
            })
            .WithSummary("Crea una copia de seguridad ahora mismo.");

        sis.MapGet("/copias/{nombre}", (string nombre, ClaimsPrincipal usuario, IConfiguration cfg, ServicioCopias copias) =>
            {
                if (!EsAdmin(usuario, cfg))
                {
                    return Prohibido();
                }

                var ruta = copias.RutaDe(nombre);
                return ruta is null
                    ? ResultadosHttp.AProblema(Error.NoEncontrado("sistema.copia_no_existe", "No existe esa copia."))
                    : Results.File(ruta, "application/octet-stream", nombre);
            })
            .WithSummary("Descarga una copia de seguridad.");

        return rutas;
    }

    private static IResult Prohibido() =>
        ResultadosHttp.AProblema(Error.Prohibido("sistema.solo_admin", "Sólo el administrador de la plataforma puede acceder al sistema."));

    private static bool EsAdmin(ClaimsPrincipal usuario, IConfiguration cfg)
    {
        var email = usuario.ObtenerIdentidad()?.Email;
        if (string.IsNullOrWhiteSpace(email))
        {
            return false;
        }

        var admins = cfg.GetSection("Plataforma:Administradores").Get<string[]>() ?? Array.Empty<string>();
        return admins.Any(a => string.Equals(a?.Trim(), email, StringComparison.OrdinalIgnoreCase));
    }
}
