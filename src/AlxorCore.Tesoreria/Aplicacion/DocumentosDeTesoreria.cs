using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Un documento que se cobra o se paga, sea del módulo que sea.</summary>
/// <param name="Total">En euros.</param>
/// <param name="TotalDivisa">En su moneda. Null si es el euro.</param>
public sealed record DocumentoDeTesoreria(TipoDocumentoTesoreria Tipo, Guid Id, string Numero, SentidoMovimiento Sentido, Guid? TerceroId, string? Tercero, string Divisa, decimal Total, decimal? TotalDivisa,
    IReadOnlyList<VencimientoFacturaDto> Plazos)
{
    /// <summary>La cuenta propia por la que se cobra o se paga. Null = la predeterminada.</summary>
    public Guid? CuentaBancariaId { get; init; }

    /// <summary>La cuenta contable en la que está la deuda, si no es la del cliente o la del proveedor.</summary>
    public string? CuentaContable { get; init; }

    /// <summary>La raíz de la cuenta del tercero: 430 o 400.</summary>
    public string CuentaDeTerceros => CuentaContable ?? (Sentido == SentidoMovimiento.Cobro ? CuentasDeTesoreria.Clientes : CuentasDeTesoreria.Proveedores);

    /// <summary>Lo que salda un movimiento suyo, para la operación en la que se registra.</summary>
    internal PartidaOperacion Partida(Movimiento m) =>
        new(Tipo, Id, Numero, m.NumeroVencimiento, m.Importe, m.Divisa, m.ImporteDivisa, m.DiferenciaCambio, TerceroId, Tercero) { Cuenta = CuentaContable };
}

/// <summary>Las cuentas del plan general que usan los asientos de tesorería.</summary>
internal static class CuentasDeTesoreria
{
    public const string Clientes = "430";
    public const string Proveedores = "400";
    public const string EfectosPorCobrar = "4310";
    public const string EfectosPorPagar = "401";
    public const string Caja = "570";
    public const string Banco = "572";
    public const string PendienteDeAplicar = "555";
    public const string Anticipos = "460";
    public const string CambioPositivo = "768";
    public const string CambioNegativo = "668";
    public const string DiferenciaPositiva = "759";
    public const string DiferenciaNegativa = "659";
    public const string InteresesCobrados = "769";
    public const string InteresesPagados = "669";

    /// <summary>La de los pagarés y las letras hasta que se cobran o se cargan.</summary>
    public static string DeEfectos(SentidoMovimiento sentido) => sentido == SentidoMovimiento.Pago ? EfectosPorPagar : EfectosPorCobrar;
}

/// <summary>Lee los documentos que se cobran o se pagan.</summary>
public sealed class LectorDocumentos
{
    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaGastos _gastos;
    private readonly IRepositorioCarteraInicial _cartera;
    private readonly ICondicionesTerceros _condiciones;
    private readonly ControlBloqueosTercero _bloqueos;

    public LectorDocumentos(IConsultaFacturas facturas, IConsultaGastos gastos, IRepositorioCarteraInicial cartera, ICondicionesTerceros condiciones, ControlBloqueosTercero bloqueos) =>
        (_facturas, _gastos, _cartera, _condiciones, _bloqueos) = (facturas, gastos, cartera, condiciones, bloqueos);

    /// <summary>El documento, esté como esté. Null si ya no existe.</summary>
    public async Task<DocumentoDeTesoreria?> LeerAsync(Guid empresaId, TipoDocumentoTesoreria tipo, Guid id, CancellationToken ct = default) => tipo switch
    {
        TipoDocumentoTesoreria.Factura => await _facturas.ObtenerAsync(id, ct).ConfigureAwait(false) is { } f ? De(f) : null,
        TipoDocumentoTesoreria.Gasto => await _gastos.ObtenerAsync(id, ct).ConfigureAwait(false) is { } g ? await DeAsync(empresaId, g, ct).ConfigureAwait(false) : null,
        _ => await _cartera.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } p ? De(p) : null,
    };

    /// <summary>El documento, si admite cobros o pagos.</summary>
    /// <param name="fecha">La del cobro o el pago.</param>
    internal async Task<Resultado<DocumentoDeTesoreria>> ParaSaldarAsync(Guid empresaId, TipoDocumentoTesoreria tipo, Guid id, DateOnly fecha, CancellationToken ct)
    {
        switch (tipo)
        {
            case TipoDocumentoTesoreria.Factura:
                var factura = await _facturas.ObtenerAsync(id, ct).ConfigureAwait(false);
                return factura is null ? Fallo(Error.NoEncontrado("factura.no_encontrada", "La factura no existe."))
                    : NoSeCobra(factura) is { } porQue ? Fallo(porQue) : Resultado.Ok(De(factura));

            case TipoDocumentoTesoreria.Gasto:
                var gasto = await _gastos.ObtenerAsync(id, ct).ConfigureAwait(false);
                return gasto is null ? Fallo(Error.NoEncontrado("gasto.no_encontrado", "La factura de compra no existe."))
                    : await NoSePagaAsync(gasto, fecha, ct).ConfigureAwait(false) is { } motivo ? Fallo(motivo) : Resultado.Ok(await DeAsync(empresaId, gasto, ct).ConfigureAwait(false));

            default:
                var partida = await _cartera.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
                return partida is null ? Fallo(Error.NoEncontrado("cartera.no_encontrada", "La partida de cartera no existe.")) : Resultado.Ok(De(partida));
        }

        static Resultado<DocumentoDeTesoreria> Fallo(Error error) => Resultado.Fallo<DocumentoDeTesoreria>(error);
    }

    /// <summary>Solo se cobra la factura vigente: la anulada no se debe y la rectificada se cobra en su rectificativa. La que se hizo a cambio de tickets, en ellos.</summary>
    internal static Error? NoSeCobra(FacturaDto factura) => factura.EsCanje ? ReglasCanje.SeCobraEnSusTickets(factura.NumeroCompleto)
        : string.Equals(factura.Estado, "Emitida", StringComparison.OrdinalIgnoreCase) ? null
        : Error.Conflicto("factura.no_cobrable", $"La factura {factura.NumeroCompleto} está {factura.Estado.ToLowerInvariant()}: no admite cobros.");

    /// <summary>Lo anulado no se debe, lo que está sin aprobar aún no se ha aceptado y al proveedor con los pagos retenidos no se le paga hasta levantarlos.</summary>
    internal async Task<Error?> NoSePagaAsync(GastoDto gasto, DateOnly? fecha, CancellationToken ct) => !EstadosGasto.Computa(gasto.Estado)
        ? Error.Conflicto("gasto.no_pagable", $"La factura de compra {Nombre(gasto)} está {(gasto.Estado == nameof(EstadoGasto.Anulado) ? "anulada" : "pendiente de aprobación")}: no admite pagos.")
        : gasto.ProveedorId is { } proveedor ? await _bloqueos.ProveedorAsync(proveedor, ProcesoBloqueado.Pagos, fecha, ct).ConfigureAwait(false) : null;

    internal static string Nombre(GastoDto gasto) => gasto.NumeroCompleto ?? gasto.NumeroFacturaProveedor ?? gasto.Concepto;

    private static DocumentoDeTesoreria De(FacturaDto f) =>
        new(TipoDocumentoTesoreria.Factura, f.Id, f.NumeroCompleto, SentidoMovimiento.Cobro, f.ClienteId, f.ClienteNombre, f.Divisa, f.Total, f.EnDivisa?.Total,
            f.Vencimientos is { Count: > 0 } suyos ? suyos : [new VencimientoFacturaDto(1, f.FechaVencimiento, f.Total, f.EnDivisa?.Total)]) { CuentaBancariaId = f.CuentaCobro?.CuentaId };

    private async Task<DocumentoDeTesoreria> DeAsync(Guid empresaId, GastoDto g, CancellationToken ct)
    {
        var condiciones = g.ProveedorId is { } proveedor ? await _condiciones.ProveedorAsync(empresaId, proveedor, ct).ConfigureAwait(false) : null;
        return new DocumentoDeTesoreria(TipoDocumentoTesoreria.Gasto, g.Id, Nombre(g), SentidoMovimiento.Pago, g.ProveedorId, g.ProveedorTexto, g.Divisa, g.Total, g.TotalEnOtraMoneda,
            g.Plazos.Select(v => new VencimientoFacturaDto(v.Numero, v.Fecha, v.Importe, g.TotalEnOtraMoneda is null ? null : v.ImporteDivisa ?? g.TotalEnOtraMoneda)).ToList())
        {
            CuentaBancariaId = condiciones?.CuentaBancariaEmpresaId,
            CuentaContable = g.Dua is null ? null : DatosDua.CuentaDeAduana,
        };
    }

    private static DocumentoDeTesoreria De(PartidaCarteraInicial p) =>
        new(TipoDocumentoTesoreria.CarteraInicial, p.Id, string.IsNullOrWhiteSpace(p.Referencia) ? p.TerceroNombre : p.Referencia, p.Sentido, p.TerceroId, p.TerceroNombre, DivisasConocidas.Euro, p.Importe, null,
            [new VencimientoFacturaDto(1, p.Vencimiento, p.Importe)]);
}
