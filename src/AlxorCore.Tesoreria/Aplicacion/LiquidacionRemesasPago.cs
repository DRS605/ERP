using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Lo que hace el banco con una remesa de pagos: cargarla en la cuenta y rechazar o devolver alguna de sus transferencias.</summary>
public sealed class LiquidacionRemesasPago
{
    private readonly IRepositorioRemesasPago _remesas;
    private readonly IRepositorioCuentasBancarias _cuentas;
    private readonly OperacionesAutomaticas _automaticas;
    private readonly OperacionesDeRemesa _banco;
    private readonly GestionRemesasPago _gestion;
    private readonly FacturasDeEntidad _facturas;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IControlBloqueoDocumentos _periodos;
    private readonly IReloj _reloj;

    public LiquidacionRemesasPago(IRepositorioRemesasPago remesas, IRepositorioCuentasBancarias cuentas, OperacionesAutomaticas automaticas, OperacionesDeRemesa banco, GestionRemesasPago gestion,
        FacturasDeEntidad facturas, IUnidadDeTrabajoTesoreria unidad, IControlBloqueoDocumentos periodos, IReloj reloj)
    {
        (_remesas, _cuentas, _automaticas, _banco, _gestion) = (remesas, cuentas, automaticas, banco, gestion);
        (_facturas, _unidad, _periodos, _reloj) = (facturas, unidad, periodos, reloj);
    }

    /// <summary>Lo que cobraría el banco por las transferencias que se cargan hasta un día.</summary>
    /// <param name="hasta">Null = hoy.</param>
    public async Task<Resultado<PropuestaPagoDto>> ProponerAsync(Guid empresaId, Guid id, DateOnly? hasta, CancellationToken ct = default)
    {
        if (await _remesas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } remesa)
        {
            return GestionRemesas.NoExiste<PropuestaPagoDto>();
        }

        var dia = hasta ?? _reloj.Hoy;
        var transferencias = RemesaPago.Agrupar(remesa.PorPagar.Where(l => l.FechaCargo <= dia));
        var condiciones = (remesa.CuentaBancariaId is { } cuenta ? await _cuentas.ObtenerAsync(empresaId, cuenta, ct).ConfigureAwait(false) : null)?.Condiciones ?? CondicionesBancarias.Ninguna;
        var comisiones = Redondeo.Dos(transferencias.Count * (condiciones.Transferencia ?? 0m));
        return Resultado.Ok(new PropuestaPagoDto(dia, transferencias.Sum(t => t.Lineas.Count), transferencias.Count, Redondeo.Dos(transferencias.Sum(t => t.Importe)), comisiones, CalculoLiquidacion.Iva(condiciones, comisiones)));
    }

    /// <summary>Registra los pagos: uno por cada cargo en la cuenta, que es el de todo el día o, si no va en un cargo único, el de cada transferencia.</summary>
    public async Task<Resultado<RemesaDePagoDto>> PagarAsync(Guid empresaId, Guid id, PagarRemesaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        await _unidad.BloquearAsync(Turnos.De("remesa", id), ct).ConfigureAwait(false);
        if (await _remesas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } remesa)
        {
            return GestionRemesas.NoExiste<RemesaDePagoDto>();
        }

        if (remesa.NoSePaga() is { } no)
        {
            return Fallo(no);
        }

        var hoy = _reloj.Hoy;
        if (comando.Fecha > hoy)
        {
            return Fallo(FechaFutura);
        }

        // Sin fecha, cada pago va en su día de cargo: los que aún no han llegado no han salido de la cuenta.
        var hasta = comando.Hasta is { } limite && (comando.Fecha is not null || limite < hoy) ? limite : comando.Fecha is null ? hoy : (DateOnly?)null;
        var pagos = remesa.PorPagar.Where(l => hasta is null || l.FechaCargo <= hasta).ToList();
        if (pagos.Count == 0)
        {
            return Fallo(Error.Conflicto("remesa.sin_pagos_vivos", remesa.PorPagar.Any() ? $"Ningún pago se carga hasta el {hasta:dd/MM/yyyy}: indica la fecha en la que ha salido de la cuenta." : "La remesa no tiene pagos por registrar."));
        }

        var gastos = comando.Gastos ?? new GastosDelBanco();
        var lugar = await _automaticas.LugarAsync(empresaId, remesa.CuentaBancariaId, null, null, ct).ConfigureAwait(false);
        var factura = await _facturas.PrepararAsync(empresaId, lugar.CuentaBancariaId, gastos, ct).ConfigureAwait(false);
        if (factura.EsFallo)
        {
            return Fallo(factura.Error);
        }

        await _banco.BloquearSaldosAsync(pagos.Select(l => l.DocumentoId), ct).ConfigureAwait(false);
        if (await NoSePaganAsync(empresaId, pagos, ct).ConfigureAwait(false) is { } problema)
        {
            return Fallo(problema);
        }

        var origen = RemesaDeOrigen.De(remesa);
        var hechos = new Dictionary<Guid, Guid>();
        var comision = factura.Valor is null ? Redondeo.Dos(gastos.Comisiones) : 0m;
        Guid? primera = null;
        foreach (var (fecha, lineas) in Cargos(remesa, pagos, comando.Fecha))
        {
            if (await _periodos.NoAdmiteMovimientoAsync(empresaId, SentidoMovimiento.Pago, fecha, ct).ConfigureAwait(false) is { } cerrado)
            {
                return Fallo(cerrado);
            }

            var suya = primera is null ? comision : 0m;
            var operacion = await _banco.DeVencimientosAsync(origen, lineas.Select(l => VencimientoDeRemesa.De(l, devuelto: false)), fecha, origen.Nombre, lugar, hechos,
                OperacionesDeRemesa.Conceptos((ConceptoOperacion.ComisionBancaria, suya)), ct).ConfigureAwait(false);
            if (operacion.EsFallo)
            {
                return Fallo(operacion.Error);
            }

            remesa.Liquidar(new LiquidacionRemesa(TipoLiquidacion.Pago, fecha, lineas.Count, Redondeo.Dos(lineas.Sum(l => l.Importe)), 0m, suya, operacion.Valor.Importe, operacion.Valor.Id));
            primera ??= operacion.Valor.Id;
        }

        var ultima = comando.Fecha ?? pagos.Max(l => l.FechaCargo);
        var marcada = remesa.MarcarPagada(ultima, hechos);
        if (marcada.EsFallo)
        {
            return Fallo(marcada.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await FacturarAsync(factura.Valor, ultima, $"Comisiones de la remesa de pagos nº {remesa.Numero}", [(remesa, primera)], ct).ConfigureAwait(false);
        return Resultado.Ok(await _gestion.FichaAsync(remesa, ct).ConfigureAwait(false));
    }

    /// <summary>Lo que carga el banco de una vez, sin partir ninguna transferencia.</summary>
    private static List<(DateOnly Fecha, List<LineaRemesaPago> Lineas)> Cargos(RemesaPago remesa, List<LineaRemesaPago> pagos, DateOnly? fecha)
    {
        var cargos = new List<(DateOnly Fecha, List<LineaRemesaPago> Lineas)>();
        foreach (var transferencia in RemesaPago.Agrupar(pagos).OrderBy(t => t.Primera.FechaCargo).ThenBy(t => t.Identificador, StringComparer.Ordinal))
        {
            var dia = fecha ?? transferencia.Primera.FechaCargo;
            if (remesa.CargoUnico && cargos.Count > 0 && cargos[^1].Fecha == dia && cargos[^1].Lineas.Count + transferencia.Lineas.Count <= OperacionTesoreria.PartidasMaximas)
            {
                cargos[^1].Lineas.AddRange(transferencia.Lineas);
            }
            else
            {
                cargos.Add((dia, [.. transferencia.Lineas]));
            }
        }

        return cargos;
    }

    /// <summary>Registra las transferencias que el banco rechaza o devuelve: las que ya se habían cargado se abonan en la cuenta y todas vuelven a estar pendientes.</summary>
    /// <returns>Las remesas a las que pertenecen.</returns>
    public async Task<Resultado<IReadOnlyList<RemesaDePagoDto>>> RechazarAsync(Guid empresaId, RechazarPagosComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var pedidos = (comando.Pagos ?? []).DistinctBy(p => p.LineaId).ToDictionary(p => p.LineaId);
        if (pedidos.Count == 0)
        {
            return FalloVarias(Error.Validacion("remesa.sin_rechazos", "Selecciona los pagos rechazados."));
        }

        if (pedidos.Values.Any(p => p.Gastos < 0m) || comando.Iva < 0m)
        {
            return FalloVarias(Error.Validacion("remesa.gastos_no_validos", "Los gastos no pueden ser negativos."));
        }

        foreach (var id in (await _remesas.DeLineasAsync(empresaId, pedidos.Keys, ct).ConfigureAwait(false)).Order())
        {
            await _unidad.BloquearAsync(Turnos.De("remesa", id), ct).ConfigureAwait(false);
        }

        // Se leen después de esperar el turno: puede que otra persona acabe de registrar alguno.
        var remesas = new List<RemesaPago>();
        foreach (var id in (await _remesas.DeLineasAsync(empresaId, pedidos.Keys, ct).ConfigureAwait(false)).Order())
        {
            remesas.Add((await _remesas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false))!);
        }

        // Una transferencia se rechaza entera, aunque se marque más de uno de sus vencimientos.
        var rechazos = remesas.SelectMany(r => r.Transferencias.Select(t => (Remesa: r, Transferencia: t, Pedidos: t.Lineas.Where(l => pedidos.ContainsKey(l.Id)).Select(l => pedidos[l.Id]).ToList())))
            .Where(x => x.Pedidos.Count > 0).ToList();
        if (rechazos.Sum(x => x.Pedidos.Count) != pedidos.Count)
        {
            return FalloVarias(Error.NoEncontrado("remesa.linea_no_encontrada", "El pago no pertenece a ninguna remesa."));
        }

        var gastos = Redondeo.Dos(pedidos.Values.Sum(p => p.Gastos));
        if (comando.Iva > 0m && comando.Iva >= gastos)
        {
            return FalloVarias(Error.Validacion("remesa.iva_no_valido", "El IVA debe ser menor que los gastos del rechazo, que lo incluyen."));
        }

        var lugares = new Dictionary<Guid, LugarDelDinero>();
        foreach (var r in remesas)
        {
            lugares[r.Id] = await _automaticas.LugarAsync(empresaId, r.CuentaBancariaId, null, null, ct).ConfigureAwait(false);
        }

        if (comando.Iva > 0m && lugares.Values.Select(l => l.CuentaBancariaId).Distinct().Count() > 1)
        {
            return FalloVarias(Error.Validacion("remesa.varias_entidades", "Los pagos son de cuentas distintas: registra por separado los rechazos con IVA de cada entidad."));
        }

        var factura = await _facturas.PrepararAsync(empresaId, lugares[remesas[0].Id].CuentaBancariaId, new GastosDelBanco(gastos - comando.Iva, comando.Iva, comando.NumeroFactura), ct).ConfigureAwait(false);
        if (factura.EsFallo)
        {
            return FalloVarias(factura.Error);
        }

        await _banco.BloquearSaldosAsync(rechazos.SelectMany(x => x.Transferencia.Lineas).Where(l => l.Pagada).Select(l => l.DocumentoId), ct).ConfigureAwait(false);
        var primeras = new List<(RemesaPago Remesa, Guid? OperacionId)>();
        DateOnly? ultima = null;
        foreach (var remesa in remesas)
        {
            var suyos = rechazos.Where(x => x.Remesa == remesa).ToDictionary(x => x.Transferencia, x => (Datos: x.Pedidos[0], Gastos: x.Pedidos.Sum(p => p.Gastos)));
            var hecha = await RechazarDeAsync(remesa, suyos, comando.Fecha, lugares[remesa.Id], factura.Valor is not null, ct).ConfigureAwait(false);
            if (hecha.EsFallo)
            {
                return FalloVarias(hecha.Error);
            }

            primeras.Add((remesa, hecha.Valor.OperacionId));
            ultima = ultima is { } u && u > hecha.Valor.Fecha ? u : hecha.Valor.Fecha;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await FacturarAsync(factura.Valor, ultima!.Value, rechazos.Count == 1 ? "Gastos por el rechazo de una transferencia" : $"Gastos por el rechazo de {rechazos.Count} transferencias", primeras, ct).ConfigureAwait(false);
        var fichas = new List<RemesaDePagoDto>();
        foreach (var remesa in remesas)
        {
            fichas.Add(await _gestion.FichaAsync(remesa, ct).ConfigureAwait(false));
        }

        return Resultado.Ok<IReadOnlyList<RemesaDePagoDto>>(fichas);
    }

    private async Task<Resultado<(Guid? OperacionId, DateOnly Fecha)>> RechazarDeAsync(RemesaPago remesa, Dictionary<TransferenciaDeRemesa, (PagoRechazado Datos, decimal Gastos)> rechazos, DateOnly? pedida, LugarDelDinero lugar,
        bool facturados, CancellationToken ct)
    {
        var pagadas = rechazos.Keys.Where(t => t.Primera.Pagada).ToList();
        var pago = await _banco.UltimaFechaAsync(pagadas.SelectMany(t => t.Lineas).Select(l => l.MovimientoId), ct).ConfigureAwait(false);
        var fecha = pedida ?? (pago is { } p && p > _reloj.Hoy ? p : _reloj.Hoy);
        if (pedida is not null && (pago > fecha ? Error.Validacion("remesa.rechazo_antes_del_pago", $"El rechazo no puede ser anterior al pago, del {pago:dd/MM/yyyy}.") : fecha > _reloj.Hoy ? FechaFutura : null) is { } mala)
        {
            return Fallo(mala);
        }

        if (await _periodos.NoAdmiteMovimientoAsync(remesa.EmpresaId, SentidoMovimiento.Pago, fecha, ct).ConfigureAwait(false) is { } cerrado && (pagadas.Count > 0 || rechazos.Values.Any(r => r.Gastos > 0m)))
        {
            return Fallo(cerrado);
        }

        foreach (var (transferencia, suyo) in rechazos)
        {
            if (remesa.Rechazar(transferencia.Identificador, new DatosDevolucion(fecha, suyo.Datos.Codigo, suyo.Datos.Motivo, suyo.Gastos)) is { EsFallo: true } no)
            {
                return Fallo(no.Error);
            }
        }

        var origen = RemesaDeOrigen.De(remesa);
        Guid? primera = null;
        foreach (var parte in pagadas)
        {
            // Cada transferencia que devuelve el banco es un abono en la cuenta.
            var movimientos = new Dictionary<Guid, Guid>();
            var gastos = facturados ? 0m : Redondeo.Dos(rechazos[parte].Gastos);
            var operacion = await _banco.DeVencimientosAsync(origen, parte.Lineas.Select(l => VencimientoDeRemesa.De(l, devuelto: true)), fecha, $"Rechazo de la {origen.Nombre[..1].ToLowerInvariant()}{origen.Nombre[1..]}", lugar, movimientos,
                OperacionesDeRemesa.Conceptos((ConceptoOperacion.ComisionBancaria, gastos)), ct).ConfigureAwait(false);
            if (operacion.EsFallo)
            {
                return Fallo(operacion.Error);
            }

            foreach (var l in parte.Lineas)
            {
                l.AnotarRechazo(operacion.Valor.Id, movimientos[l.Id]);
            }

            Anotar(operacion.Valor, parte.Lineas.Count, parte.Importe, gastos);
        }

        // Las que no han salido de la cuenta solo mueven dinero si el banco cobra por ellas.
        var sinPagar = rechazos.Where(r => !r.Key.Primera.Pagada).ToList();
        if (!facturados && Redondeo.Dos(sinPagar.Sum(r => r.Value.Gastos)) is > 0m and var comision)
        {
            var operacion = await _banco.DirectaAsync(origen, fecha, lugar, "Rechazo", OperacionesDeRemesa.Conceptos((ConceptoOperacion.ComisionBancaria, comision)), ct).ConfigureAwait(false);
            if (operacion.EsFallo)
            {
                return Fallo(operacion.Error);
            }

            foreach (var l in sinPagar.Where(r => r.Value.Gastos > 0m).SelectMany(r => r.Key.Lineas))
            {
                l.AnotarRechazo(operacion.Valor.Id, null);
            }

            Anotar(operacion.Valor, sinPagar.Sum(r => r.Key.Lineas.Count), 0m, comision);
        }

        return Resultado.Ok((primera, fecha));

        void Anotar(OperacionTesoreria operacion, int cuantos, decimal nominal, decimal comision)
        {
            remesa.Liquidar(new LiquidacionRemesa(TipoLiquidacion.Rechazo, fecha, cuantos, nominal, 0m, comision, operacion.Importe, operacion.Id));
            primera ??= operacion.Id;
        }

        static Resultado<(Guid?, DateOnly)> Fallo(Error error) => Resultado.Fallo<(Guid?, DateOnly)>(error);
    }

    /// <summary>Lee los rechazos de un fichero del banco y busca a qué pagos corresponden. No registra nada.</summary>
    public async Task<Resultado<RechazosLeidosDto>> LeerAsync(Guid empresaId, string? contenido, CancellationToken ct = default)
    {
        var fichero = DevolucionesDelBanco.Leer(contenido);
        if (fichero.EsFallo)
        {
            return Resultado.Fallo<RechazosLeidosDto>(fichero.Error);
        }

        var remesas = (await _remesas.PorMensajeAsync(empresaId, fichero.Valor.Devoluciones.Select(d => d.Mensaje).Distinct().ToList(), ct).ConfigureAwait(false)).ToDictionary(r => r.IdentificadorMensaje!);
        var leidos = new List<RechazoLeidoDto>();
        var vistas = new HashSet<string>(StringComparer.Ordinal);
        foreach (var d in fichero.Valor.Devoluciones)
        {
            var motivo = MotivosRechazoPago.Describir(d.Codigo) ?? d.Detalle;
            if (remesas.GetValueOrDefault(d.Mensaje) is not { } remesa)
            {
                leidos.Add(new RechazoLeidoDto(null, null, null, d.Adeudo ?? d.Mensaje, d.Beneficiario ?? string.Empty, d.Importe, d.Codigo, motivo, false, "No corresponde a ninguna remesa"));
                continue;
            }

            var suyas = remesa.Transferencias.Where(t => d.Adeudo is null || t.Identificador == d.Adeudo).ToList();
            if (suyas.Count == 0)
            {
                leidos.Add(new RechazoLeidoDto(remesa.Numero, remesa.Id, null, d.Adeudo!, d.Beneficiario ?? string.Empty, d.Importe, d.Codigo, motivo, false, "El pago no está en la remesa"));
                continue;
            }

            leidos.AddRange(suyas.Where(t => vistas.Add(t.Identificador)).Select(t => new RechazoLeidoDto(remesa.Numero, remesa.Id, t.Primera.Id, string.Join(", ", t.Lineas.Select(l => l.Descripcion)), t.Primera.ProveedorNombre, t.Importe,
                d.Codigo, motivo, MotivosRechazoPago.RevisarCuenta(d.Codigo),
                t.Primera.Estado == EstadoLineaPago.Rechazada ? "Ya está rechazado" : t.Primera.Estado == EstadoLineaPago.Anulada ? "La remesa está anulada"
                : d.Importe is { } importe && importe != t.Importe ? $"El fichero devuelve {Redondeo.Formatear(importe)} €" : null)));
        }

        var cuenta = remesas.Values.FirstOrDefault()?.CuentaBancariaId is { } id ? await _cuentas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) : null;
        return Resultado.Ok(new RechazosLeidosDto(fichero.Valor.Fecha, leidos, cuenta?.Condiciones.IvaComisiones, cuenta?.AcreedorId is not null));
    }

    private async Task FacturarAsync(FacturaPreparada? factura, DateOnly fecha, string concepto, IReadOnlyList<(RemesaPago Remesa, Guid? OperacionId)> remesas, CancellationToken ct)
    {
        if (factura is null || await _facturas.RegistrarAsync(factura, fecha, concepto, ct).ConfigureAwait(false) is not { } gastoId)
        {
            return;
        }

        foreach (var (remesa, operacionId) in remesas)
        {
            remesa.AnotarFactura(new FacturaEntidad(gastoId, factura.Numero, fecha, Redondeo.Dos(factura.Base + factura.Iva), operacionId));
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Lo que ya se ha pagado o compensado de otra manera no se vuelve a pagar con la remesa.</summary>
    private async Task<Error?> NoSePaganAsync(Guid empresaId, List<LineaRemesaPago> pagos, CancellationToken ct)
    {
        var problemas = new List<string>();
        foreach (var grupo in pagos.GroupBy(l => (l.TipoDocumento, l.DocumentoId)))
        {
            var (primera, importe) = (grupo.First(), Redondeo.Dos(grupo.Sum(l => l.Importe)));
            var pendiente = await _banco.PendienteAsync(empresaId, grupo.Key.TipoDocumento, grupo.Key.DocumentoId, ct).ConfigureAwait(false);
            if (pendiente is null || (importe < 0m ? importe < pendiente : importe > pendiente))
            {
                problemas.Add(pendiente is { } queda ? $"{primera.Referencia} de {primera.ProveedorNombre}: pendiente {Redondeo.Formatear(queda)} € y la remesa paga {Redondeo.Formatear(importe)} €" : $"{primera.Referencia}: el documento ya no existe");
            }
        }

        return problemas.Count == 0 ? null
            : Error.Conflicto("remesa.pago_imposible", "No se puede registrar el pago de la remesa: " + string.Join("; ", problemas) + ". Comprueba si se pagaron o se compensaron por otro medio.");
    }

    private static readonly Error FechaFutura = Error.Validacion("remesa.fecha_futura", "La fecha no puede ser posterior a hoy.");

    private static Resultado<RemesaDePagoDto> Fallo(Error error) => Resultado.Fallo<RemesaDePagoDto>(error);

    private static Resultado<IReadOnlyList<RemesaDePagoDto>> FalloVarias(Error error) => Resultado.Fallo<IReadOnlyList<RemesaDePagoDto>>(error);
}
