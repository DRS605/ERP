namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>De qué documento abierto viene lo que va a entrar o a salir.</summary>
public enum ClasePrevision
{
    /// <summary>Pedido a un proveedor que aún no ha llegado.</summary>
    PedidoCompra = 1,

    /// <summary>Pedido de un cliente por servir.</summary>
    PedidoVenta = 2,

    /// <summary>Lo que dará una orden de fabricación abierta.</summary>
    Fabricacion = 3,

    /// <summary>Lo que gastará una orden de fabricación abierta.</summary>
    ComponenteFabricacion = 4,

    /// <summary>Lo que viene de otro almacén.</summary>
    Traspaso = 5,
}

/// <summary>Lo que un documento abierto traerá o se llevará de un artículo.</summary>
/// <param name="Tercero">El cliente, el proveedor o el almacén del que viene.</param>
/// <param name="AlmacenId">Null = el documento no lo dice.</param>
/// <param name="Cantidad">En la unidad base: en positivo entra y en negativo sale.</param>
public sealed record MovimientoPrevisto(ClasePrevision Clase, Guid DocumentoId, string Numero, DateOnly Fecha, string? Tercero, Guid? AlmacenId, decimal Cantidad);

/// <summary>Los documentos abiertos de un módulo que moverán un artículo. Lo implementa cada módulo que los tiene, y quien pregunta junta todos.</summary>
public interface IMovimientosPrevistos
{
    Task<IReadOnlyList<MovimientoPrevisto>> DeArticuloAsync(Guid empresaId, Guid productoId, CancellationToken ct = default);
}
