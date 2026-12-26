using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Datos del reembolso de un saldo a favor: lo que se le devuelve al cliente o, en una factura de compra, lo que devuelve el proveedor.</summary>
/// <param name="Importe">Los euros que salen del banco o de la caja, o entran si es del proveedor. Con <paramref name="ImporteDivisa"/> puede ir a cero: se toman al cambio de ese día.</param>
/// <param name="ImporteDivisa">Lo que se devuelve en la moneda de la factura, si no es el euro.</param>
/// <param name="CajaId">La caja del movimiento, que tiene que estar abierta. Null = de ninguna.</param>
public sealed record DevolverSaldoComando(decimal Importe, DateOnly? Fecha = null, string? Metodo = null, decimal? ImporteDivisa = null, Guid? CajaId = null, Guid? CuentaBancariaId = null);

/// <summary>Con qué facturas se compensa una, y cuánto de cada una.</summary>
public sealed record CompensarFacturaComando(IReadOnlyList<FacturaQueCompensa> Facturas, DateOnly? Fecha = null);

/// <param name="Importe">En la moneda de las dos.</param>
public sealed record FacturaQueCompensa(Guid FacturaId, decimal Importe);

/// <summary>Una factura del mismo cliente o proveedor con la que se puede compensar otra.</summary>
/// <param name="Vencimiento">Cuándo vence lo primero que le falta por pagar. Null si lo que tiene es saldo a favor.</param>
/// <param name="Saldo">Lo que se puede compensar de ella, en su moneda: lo que falta por pagar sin lo que ya va en una remesa, o lo que tiene a favor.</param>
public sealed record FacturaCompensableDto(Guid Id, string NumeroCompleto, string Tipo, DateOnly FechaEmision, DateOnly? Vencimiento, decimal Total, decimal Saldo)
{
    /// <summary>En una de compra, el número que le puso el proveedor.</summary>
    public string? NumeroProveedor { get; init; }
}

/// <summary>Con qué se puede compensar una factura.</summary>
/// <param name="AFavor">La factura tiene saldo a favor del cliente, y se descuenta de las que le falta por pagar. Si no, es al revés.</param>
/// <param name="Saldo">Lo que se puede compensar de ella, en su moneda.</param>
public sealed record CompensablesDto(bool AFavor, decimal Saldo, string Divisa, IReadOnlyList<FacturaCompensableDto> Facturas);

/// <summary>
/// Lo que un cliente tiene a favor en una factura: un abono, o una rectificativa por menos de lo que ya había pagado. Se le devuelve el dinero o se le
/// descuenta de otra factura suya.
/// </summary>
public sealed class SaldosAFavor : SaldosDeTercero, ICompensacionAbonos
{
    private readonly IConsultaFacturas _facturas;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IConsultaTesoreria _tesoreria;
    private readonly IUnidadDeTrabajoTesoreria _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public SaldosAFavor(IConsultaFacturas facturas, IRepositorioMovimientos movimientos, IRepositorioRemesas remesas, IConsultaTesoreria tesoreria,
        IUnidadDeTrabajoTesoreria unidadDeTrabajo, IConversorDivisa cambios, GestionCajas cajas, IControlBloqueoDocumentos periodos, IReloj reloj)
        : base(movimientos, remesas, unidadDeTrabajo, cambios, cajas, periodos, reloj)
    {
        _facturas = facturas;
        _movimientos = movimientos;
        _tesoreria = tesoreria;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    private protected override TipoDocumentoTesoreria Tipo => TipoDocumentoTesoreria.Factura;

    private protected override async Task<Resultado<DocumentoConSaldo>> LeerAsync(Guid empresaId, Guid facturaId, CancellationToken ct)
    {
        if (await _facturas.ObtenerAsync(facturaId, ct).ConfigureAwait(false) is not { } factura)
        {
            return Resultado.Fallo<DocumentoConSaldo>(Error.NoEncontrado("factura.no_encontrada", "La factura no existe."));
        }

        return factura.EsCanje ? Resultado.Fallo<DocumentoConSaldo>(ReglasCanje.SeCobraEnSusTickets(factura.NumeroCompleto))
            : !EstadosVentaFactura.Cuenta(factura.Estado)
                ? Resultado.Fallo<DocumentoConSaldo>(Error.Conflicto("factura.no_cobrable", $"La factura {factura.NumeroCompleto} está {factura.Estado.ToLowerInvariant()}: no admite cobros."))
            : Resultado.Ok(new DocumentoConSaldo(factura.Id, factura.NumeroCompleto, factura.ClienteId?.ToString(), factura.Divisa, factura.Total,
                factura.Vencimientos is { Count: > 0 } suyos ? suyos : [new VencimientoFacturaDto(1, factura.FechaVencimiento, factura.Total, factura.EnDivisa?.Total)]) { TotalDivisa = factura.EnDivisa?.Total, Emision = factura.FechaEmision });
    }

    /// <summary>De una factura en euros, lo que falta por pagar sin lo que ya va en una remesa o, en negativo, lo que el cliente tiene a favor. Cero si está saldada o ya no vale.</summary>
    internal async Task<decimal> SaldoAsync(Guid empresaId, Guid facturaId, CancellationToken ct) =>
        await CuentaAsync(empresaId, facturaId, ct).ConfigureAwait(false) is { EsCorrecto: true, Valor: { EnEuros: true } cuenta } ? cuenta.AFavor ? -cuenta.Saldo : cuenta.Saldo : 0m;

    public Task<decimal> DescontarAbonoAsync(Guid empresaId, Guid abonoId, IReadOnlyList<ParteDeAbono> corregidas, CancellationToken ct = default) => DescontarAsync(empresaId, abonoId, corregidas, ct);

    public async Task ApuntarImpagoAsync(Guid empresaId, Guid rectificativaId, IReadOnlyList<ParteDeAbono> cuotas, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cuotas);
        foreach (var id in cuotas.Select(c => c.FacturaId).Append(rectificativaId).Order())
        {
            await _unidadDeTrabajo.BloquearAsync(Turnos.De("saldo", id), ct).ConfigureAwait(false);
        }

        var leida = await CuentaAsync(empresaId, rectificativaId, ct).ConfigureAwait(false);
        if (leida.EsFallo)
        {
            return;
        }

        var esta = leida.Valor;
        var (fecha, divisa) = (esta.Documento.Emision, esta.EnEuros ? null : esta.Documento.Divisa);
        var base_ = esta.Saldo - Math.Abs(cuotas.Sum(c => c.Importe));
        foreach (var cuota in esta.AFavor ? cuotas : [])
        {
            if (await CuentaAsync(empresaId, cuota.FacturaId, ct).ConfigureAwait(false) is { EsCorrecto: true, Valor: { AFavor: false } debe }
                && Math.Min(cuota.Importe, debe.Saldo) is > 0m and var importe
                && Movimiento.Compensar(empresaId, rectificativaId, esta.Salda(importe), cuota.FacturaId, debe.Salda(importe), divisa, fecha, _reloj, Movimiento.MetodoIvaRecuperado) is { EsCorrecto: true, Valor: var par })
            {
                _movimientos.Agregar(par.AFavor);
                _movimientos.Agregar(par.Pendiente);
                esta = esta.Menos(importe);
            }
        }

        if (base_ > 0m && Movimiento.SeSigueDebiendo(empresaId, rectificativaId, esta.AFavor, esta.Salda(base_), divisa, fecha, _reloj) is { EsCorrecto: true, Valor: var resto })
        {
            _movimientos.Agregar(resto);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Las facturas del cliente con las que se puede compensar esta, de la que vence antes a la que vence después.</summary>
    public async Task<Resultado<CompensablesDto>> CompensablesAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default)
    {
        var leida = await CuentaAsync(empresaId, facturaId, ct).ConfigureAwait(false);
        if (leida.EsFallo)
        {
            return Resultado.Fallo<CompensablesDto>(leida.Error);
        }

        var esta = leida.Valor;
        if (esta.Saldo == 0m || esta.Documento.Tercero is not { } cliente)
        {
            return Resultado.Ok(new CompensablesDto(esta.AFavor, esta.Saldo, esta.Documento.Divisa, []));
        }

        var suyas = (await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(f => f.Id != facturaId && f.ClienteId?.ToString() == cliente && EstadosVentaFactura.Cuenta(f.Estado) && f.Divisa == esta.Documento.Divisa).ToList();
        var ids = suyas.ConvertAll(f => f.Id);
        var cobrado = await _tesoreria.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Factura, ids, ct).ConfigureAwait(false);
        var enDivisa = await _tesoreria.LiquidadoDivisaPorDocumentosAsync(TipoDocumentoTesoreria.Factura, ids, ct).ConfigureAwait(false);
        var vencimientos = await _facturas.VencimientosPorFacturaAsync(empresaId, ids, ct).ConfigureAwait(false);
        var enRemesa = await EnRemesaAsync(empresaId, ids, ct).ConfigureAwait(false);
        var asignado = await _tesoreria.AsignadoPorVencimientoAsync(TipoDocumentoTesoreria.Factura, ids, ct).ConfigureAwait(false);

        var filas = suyas.Select(f =>
            {
                var falta = f.TotalDivisa is { } total ? total - enDivisa.GetValueOrDefault(f.Id) : f.Total - cobrado.GetValueOrDefault(f.Id);
                var libre = falta > 0m ? Math.Max(0m, falta - enRemesa.GetValueOrDefault(f.Id)) : falta;
                var vence = falta <= 0m ? null : CarteraMultiplazo.PendientePorVencimiento(f.Id, f.Total, f.FechaVencimiento, cobrado.GetValueOrDefault(f.Id), vencimientos, asignado: asignado.GetValueOrDefault(f.Id))
                    .Where(v => v.Pendiente > 0m).Select(v => (DateOnly?)v.Fecha).FirstOrDefault();
                return new FacturaCompensableDto(f.Id, f.NumeroCompleto, f.Tipo, f.FechaEmision, vence, f.TotalDivisa ?? f.Total, Redondeo.Dos(libre));
            })
            .Where(f => esta.AFavor ? f.Saldo > 0m : f.Saldo < 0m)
            .OrderBy(f => f.Vencimiento ?? f.FechaEmision).ThenBy(f => f.NumeroCompleto, StringComparer.Ordinal)
            .Select(f => f with { Saldo = Math.Abs(f.Saldo) })
            .ToList();
        return Resultado.Ok(new CompensablesDto(esta.AFavor, esta.Saldo, esta.Documento.Divisa, filas));
    }
}
