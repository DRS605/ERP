using AlxorCore.Identidad.Aplicacion.Puertos;
using AlxorCore.Nucleo.Seguridad;
using AlxorCore.Identidad.Dominio;
using AlxorCore.Nucleo.Aplicacion;

namespace AlxorCore.Identidad.Tests.Dobles;

/// <summary>Hasher trivial y determinista para tests (no seguro; solo pruebas).</summary>
public sealed class FakeHasherContrasena : IHasherContrasena
{
    public string Hash(string contrasena) => "hash:" + contrasena;

    public bool Verificar(string hash, string contrasena) => hash == "hash:" + contrasena;
}

/// <summary>Proveedor de tokens de prueba.</summary>
public sealed class FakeProveedorTokens : IProveedorTokens
{
    public TokenAcceso GenerarToken(IdentidadUsuario usuario, AlcanceEmpresa? alcance = null)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        return new TokenAcceso("token-" + usuario.Id, new DateTimeOffset(2026, 1, 1, 13, 0, 0, TimeSpan.Zero));
    }

    public TokenAcceso GenerarTokenPortal(AlcancePortal alcance)
    {
        ArgumentNullException.ThrowIfNull(alcance);
        return new TokenAcceso("portal-" + alcance.ClienteId, new DateTimeOffset(2026, 1, 1, 13, 0, 0, TimeSpan.Zero));
    }
}

/// <summary>Servicio de verificación de email de prueba: cuenta los envíos.</summary>
public sealed class FakeServicioVerificacionEmail : IServicioVerificacionEmail
{
    public int Envios { get; private set; }

    public Task EnviarVerificacionAsync(Usuario usuario, string token, CancellationToken ct = default)
    {
        Envios++;
        return Task.CompletedTask;
    }

    public Task EnviarRestablecimientoAsync(Usuario usuario, string token, CancellationToken ct = default)
    {
        Envios++;
        return Task.CompletedTask;
    }
}

/// <summary>Unidad de trabajo de prueba: cuenta las confirmaciones.</summary>
public sealed class FakeUnidadDeTrabajo : AlxorCore.Identidad.Aplicacion.Puertos.IUnidadDeTrabajoIdentidad
{
    public int Confirmaciones { get; private set; }

    public Task BloquearAsync(string clave, CancellationToken ct = default) => Task.CompletedTask;

    public Task<int> GuardarCambiosAsync(CancellationToken ct = default)
    {
        Confirmaciones++;
        return Task.FromResult(1);
    }
}
