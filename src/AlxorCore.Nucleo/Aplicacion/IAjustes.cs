namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto: resuelve el valor efectivo de un <b>ajuste</b> del catálogo para un grupo y, opcionalmente, una
/// empresa, aplicando la cascada <b>empresa → grupo → valor por defecto</b>. Lo publica Organización a partir
/// de su registro de ajustes y lo consume cualquier módulo que necesite un parámetro configurable simple
/// (decimales, divisa funcional, flags de negocio…) sin acoplarse a su almacenamiento.
/// </summary>
public interface IAjustes
{
    /// <summary>Valor efectivo como texto.</summary>
    Task<string> ObtenerTextoAsync(Guid grupoId, Guid? empresaId, string clave, CancellationToken ct = default);

    /// <summary>Valor efectivo como entero.</summary>
    Task<int> ObtenerEnteroAsync(Guid grupoId, Guid? empresaId, string clave, CancellationToken ct = default);

    /// <summary>Valor efectivo como decimal.</summary>
    Task<decimal> ObtenerDecimalAsync(Guid grupoId, Guid? empresaId, string clave, CancellationToken ct = default);

    /// <summary>Valor efectivo como booleano.</summary>
    Task<bool> ObtenerBooleanoAsync(Guid grupoId, Guid? empresaId, string clave, CancellationToken ct = default);
}
