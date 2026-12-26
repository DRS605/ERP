using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.Puertos;

/// <summary>Repositorio de grupos (holdings): tenant de los datos maestros compartidos.</summary>
public interface IRepositorioGrupos
{
    Task<Grupo?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    void Agregar(Grupo grupo);
}

/// <summary>Repositorio de empresas (tenants).</summary>
public interface IRepositorioEmpresas
{
    Task<Empresa?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    Task<bool> ExisteNifAsync(string nif, CancellationToken ct = default);

    /// <summary>Grupo (holding) al que pertenece la empresa, o null si no existe.</summary>
    Task<Guid?> ObtenerGrupoIdAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Zona horaria de la empresa, la de su domicilio. La península si no existe o no lo tiene puesto.</summary>
    Task<ZonaHoraria> ObtenerZonaAsync(Guid empresaId, CancellationToken ct = default);

    void Agregar(Empresa empresa);
}

/// <summary>Repositorio de roles a medida por empresa.</summary>
public interface IRepositorioRolesPersonalizados
{
    Task<IReadOnlyList<RolPersonalizado>> ListarPorEmpresaAsync(Guid empresaId, CancellationToken ct = default);

    Task<RolPersonalizado?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    Task<bool> ExisteNombreAsync(Guid empresaId, string nombre, Guid? exceptoId, CancellationToken ct = default);

    void Agregar(RolPersonalizado rol);

    void Eliminar(RolPersonalizado rol);
}

/// <summary>Repositorio de overrides de activación de módulos por empresa.</summary>
public interface IRepositorioModulos
{
    Task<IReadOnlyList<ModuloEmpresa>> ListarPorEmpresaAsync(Guid empresaId, CancellationToken ct = default);

    Task<ModuloEmpresa?> ObtenerAsync(Guid empresaId, string clave, CancellationToken ct = default);

    void Agregar(ModuloEmpresa modulo);

    void Eliminar(ModuloEmpresa modulo);
}

/// <summary>Repositorio de membresías.</summary>
public interface IRepositorioMembresias
{
    Task<Membresia?> ObtenerAsync(Guid usuarioId, Guid empresaId, CancellationToken ct = default);

    void Agregar(Membresia membresia);

    /// <summary>Membresías (activas y revocadas) de una empresa.</summary>
    Task<IReadOnlyList<Membresia>> ListarPorEmpresaAsync(Guid empresaId, CancellationToken ct = default);
}

/// <summary>Repositorio de formas de pago (modalidades: contado, aplazada…).</summary>
public interface IRepositorioFormasPago
{
    void Agregar(FormaPago forma);

    Task<FormaPago?> ObtenerAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<FormaPago>> ListarAsync(Guid empresaId, bool incluirInactivas = false, CancellationToken ct = default);
}

/// <summary>Repositorio de vistas de informe guardadas (privadas por usuario y plantillas de empresa).</summary>
public interface IRepositorioVistasInforme
{
    void Agregar(VistaInforme vista);

    void Eliminar(VistaInforme vista);

    Task<VistaInforme?> ObtenerAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Vistas visibles para un usuario en una pantalla de una empresa: las suyas privadas más las
    /// plantillas de empresa compartidas.
    /// </summary>
    Task<IReadOnlyList<VistaInforme>> ListarVisiblesAsync(Guid empresaId, Guid usuarioId, string pantalla, CancellationToken ct = default);

    /// <summary>Vistas privadas del usuario en una pantalla (para gestionar la predeterminada).</summary>
    Task<IReadOnlyList<VistaInforme>> ListarPrivadasAsync(Guid empresaId, Guid usuarioId, string pantalla, CancellationToken ct = default);
}

/// <summary>Repositorio de avisos internos (mensajes entre usuarios de una empresa).</summary>
public interface IRepositorioAvisos
{
    void Agregar(Aviso aviso);

    Task<Aviso?> ObtenerAsync(Guid id, CancellationToken ct = default);

    /// <summary>Avisos recibidos por un usuario en una empresa (más recientes primero).</summary>
    Task<IReadOnlyList<Aviso>> RecibidosAsync(Guid empresaId, Guid usuarioId, bool soloNoLeidos, int limite, CancellationToken ct = default);

    /// <summary>Avisos enviados por un usuario en una empresa (más recientes primero).</summary>
    Task<IReadOnlyList<Aviso>> EnviadosAsync(Guid empresaId, Guid usuarioId, int limite, CancellationToken ct = default);

    /// <summary>Número de avisos sin leer de un usuario (para el contador de la campana).</summary>
    Task<int> ContarNoLeidosAsync(Guid empresaId, Guid usuarioId, CancellationToken ct = default);

    /// <summary>Avisos no leídos del usuario, en seguimiento, para marcarlos como leídos en bloque.</summary>
    Task<IReadOnlyList<Aviso>> NoLeidosParaMarcarAsync(Guid empresaId, Guid usuarioId, CancellationToken ct = default);

    /// <summary>
    /// Mensajes de un hilo (conversación) en los que participa el usuario (como remitente o destinatario),
    /// más antiguos primero y en seguimiento para poder marcarlos como leídos.
    /// </summary>
    Task<IReadOnlyList<Aviso>> PorHiloAsync(Guid empresaId, Guid hiloId, Guid usuarioId, CancellationToken ct = default);

    /// <summary>Empresas, de todos los grupos, con algún aviso que ya toca enviar por correo.</summary>
    Task<IReadOnlyList<Guid>> EmpresasConCorreoPendienteAsync(DateTimeOffset ahora, CancellationToken ct = default);

    /// <summary>Los avisos de la empresa que ya toca enviar por correo, los más antiguos primero y en seguimiento.</summary>
    Task<IReadOnlyList<Aviso>> ConCorreoPendienteAsync(Guid empresaId, DateTimeOffset ahora, int limite, CancellationToken ct = default);
}
