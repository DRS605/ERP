namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Condiciones de cobro de un cliente en la empresa activa (forma de cobro, plazo y día fijo de
/// vencimiento, IBAN de domiciliación). Las publica el módulo Terceros a partir de su overlay por
/// empresa, y las consume Facturación al emitir para fijar el vencimiento del documento.
/// </summary>
public sealed record CondicionesCobroCliente(
    Guid? FormaPagoId,
    int DiasVencimiento,
    int DiaVencimientoFijo,
    string? IbanDomiciliacion);

/// <summary>Puerto: obtiene las condiciones de cobro de un cliente en la empresa activa (null si no tiene overlay).</summary>
public interface ICondicionesCobroCliente
{
    Task<CondicionesCobroCliente?> ObtenerAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default);
}
