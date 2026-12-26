using System.Globalization;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>
/// Registra lo que hace el banco con una remesa: anticipa su importe, cobra los adeudos y devuelve los que no se pagan. Cada cosa es una operación de la cuenta, con su asiento; las comisiones con IVA
/// son una factura de la entidad.
/// </summary>
public sealed class LiquidacionRemesas
{
    private readonly IRepositorioRemesas _remesas;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioOperaciones _operaciones;
    private readonly IRepositorioCuentasBancarias _cuentas;
    private readonly IRepositorioCarteraInicial _cartera;
    private readonly OperacionesAutomaticas _automaticas;
    private readonly LectorDocumentos _documentos;
    private readonly GestionRemesas _gestion;
    private readonly FacturasDeEntidad _facturas;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IControlBloqueoDocumentos _periodos;
    private readonly IAvisosPeticion _avisos;
    private readonly IReloj _reloj;

    public LiquidacionRemesas(IRepositorioRemesas remesas, IRepositorioMovimientos movimientos, IRepositorioOperaciones operaciones, IRepositorioCuentasBancarias cuentas, IRepositorioCarteraInicial cartera,
        OperacionesAutomaticas automaticas, LectorDocumentos documentos, GestionRemesas gestion, FacturasDeEntidad facturas, IUnidadDeTrabajoTesoreria unidad, IUsuariosDeEmpresa usuarios,
        IControlBloqueoDocumentos periodos, IAvisosPeticion avisos, IReloj reloj)
    {
        (_remesas, _movimientos, _operaciones, _cuentas, _cartera, _automaticas, _documentos) = (remesas, movimientos, operaciones, cuentas, cartera, automaticas, documentos);
        (_gestion, _facturas, _unidad, _usuarios, _periodos, _avisos, _reloj) = (gestion, facturas, unidad, usuarios, periodos, avisos, reloj);
    }

    /// <summary>Lo que liquidaría el banco un día según las condiciones de la cuenta.</summary>
    /// <param name="fecha">El del anticipo, o hasta el que se cobran los adeudos. Null = hoy.</param>
    public async Task<Resultado<PropuestaLiquidacionDto>> ProponerAsync(Guid empresaId, Guid id, TipoLiquidacion tipo, DateOnly? fecha, CancellationToken ct = default)
    {
        if (await _remesas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } remesa)
        {
            return GestionRemesas.NoExiste<PropuestaLiquidacionDto>();
        }

        var dia = fecha ?? _reloj.Hoy;
        var cuenta = GestionRemesas.CuentaDe(remesa, await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false));
        var condiciones = cuenta?.Condiciones ?? CondicionesBancarias.Ninguna;
        if (tipo == TipoLiquidacion.Anticipo)
        {
            var todos = remesa.PorCobrar.ToList();
            var (intereses, comisiones) = CalculoLiquidacion.Descuento(condiciones, todos.ConvertAll(l => (l.Importe, l.FechaCargo)), dia);
            var nominal = Redondeo.Dos(todos.Sum(l => l.Importe));
            return Resultado.Ok(new PropuestaLiquidacionDto(tipo, dia, todos.Count, nominal, intereses, comisiones, 0m, await SobreElLimiteAsync(empresaId, cuenta, nominal, ct).ConfigureAwait(false)));
        }

        var vencidos = remesa.PorCobrar.Where(l => l.FechaCargo <= dia).ToList();
        var gestion = remesa.Anticipada ? 0m : CalculoLiquidacion.Gestion(condiciones, vencidos.Select(l => l.Importe), primera: !remesa.Liquidaciones.Any(l => l.Tipo == TipoLiquidacion.Cobro));
        return Resultado.Ok(new PropuestaLiquidacionDto(TipoLiquidacion.Cobro, dia, vencidos.Count, Redondeo.Dos(vencidos.Sum(l => l.Importe)), 0m, gestion, CalculoLiquidacion.Iva(condiciones, gestion), null));
    }

    /// <summary>El banco anticipa la remesa: entra su importe menos los intereses y las comisiones, y se le debe hasta que cobre los adeudos.</summary>
    public async Task<Resultado<RemesaDto>> AnticiparAsync(Guid empresaId, Guid id, AnticiparRemesaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        await _unidad.BloquearAsync(Turnos.De("remesa", id), ct).ConfigureAwait(false);
        if (await _remesas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } remesa)
        {
            return GestionRemesas.NoExiste<RemesaDto>();
        }

        var fecha = comando.Fecha ?? _reloj.Hoy;
        if ((remesa.NoSeAnticipa() ?? Futura(fecha) ?? NoValidos(comando.Intereses, comando.Comisiones) ?? await PeriodoAsync(empresaId, TipoDocumento.MovimientoTesoreria, fecha, ct).ConfigureAwait(false)) is { } no)
        {
            return Fallo(no);
        }

        var adeudos = remesa.PorCobrar.ToList();
        var nominal = Redondeo.Dos(adeudos.Sum(l => l.Importe));
        var lugar = await _automaticas.LugarAsync(empresaId, remesa.CuentaBancariaId, null, null, ct).ConfigureAwait(false);
        var cuenta = (await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false)).FirstOrDefault(c => c.Id == lugar.CuentaBancariaId);
        if (await SobreElLimiteAsync(empresaId, cuenta, nominal, ct).ConfigureAwait(false) is { } aviso)
        {
            _avisos.Avisar(aviso);
        }

        var operacion = await DirectaAsync(remesa, fecha, lugar, "Anticipo",
            Conceptos((ConceptoOperacion.DeudaDescuento, -nominal), (ConceptoOperacion.InteresesDescuento, comando.Intereses), (ConceptoOperacion.ComisionBancaria, comando.Comisiones)), ct).ConfigureAwait(false);
        if (operacion.EsFallo)
        {
            return Fallo(operacion.Error);
        }

        remesa.Liquidar(new LiquidacionRemesa(TipoLiquidacion.Anticipo, fecha, adeudos.Count, nominal, Redondeo.Dos(comando.Intereses), Redondeo.Dos(comando.Comisiones), operacion.Valor.Importe, operacion.Valor.Id));
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await _gestion.FichaAsync(remesa, ct).ConfigureAwait(false));
    }

    /// <summary>Registra el cobro de los adeudos: uno por cada día de cargo, que es como los abona el banco. Si se anticiparon, no entra dinero: se cancela lo que se le debía.</summary>
    public async Task<Resultado<RemesaDto>> CobrarAsync(Guid empresaId, Guid id, CobrarRemesaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        await _unidad.BloquearAsync(Turnos.De("remesa", id), ct).ConfigureAwait(false);
        if (await _remesas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } remesa)
        {
            return GestionRemesas.NoExiste<RemesaDto>();
        }

        if (remesa.Estado != EstadoRemesa.Generada)
        {
            return Fallo(Error.Conflicto("remesa.no_generada", $"La remesa nº {remesa.Numero} está {remesa.Estado.ToString().ToLowerInvariant()}: solo se cobra una remesa generada."));
        }

        if (remesa is { Modalidad: ModalidadRemesa.Descuento, Anticipada: false })
        {
            return Fallo(Error.Conflicto("remesa.sin_anticipo", $"La remesa nº {remesa.Numero} va al descuento: registra antes el anticipo o cámbiala al cobro."));
        }

        var adeudos = remesa.PorCobrar.Where(l => comando.Hasta is not { } hasta || l.FechaCargo <= hasta).ToList();
        if (adeudos.Count == 0)
        {
            return Fallo(Error.Conflicto("remesa.sin_adeudos_vivos", comando.Hasta is { } dia && remesa.PorCobrar.Any() ? $"Ningún adeudo se carga hasta el {dia:dd/MM/yyyy}." : "Todos los adeudos de la remesa están cobrados o devueltos."));
        }

        var gastos = comando.Gastos ?? new GastosDelBanco();
        var lugar = await _automaticas.LugarAsync(empresaId, remesa.CuentaBancariaId, null, null, ct).ConfigureAwait(false);
        var factura = await _facturas.PrepararAsync(empresaId, lugar.CuentaBancariaId, gastos, ct).ConfigureAwait(false);
        if (factura.EsFallo)
        {
            return Fallo(factura.Error);
        }

        await BloquearSaldosAsync(adeudos, ct).ConfigureAwait(false);
        if (await NoSeCobranAsync(empresaId, adeudos, ct).ConfigureAwait(false) is { } problema)
        {
            return Fallo(problema);
        }

        var metodo = $"Remesa nº {remesa.Numero}";
        var cobros = new Dictionary<Guid, Guid>();
        var comision = factura.Valor is null ? Redondeo.Dos(gastos.Comisiones) : 0m;
        Guid? primera = null;

        // El banco abona de una vez los adeudos de cada día: es un solo cobro.
        foreach (var grupo in adeudos.GroupBy(l => comando.Fecha ?? l.FechaCargo).OrderBy(g => g.Key))
        {
            if (await _periodos.NoAdmiteMovimientoAsync(empresaId, SentidoMovimiento.Cobro, grupo.Key, ct).ConfigureAwait(false) is { } cerrado)
            {
                return Fallo(cerrado);
            }

            foreach (var parte in grupo.Chunk(OperacionTesoreria.PartidasMaximas))
            {
                var nominal = Redondeo.Dos(parte.Sum(l => l.Importe));
                var operacion = await DeAdeudosAsync(remesa, parte, grupo.Key, metodo, lugar, devueltos: false, cobros,
                    Conceptos((ConceptoOperacion.DeudaDescuento, remesa.Anticipada ? nominal : 0m), (ConceptoOperacion.ComisionBancaria, primera is null ? comision : 0m)), ct).ConfigureAwait(false);
                if (operacion.EsFallo)
                {
                    return Fallo(operacion.Error);
                }

                remesa.Liquidar(new LiquidacionRemesa(TipoLiquidacion.Cobro, grupo.Key, parte.Length, nominal, 0m, primera is null ? comision : 0m, operacion.Valor.Importe, operacion.Valor.Id));
                primera ??= operacion.Valor.Id;
            }
        }

        var marcar = remesa.MarcarCobrada(comando.Fecha ?? adeudos.Max(l => l.FechaCargo), cobros);
        if (marcar.EsFallo)
        {
            return Fallo(marcar.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await FacturarAsync(factura.Valor, comando.Fecha ?? adeudos.Min(l => l.FechaCargo), $"Comisiones de la remesa nº {remesa.Numero}", [(remesa, primera)], ct).ConfigureAwait(false);
        return Resultado.Ok(await _gestion.FichaAsync(remesa, ct).ConfigureAwait(false));
    }

    /// <summary>Devuelve hoy un adeudo, sin gastos.</summary>
    public async Task<Resultado<RemesaDto>> DevolverUnoAsync(Guid empresaId, Guid id, Guid lineaId, string? motivo, CancellationToken ct = default)
    {
        if (await _remesas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } remesa)
        {
            return GestionRemesas.NoExiste<RemesaDto>();
        }

        if (!remesa.Lineas.Any(l => l.Id == lineaId))
        {
            return Fallo(LineaNoEncontrada);
        }

        var hecho = await DevolverAsync(empresaId, new DevolverAdeudosComando([new AdeudoDevuelto(lineaId, Motivo: motivo)]), ct).ConfigureAwait(false);
        return hecho.EsFallo ? Fallo(hecho.Error) : Resultado.Ok(hecho.Valor[0]);
    }

    /// <summary>Registra los adeudos que devuelve el banco: los que se habían cobrado o anticipado se cargan en la cuenta y todos vuelven a estar pendientes.</summary>
    /// <returns>Las remesas a las que pertenecen.</returns>
    public async Task<Resultado<IReadOnlyList<RemesaDto>>> DevolverAsync(Guid empresaId, DevolverAdeudosComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var pedidos = (comando.Adeudos ?? []).DistinctBy(a => a.LineaId).ToDictionary(a => a.LineaId);
        if (pedidos.Count == 0)
        {
            return FalloVarias(Error.Validacion("remesa.sin_devoluciones", "Selecciona los adeudos devueltos."));
        }

        if (pedidos.Values.Any(a => a.Gastos < 0m) || comando.Iva < 0m)
        {
            return FalloVarias(GastosNoValidos);
        }

        foreach (var id in (await _remesas.DeLineasAsync(empresaId, pedidos.Keys, ct).ConfigureAwait(false)).Order())
        {
            await _unidad.BloquearAsync(Turnos.De("remesa", id), ct).ConfigureAwait(false);
        }

        // Se leen después de esperar el turno: puede que otra persona acabe de devolver alguno.
        var remesas = new List<RemesaAdeudos>();
        foreach (var id in (await _remesas.DeLineasAsync(empresaId, pedidos.Keys, ct).ConfigureAwait(false)).Order())
        {
            remesas.Add((await _remesas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false))!);
        }

        if (remesas.SelectMany(r => r.Lineas).Count(l => pedidos.ContainsKey(l.Id)) != pedidos.Count)
        {
            return FalloVarias(LineaNoEncontrada);
        }

        var gastos = Redondeo.Dos(pedidos.Values.Sum(a => a.Gastos));
        if (comando.Iva >= gastos && comando.Iva > 0m)
        {
            return FalloVarias(Error.Validacion("remesa.iva_no_valido", "El IVA debe ser menor que los gastos de devolución, que lo incluyen."));
        }

        var lugares = new Dictionary<Guid, LugarDelDinero>();
        foreach (var r in remesas)
        {
            lugares[r.Id] = await _automaticas.LugarAsync(empresaId, r.CuentaBancariaId, null, null, ct).ConfigureAwait(false);
        }

        if (comando.Iva > 0m && lugares.Values.Select(l => l.CuentaBancariaId).Distinct().Count() > 1)
        {
            return FalloVarias(Error.Validacion("remesa.varias_entidades", "Los adeudos son de cuentas distintas: registra por separado las devoluciones con IVA de cada entidad."));
        }

        var factura = await _facturas.PrepararAsync(empresaId, lugares[remesas[0].Id].CuentaBancariaId, new GastosDelBanco(gastos - comando.Iva, comando.Iva, comando.NumeroFactura), ct).ConfigureAwait(false);
        if (factura.EsFallo)
        {
            return FalloVarias(factura.Error);
        }

        var primeras = new List<(RemesaAdeudos Remesa, Guid? OperacionId)>();
        DateOnly? ultima = null;
        await BloquearSaldosAsync(remesas.SelectMany(r => r.Lineas).Where(l => pedidos.ContainsKey(l.Id) && l.Cobrada), ct).ConfigureAwait(false);
        foreach (var remesa in remesas)
        {
            var hecha = await DevolverDeAsync(remesa, remesa.Lineas.Where(l => pedidos.ContainsKey(l.Id)).ToList(), pedidos, comando, lugares[remesa.Id], factura.Valor is not null, ct).ConfigureAwait(false);
            if (hecha.EsFallo)
            {
                return FalloVarias(hecha.Error);
            }

            primeras.Add((remesa, hecha.Valor.OperacionId));
            ultima = ultima is { } u && u > hecha.Valor.Fecha ? u : hecha.Valor.Fecha;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await FacturarAsync(factura.Valor, ultima!.Value, pedidos.Count == 1 ? "Gastos de devolución de un adeudo" : $"Gastos de devolución de {pedidos.Count} adeudos", primeras, ct).ConfigureAwait(false);
        var fichas = new List<RemesaDto>();
        foreach (var remesa in remesas)
        {
            fichas.Add(await _gestion.FichaAsync(remesa, ct).ConfigureAwait(false));
        }

        return Resultado.Ok<IReadOnlyList<RemesaDto>>(fichas);
    }

    private async Task<Resultado<(Guid? OperacionId, DateOnly Fecha)>> DevolverDeAsync(RemesaAdeudos remesa, List<LineaRemesaAdeudo> lineas, Dictionary<Guid, AdeudoDevuelto> pedidos, DevolverAdeudosComando comando,
        LugarDelDinero lugar, bool facturados, CancellationToken ct)
    {
        var anticipada = remesa.Anticipada;
        var cobradas = lineas.Where(l => l.Cobrada).ToList();
        var fecha = await FechaDevolucionAsync(comando.Fecha, cobradas, ct).ConfigureAwait(false);
        if (fecha.EsFallo)
        {
            return Resultado.Fallo<(Guid?, DateOnly)>(fecha.Error);
        }

        // Antes de marcarlas: una devuelta ya no se puede devolver otra vez.
        foreach (var l in lineas)
        {
            var suya = pedidos[l.Id];
            if (remesa.DevolverLinea(l.Id, new DatosDevolucion(fecha.Valor, suya.Codigo, suya.Motivo, suya.Gastos), _reloj) is { EsFallo: true } no)
            {
                return Resultado.Fallo<(Guid?, DateOnly)>(no.Error);
            }
        }

        decimal Comision(IEnumerable<LineaRemesaAdeudo> cuales) => facturados ? 0m : Redondeo.Dos(cuales.Sum(l => pedidos[l.Id].Gastos));
        var operaciones = new Dictionary<Guid, Guid>();
        var movimientos = new Dictionary<Guid, Guid>();
        Guid? primera = null;
        var metodo = $"Devolución de la remesa nº {remesa.Numero}";
        if (cobradas.Count > 0 && await _periodos.NoAdmiteMovimientoAsync(remesa.EmpresaId, SentidoMovimiento.Cobro, fecha.Valor, ct).ConfigureAwait(false) is { } cerrado)
        {
            return Resultado.Fallo<(Guid?, DateOnly)>(cerrado);
        }

        foreach (var parte in cobradas.Chunk(OperacionTesoreria.PartidasMaximas))
        {
            var comision = Comision(parte);
            var operacion = await DeAdeudosAsync(remesa, parte, fecha.Valor, metodo, lugar, devueltos: true, movimientos, Conceptos((ConceptoOperacion.ComisionBancaria, comision)), ct).ConfigureAwait(false);
            if (operacion.EsFallo)
            {
                return Resultado.Fallo<(Guid?, DateOnly)>(operacion.Error);
            }

            Anotar(parte, operacion.Valor, Redondeo.Dos(parte.Sum(l => l.Importe)), comision);
        }

        // Los que no se han cobrado solo mueven dinero si el banco los había anticipado o cobra por devolverlos.
        var sinCobrar = lineas.Where(l => !l.Cobrada).ToList();
        var anticipado = anticipada ? Redondeo.Dos(sinCobrar.Sum(l => l.Importe)) : 0m;
        var gastos = Comision(sinCobrar);
        if (anticipado != 0m || gastos != 0m)
        {
            if (await PeriodoAsync(remesa.EmpresaId, TipoDocumento.MovimientoTesoreria, fecha.Valor, ct).ConfigureAwait(false) is { } sinPeriodo)
            {
                return Resultado.Fallo<(Guid?, DateOnly)>(sinPeriodo);
            }

            var operacion = await DirectaAsync(remesa, fecha.Valor, lugar, "Devolución", Conceptos((ConceptoOperacion.DeudaDescuento, anticipado), (ConceptoOperacion.ComisionBancaria, gastos)), ct).ConfigureAwait(false);
            if (operacion.EsFallo)
            {
                return Resultado.Fallo<(Guid?, DateOnly)>(operacion.Error);
            }

            Anotar(sinCobrar, operacion.Valor, anticipado, gastos);
        }

        foreach (var l in lineas)
        {
            Guid? cargo = null;
            if (comando.Repercutir && pedidos[l.Id].Gastos > 0m)
            {
                var partida = PartidaCarteraInicial.DeGastos(remesa.EmpresaId, l.ClienteId, l.ClienteNombre, l.Descripcion, l.GastosDevolucion, fecha.Valor, _reloj);
                if (partida.EsFallo)
                {
                    return Resultado.Fallo<(Guid?, DateOnly)>(partida.Error);
                }

                _cartera.Agregar(partida.Valor);
                cargo = partida.Valor.Id;
            }

            l.AnotarDevolucion(operaciones.TryGetValue(l.Id, out var o) ? o : null, movimientos.TryGetValue(l.Id, out var m) ? m : null, cargo);
        }

        return Resultado.Ok((primera, fecha.Valor));

        void Anotar(IReadOnlyCollection<LineaRemesaAdeudo> suyas, OperacionTesoreria operacion, decimal nominal, decimal comision)
        {
            foreach (var l in suyas)
            {
                operaciones[l.Id] = operacion.Id;
            }

            remesa.Liquidar(new LiquidacionRemesa(TipoLiquidacion.Devolucion, fecha.Valor, suyas.Count, nominal, 0m, comision, operacion.Importe, operacion.Id));
            primera ??= operacion.Id;
        }
    }

    /// <summary>Lee las devoluciones de un fichero del banco y busca a qué adeudos corresponden. No registra nada.</summary>
    public async Task<Resultado<DevolucionesLeidasDto>> LeerAsync(Guid empresaId, string? contenido, CancellationToken ct = default)
    {
        var fichero = DevolucionesDelBanco.Leer(contenido);
        if (fichero.EsFallo)
        {
            return Resultado.Fallo<DevolucionesLeidasDto>(fichero.Error);
        }

        var remesas = (await _remesas.PorMensajeAsync(empresaId, fichero.Valor.Devoluciones.Select(d => d.Mensaje).Distinct().ToList(), ct).ConfigureAwait(false)).ToDictionary(r => r.IdentificadorMensaje!);
        var cuentas = await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var leidas = new List<DevolucionLeidaDto>();
        var vistas = new HashSet<Guid>();
        foreach (var d in fichero.Valor.Devoluciones)
        {
            var motivo = MotivosDevolucionSepa.Describir(d.Codigo) ?? d.Detalle;
            if (remesas.GetValueOrDefault(d.Mensaje) is not { } remesa)
            {
                leidas.Add(new DevolucionLeidaDto(null, null, null, d.Adeudo ?? d.Mensaje, d.Deudor ?? string.Empty, d.Importe, d.Codigo, motivo, false, 0m, "No corresponde a ninguna remesa"));
                continue;
            }

            var suyas = d.Adeudo is { } uno ? remesa.Lineas.Where(l => l.IdentificadorAdeudo == uno)
                : d.Bloque is { } bloque ? FicheroAdeudos.PorBloque(remesa.Fichero)[bloque].Select(x => remesa.Lineas.FirstOrDefault(l => l.IdentificadorAdeudo == x)).OfType<LineaRemesaAdeudo>()
                : remesa.Lineas;
            var condiciones = GestionRemesas.CuentaDe(remesa, cuentas)?.Condiciones ?? CondicionesBancarias.Ninguna;
            var antes = leidas.Count;
            foreach (var l in suyas.Where(l => vistas.Add(l.Id)))
            {
                leidas.Add(new DevolucionLeidaDto(remesa.Numero, remesa.Id, l.Id, l.Descripcion, l.ClienteNombre, l.Importe, d.Codigo, motivo, MotivosDevolucionSepa.RevisarMandato(d.Codigo),
                    CalculoLiquidacion.Devolucion(condiciones, l.Importe),
                    l.Estado == EstadoLineaRemesa.Devuelta ? "Ya está devuelto" : l.Estado == EstadoLineaRemesa.Anulada ? "La remesa está anulada"
                    : d.Importe is { } importe && importe != l.Importe ? $"El fichero devuelve {Redondeo.Formatear(importe)} €" : null));
            }

            if (leidas.Count == antes && d.Adeudo is { } falta && !remesa.Lineas.Any(l => l.IdentificadorAdeudo == falta))
            {
                leidas.Add(new DevolucionLeidaDto(remesa.Numero, remesa.Id, null, falta, d.Deudor ?? string.Empty, d.Importe, d.Codigo, motivo, false, 0m, "El adeudo no está en la remesa"));
            }
        }

        var cuenta = remesas.Values.FirstOrDefault() is { } primera ? GestionRemesas.CuentaDe(primera, cuentas) : null;
        return Resultado.Ok(new DevolucionesLeidasDto(fichero.Valor.Fecha, leidas, cuenta?.Condiciones.IvaComisiones, cuenta?.AcreedorId is not null));
    }

    /// <summary>La operación con el cobro o la devolución de unos adeudos, y el movimiento de cada uno en <paramref name="hechos"/>.</summary>
    private async Task<Resultado<OperacionTesoreria>> DeAdeudosAsync(RemesaAdeudos remesa, LineaRemesaAdeudo[] lineas, DateOnly fecha, string metodo, LugarDelDinero lugar, bool devueltos, Dictionary<Guid, Guid> hechos,
        List<ConceptoAplicado> conceptos, CancellationToken ct)
    {
        var movimientos = new List<Movimiento>();
        var partidas = new List<PartidaOperacion>();
        foreach (var l in lineas)
        {
            var movimiento = devueltos ? Movimiento.Devolver(remesa.EmpresaId, l.DocumentoId, l.Importe, fecha, metodo, _reloj, tipo: l.TipoDocumento)
                : Movimiento.Crear(remesa.EmpresaId, l.TipoDocumento, l.DocumentoId, SentidoMovimiento.Cobro, l.Importe, fecha, metodo, _reloj);
            if (movimiento.EsFallo)
            {
                return Resultado.Fallo<OperacionTesoreria>(movimiento.Error);
            }

            movimientos.Add(movimiento.Valor.Del(l.NumeroVencimiento));
            partidas.Add(await _documentos.LeerAsync(remesa.EmpresaId, l.TipoDocumento, l.DocumentoId, ct).ConfigureAwait(false) is { } documento ? documento.Partida(movimiento.Valor)
                : new PartidaOperacion(l.TipoDocumento, l.DocumentoId, l.Referencia, l.NumeroVencimiento, movimiento.Valor.Importe, null, null, 0m, l.ClienteId, l.ClienteNombre));
            hechos[l.Id] = movimiento.Valor.Id;
        }

        var operacion = OperacionTesoreria.DeDocumentos(remesa.EmpresaId, TipoOperacion.Cobro, fecha, lugar, partidas, conceptos, new DatosOperacion(metodo), OrigenOperacion.Remesa, remesa.Id,
            await _usuarios.ActualAsync(ct).ConfigureAwait(false), _reloj.AhoraUtc);
        if (operacion.EsCorrecto)
        {
            await _automaticas.NumerarAsync(operacion.Valor, null, ct).ConfigureAwait(false);
            _operaciones.Agregar(operacion.Valor);
            movimientos.ForEach(m => _movimientos.Agregar(m.EnOperacion(operacion.Valor.Id)));
        }

        return operacion;
    }

    /// <param name="referencia">Lo que ha hecho el banco.</param>
    private async Task<Resultado<OperacionTesoreria>> DirectaAsync(RemesaAdeudos remesa, DateOnly fecha, LugarDelDinero lugar, string referencia, List<ConceptoAplicado> conceptos, CancellationToken ct)
    {
        var operacion = OperacionTesoreria.Directa(remesa.EmpresaId, fecha, lugar, conceptos, new DatosOperacion($"Remesa nº {remesa.Numero}", referencia), OrigenOperacion.Remesa, remesa.Id,
            await _usuarios.ActualAsync(ct).ConfigureAwait(false), _reloj.AhoraUtc);
        if (operacion.EsCorrecto)
        {
            await _automaticas.NumerarAsync(operacion.Valor, null, ct).ConfigureAwait(false);
            _operaciones.Agregar(operacion.Valor);
        }

        return operacion;
    }

    private async Task FacturarAsync(FacturaPreparada? factura, DateOnly fecha, string concepto, IReadOnlyList<(RemesaAdeudos Remesa, Guid? OperacionId)> remesas, CancellationToken ct)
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

    /// <summary>Lo que ya se ha cobrado de otra manera no se vuelve a cobrar con la remesa.</summary>
    private async Task<Error?> NoSeCobranAsync(Guid empresaId, List<LineaRemesaAdeudo> adeudos, CancellationToken ct)
    {
        var problemas = new List<string>();
        foreach (var grupo in adeudos.GroupBy(l => (l.TipoDocumento, l.DocumentoId)))
        {
            var (primera, importe) = (grupo.First(), Redondeo.Dos(grupo.Sum(l => l.Importe)));
            var documento = await _documentos.ParaSaldarAsync(empresaId, grupo.Key.TipoDocumento, grupo.Key.DocumentoId, primera.FechaCargo, ct).ConfigureAwait(false);
            if (documento.EsFallo)
            {
                problemas.Add($"{primera.Referencia}: {documento.Error.Mensaje.TrimEnd('.')}");
                continue;
            }

            var pendiente = Redondeo.Dos(documento.Valor.Total - await _movimientos.SumaAsync(grupo.Key.TipoDocumento, grupo.Key.DocumentoId, ct).ConfigureAwait(false));
            if (importe > pendiente)
            {
                problemas.Add($"{primera.Referencia}: pendiente {Redondeo.Formatear(pendiente)} € y la remesa carga {Redondeo.Formatear(importe)} €. Comprueba si se cobró manualmente");
            }
        }

        return problemas.Count == 0 ? null
            : Error.Conflicto("remesa.cobro_imposible", "No se puede cobrar la remesa: " + string.Join("; ", problemas) + ". Devuelve esos adeudos y vuelve a intentarlo.");
    }

    private async Task<Resultado<DateOnly>> FechaDevolucionAsync(DateOnly? pedida, List<LineaRemesaAdeudo> cobradas, CancellationToken ct)
    {
        DateOnly? cobro = null;
        foreach (var l in cobradas)
        {
            if (await _movimientos.ObtenerAsync(l.MovimientoId!.Value, ct).ConfigureAwait(false) is { } m && (cobro is null || m.Fecha > cobro))
            {
                cobro = m.Fecha;
            }
        }

        if (pedida is not { } fecha)
        {
            return Resultado.Ok(cobro is { } c && c > _reloj.Hoy ? c : _reloj.Hoy);
        }

        return cobro > fecha ? Resultado.Fallo<DateOnly>(Error.Validacion("remesa.devolucion_antes_del_cobro", $"La devolución no puede ser anterior al cobro, del {cobro:dd/MM/yyyy}."))
            : Futura(fecha) is { } futura ? Resultado.Fallo<DateOnly>(futura) : Resultado.Ok(fecha);
    }

    private async Task BloquearSaldosAsync(IEnumerable<LineaRemesaAdeudo> lineas, CancellationToken ct)
    {
        foreach (var documento in lineas.Select(l => l.DocumentoId).Distinct().Order())
        {
            await _unidad.BloquearAsync(Turnos.De("saldo", documento), ct).ConfigureAwait(false);
        }
    }

    /// <summary>El aviso de que con ese importe se pasa el límite de la línea de descuento de la cuenta.</summary>
    private async Task<string?> SobreElLimiteAsync(Guid empresaId, CuentaBancaria? cuenta, decimal nominal, CancellationToken ct)
    {
        if (cuenta?.Condiciones.DescuentoLimite is not { } limite)
        {
            return null;
        }

        var riesgo = (await _remesas.RiesgoDescuentoAsync(empresaId, ct).ConfigureAwait(false)).GetValueOrDefault(cuenta.Id) + nominal;
        return riesgo <= limite ? null : $"Con esta remesa el riesgo en «{cuenta.Alias}» es de {Redondeo.Formatear(riesgo)} € y su línea de descuento tiene un límite de {Redondeo.Formatear(limite)} €.";
    }

    private Task<Error?> PeriodoAsync(Guid empresaId, TipoDocumento tipo, DateOnly fecha, CancellationToken ct) => _periodos.NoAdmiteAsync(empresaId, tipo, fecha, "movimiento", ct);

    private Error? Futura(DateOnly fecha) => fecha > _reloj.Hoy ? Error.Validacion("remesa.fecha_futura", "La fecha no puede ser posterior a hoy.") : null;

    private static Error? NoValidos(params decimal[] importes) => importes.Any(i => i < 0m) ? GastosNoValidos : null;

    private static readonly Error LineaNoEncontrada = Error.NoEncontrado("remesa.linea_no_encontrada", "El adeudo no pertenece a esta remesa.");

    private static readonly Error GastosNoValidos = Error.Validacion("remesa.gastos_no_validos", "Los intereses, las comisiones y los gastos no pueden ser negativos.");

    private static List<ConceptoAplicado> Conceptos(params (ConceptoOperacion Concepto, decimal Importe)[] importes) =>
        importes.Select(i => (i.Concepto, Importe: Redondeo.Dos(i.Importe))).Where(i => i.Importe != 0m).Select(i => ConceptosDeOperacion.De(i.Concepto).Por(i.Importe)).ToList();

    private static Resultado<RemesaDto> Fallo(Error error) => Resultado.Fallo<RemesaDto>(error);

    private static Resultado<IReadOnlyList<RemesaDto>> FalloVarias(Error error) => Resultado.Fallo<IReadOnlyList<RemesaDto>>(error);
}

/// <summary>Las comisiones de una entidad listas para registrarse como factura.</summary>
public sealed record FacturaPreparada(Guid EmpresaId, Guid AcreedorId, Guid? CuentaBancariaId, string Numero, decimal Base, decimal Iva, string CodigoIva);

/// <summary>
/// Registra las comisiones que la entidad factura con IVA: la factura de compra a nombre del acreedor de la cuenta, para que el IVA llegue a la declaración, y su pago, que el banco ya ha cargado.
/// </summary>
public sealed class FacturasDeEntidad
{
    private readonly IRepositorioCuentasBancarias _cuentas;
    private readonly RegistrarGasto _registrar;
    private readonly RegistrarPago _pagar;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly ICatalogoIvaEmpresa _tiposIva;
    private readonly IPermisosUsuario _permisos;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IAvisosPeticion _avisos;

    public FacturasDeEntidad(IRepositorioCuentasBancarias cuentas, RegistrarGasto registrar, RegistrarPago pagar, IRepositorioMovimientos movimientos, ICatalogoIvaEmpresa tiposIva, IPermisosUsuario permisos,
        IUsuariosDeEmpresa usuarios, IAvisosPeticion avisos) =>
        (_cuentas, _registrar, _pagar, _movimientos, _tiposIva, _permisos, _usuarios, _avisos) = (cuentas, registrar, pagar, movimientos, tiposIva, permisos, usuarios, avisos);

    /// <summary>Comprueba que se podrá registrar antes de tocar la remesa. Null si no hay IVA: van en la misma operación.</summary>
    internal async Task<Resultado<FacturaPreparada?>> PrepararAsync(Guid empresaId, Guid? cuentaId, GastosDelBanco gastos, CancellationToken ct)
    {
        if (gastos.Comisiones < 0m || gastos.Iva < 0m)
        {
            return Fallo("remesa.gastos_no_validos", "Los intereses, las comisiones y los gastos no pueden ser negativos.");
        }

        if (gastos.Iva == 0m)
        {
            return Resultado.Ok<FacturaPreparada?>(null);
        }

        if (gastos.Comisiones == 0m)
        {
            return Fallo("remesa.iva_no_valido", "Indica el importe de las comisiones a las que corresponde el IVA.");
        }

        if (string.IsNullOrWhiteSpace(gastos.NumeroFactura))
        {
            return Fallo("remesa.sin_numero_factura", "Indica el número de la factura o de la liquidación del banco: con IVA, sus comisiones se registran como factura de compra.");
        }

        var cuenta = cuentaId is { } id ? await _cuentas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) : null;
        if (cuenta?.AcreedorId is not { } acreedor)
        {
            return Fallo("remesa.sin_acreedor", cuenta is null ? "Indica una cuenta bancaria para la empresa: sin ella no se sabe qué entidad factura las comisiones."
                : $"Indica el acreedor de la entidad en la ficha de la cuenta «{cuenta.Alias}» para registrar la factura de sus comisiones.");
        }

        if (!_permisos.Tiene(Permisos.GastoGestionar))
        {
            return Resultado.Fallo<FacturaPreparada?>(Error.Prohibido("remesa.sin_permiso_facturas", "Las comisiones con IVA se registran como factura de compra y no tienes permiso para gestionar facturas de compra."));
        }

        var iva = await _tiposIva.ObtenerAsync(ct).ConfigureAwait(false);
        var tipo = gastos.Iva / gastos.Comisiones * 100m;
        // El tipo que más se acerca: en unas comisiones de céntimos, el redondeo mueve el porcentaje.
        var suyo = iva.Activos.Select(t => t.Porcentaje).Where(p => p > 0m && Math.Abs(Redondeo.Dos(gastos.Comisiones * p / 100m) - gastos.Iva) <= 0.05m).OrderBy(p => Math.Abs(p - tipo)).Cast<decimal?>().FirstOrDefault();
        return suyo is { } porcentaje && iva.PorPorcentaje(porcentaje) is { } codigo
            ? Resultado.Ok<FacturaPreparada?>(new FacturaPreparada(empresaId, acreedor, cuenta.Id, gastos.NumeroFactura.Trim(), Redondeo.Dos(gastos.Comisiones), Redondeo.Dos(gastos.Iva), codigo))
            : Fallo("remesa.iva_no_valido", $"El IVA indicado es un {tipo.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',')} % de las comisiones y no corresponde a ningún tipo de la empresa.");
    }

    /// <summary>La liquidación ya está guardada: si la factura no se puede registrar, se avisa.</summary>
    internal async Task<Guid?> RegistrarAsync(FacturaPreparada f, DateOnly fecha, string concepto, CancellationToken ct)
    {
        var quien = await _usuarios.ActualAsync(ct).ConfigureAwait(false);
        var gasto = await _registrar.EjecutarAsync(f.EmpresaId, new RegistrarGastoComando(concepto, f.Base, f.AcreedorId, Fecha: fecha, NumeroFacturaProveedor: f.Numero)
        {
            FechaFactura = fecha, Lineas = [new LineaFacturaCompraComando(concepto, 1m, f.Base, f.CodigoIva)], Cuotas = [new CuotaIndicada(f.CodigoIva, f.Iva)],
        }, quien.Id ?? Guid.Empty, ct).ConfigureAwait(false);
        if (gasto.EsFallo)
        {
            _avisos.Avisar($"No se ha registrado la factura {f.Numero} de la entidad: {gasto.Error.Mensaje}");
            return null;
        }

        if (gasto.Valor.Estado == nameof(EstadoGasto.PendienteAprobacion))
        {
            _avisos.Avisar($"La factura {f.Numero} de la entidad está pendiente de aprobación: registra su pago cuando se apruebe.");
            return gasto.Valor.Id;
        }

        var pendiente = Redondeo.Dos(gasto.Valor.Total - await _movimientos.SumaAsync(TipoDocumentoTesoreria.Gasto, gasto.Valor.Id, ct).ConfigureAwait(false));
        if (pendiente > 0m && await _pagar.EjecutarAsync(f.EmpresaId, new RegistrarPagoComando(gasto.Valor.Id, pendiente, fecha, "Domiciliacion", CuentaBancariaId: f.CuentaBancariaId), ct).ConfigureAwait(false) is { EsFallo: true } pago)
        {
            _avisos.Avisar($"No se ha registrado el pago de la factura {f.Numero} de la entidad: {pago.Error.Mensaje}");
        }

        return gasto.Valor.Id;
    }

    private static Resultado<FacturaPreparada?> Fallo(string codigo, string mensaje) => Resultado.Fallo<FacturaPreparada?>(Error.Validacion(codigo, mensaje));
}
