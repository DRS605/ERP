using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Una factura, de venta o de compra, con lo que hace falta para saldarla.</summary>
/// <param name="Tercero">De quién es. Null = no se sabe, y no se compensa con otras.</param>
/// <param name="Total">En euros.</param>
internal sealed record DocumentoConSaldo(Guid Id, string Numero, string? Tercero, string Divisa, decimal Total, IReadOnlyList<VencimientoFacturaDto> Plazos)
{
    /// <summary>El total en su moneda. Null si es el euro.</summary>
    public decimal? TotalDivisa { get; init; }

    /// <summary>Cuándo se expidió.</summary>
    public DateOnly Emision { get; init; }
}

/// <summary>
/// Los saldos a favor de un cliente o, en las compras, de la empresa: un abono, o una rectificativa por menos de lo que ya se había pagado. Se liquidan con un reembolso o se descuentan de otra factura.
/// </summary>
public abstract class SaldosDeTercero
{
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioRemesas _remesas;
    private readonly IUnidadDeTrabajoTesoreria _unidadDeTrabajo;
    private readonly IConversorDivisa _cambios;
    private readonly GestionCajas _cajas;
    private readonly IControlBloqueoDocumentos _periodos;
    private readonly IReloj _reloj;

    private protected SaldosDeTercero(IRepositorioMovimientos movimientos, IRepositorioRemesas remesas, IUnidadDeTrabajoTesoreria unidadDeTrabajo, IConversorDivisa cambios, GestionCajas cajas,
        IControlBloqueoDocumentos periodos, IReloj reloj)
    {
        _periodos = periodos;
        _cajas = cajas;
        _movimientos = movimientos;
        _remesas = remesas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _cambios = cambios;
        _reloj = reloj;
    }

    private protected abstract TipoDocumentoTesoreria Tipo { get; }

    private bool DeCompra => Tipo == TipoDocumentoTesoreria.Gasto;

    /// <summary>De quién es el saldo a favor, en una frase.</summary>
    private string DeQuien => DeCompra ? "de la empresa" : "del cliente";

    /// <summary>Lee la factura. Falla si no existe o si no admite cobros o pagos.</summary>
    private protected abstract Task<Resultado<DocumentoConSaldo>> LeerAsync(Guid empresaId, Guid facturaId, CancellationToken ct);

    /// <summary>Apunta el dinero con el que se liquida un saldo a favor: el que se le devuelve al cliente o el que devuelve el proveedor.</summary>
    public async Task<Resultado> DevolverAsync(Guid empresaId, Guid facturaId, DevolverSaldoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (await _periodos.NoAdmiteMovimientoAsync(empresaId, DeCompra ? SentidoMovimiento.Pago : SentidoMovimiento.Cobro, comando.Fecha ?? _reloj.Hoy, ct).ConfigureAwait(false) is { } cerrado)
        {
            return Resultado.Fallo(cerrado);
        }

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
            return Resultado.Fallo(SinSaldoAFavor(cuenta.Documento));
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
            return Resultado.Fallo(Error.Validacion("movimiento.no_divisa", $"La factura {cuenta.Documento.Numero} está en euros: el reembolso también."));
        }

        if (suyo > cuenta.Saldo)
        {
            return Resultado.Fallo(Error.Conflicto("movimiento.devolucion_excesiva",
                $"El saldo a favor {DeQuien} en la factura {cuenta.Documento.Numero} es de {Redondeo.Formatear(cuenta.Saldo)} {cuenta.Documento.Divisa}."));
        }

        if (euros == 0m)
        {
            if (await _cambios.AEurosAsync(empresaId, cuenta.Documento.Divisa, suyo, fecha, ct).ConfigureAwait(false) is not { } alDia)
            {
                return Resultado.Fallo(Error.Validacion("divisa.sin_tasa",
                    $"Sin tipo de cambio de {cuenta.Documento.Divisa} para el {fecha:dd/MM/yyyy}: indica el importe en euros del movimiento bancario."));
            }

            euros = alDia;
        }

        var salda = cuenta.Salda(suyo);
        var movimiento = Movimiento.Devolver(empresaId, facturaId, salda.Euros, fecha, comando.Metodo, _reloj,
            salda.EnDivisa is { } enDivisa ? new CobroEnDivisa(cuenta.Documento.Divisa, enDivisa, euros - salda.Euros) : null, Tipo);
        if (movimiento.EsFallo)
        {
            return Resultado.Fallo(movimiento.Error);
        }

        _movimientos.Agregar(movimiento.Valor.EnCaja(caja.Valor).EnCuenta(comando.CuentaBancariaId));
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Descuenta unas facturas de otra: la que tiene saldo a favor de las que están por pagar, o al revés.</summary>
    public async Task<Resultado> CompensarAsync(Guid empresaId, Guid facturaId, CompensarFacturaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var con = (comando.Facturas ?? []).Where(f => f.Importe != 0m).ToList();
        if (con.Count == 0)
        {
            return Resultado.Fallo(Error.Validacion("compensacion.sin_facturas", "Selecciona las facturas a compensar."));
        }

        if (con.Exists(f => f.Importe < 0m) || con.Exists(f => f.FacturaId == facturaId) || con.DistinctBy(f => f.FacturaId).Count() != con.Count)
        {
            return Resultado.Fallo(Error.Validacion("compensacion.no_valida", "Cada factura se compensa una sola vez, con un importe mayor que cero."));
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
            var hecha = Movimiento.Compensar(empresaId, aFavor.Documento.Id, aFavor.Salda(importe), pendiente.Documento.Id, pendiente.Salda(importe),
                aFavor.EnEuros ? null : aFavor.Documento.Divisa, fecha, _reloj, tipo: Tipo);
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
    private protected async Task<decimal> DescontarAsync(Guid empresaId, Guid abonoId, IReadOnlyList<ParteDeAbono> corregidas, CancellationToken ct)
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

    private Error? Comprobar(CuentaDeFactura esta, CuentaDeFactura otra, decimal importe)
    {
        if (!esta.AFavor && !otra.AFavor)
        {
            return SinSaldoAFavor(otra.Documento);
        }

        if (esta.AFavor && otra.AFavor)
        {
            return Error.Conflicto("compensacion.sin_pendiente", $"La factura {otra.Documento.Numero} no tiene importe pendiente de pago.");
        }

        if (esta.Documento.Tercero is null || esta.Documento.Tercero != otra.Documento.Tercero)
        {
            return Error.Conflicto(DeCompra ? "compensacion.otro_proveedor" : "compensacion.otro_cliente", $"Las facturas {esta.Documento.Numero} y {otra.Documento.Numero} no son del mismo {(DeCompra ? "proveedor" : "cliente")}.");
        }

        if (esta.Documento.Divisa != otra.Documento.Divisa)
        {
            return Error.Conflicto("compensacion.otra_divisa",
                $"La factura {esta.Documento.Numero} está en {esta.Documento.Divisa} y la {otra.Documento.Numero} en {otra.Documento.Divisa}: se liquidan por separado, con un reembolso y un {(DeCompra ? "pago" : "cobro")}.");
        }

        var corta = importe > esta.Saldo ? esta : importe > otra.Saldo ? otra : null;
        return corta is null ? null
            : corta.EnRemesa > 0m ? Error.Conflicto("factura.en_remesa",
                $"La factura {corta.Documento.Numero} tiene {Redondeo.Formatear(corta.EnRemesa)} € en una remesa en curso: solo se pueden compensar {Redondeo.Formatear(corta.Saldo)} {corta.Documento.Divisa}.")
            : Error.Conflicto("compensacion.excesiva",
                $"De la factura {corta.Documento.Numero} solo se pueden compensar {Redondeo.Formatear(corta.Saldo)} {corta.Documento.Divisa}.");
    }

    private Error SinSaldoAFavor(DocumentoConSaldo documento) =>
        Error.Conflicto("factura.sin_saldo_a_favor", $"La factura {documento.Numero} no tiene saldo a favor {DeQuien}.");

    /// <summary>Cómo está la cuenta de una factura que vale.</summary>
    private protected async Task<Resultado<CuentaDeFactura>> CuentaAsync(Guid empresaId, Guid facturaId, CancellationToken ct)
    {
        var leido = await LeerAsync(empresaId, facturaId, ct).ConfigureAwait(false);
        if (leido.EsFallo)
        {
            return Resultado.Fallo<CuentaDeFactura>(leido.Error);
        }

        var factura = leido.Valor;
        var cobrado = await _movimientos.SumaAsync(Tipo, facturaId, ct).ConfigureAwait(false);
        var falta = Redondeo.Dos(factura.Total - cobrado);
        if (factura.TotalDivisa is { } totalDivisa)
        {
            var cobradoDivisa = await _movimientos.SumaDivisaAsync(Tipo, facturaId, ct).ConfigureAwait(false);
            var faltaDivisa = Redondeo.Dos(totalDivisa - cobradoDivisa);
            var asignado = (await _movimientos.AsignadoPorVencimientoAsync(Tipo, [facturaId], ct).ConfigureAwait(false)).GetValueOrDefault(facturaId);
            var deuda = faltaDivisa > 0m
                ? RepartoVencimientos.EnDivisa(factura.Plazos, cobradoDivisa, asignado?.EnDivisa).Zip(RepartoVencimientos.Calcular(factura.Plazos, cobrado, asignado?.Euros), (suya, euros) => new PlazoEnDivisa(suya.Pendiente, euros.Pendiente)).ToList()
                : [new PlazoEnDivisa(-faltaDivisa, Math.Max(0m, -falta))];
            // Solo se remesan euros.
            return Resultado.Ok(new CuentaDeFactura(factura, faltaDivisa < 0m, Math.Abs(faltaDivisa), 0m, new DeudaEnDivisa(factura.Divisa, deuda)));
        }

        var enRemesa = falta == 0m ? 0m : (await EnRemesaAsync(empresaId, [facturaId], ct).ConfigureAwait(false)).GetValueOrDefault(facturaId);
        return Resultado.Ok(new CuentaDeFactura(factura, falta < 0m, Math.Abs(SinRemesar(falta, enRemesa)), Math.Abs(enRemesa), null));
    }

    /// <summary>Lo pendiente que no va en ninguna remesa. En una de pagos también se descuentan abonos, en negativo.</summary>
    private protected static decimal SinRemesar(decimal falta, decimal enRemesa) => falta < 0m ? Math.Min(0m, falta - enRemesa) : Math.Max(0m, falta - enRemesa);

    /// <summary>Lo que va de cada factura en una remesa que el banco aún puede cargar.</summary>
    private protected async Task<Dictionary<Guid, decimal>> EnRemesaAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct) =>
        facturaIds.Count == 0 ? [] : (await _remesas.LineasVivasAsync(empresaId, facturaIds, ct).ConfigureAwait(false))
            .Where(l => l.Tipo == Tipo && l.PorCargar)
            .GroupBy(l => l.DocumentoId)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Importe));

    /// <param name="AFavor">Tiene saldo a favor: del cliente o, en una compra, de la empresa. Si no, está por pagar.</param>
    /// <param name="Saldo">Lo que se puede compensar o devolver, en la moneda de la factura y siempre en positivo.</param>
    /// <param name="EnRemesa">Lo que está por pagar pero ya va en una remesa.</param>
    /// <param name="Deuda">Lo mismo en las dos monedas, si no va en euros.</param>
    private protected sealed record CuentaDeFactura(DocumentoConSaldo Documento, bool AFavor, decimal Saldo, decimal EnRemesa, DeudaEnDivisa? Deuda)
    {
        public bool EnEuros => Deuda is null;

        public ImporteCompensado Salda(decimal importe) => Deuda is null ? new ImporteCompensado(importe) : new ImporteCompensado(Deuda.EurosQueSalda(importe), importe);

        /// <summary>Lo que queda después de compensar una parte.</summary>
        public CuentaDeFactura Menos(decimal importe) => this with { Saldo = Saldo - importe, Deuda = Deuda?.Menos(importe) };
    }
}
