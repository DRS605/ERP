namespace AlxorCore.Compras.Aplicacion;

/// <summary>Cómo quedó apuntada en el almacén la entrada de una compra.</summary>
/// <param name="Referencia">«Albarán 12».</param>
/// <param name="Apuntada">Cuándo se apuntó: el número se repite cada año.</param>
public sealed record EntradaApuntada(string Referencia, DateTimeOffset Apuntada);

/// <summary>El albarán con el que entró una mercancía y de quién es.</summary>
/// <param name="SuAlbaran">El número del albarán del proveedor.</param>
public sealed record RecepcionDeCompra(Guid AlbaranId, string Numero, DateOnly Fecha, string? SuAlbaran, Guid PedidoId, string Pedido, Guid? ProveedorId, string Proveedor);

/// <summary>De quién vino lo que entró en el almacén: los movimientos llevan el número de su albarán y aquí se sabe cuál es.</summary>
public interface IConsultaRecepciones
{
    /// <summary>Cómo se apunta en el almacén lo recibido con el albarán de ese número.</summary>
    static string Referencia(int numero) => $"Albarán {numero}";

    /// <summary>Las que se encuentran.</summary>
    Task<IReadOnlyDictionary<EntradaApuntada, RecepcionDeCompra>> BuscarAsync(Guid empresaId, IReadOnlyCollection<EntradaApuntada> entradas, CancellationToken ct = default);
}
