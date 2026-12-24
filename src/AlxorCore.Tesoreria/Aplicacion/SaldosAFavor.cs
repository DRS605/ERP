using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Datos para devolverle dinero a un cliente de una factura en la que tiene saldo a favor.</summary>
/// <param name="Importe">Los euros que salen del banco o de la caja. Con <paramref name="ImporteDivisa"/> puede ir a cero: se toman al cambio de ese día.</param>
/// <param name="ImporteDivisa">Lo que se le devuelve en la moneda de la factura, si no es el euro.</param>
/// <param name="CajaId">De qué caja sale, que tiene que estar abierta. Null = de ninguna.</param>
public sealed record DevolverSaldoComando(decimal Importe, DateOnly? Fecha = null, string? Metodo = null, decimal? ImporteDivisa = null, Guid? CajaId = null);

/// <summary>Con qué facturas se compensa una, y cuánto de cada una.</summary>
public sealed record CompensarFacturaComando(IReadOnlyList<FacturaQueCompensa> Facturas, DateOnly? Fecha = null);

/// <param name="Importe">En la moneda de las dos.</param>
public sealed record FacturaQueCompensa(Guid FacturaId, decimal Importe);

/// <summary>Una factura del mismo cliente con la que se puede compensar otra.</summary>
/// <param name="Vencimiento">Cuándo vence lo primero que le falta por pagar. Null si lo que tiene es saldo a favor.</param>
/// <param name="Saldo">Lo que se puede compensar de ella, en su moneda: lo que falta por pagar sin lo que ya va en una remesa, o lo que tiene a favor.</param>
public sealed record FacturaCompensableDto(Guid Id, string NumeroCompleto, string Tipo, DateOnly FechaEmision, DateOnly? Vencimiento, decimal Total, decimal Saldo);

/// <summary>Con qué se puede compensar una factura.</summary>
/// <param name="AFavor">La factura tiene saldo a favor del cliente, y se descuenta de las que le falta por pagar. Si no, es al revés.</param>
/// <param name="Saldo">Lo que se puede compensar de ella, en su moneda.</param>
public sealed record CompensablesDto(bool AFavor, decimal Saldo, string Divisa, IReadOnlyList<FacturaCompensableDto> Facturas);

/// <summary>
/// Lo que un cliente tiene a favor en una factura: un abono, o una rectificativa por menos de lo que ya había pagado. Se le devuelve el dinero o se le
/// descuenta de otra factura suya.
/// </summary>
public sealed class SaldosAFavor : ICompensacionAbonos
{
    private readonly IConsultaFacturas _facturas;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioRemesas _remesas;
    private readonly IConsultaTesoreria _tesoreria;
    private readonly IUnidadDeTrabajoTesoreria _unidadDeTrabajo;
    private readonly IConversorDivisa _cambios;
    private readonly GestionCajas _cajas;
    private readonly IReloj _reloj;

    public SaldosAFavor(IConsultaFacturas facturas, IRepositorioMovimientos movimientos, IRepositorioRemesas remesas, IConsultaTesoreria tesoreria,
        IUnidadDeTrabajoTesoreria unidadDeTrabajo, IConversorDivisa cambios, GestionCajas cajas, IReloj reloj)
    {
        _cajas = cajas;
        _facturas = facturas;
        _movimientos = movimientos;
        _remesas = remesas;
        _tesoreria = tesoreria;
        _unidadDeTrabajo = unidadDeTrabajo;
        _cambios = cambios;
        _reloj = reloj;
    }

    /// <summary>De una factura en euros, lo que falta por pagar sin lo que ya va en una remesa o, en negativo, lo que el cliente tiene a favor. Cero si está saldada o ya no vale.</summary>
    internal async Task<decimal> SaldoAsync(Guid empresaId, Guid facturaId, CancellationToken ct) =>
        await CuentaAsync(empresaId, facturaId, ct).ConfigureAwait(false) is { EsCorrecto: true, Valor: { EnEuros: true } cuenta } ? cuenta.AFavor ? -cuenta.Saldo : cuenta.Saldo : 0m;

    /// <summary>Apunta el dinero que se le devuelve al cliente.</summary>
    public async Task<Resultado> DevolverAsync(Guid empresaId, Guid facturaId, DevolverSaldoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var caja = await _cajas.TurnoParaAsync(empresaId, comando.CajaId, comando.Metodo, ct).ConfigureAwait(false);
        if (caja.EsFallo)
        {
            return Resultado.Fallo(caja.Error);
        }

        await _unidadDeTrabajo.BloquearAsync(Turnos.De("saldo", facturaId), ct).ConfigureAwait(false);
        var leido = await CuentaAsync(empresaId, facturaId, ct).ConfigureAwait(false);
        if (leido.EsFallo)
        {
            return Resultado.Fallo(leido.Error);
        }

        var cuenta = leido.Valor;
        if (!cuenta.AFavor)
        {
            return Resultado.Fallo(SinSaldoAFavor(cuenta.Factura));
        }

        var fecha = comando.Fecha ?? _reloj.Hoy;
        var euros = Redondeo.Dos(comando.Importe);
        var suyo = cuenta.EnEuros ? euros : Redondeo.Dos(comando.ImporteDivisa ?? 0m);
        if (suyo <= 0m || euros < 0m)
        {
            return Resultado.Fallo(Error.Validacion("movimiento.importe_invalido", "El importe debe ser mayor que cero."));
        }

        if (cuenta.EnEuros && comando.ImporteDivisa is not null)
        {
            return Resultado.Fallo(Error.Validacion("movimiento.no_divisa", $"La factura {cuenta.Factura.NumeroCompleto} está en euros: se devuelve en euros."));
        }

        if (suyo > cuenta.Saldo)
        {
            return Resultado.Fallo(Error.Conflicto("movimiento.devolucion_excesiva",
                $"El cliente solo tiene {Redondeo.Formatear(cuenta.Saldo)} {cuenta.Factura.Divisa} a favor en la factura {cuenta.Factura.NumeroCompleto}."));
        }

        if (euros == 0m)
        {
            if (await _cambios.AEurosAsync(empresaId, cuenta.Factura.Divisa, suyo, fecha, ct).ConfigureAwait(false) is not { } alDia)
            {
                return Resultado.Fallo(Error.Validacion("divisa.sin_tasa",
                    $"No hay un tipo de cambio de {cuenta.Factura.Divisa} para el {fecha:dd/MM/yyyy}: di cuántos euros han salido del banco."));
            }

            euros = alDia;
        }

        var salda = cuenta.Salda(suyo);
        var movimiento = Movimiento.Devolver(empresaId, facturaId, salda.Euros, fecha, comando.Metodo, _reloj,
            salda.EnDivisa is { } enDivisa ? new CobroEnDivisa(cuenta.Factura.Divisa, enDivisa, euros - salda.Euros) : null);
        if (movimiento.EsFallo)
        {
            return Resultado.Fallo(movimiento.Error);
        }

        _movimientos.Agregar(movimiento.Valor.EnCaja(caja.Valor));
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Descuenta unas facturas de otra: la que tiene saldo a favor de las que le falta por pagar al cliente, o al revés.</summary>
    public async Task<Resultado> CompensarAsync(Guid empresaId, Guid facturaId, CompensarFacturaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var con = (comando.Facturas ?? []).Where(f => f.Importe != 0m).ToList();
        if (con.Count == 0)
        {
            return Resultado.Fallo(Error.Validacion("compensacion.sin_facturas", "Elige con qué facturas se compensa."));
        }

        if (con.Exists(f => f.Importe < 0m) || con.Exists(f => f.FacturaId == facturaId) || con.DistinctBy(f => f.FacturaId).Count() != con.Count)
        {
            return Resultado.Fallo(Error.Validacion("compensacion.no_valida", "Cada factura se compensa una vez, con un importe mayor que cero."));
        }

        // Siempre en el mismo orden, para que dos compensaciones cruzadas no se esperen la una a la otra.
        foreach (var id in con.Select(f => f.FacturaId).Append(facturaId).Order())
        {
            await _unidadDeTrabajo.BloquearAsync(Turnos.De("saldo", id), ct).ConfigureAwait(false);
        }

        var leida = await CuentaAsync(empresaId, facturaId, ct).ConfigureAwait(false);
        if (leida.EsFallo)
        {
            return Resultado.Fallo(leida.Error);
        }

        var esta = leida.Valor;
        var fecha = comando.Fecha ?? _reloj.Hoy;
        var movimientos = new List<Movimiento>();
        foreach (var otra in con)
        {
            var suya = await CuentaAsync(empresaId, otra.FacturaId, ct).ConfigureAwait(false);
            if (suya.EsFallo)
            {
                return Resultado.Fallo(suya.Error);
            }

            if (Comprobar(esta, suya.Valor, Redondeo.Dos(otra.Importe)) is { } error)
            {
                return Resultado.Fallo(error);
            }

            var importe = Redondeo.Dos(otra.Importe);
            var (aFavor, pendiente) = esta.AFavor ? (esta, suya.Valor) : (suya.Valor, esta);
            var hecha = Movimiento.Compensar(empresaId, aFavor.Factura.Id, aFavor.Salda(importe), pendiente.Factura.Id, pendiente.Salda(importe),
                aFavor.EnEuros ? null : aFavor.Factura.Divisa, fecha, _reloj);
            if (hecha.EsFallo)
            {
                return Resultado.Fallo(hecha.Error);
            }

            movimientos.AddRange([hecha.Valor.AFavor, hecha.Valor.Pendiente]);
            esta = esta.Menos(importe);
        }

        movimientos.ForEach(_movimientos.Agregar);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>
    /// Descuenta un abono recién hecho de lo que falte por pagar de las facturas que corrige: de cada una lo suyo y, si alguna ya estaba pagada, de las otras. Lo que ya se había pagado, o va en una remesa, se queda a favor del cliente.
    /// </summary>
    /// <returns>Lo compensado, en la moneda de las dos.</returns>
    public async Task<decimal> DescontarAbonoAsync(Guid empresaId, Guid abonoId, IReadOnlyList<ParteDeAbono> corregidas, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(corregidas);
        var abono = await CuentaAsync(empresaId, abonoId, ct).ConfigureAwait(false);
        if (abono.EsFallo || !abono.Valor.AFavor)
        {
            return 0m;
        }

        var deben = new List<(Guid Id, decimal Falta, decimal Quita)>();
        foreach (var parte in corregidas)
        {
            if (await CuentaAsync(empresaId, parte.FacturaId, ct).ConfigureAwait(false) is { EsCorrecto: true, Valor: { AFavor: false, Saldo: > 0m and var falta } })
            {
                deben.Add((parte.FacturaId, falta, Math.Max(0m, parte.Importe)));
            }
        }

        var queda = abono.Valor.Saldo;
        var importes = deben.ConvertAll(d => Tomar(Math.Min(d.Falta, d.Quita)));
        var con = deben.Select((d, i) => new FacturaQueCompensa(d.Id, importes[i] + Tomar(d.Falta - importes[i]))).Where(c => c.Importe > 0m).ToList();

        decimal Tomar(decimal hasta)
        {
            var toma = Math.Min(queda, hasta);
            queda -= toma;
            return toma;
        }

        return con.Count > 0 && (await CompensarAsync(empresaId, abonoId, new CompensarFacturaComando(con), ct).ConfigureAwait(false)).EsCorrecto ? con.Sum(c => c.Importe) : 0m;
    }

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
        var (fecha, divisa) = (esta.Factura.FechaEmision, esta.EnEuros ? null : esta.Factura.Divisa);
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
        if (esta.Saldo == 0m || esta.Factura.ClienteId is not { } clienteId)
        {
            return Resultado.Ok(new CompensablesDto(esta.AFavor, esta.Saldo, esta.Factura.Divisa, []));
        }

        var suyas = (await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(f => f.Id != facturaId && f.ClienteId == clienteId && EstadosVentaFactura.Cuenta(f.Estado) && f.Divisa == esta.Factura.Divisa).ToList();
        var ids = suyas.ConvertAll(f => f.Id);
        var cobrado = await _tesoreria.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Factura, ids, ct).ConfigureAwait(false);
        var enDivisa = await _tesoreria.LiquidadoDivisaPorDocumentosAsync(TipoDocumentoTesoreria.Factura, ids, ct).ConfigureAwait(false);
        var vencimientos = await _facturas.VencimientosPorFacturaAsync(empresaId, ids, ct).ConfigureAwait(false);
        var enRemesa = await EnRemesaAsync(empresaId, ids, ct).ConfigureAwait(false);

        var filas = suyas.Select(f =>
            {
                var falta = f.TotalDivisa is { } total ? total - enDivisa.GetValueOrDefault(f.Id) : f.Total - cobrado.GetValueOrDefault(f.Id);
                var libre = falta > 0m ? Math.Max(0m, falta - enRemesa.GetValueOrDefault(f.Id)) : falta;
                var vence = falta <= 0m ? null : CarteraMultiplazo.PendientePorVencimiento(f.Id, f.Total, f.FechaVencimiento, cobrado.GetValueOrDefault(f.Id), vencimientos)
                    .Where(v => v.Pendiente > 0m).Select(v => (DateOnly?)v.Fecha).FirstOrDefault();
                return new FacturaCompensableDto(f.Id, f.NumeroCompleto, f.Tipo, f.FechaEmision, vence, f.TotalDivisa ?? f.Total, Redondeo.Dos(libre));
            })
            .Where(f => esta.AFavor ? f.Saldo > 0m : f.Saldo < 0m)
            .OrderBy(f => f.Vencimiento ?? f.FechaEmision).ThenBy(f => f.NumeroCompleto, StringComparer.Ordinal)
            .Select(f => f with { Saldo = Math.Abs(f.Saldo) })
            .ToList();
        return Resultado.Ok(new CompensablesDto(esta.AFavor, esta.Saldo, esta.Factura.Divisa, filas));
    }

    private static Error? Comprobar(CuentaDeFactura esta, CuentaDeFactura otra, decimal importe)
    {
        if (!esta.AFavor && !otra.AFavor)
        {
            return SinSaldoAFavor(otra.Factura);
        }

        if (esta.AFavor && otra.AFavor)
        {
            return Error.Conflicto("compensacion.sin_pendiente", $"En la factura {otra.Factura.NumeroCompleto} no queda nada por pagar.");
        }

        if (esta.Factura.ClienteId is null || esta.Factura.ClienteId != otra.Factura.ClienteId)
        {
            return Error.Conflicto("compensacion.otro_cliente", $"Las facturas {esta.Factura.NumeroCompleto} y {otra.Factura.NumeroCompleto} no son del mismo cliente.");
        }

        if (esta.Factura.Divisa != otra.Factura.Divisa)
        {
            return Error.Conflicto("compensacion.otra_divisa",
                $"La factura {esta.Factura.NumeroCompleto} está en {esta.Factura.Divisa} y la {otra.Factura.NumeroCompleto} en {otra.Factura.Divisa}: devuélvele el dinero de una y cobra la otra.");
        }

        var corta = importe > esta.Saldo ? esta : importe > otra.Saldo ? otra : null;
        return corta is null ? null
            : corta.EnRemesa > 0m ? Error.Conflicto("factura.en_remesa",
                $"De la factura {corta.Factura.NumeroCompleto} quedan {Redondeo.Formatear(corta.EnRemesa)} € en una remesa que el banco aún puede cargar: solo se pueden compensar {Redondeo.Formatear(corta.Saldo)} {corta.Factura.Divisa}.")
            : Error.Conflicto("compensacion.excesiva",
                $"De la factura {corta.Factura.NumeroCompleto} solo se pueden compensar {Redondeo.Formatear(corta.Saldo)} {corta.Factura.Divisa}.");
    }

    private static Error SinSaldoAFavor(FacturaDto factura) =>
        Error.Conflicto("factura.sin_saldo_a_favor", $"El cliente no tiene nada a favor en la factura {factura.NumeroCompleto}.");

    /// <summary>Cómo está la cuenta de una factura que vale.</summary>
    private async Task<Resultado<CuentaDeFactura>> CuentaAsync(Guid empresaId, Guid facturaId, CancellationToken ct)
    {
        if (await _facturas.ObtenerAsync(facturaId, ct).ConfigureAwait(false) is not { } factura)
        {
            return Resultado.Fallo<CuentaDeFactura>(Error.NoEncontrado("factura.no_encontrada", "La factura no existe."));
        }

        if (factura.EsCanje)
        {
            return Resultado.Fallo<CuentaDeFactura>(ReglasCanje.SeCobraEnSusTickets(factura.NumeroCompleto));
        }

        if (!EstadosVentaFactura.Cuenta(factura.Estado))
        {
            return Resultado.Fallo<CuentaDeFactura>(Error.Conflicto("factura.no_cobrable", $"La factura {factura.NumeroCompleto} está {factura.Estado.ToLowerInvariant()}: no admite cobros."));
        }

        var cobrado = await _movimientos.SumaAsync(TipoDocumentoTesoreria.Factura, facturaId, ct).ConfigureAwait(false);
        var falta = Redondeo.Dos(factura.Total - cobrado);
        IReadOnlyList<VencimientoFacturaDto> plazos = factura.Vencimientos is { Count: > 0 } suyos ? suyos : [new VencimientoFacturaDto(1, factura.FechaVencimiento, factura.Total, factura.EnDivisa?.Total)];
        if (factura.EnDivisa is { } enSuMoneda)
        {
            var cobradoDivisa = await _movimientos.SumaDivisaAsync(TipoDocumentoTesoreria.Factura, facturaId, ct).ConfigureAwait(false);
            var faltaDivisa = Redondeo.Dos(enSuMoneda.Total - cobradoDivisa);
            var deuda = faltaDivisa > 0m
                ? RepartoVencimientos.EnDivisa(plazos, cobradoDivisa).Zip(RepartoVencimientos.Calcular(plazos, cobrado), (suya, euros) => new PlazoEnDivisa(suya.Pendiente, euros.Pendiente)).ToList()
                : [new PlazoEnDivisa(-faltaDivisa, Math.Max(0m, -falta))];
            // Solo se remesan euros.
            return Resultado.Ok(new CuentaDeFactura(factura, faltaDivisa < 0m, Math.Abs(faltaDivisa), 0m, new DeudaEnDivisa(factura.Divisa, deuda)));
        }

        var enRemesa = falta <= 0m ? 0m : (await EnRemesaAsync(empresaId, [facturaId], ct).ConfigureAwait(false)).GetValueOrDefault(facturaId);
        return Resultado.Ok(new CuentaDeFactura(factura, falta < 0m, falta < 0m ? -falta : Math.Max(0m, falta - enRemesa), enRemesa, null));
    }

    /// <summary>Lo que va de cada factura en una remesa que el banco aún puede cargar.</summary>
    private async Task<Dictionary<Guid, decimal>> EnRemesaAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct) =>
        facturaIds.Count == 0 ? [] : (await _remesas.LineasVivasAsync(empresaId, facturaIds, ct).ConfigureAwait(false))
            .Where(l => l.Tipo == TipoDocumentoTesoreria.Factura && l.EstadoRemesa == EstadoRemesa.Generada && l.MovimientoId is null)
            .GroupBy(l => l.DocumentoId)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Importe));

    /// <param name="AFavor">El cliente tiene dinero a favor. Si no, le falta por pagar.</param>
    /// <param name="Saldo">Lo que se puede compensar o devolver, en la moneda de la factura y siempre en positivo.</param>
    /// <param name="EnRemesa">Lo que le falta por pagar pero ya va en una remesa.</param>
    /// <param name="Deuda">Lo mismo en las dos monedas, si no va en euros.</param>
    private sealed record CuentaDeFactura(FacturaDto Factura, bool AFavor, decimal Saldo, decimal EnRemesa, DeudaEnDivisa? Deuda)
    {
        public bool EnEuros => Deuda is null;

        public ImporteCompensado Salda(decimal importe) => Deuda is null ? new ImporteCompensado(importe) : new ImporteCompensado(Deuda.EurosQueSalda(importe), importe);

        /// <summary>Lo que queda después de compensar una parte.</summary>
        public CuentaDeFactura Menos(decimal importe) => this with { Saldo = Saldo - importe, Deuda = Deuda?.Menos(importe) };
    }
}
