using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Organizacion.Dominio;

/// <summary>
/// Rol a medida de una empresa: un nombre y un subconjunto de <see cref="Permisos"/> elegido por el
/// cliente. Permite la segregación de funciones (p. ej. «Almacén», «Comercial», «Contable») más allá
/// de los tres roles predefinidos. Se identifica por su <see cref="RaizAgregado{TId}.Id"/>, que es lo
/// que guarda la membresía del usuario.
/// </summary>
public sealed class RolPersonalizado : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaNombre = 60;

    private RolPersonalizado(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
        PermisosCsv = string.Empty;
    }

    private RolPersonalizado(Guid id, Guid empresaId, string nombre, string permisosCsv, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Nombre = nombre;
        PermisosCsv = permisosCsv;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public string Nombre { get; private set; }

    /// <summary>Permisos del rol, serializados como lista separada por comas (los códigos no llevan comas).</summary>
    public string PermisosCsv { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>Permisos concedidos por el rol.</summary>
    public IReadOnlyList<string> Permisos =>
        string.IsNullOrEmpty(PermisosCsv) ? [] : PermisosCsv.Split(',', StringSplitOptions.RemoveEmptyEntries);

    public static Resultado<RolPersonalizado> Crear(Guid empresaId, string? nombre, IEnumerable<string>? permisos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var nom = nombre?.Trim();
        if (string.IsNullOrWhiteSpace(nom))
        {
            return Resultado.Fallo<RolPersonalizado>(Error.Validacion("rol.nombre_vacio", "El rol necesita un nombre."));
        }

        if (nom.Length > LongitudMaximaNombre)
        {
            return Resultado.Fallo<RolPersonalizado>(Error.Validacion("rol.nombre_largo", "El nombre del rol es demasiado largo."));
        }

        var validos = CatalogoPermisos.Validos(permisos);
        if (validos.Count == 0)
        {
            return Resultado.Fallo<RolPersonalizado>(Error.Validacion("rol.sin_permisos", "El rol necesita al menos un permiso."));
        }

        return Resultado.Ok(new RolPersonalizado(Guid.NewGuid(), empresaId, nom, string.Join(',', validos), reloj.AhoraUtc));
    }

    public Resultado Actualizar(string? nombre, IEnumerable<string>? permisos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var nom = nombre?.Trim();
        if (string.IsNullOrWhiteSpace(nom) || nom.Length > LongitudMaximaNombre)
        {
            return Resultado.Fallo(Error.Validacion("rol.nombre_invalido", "El nombre del rol no es válido."));
        }

        var validos = CatalogoPermisos.Validos(permisos);
        if (validos.Count == 0)
        {
            return Resultado.Fallo(Error.Validacion("rol.sin_permisos", "El rol necesita al menos un permiso."));
        }

        Nombre = nom;
        PermisosCsv = string.Join(',', validos);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }
}
