using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Lo que se ha ganado o perdido con el cambio al cobrar una factura que no va en euros.</summary>
/// <param name="Saldado">Los euros de la factura que saldó el cobro, al cambio de la factura.</param>
/// <param name="EnBanco">Los que entraron de verdad.</param>
/// <param name="Diferencia">Positiva, ingreso; negativa, gasto.</param>
/// <param name="Cuenta">La cuenta contable a la que va: 768 si es ingreso, 668 si es gasto.</param>
public sealed record DiferenciaCambioDto(Guid Id, DateOnly Fecha, Guid FacturaId, string Factura, Guid? ClienteId, string Cliente, string Divisa, decimal ImporteDivisa,
    decimal Saldado, decimal EnBanco, decimal Diferencia, string Cuenta);

public sealed record DiferenciasCambioDto(IReadOnlyList<DiferenciaCambioDto> Cobros, decimal Ganado, decimal Perdido, decimal Neto);

/// <summary>Caso de uso: las diferencias de cambio de los cobros de un periodo, para llevarlas a la contabilidad.</summary>
public sealed class ListarDiferenciasCambio
{
    /// <summary>Diferencias positivas y negativas de cambio en el Plan General Contable.</summary>
    public const string CuentaIngreso = "768";
    public const string CuentaGasto = "668";

    private readonly IRepositorioMovimientos _movimientos;
    private readonly IConsultaFacturas _facturas;

    public ListarDiferenciasCambio(IRepositorioMovimientos movimientos, IConsultaFacturas facturas)
    {
        _movimientos = movimientos;
        _facturas = facturas;
    }

    public async Task<DiferenciasCambioDto> EjecutarAsync(Guid empresaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default)
    {
        var cobros = await _movimientos.ConDiferenciaCambioAsync(empresaId, desde, hasta, ct).ConfigureAwait(false);
        if (cobros.Count == 0)
        {
            return new DiferenciasCambioDto([], 0m, 0m, 0m);
        }

        var facturas = (await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false)).ToDictionary(f => f.Id);
        var filas = cobros.Select(m =>
        {
            var factura = facturas.GetValueOrDefault(m.DocumentoId);
            return new DiferenciaCambioDto(m.Id, m.Fecha, m.DocumentoId, factura?.NumeroCompleto ?? string.Empty, factura?.ClienteId, factura?.ClienteNombre ?? string.Empty,
                m.Divisa ?? string.Empty, m.ImporteDivisa ?? 0m, m.Importe, m.ImporteBanco, m.DiferenciaCambio, m.DiferenciaCambio > 0m ? CuentaIngreso : CuentaGasto);
        }).ToList();
        var ganado = Redondeo.Dos(filas.Where(f => f.Diferencia > 0m).Sum(f => f.Diferencia));
        var perdido = Redondeo.Dos(-filas.Where(f => f.Diferencia < 0m).Sum(f => f.Diferencia));
        return new DiferenciasCambioDto(filas, ganado, perdido, Redondeo.Dos(ganado - perdido));
    }
}
