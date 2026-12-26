using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Gastos.Aplicacion;

/// <summary>Cómo está una factura de compra: por aprobar, por pagar, pagada…</summary>
public enum SituacionFacturaCompra
{
    PendienteAprobacion = 1,
    PorPagar = 2,

    /// <summary>Por pagar, y ha vencido algo.</summary>
    Vencida = 3,
    Pagada = 4,

    /// <summary>Se ha pagado de más, o es un abono del proveedor que no se ha compensado.</summary>
    AFavor = 5,
    Anulada = 6,
}

public static class PagoDeFactura
{
    /// <param name="estado">El de la factura (<see cref="EstadoGasto"/>).</param>
    /// <param name="pendiente">Lo que falta por pagar. En negativo, lo que la empresa tiene a favor.</param>
    /// <param name="vencida">Ha vencido algo que no se ha pagado.</param>
    public static SituacionFacturaCompra Situacion(string estado, decimal pendiente, bool vencida) => estado switch
    {
        nameof(EstadoGasto.Anulado) => SituacionFacturaCompra.Anulada,
        nameof(EstadoGasto.PendienteAprobacion) => SituacionFacturaCompra.PendienteAprobacion,
        _ => pendiente == 0m ? SituacionFacturaCompra.Pagada : pendiente < 0m ? SituacionFacturaCompra.AFavor : vencida ? SituacionFacturaCompra.Vencida : SituacionFacturaCompra.PorPagar,
    };
}

/// <summary>Una factura de compra en la lista. Los importes, en euros.</summary>
/// <param name="Numero">El de registro.</param>
/// <param name="NumeroProveedor">El que le puso el proveedor, o el del documento que expidió la empresa.</param>
/// <param name="Base">Lo que suma sin impuestos ni suplidos.</param>
/// <param name="Vencimiento">El primer plazo que queda por pagar. Null = ninguno.</param>
/// <param name="Documentos">Los números de los albaranes y pedidos que factura.</param>
/// <param name="Adjuntos">Cuántos documentos originales tiene guardados.</param>
public sealed record FacturaCompraEnLista(Guid Id, string Numero, string? NumeroProveedor, DateOnly Fecha, DateOnly FechaFactura, Guid? ProveedorId, string? Proveedor, string? ProveedorNif, string Concepto,
    SituacionFacturaCompra Situacion, decimal Base, decimal Total, decimal Pagado, decimal Pendiente, DateOnly? Vencimiento, string Divisa, decimal TotalDivisa, string? DocumentoExpedido, DateOnly? FirmadoEn,
    IReadOnlyList<string> Documentos, int Adjuntos)
{
    /// <summary>Es una rectificativa del proveedor.</summary>
    public bool Rectificativa { get; init; }

    /// <summary>Es una declaración de importación.</summary>
    public bool Dua { get; init; }
}

/// <param name="HayMas">Se muestran las más recientes: hay más que cumplen el filtro.</param>
public sealed record ListaFacturasCompraDto(IReadOnlyList<FacturaCompraEnLista> Facturas, bool HayMas);

/// <param name="Desde">Fecha de registro.</param>
/// <param name="Documento">Un <see cref="DocumentoExpedido"/>, o <c>Expedido</c> para cualquiera de ellos.</param>
/// <param name="Rectificativas">Solo las rectificativas, o solo las que no lo son. Null = todas.</param>
/// <param name="SinDua">Las de importación sin declaración registrada.</param>
/// <param name="Texto">En su número, el del proveedor, el nombre o el NIF del proveedor, el concepto, sus líneas y los documentos que factura.</param>
public sealed record FiltroFacturasCompra(DateOnly? Desde = null, DateOnly? Hasta = null, Guid? ProveedorId = null, SituacionFacturaCompra? Situacion = null, string? Documento = null, bool SinFirmar = false,
    bool SinAdjunto = false, string? Texto = null, bool? Rectificativas = null, bool SinDua = false)
{
    public const int Maximo = 1000;
}

/// <summary>La lista de facturas de compra, filtrada en la base de datos y con lo que se ha pagado de cada una.</summary>
public interface IConsultaFacturasCompra
{
    Task<ListaFacturasCompraDto> ListarAsync(Guid empresaId, FiltroFacturasCompra filtro, DateOnly hoy, CancellationToken ct = default);
}
