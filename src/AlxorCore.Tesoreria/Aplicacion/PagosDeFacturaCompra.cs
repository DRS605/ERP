using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Lo que falta por pagar de un vencimiento.</summary>
/// <param name="Vencido">Ha pasado su día y le falta algo.</param>
/// <param name="RemesaNumero">La remesa de transferencias en la que va, si va en una.</param>
/// <param name="RemesaPagada">El banco ya ha hecho su transferencia.</param>
public sealed record PagoVencimientoDto(int Numero, DateOnly Fecha, decimal Importe, decimal Pendiente, bool Vencido, Guid? RemesaId, int? RemesaNumero, bool RemesaPagada)
{
    /// <summary>En la moneda de la factura. Null si es el euro.</summary>
    public decimal? ImporteDivisa { get; init; }

    public decimal? PendienteDivisa { get; init; }

    /// <summary>Los pagarés, cheques o letras emitidos que lo documentan y no se han cargado.</summary>
    public IReadOnlyList<EfectoDeVencimiento> Efectos { get; init; } = [];
}

/// <summary>Un pago que se ha hecho de la factura. En negativo, dinero que ha devuelto el proveedor.</summary>
public sealed record PagoHechoDto(Guid Id, DateOnly Fecha, decimal Importe, string? Metodo, int? RemesaNumero)
{
    public Guid? RemesaId { get; init; }

    /// <summary>El turno de la caja de la que salió. Null si no fue de una caja.</summary>
    public Guid? TurnoCajaId { get; init; }

    /// <summary>El pago en el que se registró. Null en las compensaciones.</summary>
    public Guid? OperacionId { get; init; }

    public string? Operacion { get; init; }

    /// <summary>Lo que se pagó en la moneda de la factura. Null si es el euro.</summary>
    public decimal? ImporteDivisa { get; init; }

    /// <summary>Los euros que salieron del banco.</summary>
    public decimal EnBanco { get; init; }

    /// <summary>Lo que se ganó (positivo) o perdió (negativo) con el cambio.</summary>
    public decimal DiferenciaCambio { get; init; }

    /// <summary>La factura de la que se descontó. Null si se pagó o se devolvió dinero.</summary>
    public FacturaCompensadaDto? CompensadaCon { get; init; }
}

/// <summary>Cómo va el pago de una factura de compra, en euros.</summary>
/// <param name="Pendiente">Lo que falta por pagar. En negativo, lo que la empresa tiene a favor.</param>
public sealed record PagoFacturaCompraDto(decimal Total, decimal Pagado, decimal Pendiente, SituacionFacturaCompra Situacion, IReadOnlyList<PagoVencimientoDto> Vencimientos, IReadOnlyList<PagoHechoDto> Pagos)
{
    /// <summary>La moneda de la factura.</summary>
    public string Divisa { get; init; } = DivisasConocidas.Euro;

    /// <summary>Lo que falta en ella. Null si es el euro.</summary>
    public decimal? PendienteDivisa { get; init; }

    /// <summary>La cuenta propia por la que se paga al proveedor. Null = la predeterminada.</summary>
    public Guid? CuentaBancariaId { get; init; }

    /// <summary>Lo que se ha ganado o perdido con el cambio en sus pagos.</summary>
    public decimal DiferenciaCambio { get; init; }
}

/// <summary>Los vencimientos de una factura de compra con lo que falta de cada uno, y los pagos hechos.</summary>
public sealed class PagosDeFacturaCompra
{
    private readonly IConsultaGastos _gastos;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioRemesas _remesas;
    private readonly IRepositorioOperaciones _operaciones;
    private readonly ICondicionesTerceros _condiciones;
    private readonly IReloj _reloj;

    public PagosDeFacturaCompra(IConsultaGastos gastos, IRepositorioMovimientos movimientos, IRepositorioRemesas remesas, IRepositorioOperaciones operaciones, ICondicionesTerceros condiciones, IReloj reloj) =>
        (_gastos, _movimientos, _remesas, _operaciones, _condiciones, _reloj) = (gastos, movimientos, remesas, operaciones, condiciones, reloj);

    public async Task<Resultado<PagoFacturaCompraDto>> EjecutarAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default)
    {
        if (await _gastos.ObtenerAsync(facturaId, ct).ConfigureAwait(false) is not { } factura)
        {
            return Resultado.Fallo<PagoFacturaCompraDto>(Error.NoEncontrado("gasto.no_encontrado", "La factura de compra no existe."));
        }

        var pagos = await _movimientos.ListarAsync(TipoDocumentoTesoreria.Gasto, facturaId, ct).ConfigureAwait(false);
        var remesados = (await _remesas.LineasVivasAsync(empresaId, [facturaId], ct).ConfigureAwait(false)).Where(l => l.Tipo == TipoDocumentoTesoreria.Gasto && l.EstadoRemesa != EstadoRemesa.Anulada).ToList();
        var pagado = Redondeo.Dos(pagos.Sum(m => m.Importe));

        // Lo que no vale, o no se ha aprobado, no se espera pagar.
        var vale = factura.Estado == nameof(EstadoGasto.Registrado);
        var pagadoDivisa = Redondeo.Dos(pagos.Sum(m => m.ImporteDivisa ?? 0m));
        var asignado = ConsultarSaldo.Asignado(pagos);
        var enDivisa = factura.TotalEnOtraMoneda is null ? null : factura.PendientePorVencimiento(pagadoDivisa, enDivisa: true, asignado).ToDictionary(p => p.Numero);
        var vencimientos = factura.PendientePorVencimiento(pagado, asignado: asignado).Select(p =>
        {
            var remesa = remesados.Where(l => l.NumeroVencimiento == p.Numero && l.Efecto is null).OrderByDescending(l => l.RemesaNumero).FirstOrDefault();
            var pendiente = vale ? p.Pendiente : 0m;
            return new PagoVencimientoDto(p.Numero, p.Fecha, p.Importe, pendiente, pendiente > 0m && p.Fecha < _reloj.Hoy, remesa?.RemesaId, remesa?.RemesaNumero, remesa?.MovimientoId is not null)
            {
                ImporteDivisa = enDivisa?[p.Numero].Importe,
                PendienteDivisa = enDivisa is null ? null : vale ? enDivisa[p.Numero].Pendiente : 0m,
                Efectos = remesados.Where(l => l.NumeroVencimiento == p.Numero).Select(l => l.Efecto).OfType<EfectoDeVencimiento>().OrderBy(e => e.Vencimiento).ToList(),
            };
        }).ToList();
        var anulada = factura.Estado == nameof(EstadoGasto.Anulado);
        var faltaDivisa = factura.TotalEnOtraMoneda is not { } deEsta ? (decimal?)null : anulada ? 0m : Redondeo.Dos(deEsta - pagadoDivisa);
        var falta = anulada || faltaDivisa == 0m ? 0m : Redondeo.Dos(factura.Total - pagado);
        var compensadas = await CompensadasAsync(facturaId, pagos, ct).ConfigureAwait(false);
        var enRemesa = await _remesas.DeMovimientosAsync(empresaId, pagos.Select(m => m.Id).ToList(), ct).ConfigureAwait(false);
        var numeros = await _operaciones.NumerosAsync(pagos.Select(m => m.OperacionId).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false);
        return Resultado.Ok(new PagoFacturaCompraDto(factura.Total, pagado, falta, PagoDeFactura.Situacion(factura.Estado, falta, vencimientos.Exists(v => v.Vencido)), vencimientos,
            pagos.OrderBy(m => m.Fecha).Select(m => new PagoHechoDto(m.Id, m.Fecha, m.Importe, m.Metodo, enRemesa.GetValueOrDefault(m.Id)?.Numero) 
            {
                RemesaId = enRemesa.GetValueOrDefault(m.Id)?.Id,
                TurnoCajaId = m.TurnoCajaId,
                OperacionId = m.OperacionId,
                Operacion = m.OperacionId is { } o ? numeros.GetValueOrDefault(o) : null,
                ImporteDivisa = m.ImporteDivisa,
                EnBanco = m.ImporteBanco,
                DiferenciaCambio = m.ResultadoCambio,
                CompensadaCon = m.CompensacionId is { } c ? compensadas.GetValueOrDefault(c) : null,
            }).ToList())
        {
            Divisa = factura.Divisa,
            CuentaBancariaId = factura.ProveedorId is { } p ? (await _condiciones.ProveedorAsync(empresaId, p, ct).ConfigureAwait(false))?.CuentaBancariaEmpresaId : null,
            PendienteDivisa = faltaDivisa,
            DiferenciaCambio = Redondeo.Dos(pagos.Sum(m => m.ResultadoCambio)),
        });
    }

    /// <summary>La otra factura de cada compensación.</summary>
    private async Task<Dictionary<Guid, FacturaCompensadaDto>> CompensadasAsync(Guid facturaId, IReadOnlyList<Movimiento> pagos, CancellationToken ct)
    {
        var compensaciones = pagos.Select(m => m.CompensacionId).OfType<Guid>().Distinct().ToList();
        var resultado = new Dictionary<Guid, FacturaCompensadaDto>();
        foreach (var otro in compensaciones.Count == 0 ? [] : await _movimientos.DeCompensacionesAsync(compensaciones, ct).ConfigureAwait(false))
        {
            if (otro.DocumentoId != facturaId && await _gastos.ObtenerAsync(otro.DocumentoId, ct).ConfigureAwait(false) is { } factura)
            {
                resultado[otro.CompensacionId!.Value] = new FacturaCompensadaDto(factura.Id, factura.NumeroCompleto ?? factura.NumeroFacturaProveedor ?? factura.Concepto);
            }
        }

        return resultado;
    }
}
