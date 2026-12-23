namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Cómo quedó apuntada en el almacén la salida de una venta.</summary>
/// <param name="Numero">El del documento con el que salió.</param>
/// <param name="ConAlbaran">Salió al entregar un pedido. Si no, con la factura o el ticket.</param>
/// <param name="Apuntada">Cuándo se apuntó: un albarán sin serie repite número cada año.</param>
public sealed record SalidaApuntada(string Numero, bool ConAlbaran, DateTimeOffset Apuntada);

/// <summary>El documento con el que salió una mercancía y a quién fue.</summary>
/// <param name="Tipo">«Albaran», «Factura» o «Ticket».</param>
/// <param name="ClienteId">Null en las ventas de mostrador sin cliente.</param>
public sealed record DestinoVenta(string Tipo, Guid DocumentoId, string Numero, DateOnly Fecha, Guid? ClienteId, string Cliente, string? DireccionEnvio);

/// <summary>
/// A quién fue lo que salió del almacén: los movimientos de venta llevan el número de su documento y aquí se sabe cuál es y de qué cliente.
/// </summary>
public interface IConsultaDestinosVenta
{
    /// <summary>Los que se encuentran; lo que se borró o viene de otro programa no está.</summary>
    Task<IReadOnlyDictionary<SalidaApuntada, DestinoVenta>> BuscarAsync(Guid empresaId, IReadOnlyCollection<SalidaApuntada> salidas, CancellationToken ct = default);
}
