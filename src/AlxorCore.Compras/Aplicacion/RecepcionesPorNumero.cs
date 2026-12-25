namespace AlxorCore.Compras.Aplicacion;

/// <summary>Cómo quedó apuntada en el almacén la entrada de una compra.</summary>
/// <param name="Referencia">«Albarán AC2026/00012».</param>
/// <param name="Apuntada">Cuándo se apuntó: los números sin serie se repiten cada año.</param>
public sealed record EntradaApuntada(string Referencia, DateTimeOffset Apuntada);

/// <summary>El albarán con el que entró una mercancía y de quién es.</summary>
/// <param name="SuAlbaran">El número del albarán del proveedor.</param>
/// <param name="PedidoId">Null si se recibió sin pedido o si trae mercancía de varios.</param>
/// <param name="Pedido">Los números de sus pedidos. Null si se recibió sin pedido.</param>
public sealed record RecepcionDeCompra(Guid AlbaranId, string Numero, DateOnly Fecha, string? SuAlbaran, Guid? PedidoId, string? Pedido, Guid? ProveedorId, string Proveedor);

/// <summary>De quién vino lo que entró en el almacén: los movimientos llevan el número de su albarán y aquí se sabe cuál es.</summary>
public interface IConsultaRecepciones
{
    /// <summary>Cómo se apunta en el almacén lo recibido con el albarán de ese número, con su serie.</summary>
    static string Referencia(string numeroCompleto) => $"Albarán {numeroCompleto}";

    /// <summary>Las que se encuentran.</summary>
    Task<IReadOnlyDictionary<EntradaApuntada, RecepcionDeCompra>> BuscarAsync(Guid empresaId, IReadOnlyCollection<EntradaApuntada> entradas, CancellationToken ct = default);
}
