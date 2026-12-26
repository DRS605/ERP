using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Una factura, de venta o de compra, que no va en euros.</summary>
/// <param name="Total">En euros, al cambio de la factura.</param>
/// <param name="Plazos">Sus vencimientos, en euros y en su moneda.</param>
internal sealed record DocumentoEnDivisa(TipoDocumentoTesoreria Tipo, Guid Id, string Numero, string Divisa, decimal Total, IReadOnlyList<VencimientoFacturaDto> Plazos);

/// <summary>El dinero que ha entrado o salido.</summary>
/// <param name="Euros">Los del banco. Cero, con el importe en su moneda: los del cambio de ese día.</param>
/// <param name="EnDivisa">Lo que se ha pagado en la moneda de la factura. Null: lo que salda son los euros, al cambio de la factura.</param>
/// <param name="CuentaBancariaId">Por qué cuenta propia pasa. Null = la que le corresponda al documento.</param>
internal sealed record DineroEnDivisa(decimal Euros, decimal? EnDivisa, DateOnly? Fecha, string? Metodo, Guid? TurnoCajaId, Guid? CuentaBancariaId = null);

/// <summary>Apunta el cobro o el pago de una factura que no va en euros: salda lo que se paga en su moneda, y aparte queda la diferencia de cambio.</summary>
internal sealed class MovimientosEnDivisa(IRepositorioMovimientos movimientos, IUnidadDeTrabajoTesoreria unidadDeTrabajo, IConversorDivisa cambios, IReloj reloj)
{
    public async Task<Resultado<SaldoDto>> RegistrarAsync(Guid empresaId, DocumentoEnDivisa documento, DineroEnDivisa dinero, CancellationToken ct)
    {
        var fecha = dinero.Fecha ?? reloj.Hoy;
        var euros = Redondeo.Dos(dinero.Euros);
        if (euros < 0m || (dinero.EnDivisa is { } escrito ? Redondeo.Dos(escrito) <= 0m : euros == 0m))
        {
            return Resultado.Fallo<SaldoDto>(Error.Validacion("movimiento.importe_invalido", "El importe debe ser mayor que cero."));
        }

        var sale = documento.Tipo == TipoDocumentoTesoreria.Gasto;
        if (dinero.EnDivisa is { } pagado && euros == 0m)
        {
            if (await cambios.AEurosAsync(empresaId, documento.Divisa, pagado, fecha, ct).ConfigureAwait(false) is not { } alDia)
            {
                return Resultado.Fallo<SaldoDto>(Error.Validacion("divisa.sin_tasa",
                    $"Sin tipo de cambio de {documento.Divisa} para el {fecha:dd/MM/yyyy}: indica el importe en euros {(sale ? "cargado por" : "ingresado en")} el banco."));
            }

            euros = alDia;
        }

        await unidadDeTrabajo.BloquearAsync(Turnos.De("saldo", documento.Id), ct).ConfigureAwait(false);
        var liquidado = await movimientos.SumaAsync(documento.Tipo, documento.Id, ct).ConfigureAwait(false);
        var liquidadoDivisa = await movimientos.SumaDivisaAsync(documento.Tipo, documento.Id, ct).ConfigureAwait(false);
        var asignado = (await movimientos.AsignadoPorVencimientoAsync(documento.Tipo, [documento.Id], ct).ConfigureAwait(false)).GetValueOrDefault(documento.Id);
        var deuda = new DeudaEnDivisa(documento.Divisa, RepartoVencimientos.EnDivisa(documento.Plazos, liquidadoDivisa, asignado?.EnDivisa)
            .Zip(RepartoVencimientos.Calcular(documento.Plazos, liquidado, asignado?.Euros), (suya, enEuros) => new PlazoEnDivisa(suya.Pendiente, enEuros.Pendiente)).ToList());
        var enDivisa = dinero.EnDivisa is { } suyo ? Redondeo.Dos(suyo) : deuda.EnSuMoneda(euros);
        var salda = dinero.EnDivisa is null ? euros : deuda.EurosQueSalda(enDivisa);
        if (enDivisa > deuda.Pendiente || salda > deuda.PendienteEuros)
        {
            return Resultado.Fallo<SaldoDto>(Error.Conflicto("movimiento.sobrepago",
                $"El importe supera lo pendiente de la factura {documento.Numero}: quedan {Redondeo.Formatear(Math.Max(0m, deuda.Pendiente))} {documento.Divisa}."));
        }

        var movimiento = Movimiento.Crear(empresaId, documento.Tipo, documento.Id, sale ? SentidoMovimiento.Pago : SentidoMovimiento.Cobro, salda, fecha, dinero.Metodo, reloj,
            new CobroEnDivisa(documento.Divisa, enDivisa, euros - salda));
        if (movimiento.EsFallo)
        {
            return Resultado.Fallo<SaldoDto>(movimiento.Error);
        }

        movimientos.Agregar(movimiento.Valor.EnCaja(dinero.TurnoCajaId).EnCuenta(dinero.CuentaBancariaId));
        await unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);

        var saldado = Redondeo.Dos(liquidado + salda);
        return Resultado.Ok(new SaldoDto(documento.Tipo.ToString(), documento.Id, documento.Total, saldado, Redondeo.Dos(documento.Total - saldado),
            Movimiento.DerivarEstado(documento.Total, saldado).ToString(), [MovimientoDto.Desde(movimiento.Valor)])
        {
            Divisa = documento.Divisa,
            PendienteDivisa = Redondeo.Dos(deuda.Pendiente - enDivisa),
        });
    }
}
