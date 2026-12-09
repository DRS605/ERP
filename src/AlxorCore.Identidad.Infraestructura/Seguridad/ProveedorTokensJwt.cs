using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Seguridad;
using AlxorCore.Nucleo.Tiempo;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace AlxorCore.Identidad.Infraestructura.Seguridad;

/// <summary>Emite tokens JWT firmados con HMAC-SHA256 para los usuarios autenticados.</summary>
internal sealed class ProveedorTokensJwt : IProveedorTokens
{
    private readonly OpcionesJwt _opciones;
    private readonly IReloj _reloj;

    public ProveedorTokensJwt(IOptions<OpcionesJwt> opciones, IReloj reloj)
    {
        _opciones = opciones.Value;
        _reloj = reloj;
    }

    public TokenAcceso GenerarToken(IdentidadUsuario usuario, AlcanceEmpresa? alcance = null)
    {
        ArgumentNullException.ThrowIfNull(usuario);

        var ahora = _reloj.AhoraUtc;
        var expira = ahora.AddMinutes(_opciones.MinutosExpiracion);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, usuario.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, usuario.Email),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("nombre", usuario.Nombre),
            new("email_verificado", usuario.EmailVerificado ? "true" : "false"),
        };

        if (alcance is not null)
        {
            claims.Add(new Claim(ClaimsAlxor.EmpresaId, alcance.EmpresaId.ToString()));
            claims.Add(new Claim(ClaimsAlxor.GrupoId, alcance.GrupoId.ToString()));
            claims.Add(new Claim(ClaimsAlxor.Rol, alcance.RolCodigo));
            claims.AddRange(alcance.Permisos.Select(p => new Claim(ClaimsAlxor.Permiso, p)));
        }

        var clave = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_opciones.ClaveSecreta));
        var credenciales = new SigningCredentials(clave, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _opciones.Emisor,
            audience: _opciones.Audiencia,
            claims: claims,
            notBefore: ahora.UtcDateTime,
            expires: expira.UtcDateTime,
            signingCredentials: credenciales);

        var textoToken = new JwtSecurityTokenHandler().WriteToken(token);
        return new TokenAcceso(textoToken, expira);
    }

    public TokenAcceso GenerarTokenPortal(AlcancePortal alcance)
    {
        ArgumentNullException.ThrowIfNull(alcance);

        var ahora = _reloj.AhoraUtc;
        var expira = ahora.AddDays(Math.Clamp(alcance.DiasValidez, 1, 365));

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, alcance.ClienteId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("nombre", alcance.ClienteNombre),
            new(ClaimsAlxor.EmpresaId, alcance.EmpresaId.ToString()),
            new(ClaimsAlxor.GrupoId, alcance.GrupoId.ToString()),
            new(ClaimsAlxor.ClienteId, alcance.ClienteId.ToString()),
            new(ClaimsAlxor.Permiso, Permisos.PortalAcceso),
        };

        var clave = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_opciones.ClaveSecreta));
        var credenciales = new SigningCredentials(clave, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _opciones.Emisor,
            audience: _opciones.Audiencia,
            claims: claims,
            notBefore: ahora.UtcDateTime,
            expires: expira.UtcDateTime,
            signingCredentials: credenciales);

        return new TokenAcceso(new JwtSecurityTokenHandler().WriteToken(token), expira);
    }
}
