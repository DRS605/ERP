using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Lo que un documento de venta le deja a pagar a un acreedor por uno de sus cargos.</summary>
/// <param name="Destino">Si se le cobró al cliente aparte, dentro del precio, o no se le cobró.</param>
/// <param name="EsAlbaran">Está entregado y sin facturar. False = es de una factura.</param>
/// <param name="Importe">En euros y sin IVA. Negativo si es un abono o una rectificativa que lo quita.</param>
public sealed record CargoDeAcreedor(Guid AcreedorId, string Acreedor, string Concepto, DestinoCargo Destino, Guid DocumentoId, bool EsAlbaran, string Documento, DateOnly Fecha,
    Guid? ClienteId, string Cliente, decimal Importe)
{
    /// <summary>De una factura, los albaranes que factura.</summary>
    public IReadOnlyList<Guid> Albaranes { get; init; } = [];

    /// <summary>Las facturas en vigor de sus albaranes, o del albarán si no es de una factura.</summary>
    public IReadOnlyList<Guid> Facturas { get; init; } = [];

    /// <summary>La factura a la que sustituye, si es una rectificativa.</summary>
    public Guid? SustituyeA { get; init; }

    /// <summary>Cuándo se hizo el documento.</summary>
    public DateTimeOffset CreadoEn { get; init; }
}

/// <summary>Los cargos de los documentos de venta que la empresa le paga a otro.</summary>
public interface IConsultaCargosAcreedor
{
    /// <summary>
    /// Los de las facturas emitidas entre esos días y los de los albaranes de esos días que aún no se han facturado. Una factura anulada, o sustituida por su
    /// rectificativa, no cuenta: cuenta la que la sustituye.
    /// </summary>
    /// <param name="acreedorId">Solo los de ese proveedor. Null = los de todos.</param>
    Task<IReadOnlyList<CargoDeAcreedor>> ListarAsync(Guid empresaId, DateOnly desde, DateOnly hasta, Guid? acreedorId, bool facturados, bool sinFacturar, CancellationToken ct = default);
}
