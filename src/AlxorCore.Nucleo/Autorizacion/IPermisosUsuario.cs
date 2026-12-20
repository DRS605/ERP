namespace AlxorCore.Nucleo.Autorizacion;

/// <summary>
/// Usuario de la petición en curso, para las decisiones que se toman dentro de un caso de uso y no solo
/// en la ruta: cambiar un límite de riesgo, vender por encima de él o firmar un cambio con su nombre.
/// Lo implementa la API con los claims del token; fuera de una petición (procesos en segundo plano) no
/// tiene permisos ni nombre.
/// </summary>
public interface IPermisosUsuario
{
    /// <summary>Si el usuario tiene el permiso indicado (<see cref="Permisos"/>).</summary>
    bool Tiene(string permiso);

    /// <summary>Nombre del usuario (o su email) para firmar cambios; null fuera de una petición.</summary>
    string? NombreUsuario => null;

    /// <summary>Si la petición pide pasar por encima del límite de riesgo (cabecera <c>X-Forzar-Riesgo</c>).</summary>
    bool PideForzarRiesgo => false;

    /// <summary>Forzar el riesgo: lo pide la petición y el usuario tiene <see cref="Permisos.RiesgoForzar"/>.</summary>
    bool FuerzaRiesgo => PideForzarRiesgo && Tiene(Permisos.RiesgoForzar);
}
