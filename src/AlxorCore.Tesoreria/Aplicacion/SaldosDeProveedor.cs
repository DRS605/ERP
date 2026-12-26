using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>
/// Lo que la empresa tiene a favor en una factura de compra: un abono del proveedor, o una rectificativa por menos de lo que ya se le había pagado. El proveedor lo devuelve o se descuenta de
/// otra factura suya.
/// </summary>
public sealed class SaldosDeProveedor : SaldosDeTercero, IAbonosDeProveedor
{
    private readonly IConsultaGastos _gastos;
    private readonly IConsultaFacturasCompra _facturas;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IConsultaTesoreria _tesoreria;
    private readonly IUnidadDeTrabajoTesoreria _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public SaldosDeProveedor(IConsultaGastos gastos, IConsultaFacturasCompra facturas, IRepositorioMovimientos movimientos, IRepositorioRemesas remesas, IConsultaTesoreria tesoreria,
        IUnidadDeTrabajoTesoreria unidadDeTrabajo, IConversorDivisa cambios, GestionCajas cajas, IControlBloqueoDocumentos periodos, IReloj reloj)
        : base(movimientos, remesas, unidadDeTrabajo, cambios, cajas, periodos, reloj) =>
        (_gastos, _facturas, _movimientos, _tesoreria, _unidadDeTrabajo, _reloj) = (gastos, facturas, movimientos, tesoreria, unidadDeTrabajo, reloj);

    private protected override TipoDocumentoTesoreria Tipo => TipoDocumentoTesoreria.Gasto;

    private protected override async Task<Resultado<DocumentoConSaldo>> LeerAsync(Guid empresaId, Guid facturaId, CancellationToken ct)
    {
        if (await _gastos.ObtenerAsync(facturaId, ct).ConfigureAwait(false) is not { } g)
        {
            return Resultado.Fallo<DocumentoConSaldo>(Error.NoEncontrado("gasto.no_encontrado", "La factura de compra no existe."));
        }

        var numero = g.NumeroCompleto ?? g.NumeroFacturaProveedor ?? g.Concepto;
        return !EstadosGasto.Computa(g.Estado)
            ? Resultado.Fallo<DocumentoConSaldo>(Error.Conflicto("gasto.no_pagable", $"La factura {numero} está {(g.Estado == nameof(EstadoGasto.Anulado) ? "anulada" : "pendiente de aprobación")}: no admite pagos."))
            : Resultado.Ok(new DocumentoConSaldo(g.Id, numero, Tercero(g.ProveedorId, g.ProveedorNif, g.ProveedorTexto), g.Divisa, g.Total,
                g.Plazos.Select(v => new VencimientoFacturaDto(v.Numero, v.Fecha, v.Importe, v.ImporteDivisa ?? g.TotalEnOtraMoneda)).ToList()) { TotalDivisa = g.TotalEnOtraMoneda });
    }

    // Sin ficha, el proveedor es su NIF o, a falta de él, su nombre.
    private static string? Tercero(Guid? id, string? nif, string? nombre) => id?.ToString() ?? (string.IsNullOrWhiteSpace(nif) ? string.IsNullOrWhiteSpace(nombre) ? null : nombre.Trim().ToUpperInvariant() : Nif.Compactar(nif));

    Task<decimal> IAbonosDeProveedor.DescontarAsync(Guid empresaId, Guid abonoId, IReadOnlyList<ParteDeAbono> rectificadas, CancellationToken ct) => DescontarAsync(empresaId, abonoId, rectificadas, ct);

    public async Task<bool> DeshacerAsync(Guid empresaId, Guid abonoId, CancellationToken ct = default)
    {
        await _unidadDeTrabajo.BloquearAsync(Turnos.De("saldo", abonoId), ct).ConfigureAwait(false);
        var suyos = await _movimientos.ListarAsync(TipoDocumentoTesoreria.Gasto, abonoId, ct).ConfigureAwait(false);
        if (suyos.Any(m => m.CompensacionId is null))
        {
            return false;
        }

        foreach (var movimiento in suyos.Count == 0 ? [] : await _movimientos.DeCompensacionesAsync(suyos.Select(m => m.CompensacionId!.Value).ToList(), ct).ConfigureAwait(false))
        {
            _movimientos.Eliminar(movimiento);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return true;
    }

    /// <summary>Las facturas del proveedor con las que se puede compensar esta, de la que vence antes a la que vence después.</summary>
    public async Task<Resultado<CompensablesDto>> CompensablesAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default)
    {
        var leida = await CuentaAsync(empresaId, facturaId, ct).ConfigureAwait(false);
        if (leida.EsFallo)
        {
            return Resultado.Fallo<CompensablesDto>(leida.Error);
        }

        var esta = leida.Valor;
        if (esta.Saldo == 0m || esta.Documento.Tercero is not { } tercero || await _gastos.ObtenerAsync(facturaId, ct).ConfigureAwait(false) is not { } factura)
        {
            return Resultado.Ok(new CompensablesDto(esta.AFavor, esta.Saldo, esta.Documento.Divisa, []));
        }

        var filtro = new FiltroFacturasCompra(ProveedorId: factura.ProveedorId, Situacion: esta.AFavor ? SituacionFacturaCompra.PorPagar : SituacionFacturaCompra.AFavor,
            Texto: factura.ProveedorId is null ? factura.ProveedorNif ?? factura.ProveedorTexto : null);
        var suyas = (await _facturas.ListarAsync(empresaId, filtro, _reloj.Hoy, ct).ConfigureAwait(false)).Facturas
            .Where(f => f.Id != facturaId && f.Divisa == esta.Documento.Divisa && Tercero(f.ProveedorId, f.ProveedorNif, f.Proveedor) == tercero).ToList();
        var ids = suyas.ConvertAll(f => f.Id);
        var enDivisa = esta.EnEuros ? null : await _tesoreria.LiquidadoDivisaPorDocumentosAsync(TipoDocumentoTesoreria.Gasto, ids, ct).ConfigureAwait(false);
        var enRemesa = await EnRemesaAsync(empresaId, ids, ct).ConfigureAwait(false);
        var filas = suyas.Select(f =>
            {
                var falta = enDivisa is null ? f.Pendiente : f.TotalDivisa - enDivisa.GetValueOrDefault(f.Id);
                return new FacturaCompensableDto(f.Id, f.Numero, f.Rectificativa ? "Rectificativa" : "Factura", f.FechaFactura, falta > 0m ? f.Vencimiento : null, enDivisa is null ? f.Total : f.TotalDivisa,
                    Redondeo.Dos(falta > 0m ? Math.Max(0m, falta - enRemesa.GetValueOrDefault(f.Id)) : falta)) { NumeroProveedor = f.NumeroProveedor };
            })
            .Where(f => esta.AFavor ? f.Saldo > 0m : f.Saldo < 0m)
            .OrderBy(f => f.Vencimiento ?? f.FechaEmision).ThenBy(f => f.NumeroCompleto, StringComparer.Ordinal)
            .Select(f => f with { Saldo = Math.Abs(f.Saldo) }).ToList();
        return Resultado.Ok(new CompensablesDto(esta.AFavor, esta.Saldo, esta.Documento.Divisa, filas));
    }
}
