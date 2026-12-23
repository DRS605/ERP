namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Claves con las que se espera turno (<see cref="IUnidadDeTrabajo.BloquearAsync"/>) antes de dar un número o un código, o de decidir algo
/// que solo puede hacerse una vez. Cada petición coge las de un módulo y las suelta al guardar.
/// </summary>
public static class Turnos
{
    /// <param name="que">Lo que se numera o se decide: «presupuesto», «cliente»…</param>
    /// <param name="deQuien">La empresa o el grupo.</param>
    public static string De(string que, Guid deQuien) => $"{que}:{deQuien:N}";

    /// <summary>Los códigos de los artículos del grupo.</summary>
    public static string Articulos(Guid grupoId) => De("articulo", grupoId);

    /// <summary>Asientos, cuentas y cierres de la empresa: se numeran y se crean juntos.</summary>
    public static string Contabilidad(Guid empresaId) => De("contabilidad", empresaId);

    /// <summary>Las remesas de la empresa: el mismo recibo no puede ir en dos.</summary>
    public static string Remesas(Guid empresaId) => De("remesa", empresaId);

    /// <summary>Lo que se liquida a los comerciales de la empresa.</summary>
    public static string Comisiones(Guid empresaId) => De("liquidacion_comisiones", empresaId);

    /// <summary>Los pedidos de compra de la empresa, lo que se recibe de ellos y lo que se factura: lo mismo no se recibe ni se factura dos veces.</summary>
    public static string Compras(Guid empresaId) => De("compras", empresaId);
}
