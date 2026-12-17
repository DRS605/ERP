using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Inventario.Dominio;

/// <summary>
/// Un almacén. Puede ser <b>privado</b> de su empresa o <b>compartido</b> con todo el grupo (holding):
/// un mismo almacén físico que operan varias empresas del grupo. El stock (existencias y movimientos)
/// sigue perteneciendo a cada empresa, de modo que cada sociedad ve y valora el suyo dentro del almacén.
/// </summary>
public sealed class Almacen : RaizAgregadoEmpresaCompartible<Guid>
{
    public const int LongitudMaximaCodigo = 20;
    public const int LongitudMaximaNombre = 120;

    private Almacen(Guid id) : base(id, Guid.Empty, Guid.Empty, false) { Codigo = null!; Nombre = null!; }

    private Almacen(Guid id, Guid empresaId, Guid grupoId, string codigo, string nombre, bool esCompartido)
        : base(id, empresaId, grupoId, esCompartido)
    {
        Codigo = codigo;
        Nombre = nombre;
        Activo = true;
    }

    public string Codigo { get; private set; }

    public string Nombre { get; private set; }

    public bool Activo { get; private set; }

    public static Resultado<Almacen> Crear(Guid empresaId, Guid grupoId, string? codigo, string? nombre, bool esCompartido = false)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return Resultado.Fallo<Almacen>(Error.Validacion("almacen.codigo_vacio", "El código del almacén es obligatorio."));
        }

        if (string.IsNullOrWhiteSpace(nombre))
        {
            return Resultado.Fallo<Almacen>(Error.Validacion("almacen.nombre_vacio", "El nombre del almacén es obligatorio."));
        }

        return Resultado.Ok(new Almacen(Guid.NewGuid(), empresaId, grupoId, codigo.Trim(), nombre.Trim(), esCompartido));
    }

    /// <summary>Comparte el almacén con todo el grupo (lo hace visible/usable por las empresas hermanas).</summary>
    public void Compartir() => EsCompartido = true;

    /// <summary>Deja de compartir el almacén: vuelve a ser privado de su empresa propietaria.</summary>
    public void DejarDeCompartir() => EsCompartido = false;

    public void Desactivar() => Activo = false;
}

/// <summary>Una ubicación dentro de un almacén (p. ej. «PASILLO-A / ESTANTE-3»). Hereda del almacén si es compartida.</summary>
public sealed class Ubicacion : RaizAgregadoEmpresaCompartible<Guid>
{
    private Ubicacion(Guid id) : base(id, Guid.Empty, Guid.Empty, false) { Codigo = null!; Nombre = null!; }

    private Ubicacion(Guid id, Guid empresaId, Guid grupoId, Guid almacenId, string codigo, string nombre, bool esCompartido)
        : base(id, empresaId, grupoId, esCompartido)
    {
        AlmacenId = almacenId;
        Codigo = codigo;
        Nombre = nombre;
    }

    public Guid AlmacenId { get; private set; }

    public string Codigo { get; private set; }

    public string Nombre { get; private set; }

    public static Resultado<Ubicacion> Crear(Guid empresaId, Guid grupoId, Guid almacenId, string? codigo, string? nombre, bool esCompartido = false)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return Resultado.Fallo<Ubicacion>(Error.Validacion("ubicacion.codigo_vacio", "El código de la ubicación es obligatorio."));
        }

        return Resultado.Ok(new Ubicacion(Guid.NewGuid(), empresaId, grupoId, almacenId,
            codigo.Trim(), string.IsNullOrWhiteSpace(nombre) ? codigo.Trim() : nombre.Trim(), esCompartido));
    }

    /// <summary>Alinea el compartido de la ubicación con el de su almacén.</summary>
    public void FijarCompartido(bool compartido) => EsCompartido = compartido;
}
