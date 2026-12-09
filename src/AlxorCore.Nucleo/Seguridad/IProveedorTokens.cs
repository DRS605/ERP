namespace AlxorCore.Nucleo.Seguridad;

/// <summary>Identidad mínima de un usuario necesaria para emitir un token, sin acoplarse al agregado.</summary>
public sealed record IdentidadUsuario(Guid Id, string Email, string Nombre, bool EmailVerificado);

/// <summary>
/// Alcance de empresa que se incrusta en el token cuando el usuario opera dentro de una empresa:
/// la empresa activa, su rol y los permisos concedidos. Otros módulos lo usan para autorizar.
/// </summary>
public sealed record AlcanceEmpresa(Guid EmpresaId, Guid GrupoId, string RolCodigo, IReadOnlyCollection<string> Permisos);

/// <summary>Token de acceso emitido para un usuario autenticado.</summary>
public sealed record TokenAcceso(string Token, DateTimeOffset ExpiraEn);

/// <summary>
/// Alcance de un token de <b>portal de cliente</b>: la empresa (tenant), el cliente al que da acceso y su
/// duración. El token solo lleva el permiso <c>portal.acceso</c>, así que no puede operar el ERP, solo
/// consultar los documentos de ese cliente.
/// </summary>
public sealed record AlcancePortal(Guid EmpresaId, Guid GrupoId, Guid ClienteId, string ClienteNombre, int DiasValidez);

/// <summary>
/// Puerto de emisión de tokens de acceso (JWT). La firma y la configuración concretas viven
/// en la infraestructura. El token puede incluir opcionalmente el alcance de una empresa.
/// </summary>
public interface IProveedorTokens
{
    /// <summary>Genera un token para el usuario, opcionalmente con el alcance de una empresa activa.</summary>
    TokenAcceso GenerarToken(IdentidadUsuario usuario, AlcanceEmpresa? alcance = null);

    /// <summary>Genera un token de acceso al portal de un cliente (solo permiso <c>portal.acceso</c>).</summary>
    TokenAcceso GenerarTokenPortal(AlcancePortal alcance);
}
