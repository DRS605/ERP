using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Un asiento que hay que anular.</summary>
/// <param name="Dia">El día en que dejó de valer. Null = se corrige en su propia fecha.</param>
public sealed record AsientoDeTesoreria(Guid EmpresaId, string OrigenTipo, Guid OrigenId, DateOnly? Dia = null);

/// <summary>
/// Manda a contabilizar los cobros, los pagos, los traspasos, los movimientos directos y los cierres de caja. Lo que se hace en una caja va en un solo asiento, el de su cierre, para que un día de
/// mostrador no sean cientos.
/// </summary>
public sealed class AsientosDeTesoreria
{
    private readonly IRepositorioOperaciones _operaciones;
    private readonly LectorDocumentos _documentos;
    private readonly IRepositorioCuentasBancarias _cuentas;
    private readonly IRepositorioCajas _cajas;
    private readonly IColaContabilizacion _cola;
    private readonly IReversionContable _reversion;
    private readonly IReloj _reloj;

    public AsientosDeTesoreria(IRepositorioOperaciones operaciones, LectorDocumentos documentos, IRepositorioCuentasBancarias cuentas, IRepositorioCajas cajas, IColaContabilizacion cola, IReversionContable reversion,
        IReloj reloj) =>
        (_operaciones, _documentos, _cuentas, _cajas, _cola, _reversion, _reloj) = (operaciones, documentos, cuentas, cajas, cola, reversion, reloj);

    /// <summary>Si la operación tiene asiento propio: no lo tienen las de una caja, que van en el de su cierre, ni las de antes de numerarlas.</summary>
    public static bool TieneElSuyo(OperacionTesoreria operacion)
    {
        ArgumentNullException.ThrowIfNull(operacion);
        return operacion is { Viva: true, TurnoCajaId: null, DestinoTurnoId: null } && operacion.Origen != OrigenOperacion.Anterior;
    }

    public Task AnularAsync(AsientoDeTesoreria asiento, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(asiento);
        return asiento.Dia is { } dia ? _reversion.RevertirElDiaAsync(asiento.EmpresaId, asiento.OrigenTipo, asiento.OrigenId, dia, ct)
            : _reversion.RevertirEnSuFechaAsync(asiento.EmpresaId, asiento.OrigenTipo, asiento.OrigenId, ct);
    }

    public async Task OperacionAsync(OperacionTesoreria operacion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(operacion);
        var plan = await PlanAsync(operacion.EmpresaId, ct).ConfigureAwait(false);
        await _cola.EncolarAsync(operacion.EmpresaId, new DocumentoContabilizable(SentidoContable.Tesoreria, OrigenesContabilizacion.Operacion, operacion.ContableId, operacion.NumeroCompleto, operacion.TerceroId,
            operacion.Tercero ?? string.Empty, operacion.Fecha, 0m, string.Empty, 0m, 0m, 0m, operacion.Importe) { Apuntes = De(operacion, plan) }, ct).ConfigureAwait(false);
    }

    /// <summary>El asiento de un cierre de caja: lo cobrado y lo pagado en ella, las entradas y salidas, lo que falta o sobra y lo que se retira.</summary>
    public async Task CierreAsync(TurnoCaja turno, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(turno);
        if (turno.ContableId is not { } id)
        {
            return;
        }

        var plan = await PlanAsync(turno.EmpresaId, ct).ConfigureAwait(false);
        var texto = $"Cierre {turno.Numero} de la caja {turno.CajaNombre}";
        var suya = plan.DeCaja(turno.CajaId);
        var apuntes = new List<ApunteContabilizable>();
        void Apuntar(string debe, string haber, decimal importe, string concepto)
        {
            // La misma cuenta en los dos lados no dice nada: la caja sin subcuenta propia y el efectivo de la empresa.
            if (importe != 0m && debe != haber)
            {
                apuntes.Add(new ApunteContabilizable(debe, importe, 0m, debe == suya ? texto : concepto));
                apuntes.Add(new ApunteContabilizable(haber, 0m, importe, haber == suya ? texto : concepto));
            }
        }

        foreach (var operacion in (await _operaciones.DeTurnoAsync(turno.Id, ct).ConfigureAwait(false)).Where(o => o.Viva))
        {
            if (operacion.Tipo == TipoOperacion.Traspaso)
            {
                // De una caja a otra, cada cierre lleva su mitad contra el efectivo de la empresa: no se cierran a la vez.
                var sale = operacion.TurnoCajaId == turno.Id;
                var (deBanco, deCaja) = sale ? (operacion.DestinoCuentaId, operacion.DestinoCajaId) : (operacion.CuentaBancariaId, operacion.CajaId);
                var otra = deCaja is null ? plan.De(deBanco, null) : CuentasDeTesoreria.Caja;
                Apuntar(sale ? otra : suya, sale ? suya : otra, operacion.ImporteDestino, operacion.NumeroCompleto);
                continue;
            }

            // El dinero, en una línea por cuenta; los tickets sin cliente, juntos.
            apuntes.AddRange(De(operacion, plan).Select((a, i) => i == 0 ? a with { Concepto = texto } : a.TerceroId is null && a.Cuenta == CuentasDeTesoreria.Clientes ? a with { Concepto = $"Cobros del cierre {turno.Numero}" } : a));
        }

        Apuntar(suya, CuentasDeTesoreria.Caja, turno.FondoAnterior is null ? turno.Fondo : 0m, "Fondo de apertura");
        foreach (var a in turno.Apuntes.Where(a => a.OperacionId is null))
        {
            var contra = a.Motivo switch
            {
                MotivoApunteCaja.Banco => plan.De(null, null),
                MotivoApunteCaja.Compra or MotivoApunteCaja.Otro => CuentasDeTesoreria.PendienteDeAplicar,
                MotivoApunteCaja.Anticipo => CuentasDeTesoreria.Anticipos,
                _ => CuentasDeTesoreria.Caja,
            };
            Apuntar(suya, contra, a.ConSigno, a.Concepto ?? (a.Motivo == MotivoApunteCaja.Cambio ? "Cambio" : a.Tipo == TipoApunteCaja.Entrada ? "Entrada en caja" : "Salida de caja"));
        }

        Diferencia(suya, turno.DiferenciaAlAbrir, "Diferencia de apertura");
        foreach (var r in turno.Recuento)
        {
            Diferencia(r.Metodo == TurnoCaja.Efectivo ? suya : plan.De(null, null), r.Diferencia, $"Diferencia de arqueo, {CobroMostrador.EnFrase(r.Metodo)}");
        }

        Apuntar(CuentasDeTesoreria.Caja, suya, turno.Retirado, "Efectivo retirado");
        if (apuntes.Count > 0)
        {
            await _cola.EncolarAsync(turno.EmpresaId, new DocumentoContabilizable(SentidoContable.Tesoreria, OrigenesContabilizacion.CierreCaja, id, texto, null, string.Empty, turno.Dia, 0m, string.Empty, 0m, 0m, 0m,
                turno.Cobrado) { Apuntes = apuntes }, ct).ConfigureAwait(false);
        }

        void Diferencia(string cuenta, decimal importe, string concepto) => Apuntar(cuenta, importe > 0m ? CuentasDeTesoreria.DiferenciaPositiva : CuentasDeTesoreria.DiferenciaNegativa, importe, concepto);
    }

    /// <summary>La ganancia o la pérdida que deja compensar dos facturas en otra moneda, cada una con su cambio.</summary>
    /// <param name="abono">El movimiento de la factura con saldo a favor, que es el que la lleva.</param>
    public async Task CompensacionAsync(Movimiento abono, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(abono);
        if (abono.CompensacionId is not { } id || abono.ResultadoCambio == 0m || await _documentos.LeerAsync(abono.EmpresaId, abono.TipoDocumento, abono.DocumentoId, ct).ConfigureAwait(false) is not { } documento)
        {
            return;
        }

        var texto = $"Compensación {documento.Numero}";
        await _cola.EncolarAsync(abono.EmpresaId, new DocumentoContabilizable(SentidoContable.Tesoreria, OrigenesContabilizacion.Compensacion, id, texto, documento.TerceroId, documento.Tercero ?? string.Empty, abono.Fecha,
            0m, string.Empty, 0m, 0m, 0m, abono.ResultadoCambio)
        {
            Apuntes = [new(documento.CuentaDeTerceros, abono.ResultadoCambio, 0m, texto, documento.TerceroId), Cambio(abono.ResultadoCambio, texto)],
        }, ct).ConfigureAwait(false);
    }

    /// <summary>El registro de un pagaré o de una letra: la deuda pasa a los efectos comerciales hasta que se cobra o se carga.</summary>
    public async Task EfectoAsync(Efecto efecto, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(efecto);
        if (efecto.ContableId is not { } id)
        {
            return;
        }

        var pago = efecto.Sentido == SentidoMovimiento.Pago;
        var apuntes = new List<ApunteContabilizable> { new(CuentasDeTesoreria.DeEfectos(efecto.Sentido), pago ? 0m : efecto.Importe, pago ? efecto.Importe : 0m, $"{efecto.Nombre} {efecto.Tercero}") };
        foreach (var p in efecto.Partidas)
        {
            var cuenta = (await _documentos.LeerAsync(efecto.EmpresaId, p.TipoDocumento, p.DocumentoId, ct).ConfigureAwait(false))?.CuentaDeTerceros ?? (pago ? CuentasDeTesoreria.Proveedores : CuentasDeTesoreria.Clientes);
            apuntes.Add(new ApunteContabilizable(cuenta, pago ? p.Importe : 0m, pago ? 0m : p.Importe, $"{efecto.Nombre} {p.Referencia}", efecto.TerceroId));
        }

        await _cola.EncolarAsync(efecto.EmpresaId, new DocumentoContabilizable(SentidoContable.Tesoreria, OrigenesContabilizacion.Efecto, id, efecto.Nombre, efecto.TerceroId, efecto.Tercero, efecto.FechaContable, 0m, string.Empty,
            0m, 0m, 0m, efecto.Importe) { Apuntes = apuntes }, ct).ConfigureAwait(false);
    }

    /// <summary>Lo que se añade a la deuda sin factura: los gastos de una devolución o los intereses de una renovación.</summary>
    public Task CargoAsync(PartidaCarteraInicial partida, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(partida);
        var texto = partida.Referencia ?? "Gastos de devolución";
        return _cola.EncolarAsync(partida.EmpresaId, new DocumentoContabilizable(SentidoContable.Tesoreria, OrigenesContabilizacion.CargoCliente, partida.Id, texto, partida.TerceroId, partida.TerceroNombre, partida.FechaEmision,
            0m, string.Empty, 0m, 0m, 0m, partida.Importe)
        {
            Apuntes = partida.Sentido == SentidoMovimiento.Pago
                ? [new(CuentasDeTesoreria.InteresesPagados, partida.Importe, 0m, texto), new(CuentasDeTesoreria.Proveedores, 0m, partida.Importe, texto, partida.TerceroId)]
                : [new(CuentasDeTesoreria.Clientes, partida.Importe, 0m, texto, partida.TerceroId),
                    new(partida.Origen == OrigenCartera.Intereses ? CuentasDeTesoreria.InteresesCobrados : CuentasDeTesoreria.DiferenciaPositiva, 0m, partida.Importe, texto)],
        }, ct);
    }

    /// <summary>Lo ganado con el cambio, en su cuenta, o lo perdido, en la suya.</summary>
    private static ApunteContabilizable Cambio(decimal resultado, string texto) =>
        resultado > 0m ? new(CuentasDeTesoreria.CambioPositivo, 0m, resultado, $"Diferencia de cambio, {texto}") : new(CuentasDeTesoreria.CambioNegativo, -resultado, 0m, $"Diferencia de cambio, {texto}");

    /// <summary>Los apuntes de una operación. Los importes negativos los pasa Contabilidad a la otra columna.</summary>
    private static List<ApunteContabilizable> De(OperacionTesoreria o, Plan plan)
    {
        var pago = o.Tipo == TipoOperacion.Pago;
        var texto = o.Partidas.Count == 1 ? $"{(pago ? "Pago" : "Cobro")} {o.Partidas[0].Numero}" : o.Conceptos.Count == 1 && o.Partidas.Count == 0 ? o.Conceptos[0].Descripcion : o.NumeroCompleto;
        var apuntes = new List<ApunteContabilizable> { new(plan.De(o.CuentaBancariaId, o.CajaId, o.Medio), o.EnSuCuenta, 0m, texto) };
        foreach (var p in o.Partidas)
        {
            var suyo = $"{(pago ? "Pago" : "Cobro")} {p.Numero}";
            var cuenta = p.Cuenta ?? (pago ? CuentasDeTesoreria.Proveedores : CuentasDeTesoreria.Clientes);
            apuntes.Add(new ApunteContabilizable(cuenta, pago ? p.Importe : 0m, pago ? 0m : p.Importe, suyo, p.Cuenta is null ? p.TerceroId : null));
            if (p.DiferenciaCambio != 0m)
            {
                apuntes.Add(Cambio(pago ? -p.DiferenciaCambio : p.DiferenciaCambio, p.Numero));
            }
        }

        if (o.Tipo == TipoOperacion.Traspaso)
        {
            apuntes.Add(new ApunteContabilizable(plan.De(o.DestinoCuentaId, o.DestinoCajaId), o.ImporteDestino, 0m, texto));
        }

        apuntes.AddRange(o.Conceptos.Select(c => new ApunteContabilizable(c.Cuenta, c.Importe, 0m, c.Descripcion)));
        return apuntes;
    }

    private async Task<Plan> PlanAsync(Guid empresaId, CancellationToken ct) =>
        new(await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false), await _cajas.ListarAsync(empresaId, ct).ConfigureAwait(false));

    /// <summary>Las subcuentas de las cuentas bancarias y las cajas de la empresa.</summary>
    private sealed class Plan(IReadOnlyList<CuentaBancaria> cuentas, IReadOnlyList<Caja> cajas)
    {
        public string DeCaja(Guid cajaId) => cajas.FirstOrDefault(c => c.Id == cajaId)?.Subcuenta ?? CuentasDeTesoreria.Caja;

        /// <summary>Sin decir cuál, la del banco predeterminado o, si se paga en efectivo, la de la caja de la empresa.</summary>
        public string De(Guid? cuentaId, Guid? cajaId, string? medio = null) => cajaId is { } caja ? DeCaja(caja)
            : cuentaId is { } id ? cuentas.FirstOrDefault(c => c.Id == id)?.Subcuenta ?? CuentasDeTesoreria.Banco
            : medio is not null && LimiteEfectivo.EsEfectivo(medio) ? CuentasDeTesoreria.Caja
            : cuentas.FirstOrDefault(c => c.Predeterminada)?.Subcuenta ?? CuentasDeTesoreria.Banco;
    }
}
