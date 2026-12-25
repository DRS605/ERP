using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Lo que se ha ganado o perdido con el cambio al cobrar o pagar una factura que no va en euros.</summary>
/// <param name="EsPago">Es el pago de una factura de compra. Si no, el cobro de una de venta.</param>
/// <param name="Saldado">Los euros de la factura que saldó, al cambio de la factura.</param>
/// <param name="EnBanco">Los que entraron o salieron de verdad.</param>
/// <param name="Diferencia">Positiva, ingreso; negativa, gasto.</param>
/// <param name="Cuenta">La cuenta contable a la que va: 768 si es ingreso, 668 si es gasto.</param>
public sealed record DiferenciaCambioDto(Guid Id, DateOnly Fecha, bool EsPago, Guid FacturaId, string Factura, Guid? TerceroId, string Tercero, string Divisa, decimal ImporteDivisa,
    decimal Saldado, decimal EnBanco, decimal Diferencia, string Cuenta);

public sealed record DiferenciasCambioDto(IReadOnlyList<DiferenciaCambioDto> Movimientos, decimal Ganado, decimal Perdido, decimal Neto);

/// <summary>Caso de uso: las diferencias de cambio de los cobros y pagos de un periodo, para llevarlas a la contabilidad.</summary>
public sealed class ListarDiferenciasCambio
{
    /// <summary>Diferencias positivas y negativas de cambio en el Plan General Contable.</summary>
    public const string CuentaIngreso = "768";
    public const string CuentaGasto = "668";

    private readonly IRepositorioMovimientos _movimientos;
    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaGastos _gastos;

    public ListarDiferenciasCambio(IRepositorioMovimientos movimientos, IConsultaFacturas facturas, IConsultaGastos gastos) => (_movimientos, _facturas, _gastos) = (movimientos, facturas, gastos);

    public async Task<DiferenciasCambioDto> EjecutarAsync(Guid empresaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default)
    {
        var movimientos = await _movimientos.ConDiferenciaCambioAsync(empresaId, desde, hasta, ct).ConfigureAwait(false);
        var documentos = new Dictionary<Guid, (string Numero, Guid? TerceroId, string Tercero)>();
        if (movimientos.Any(m => m.TipoDocumento == TipoDocumentoTesoreria.Factura))
        {
            foreach (var f in await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            {
                documentos[f.Id] = (f.NumeroCompleto, f.ClienteId, f.ClienteNombre);
            }
        }

        if (movimientos.Any(m => m.TipoDocumento == TipoDocumentoTesoreria.Gasto))
        {
            foreach (var g in await _gastos.ListarAsync(empresaId, ct).ConfigureAwait(false))
            {
                documentos[g.Id] = (g.NumeroFacturaProveedor ?? g.NumeroCompleto ?? g.Concepto, g.ProveedorId, g.ProveedorTexto ?? string.Empty);
            }
        }

        var filas = movimientos.Select(m =>
        {
            var (numero, terceroId, tercero) = documentos.GetValueOrDefault(m.DocumentoId, (string.Empty, null, string.Empty));
            return new DiferenciaCambioDto(m.Id, m.Fecha, m.Sentido == SentidoMovimiento.Pago, m.DocumentoId, numero, terceroId, tercero, m.Divisa ?? string.Empty, m.ImporteDivisa ?? 0m, m.Importe, m.ImporteBanco,
                m.ResultadoCambio, m.ResultadoCambio > 0m ? CuentaIngreso : CuentaGasto);
        }).ToList();
        var ganado = Redondeo.Dos(filas.Where(f => f.Diferencia > 0m).Sum(f => f.Diferencia));
        var perdido = Redondeo.Dos(-filas.Where(f => f.Diferencia < 0m).Sum(f => f.Diferencia));
        return new DiferenciasCambioDto(filas, ganado, perdido, Redondeo.Dos(ganado - perdido));
    }
}
