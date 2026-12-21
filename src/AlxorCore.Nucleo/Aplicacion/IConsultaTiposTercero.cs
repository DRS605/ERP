namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto: el maestro de tipos de cliente/proveedor (Terceros), para los módulos que guardan el tipo por su nombre
/// (reglas de contabilización, cargos y abonos por defecto). Así no se guarda un tipo que no existe y se guarda escrito
/// como en el maestro, que es lo que se renombra cuando el tipo cambia de nombre.
/// </summary>
public interface IConsultaTiposTercero
{
    /// <summary>
    /// El nombre del tipo tal como está en el maestro si existe (activo o no) y se aplica a clientes
    /// (<paramref name="deClientes"/>) o a proveedores; null si no.
    /// </summary>
    Task<string?> NombreAsync(string nombre, bool deClientes, CancellationToken ct = default);
}
