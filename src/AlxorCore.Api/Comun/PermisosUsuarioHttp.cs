using System.IdentityModel.Tokens.Jwt;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Seguridad;

namespace AlxorCore.Api.Comun;

/// <summary>
/// Permisos del usuario de la petición, leídos de los claims de su token. Quien tiene permiso para vender por
/// encima del límite de riesgo lo pide en cada documento con la cabecera <see cref="CabeceraForzarRiesgo"/>.
/// </summary>
public sealed class PermisosUsuarioHttp : IPermisosUsuario
{
    public const string CabeceraForzarRiesgo = "X-Forzar-Riesgo";

    private readonly IHttpContextAccessor _http;

    public PermisosUsuarioHttp(IHttpContextAccessor http) => _http = http;

    public bool Tiene(string permiso) => _http.HttpContext?.User.HasClaim(ClaimsAlxor.Permiso, permiso) ?? false;

    public string? NombreUsuario
    {
        get
        {
            var usuario = _http.HttpContext?.User;
            if (usuario is null)
            {
                return null;
            }

            var nombre = usuario.FindFirst("nombre")?.Value;
            return string.IsNullOrWhiteSpace(nombre) ? usuario.FindFirst(JwtRegisteredClaimNames.Email)?.Value : nombre;
        }
    }

    public bool PideForzarRiesgo =>
        _http.HttpContext?.Request.Headers.TryGetValue(CabeceraForzarRiesgo, out var v) == true
        && string.Equals(v.ToString(), "true", StringComparison.OrdinalIgnoreCase);
}
