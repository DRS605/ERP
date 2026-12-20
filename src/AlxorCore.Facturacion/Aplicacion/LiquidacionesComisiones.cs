using AlxorCore.Facturacion.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Repositorio de liquidaciones de comisiones (por empresa).</summary>
public interface IRepositorioLiquidacionesComisiones
{
    void Agregar(LiquidacionComisiones liquidacion);

    Task<LiquidacionComisiones?> ObtenerAsync(Guid id, CancellationToken ct = default);

    /// <summary>Liquidaciones de la empresa (de un comercial, si se indica), de la más reciente a la más antigua.</summary>
    Task<IReadOnlyList<LiquidacionComisiones>> ListarAsync(Guid empresaId, Guid? comercialId, CancellationToken ct = default);

    /// <summary>Liquidaciones cuya factura del agente es ese gasto.</summary>
    Task<IReadOnlyList<LiquidacionComisiones>> PorGastoAsync(Guid gastoId, CancellationToken ct = default);

    Task<int> SiguienteNumeroAsync(Guid empresaId, int ejercicio, CancellationToken ct = default);

    /// <summary>
    /// Lo liquidado por cada factura en las liquidaciones emitidas (no anuladas) de la empresa, con el comercial al que
    /// se le liquidó: una factura ya liquidada sigue siendo de ese comercial aunque luego cambie el de la factura.
    /// </summary>
    Task<IReadOnlyList<ImporteLiquidadoFactura>> LiquidadoPorFacturaAsync(Guid empresaId, CancellationToken ct = default);
}

/// <summary>Lo liquidado a un comercial por una factura (suma de sus liquidaciones emitidas).</summary>
public sealed record ImporteLiquidadoFactura(Guid FacturaId, Guid ComercialId, decimal Importe);

/// <summary>Una factura en una liquidación de comisiones (o pendiente de liquidar).</summary>
public sealed record LineaLiquidacionComisionesDto(
    Guid FacturaId, string Factura, DateOnly Fecha, string? Cliente, decimal BaseVenta, decimal Comision, decimal PorcentajeDevengado,
    decimal YaLiquidado, decimal Importe);

/// <summary>Factura de comisiones del agente (el gasto registrado a su ficha de acreedor).</summary>
public sealed record FacturaAgenteDto(Guid GastoId, string? Numero, DateOnly Fecha, decimal BaseImponible, string CodigoIva, decimal CuotaIva,
    decimal PorcentajeIrpf, decimal RetencionIrpf, decimal Total, string Estado);

/// <summary>Una liquidación de comisiones.</summary>
public sealed record LiquidacionComisionesDto(
    Guid Id,
    string Numero,
    Guid ComercialId,
    string Comercial,
    string? ComercialCodigo,
    bool Agente,
    string Devengo,
    DateOnly Fecha,
    DateOnly Desde,
    DateOnly Hasta,
    string Estado,
    int NumFacturas,
    decimal BaseVenta,
    decimal Importe,
    Guid? GastoId,
    string? NumeroFacturaAgente,
    string? Observaciones,
    string? MotivoAnulacion,
    DateTimeOffset? AnuladaEn,
    IReadOnlyList<LineaLiquidacionComisionesDto> Lineas,
    FacturaAgenteDto? FacturaAgente = null)
{
    public const string DevengoAlFacturar = "AlFacturar";
    public const string DevengoAlCobrar = "AlCobrar";

    /// <summary>Vista de la liquidación; sin <paramref name="conLineas"/>, solo la cabecera (para listas).</summary>
    public static LiquidacionComisionesDto De(LiquidacionComisiones l, bool conLineas = true, FacturaAgenteDto? factura = null)
    {
        ArgumentNullException.ThrowIfNull(l);
        var lineas = l.Lineas;
        return new(l.Id, l.NumeroCompleto, l.ComercialId, l.ComercialNombre, l.ComercialCodigo, l.Agente, l.AlCobrar ? DevengoAlCobrar : DevengoAlFacturar,
            l.Fecha, l.Desde, l.Hasta, l.Estado.ToString(), lineas.Count, l.BaseVenta, l.Importe, l.GastoId, l.NumeroFacturaAgente, l.Observaciones,
            l.MotivoAnulacion, l.AnuladaEn,
            conLineas
                ? lineas.Select(x => new LineaLiquidacionComisionesDto(x.FacturaId, x.FacturaNumero, x.FechaFactura, x.Cliente, x.BaseVenta, x.ComisionFactura,
                    x.PorcentajeDevengado, x.YaLiquidado, x.Importe)).ToList()
                : [],
            factura);
    }
}
