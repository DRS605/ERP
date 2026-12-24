using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto del <b>maestro de entidades bancarias</b> del grupo activo (lo implementa Terceros). Las cuentas de los
/// terceros y las de la empresa lo usan para mostrar el banco de un IBAN y proponer su BIC: manda lo que el grupo tiene
/// en su maestro (también que una entidad esté de baja) y, lo que no tiene, se busca en la lista estándar
/// (<see cref="EntidadesBancarias.Estandar"/>).
/// </summary>
public interface IEntidadesBancarias
{
    /// <summary>El directorio del grupo activo, cargado una vez para resolver varias cuentas.</summary>
    Task<IDirectorioEntidadesBancarias> DirectorioAsync(CancellationToken ct = default);
}

/// <summary>Una cuenta bancaria de la empresa activa (Tesorería), para saber en qué entidad está y cuál se le dice a quien tiene que ingresar.</summary>
public sealed record CuentaPropiaResumen(Guid Id, string Alias, string Iban, string? Banco, bool Activa, bool Predeterminada, string? Bic = null);

/// <summary>Puerto de las cuentas bancarias de la empresa activa (lo implementa Tesorería).</summary>
public interface IConsultaCuentasPropias
{
    Task<IReadOnlyList<CuentaPropiaResumen>> ListarAsync(CancellationToken ct = default);
}
