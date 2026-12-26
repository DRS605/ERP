using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Las remesas de adeudos: su lista, su ficha, su fichero y lo que se cambia de ellas antes de que el banco las liquide.</summary>
public sealed class GestionRemesas
{
    /// <summary>Las que caben en la lista.</summary>
    public const int MaximoEnLista = 1000;

    private readonly IRepositorioRemesas _remesas;
    private readonly IRepositorioCuentasBancarias _cuentas;
    private readonly IRepositorioOperaciones _operaciones;
    private readonly DeshacerRemesas _deshacer;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IReloj _reloj;

    public GestionRemesas(IRepositorioRemesas remesas, IRepositorioCuentasBancarias cuentas, IRepositorioOperaciones operaciones, DeshacerRemesas deshacer, IUnidadDeTrabajoTesoreria unidad, IReloj reloj) =>
        (_remesas, _cuentas, _operaciones, _deshacer, _unidad, _reloj) = (remesas, cuentas, operaciones, deshacer, unidad, reloj);

    public async Task<IReadOnlyList<RemesaDto>> ListarAsync(Guid empresaId, FiltroRemesas filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var nombres = (await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Alias);
        DateTimeOffset? desde = filtro.Desde is { } primero ? _reloj.Zona.Inicio(primero).ToUniversalTime() : null;
        DateTimeOffset? antesDe = filtro.Hasta is { } ultimo ? _reloj.Zona.Fin(ultimo).ToUniversalTime() : null;
        return (await _remesas.ResumirAsync(empresaId, filtro, desde, antesDe, MaximoEnLista, ct).ConfigureAwait(false))
            .Select(f => RemesaDto.Desde(f, f.CuentaBancariaId is { } cuenta ? nombres.GetValueOrDefault(cuenta) : null)).ToList();
    }

    public async Task<Resultado<RemesaDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _remesas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } remesa ? Resultado.Ok(await FichaAsync(remesa, ct).ConfigureAwait(false)) : NoExiste<RemesaDto>();

    public async Task<Resultado<FicheroRemesaDto>> FicheroAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _remesas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } remesa
            ? Resultado.Ok(new FicheroRemesaDto(remesa.NombreArchivo, remesa.Fichero, remesa.Formato == FormatoRemesa.SepaXml ? "application/xml" : "text/plain")) : NoExiste<FicheroRemesaDto>();

    public Task<Resultado<RemesaDto>> ModificarAsync(Guid empresaId, Guid id, ModificarRemesaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        return CambiarAsync(empresaId, id, remesa =>
        {
            var cambiada = remesa.EnModalidad(comando.Modalidad);
            if (cambiada.EsCorrecto)
            {
                remesa.Anotar(comando.Notas);
            }

            return Task.FromResult(cambiada.EsFallo ? cambiada.Error : null);
        }, ct);
    }

    /// <summary>Anota el día en que se entrega al banco.</summary>
    public Task<Resultado<RemesaDto>> PresentarAsync(Guid empresaId, Guid id, PresentarRemesaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        return CambiarAsync(empresaId, id, remesa =>
        {
            var hecho = remesa.Presentar(comando.Quitar ? null : _reloj.NoFutura(comando.Fecha));
            return Task.FromResult(hecho.EsFallo ? hecho.Error : null);
        }, ct);
    }

    /// <summary>Quita unos adeudos antes de entregarla: se rehace el fichero y sus vencimientos vuelven a estar libres.</summary>
    public Task<Resultado<RemesaDto>> QuitarAsync(Guid empresaId, Guid id, QuitarAdeudosComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        return CambiarAsync(empresaId, id, remesa =>
        {
            if (remesa.Formato != FormatoRemesa.SepaXml)
            {
                return Task.FromResult<Error?>(Error.Conflicto("remesa.formato_sin_cambios", $"La remesa nº {remesa.Numero} está en Cuaderno 19: anúlala y genérala de nuevo sin esos adeudos."));
            }

            var quitados = remesa.Quitar((comando.Adeudos ?? []).Distinct().ToList());
            if (quitados.EsFallo)
            {
                return Task.FromResult<Error?>(quitados.Error);
            }

            var ahora = _reloj.Ahora;
            var mensaje = FicheroAdeudos.Identificador(remesa.Numero, ahora);
            var (fichero, secuencias) = FicheroAdeudos.Quitar(remesa.Fichero, quitados.Valor.Select(l => l.IdentificadorAdeudo).ToHashSet(StringComparer.Ordinal), mensaje, ahora);
            remesa.AdjuntarFichero(remesa.NombreArchivo, fichero, mensaje);
            remesa.CambiarSecuencias(secuencias);
            return Task.FromResult<Error?>(null);
        }, ct);
    }

    /// <summary>Anula una remesa que el banco aún no ha liquidado.</summary>
    public Task<Resultado<RemesaDto>> AnularAsync(Guid empresaId, Guid id, MotivoRemesaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        return CambiarAsync(empresaId, id, remesa =>
        {
            var hecho = remesa.Anular(comando.Motivo, _reloj);
            return Task.FromResult(hecho.EsFallo ? hecho.Error : null);
        }, ct);
    }

    /// <summary>Deshace una devolución que no llegó a pasar por la cuenta: el adeudo vuelve a la remesa.</summary>
    public Task<Resultado<RemesaDto>> RestituirAsync(Guid empresaId, Guid id, Guid lineaId, CancellationToken ct = default) => CambiarAsync(empresaId, id, async remesa =>
    {
        var cargo = remesa.Lineas.FirstOrDefault(l => l.Id == lineaId)?.CargoGastosId;
        var linea = remesa.Restituir(lineaId);
        return linea.EsFallo ? linea.Error
            : await _deshacer.NoVuelvenAsync(empresaId, [VencimientoDeRemesa.De(linea.Valor, devuelto: false)], ct).ConfigureAwait(false) ?? (cargo is { } suyo ? await _deshacer.QuitarCargoAsync(empresaId, suyo, ct).ConfigureAwait(false) : null);
    }, ct);

    private async Task<Resultado<RemesaDto>> CambiarAsync(Guid empresaId, Guid id, Func<RemesaAdeudos, Task<Error?>> cambio, CancellationToken ct)
    {
        await _unidad.BloquearAsync(Turnos.De("remesa", id), ct).ConfigureAwait(false);
        if (await _remesas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } remesa)
        {
            return NoExiste<RemesaDto>();
        }

        if (await cambio(remesa).ConfigureAwait(false) is { } error)
        {
            return Resultado.Fallo<RemesaDto>(error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await FichaAsync(remesa, ct).ConfigureAwait(false));
    }

    internal async Task<RemesaDto> FichaAsync(RemesaAdeudos remesa, CancellationToken ct)
    {
        var cuentas = await _cuentas.ListarAsync(remesa.EmpresaId, ct).ConfigureAwait(false);
        var cuenta = CuentaDe(remesa, cuentas);
        var numeros = await _operaciones.NumerosAsync(remesa.Liquidaciones.Select(l => l.OperacionId).ToList(), ct).ConfigureAwait(false);
        var ficha = RemesaDto.Desde(remesa, cuentas.FirstOrDefault(c => c.Id == remesa.CuentaBancariaId)?.Alias);
        var condiciones = cuenta?.Condiciones ?? CondicionesBancarias.Ninguna;
        return ficha with
        {
            IvaComisiones = condiciones.IvaComisiones, EntidadConFicha = cuenta?.AcreedorId is not null,
            Liquidaciones = remesa.Liquidaciones.Select(l => new LiquidacionRemesaDto(l.Tipo, l.Fecha, l.Adeudos, l.Nominal, l.Intereses, l.Comisiones, l.Liquido, l.OperacionId, numeros.GetValueOrDefault(l.OperacionId))).ToList(),
            Lineas = ficha.Lineas!.Select(l => l.Estado == nameof(EstadoLineaRemesa.Incluida) ? l with { GastosPropuestos = CalculoLiquidacion.Devolucion(condiciones, l.Importe) } : l).ToList(),
        };
    }

    /// <summary>La cuenta en la que se abona. Si se generó con los datos de cobro de la empresa, la de ese IBAN o la predeterminada.</summary>
    internal static CuentaBancaria? CuentaDe(RemesaAdeudos remesa, IReadOnlyList<CuentaBancaria> cuentas) =>
        cuentas.FirstOrDefault(c => c.Id == remesa.CuentaBancariaId) ?? cuentas.FirstOrDefault(c => c.Iban == remesa.IbanAbono) ?? cuentas.FirstOrDefault(c => c.Predeterminada);

    internal static Resultado<T> NoExiste<T>() => Resultado.Fallo<T>(Error.NoEncontrado("remesa.no_encontrada", "La remesa no existe."));
}

/// <summary>Lo que cobra el banco según las condiciones pactadas.</summary>
internal static class CalculoLiquidacion
{
    /// <summary>La comisión por gestionar el cobro y el gasto por presentar la remesa, sin IVA.</summary>
    /// <param name="primera">El gasto de la remesa se cobra una vez.</param>
    public static decimal Gestion(CondicionesBancarias c, IEnumerable<decimal> importes, bool primera) =>
        Redondeo.Dos(importes.Sum(i => Comision(i, c.GestionPorcentaje, c.GestionMinimo)) + (primera ? c.GastoRemesa ?? 0m : 0m));

    /// <summary>Los intereses por anticipar cada adeudo hasta que se cobra, con el año de 360 días, y la comisión.</summary>
    public static (decimal Intereses, decimal Comisiones) Descuento(CondicionesBancarias c, IReadOnlyCollection<(decimal Importe, DateOnly Cargo)> adeudos, DateOnly fecha) =>
        (Redondeo.Dos(adeudos.Sum(a => a.Importe * (c.DescuentoInteres ?? 0m) / 100m * Math.Max(Math.Max(a.Cargo.DayNumber - fecha.DayNumber, 0), c.DescuentoDiasMinimos ?? 0) / 360m)),
            Redondeo.Dos(adeudos.Sum(a => Comision(a.Importe, c.DescuentoPorcentaje, c.DescuentoMinimo)) + (c.GastoRemesa ?? 0m)));

    /// <summary>Lo que cobra por devolver un adeudo, con su IVA.</summary>
    public static decimal Devolucion(CondicionesBancarias c, decimal importe) => Redondeo.Dos(Comision(importe, c.DevolucionPorcentaje, c.DevolucionMinimo) * (1m + (c.IvaComisiones ?? 0m) / 100m));

    public static decimal Iva(CondicionesBancarias c, decimal comisiones) => Redondeo.Dos(comisiones * (c.IvaComisiones ?? 0m) / 100m);

    private static decimal Comision(decimal importe, decimal? porcentaje, decimal? minimo) => Redondeo.Dos(Math.Max(importe * (porcentaje ?? 0m) / 100m, minimo ?? 0m));
}

/// <summary>
/// Deja una remesa o un efecto como estaban cuando se anula la operación de una de sus liquidaciones: lo cobrado vuelve a estar por cobrar y lo devuelto, en la remesa o en la cartera, sin los
/// gastos que se reclamaban al cliente.
/// </summary>
public sealed class DeshacerRemesas
{
    private readonly IRepositorioRemesas _remesas;
    private readonly IRepositorioRemesasPago _pagos;
    private readonly IRepositorioEfectos _efectos;
    private readonly CoberturaDeEfectos _cobertura;
    private readonly IRepositorioCarteraInicial _cartera;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly LectorDocumentos _documentos;
    private readonly IAvisosPeticion _avisos;
    private readonly IReloj _reloj;

    public DeshacerRemesas(IRepositorioRemesas remesas, IRepositorioRemesasPago pagos, IRepositorioEfectos efectos, CoberturaDeEfectos cobertura, IRepositorioCarteraInicial cartera, IRepositorioMovimientos movimientos,
        LectorDocumentos documentos, IAvisosPeticion avisos, IReloj reloj) =>
        (_remesas, _pagos, _efectos, _cobertura, _cartera, _movimientos, _documentos, _avisos, _reloj) = (remesas, pagos, efectos, cobertura, cartera, movimientos, documentos, avisos, reloj);

    /// <summary>Por qué no se puede anular la operación. Null si se puede.</summary>
    internal async Task<Error?> NoSeDeshaceAsync(OperacionTesoreria operacion, IReadOnlyList<Movimiento> movimientos, CancellationToken ct)
    {
        var ids = movimientos.Select(m => m.Id).ToHashSet();
        if (operacion.Origen == OrigenOperacion.RemesaPago)
        {
            return (await DePagosAsync(operacion, ct).ConfigureAwait(false))?.NoSeDeshace(ids);
        }

        if (operacion.Origen == OrigenOperacion.Efecto)
        {
            return (await _efectos.DeOperacionAsync(operacion.EmpresaId, operacion.Id, ct).ConfigureAwait(false)).Select(e => e.NoSeDeshace(operacion.Id)).FirstOrDefault(e => e is not null);
        }

        return (await DeAsync(operacion, ids, ct).ConfigureAwait(false)).Select(r => r.NoSeDeshace(operacion.Id, ids)).FirstOrDefault(e => e is not null);
    }

    /// <summary>Se guarda con la anulación de la operación.</summary>
    internal async Task<Error?> EjecutarAsync(OperacionTesoreria operacion, IReadOnlyList<Movimiento> movimientos, CancellationToken ct)
    {
        var ids = movimientos.Select(m => m.Id).ToHashSet();
        if (operacion.Origen == OrigenOperacion.RemesaPago)
        {
            return await DePagosAsync(operacion, ct).ConfigureAwait(false) is { } suya ? await PagosAsync(suya, operacion.Id, ids, ct).ConfigureAwait(false) : null;
        }

        if (operacion.Origen == OrigenOperacion.Efecto)
        {
            return await EfectosAsync(operacion, ct).ConfigureAwait(false);
        }

        foreach (var remesa in await DeAsync(operacion, ids, ct).ConfigureAwait(false))
        {
            var facturada = remesa.Facturas.Any(f => f.OperacionId == operacion.Id);
            var cargos = remesa.Lineas.Where(l => l.OperacionDevolucionId == operacion.Id).Select(l => l.CargoGastosId).OfType<Guid>().ToList();
            var hecho = remesa.Deshacer(operacion.Id, ids);
            if (hecho.EsFallo)
            {
                return hecho.Error;
            }

            if (await NoVuelvenAsync(remesa.EmpresaId, hecho.Valor.Select(l => VencimientoDeRemesa.De(l, devuelto: false)).ToList(), ct).ConfigureAwait(false) is { } no)
            {
                return no;
            }

            foreach (var cargo in cargos)
            {
                if (await QuitarCargoAsync(remesa.EmpresaId, cargo, ct).ConfigureAwait(false) is { } cobrado)
                {
                    return cobrado;
                }
            }

            if (facturada)
            {
                AvisarDeLaFactura();
            }
        }

        return null;
    }

    private async Task<Error?> EfectosAsync(OperacionTesoreria operacion, CancellationToken ct)
    {
        foreach (var efecto in await _efectos.DeOperacionAsync(operacion.EmpresaId, operacion.Id, ct).ConfigureAwait(false))
        {
            var cargo = operacion.Id == efecto.OperacionDevolucionId ? efecto.CargoGastosId : null;
            var hecho = efecto.Deshacer(operacion.Id, _reloj.Hoy);
            if (hecho.EsFallo)
            {
                return hecho.Error;
            }

            // Si ya se ha saldado, remesado o documentado de otra forma, la devolución no se puede deshacer.
            if (((hecho.Valor ? await _cobertura.NoVuelveAsync(efecto, ct).ConfigureAwait(false) : null)
                    ?? (cargo is { } suyo ? await QuitarCargoAsync(efecto.EmpresaId, suyo, ct).ConfigureAwait(false) : null)) is { } no)
            {
                return no;
            }
        }

        return null;
    }

    private async Task<Error?> PagosAsync(RemesaPago remesa, Guid operacionId, HashSet<Guid> movimientos, CancellationToken ct)
    {
        var facturada = remesa.Facturas.Any(f => f.OperacionId == operacionId);
        var hecho = remesa.Deshacer(operacionId, movimientos);
        var error = hecho.EsFallo ? hecho.Error
            : await NoVuelvenAsync(remesa.EmpresaId, hecho.Valor.Select(l => VencimientoDeRemesa.De(l, devuelto: false)).ToList(), ct, pagos: true).ConfigureAwait(false);
        if (error is null && facturada)
        {
            AvisarDeLaFactura();
        }

        return error;
    }

    private void AvisarDeLaFactura() => _avisos.Avisar("La factura de la entidad con las comisiones sigue registrada: anúlala en Facturas de compra si no procede.");

    private Task<RemesaPago?> DePagosAsync(OperacionTesoreria operacion, CancellationToken ct) => _pagos.ObtenerAsync(operacion.EmpresaId, operacion.OrigenId ?? Guid.Empty, ct);

    /// <summary>Quita de la cartera los gastos que se reclamaban al cliente, si no los ha pagado.</summary>
    internal async Task<Error?> QuitarCargoAsync(Guid empresaId, Guid cargo, CancellationToken ct)
    {
        if (await _cartera.ObtenerAsync(empresaId, cargo, ct).ConfigureAwait(false) is not { } partida)
        {
            return null;
        }

        if (await _movimientos.SumaAsync(TipoDocumentoTesoreria.CarteraInicial, cargo, ct).ConfigureAwait(false) != 0m)
        {
            return Error.Conflicto("cartera.con_movimientos", $"«{partida.Referencia}» de {partida.TerceroNombre} ya está cobrado: anula antes ese cobro.");
        }

        _cartera.Eliminar(partida);
        return null;
    }

    /// <summary>Si el vencimiento de un adeudo devuelto o de un pago rechazado ya se ha vuelto a remesar o se ha saldado, no puede volver a su remesa.</summary>
    internal async Task<Error?> NoVuelvenAsync(Guid empresaId, IReadOnlyList<VencimientoDeRemesa> lineas, CancellationToken ct, bool pagos = false)
    {
        if (lineas.Count == 0)
        {
            return null;
        }

        var vivas = await _remesas.LineasVivasAsync(empresaId, lineas.Select(l => l.DocumentoId).Distinct().ToList(), ct).ConfigureAwait(false);
        foreach (var l in lineas)
        {
            if (vivas.FirstOrDefault(v => v.Tipo == l.Tipo && v.DocumentoId == l.DocumentoId && v.NumeroVencimiento == l.Vencimiento && (!pagos || v.MovimientoId is null)) is { } otra)
            {
                return Error.Conflicto("remesa.vencimiento_remesado", otra.Efecto is null ? $"{l.Descripcion} ya está en {otra.Donde}." : $"{l.Descripcion} {otra.Situacion}.");
            }
        }

        foreach (var documento in lineas.GroupBy(l => (l.Tipo, l.DocumentoId)))
        {
            var total = (await _documentos.LeerAsync(empresaId, documento.Key.Tipo, documento.Key.DocumentoId, ct).ConfigureAwait(false))?.Total ?? 0m;
            var (pendiente, importe) = (Redondeo.Dos(total - await _movimientos.SumaAsync(documento.Key.Tipo, documento.Key.DocumentoId, ct).ConfigureAwait(false)), documento.Sum(l => l.Importe));
            if (importe < 0m ? pendiente > importe : pendiente < importe)
            {
                return pagos ? Error.Conflicto("remesa.ya_pagado", $"{documento.First().Descripcion} ya se ha pagado después de su rechazo: anula antes ese pago.")
                    : Error.Conflicto("remesa.ya_cobrado", $"{documento.First().Descripcion} ya se ha cobrado después de su devolución: anula antes ese cobro.");
            }
        }

        return null;
    }

    private async Task<IReadOnlyList<RemesaAdeudos>> DeAsync(OperacionTesoreria operacion, HashSet<Guid> movimientos, CancellationToken ct)
    {
        if (operacion is { Origen: OrigenOperacion.Remesa, OrigenId: { } suya })
        {
            return await _remesas.ObtenerAsync(operacion.EmpresaId, suya, ct).ConfigureAwait(false) is { } remesa ? [remesa] : [];
        }

        return movimientos.Count == 0 ? [] : await _remesas.DeCobrosAsync(operacion.EmpresaId, movimientos, ct).ConfigureAwait(false);
    }
}
