using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Los cobros, los pagos, los traspasos y los movimientos directos: se registran, se consultan, se corrigen y se anulan.</summary>
public sealed class GestionOperaciones
{
    /// <summary>Las que caben en la lista.</summary>
    public const int MaximoEnLista = 1000;

    private static readonly Error NoEncontrada = Error.NoEncontrado("operacion.no_encontrada", "La operación no existe.");

    private readonly IRepositorioOperaciones _operaciones;
    private readonly OperacionesAutomaticas _automaticas;
    private readonly LectorDocumentos _documentos;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IConsultaTesoreria _saldos;
    private readonly IRepositorioRemesas _remesas;
    private readonly IRepositorioCuentasBancarias _cuentas;
    private readonly IRepositorioCajas _cajas;
    private readonly GestionCajas _mostrador;
    private readonly DeshacerRemesas _deshacer;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IControlBloqueoDocumentos _periodos;
    private readonly IConsultaPlanContable _plan;
    private readonly IConversorDivisa _cambios;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IAvisosPeticion _avisos;
    private readonly IReloj _reloj;

    public GestionOperaciones(IRepositorioOperaciones operaciones, OperacionesAutomaticas automaticas, LectorDocumentos documentos, IRepositorioMovimientos movimientos, IConsultaTesoreria saldos, IRepositorioRemesas remesas,
        IRepositorioCuentasBancarias cuentas, IRepositorioCajas cajas, GestionCajas mostrador, IUnidadDeTrabajoTesoreria unidad, IControlBloqueoDocumentos periodos, IConsultaPlanContable plan, IConversorDivisa cambios,
        IUsuariosDeEmpresa usuarios, IAvisosPeticion avisos, DeshacerRemesas deshacer, IReloj reloj)
    {
        _deshacer = deshacer;
        (_operaciones, _automaticas, _documentos, _movimientos, _saldos, _remesas, _cuentas, _cajas) = (operaciones, automaticas, documentos, movimientos, saldos, remesas, cuentas, cajas);
        (_mostrador, _unidad, _periodos, _plan, _cambios, _usuarios, _avisos, _reloj) = (mostrador, unidad, periodos, plan, cambios, usuarios, avisos, reloj);
    }

    // ------------------------------------------------------------------------------------ Consultar

    public async Task<ListaOperaciones> ListarAsync(Guid empresaId, FiltroOperaciones filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var suyas = await _operaciones.ListarAsync(empresaId, filtro, MaximoEnLista + 1, ct).ConfigureAwait(false);
        var nombres = await NombresAsync(empresaId, ct).ConfigureAwait(false);
        return new ListaOperaciones(suyas.Take(MaximoEnLista).Select(nombres.Resumen).ToList(), suyas.Count > MaximoEnLista);
    }

    public async Task<Resultado<OperacionDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _operaciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } operacion
            ? Resultado.Ok((await NombresAsync(empresaId, ct).ConfigureAwait(false)).Entera(operacion, (await NoSeAnulaAsync(operacion, ct).ConfigureAwait(false))?.Mensaje))
            : Resultado.Fallo<OperacionDto>(NoEncontrada);

    /// <summary>Con qué origen se contabiliza: el suyo o el del cierre de la caja en la que se hizo. Null si no se contabiliza.</summary>
    public async Task<Resultado<(string OrigenTipo, Guid OrigenId)?>> AsientoAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _operaciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } operacion)
        {
            return Resultado.Fallo<(string, Guid)?>(NoEncontrada);
        }

        if ((operacion.TurnoCajaId ?? operacion.DestinoTurnoId) is not { } turnoId)
        {
            return Resultado.Ok<(string, Guid)?>(operacion.Origen == OrigenOperacion.Anterior ? null : (OrigenesContabilizacion.Operacion, operacion.ContableId));
        }

        var turno = await _cajas.TurnoAsync(empresaId, turnoId, ct).ConfigureAwait(false);
        return Resultado.Ok<(string, Guid)?>(turno?.ContableId is { } cierre && operacion.Viva ? (OrigenesContabilizacion.CierreCaja, cierre) : null);
    }

    /// <summary>Lo que ha entrado y salido por una cuenta bancaria en un periodo, con el saldo que deja cada movimiento.</summary>
    public async Task<Resultado<ExtractoCuentaDto>> ExtractoAsync(Guid empresaId, Guid cuentaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default)
    {
        if (await _cuentas.ObtenerAsync(empresaId, cuentaId, ct).ConfigureAwait(false) is not { } cuenta)
        {
            return Resultado.Fallo<ExtractoCuentaDto>(GestionCuentasBancarias.NoEncontrada);
        }

        var fin = hasta ?? _reloj.Hoy;
        var inicio = desde ?? fin.AddMonths(-3);
        var antes = (await _operaciones.VariacionPorCuentaAsync(empresaId, inicio, ct).ConfigureAwait(false)).GetValueOrDefault(cuentaId);
        var nombres = await NombresAsync(empresaId, ct).ConfigureAwait(false);

        // El saldo inicial es el del final de su día: lo de ese día y lo anterior ya está en él.
        var suyas = (await _operaciones.DeCuentaAsync(empresaId, cuentaId, inicio, fin, ct).ConfigureAwait(false)).Where(o => cuenta.FechaSaldoInicial is not { } partida || o.Fecha > partida).ToList();
        var saldo = cuenta.SaldoInicial + antes;
        var anterior = saldo;
        var filas = suyas.ConvertAll(o =>
        {
            var importe = o.CuentaBancariaId == cuentaId ? o.EnSuCuenta : o.ImporteDestino;
            saldo += importe;
            return new MovimientoDeCuentaDto(nombres.Resumen(o), importe, saldo);
        });
        return Resultado.Ok(new ExtractoCuentaDto(inicio, fin, anterior, filas.Where(f => f.Importe > 0m).Sum(f => f.Importe), filas.Where(f => f.Importe < 0m).Sum(f => f.Importe), saldo, filas));
    }

    // ------------------------------------------------------------------------------------ Registrar

    public async Task<Resultado<OperacionDto>> RegistrarAsync(Guid empresaId, RegistrarOperacionComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var fecha = comando.Fecha ?? _reloj.Hoy;
        if (!Enum.IsDefined(comando.Tipo))
        {
            return Fallo(Error.Validacion("operacion.tipo_no_valido", "Indica si es un cobro, un pago, un traspaso o un movimiento directo."));
        }

        if (await _periodos.NoAdmiteAsync(empresaId, OperacionesAutomaticas.DocumentoDe(comando.Tipo), fecha, "operacion", ct).ConfigureAwait(false) is { } cerrado)
        {
            return Fallo(cerrado);
        }

        var conceptos = await ConceptosAsync(empresaId, comando.Conceptos ?? [], ct).ConfigureAwait(false);
        if (conceptos.EsFallo)
        {
            return Fallo(conceptos.Error);
        }

        var cuentas = await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false);
        if ((NoSirve(cuentas, comando.CuentaBancariaId) ?? NoSirve(cuentas, comando.DestinoCuentaId)) is { } mala)
        {
            return Fallo(mala);
        }

        var hecha = comando.Tipo switch
        {
            TipoOperacion.Traspaso => await TraspasarAsync(empresaId, comando, fecha, conceptos.Valor, ct).ConfigureAwait(false),
            TipoOperacion.Apunte => await DirectaAsync(empresaId, comando, fecha, conceptos.Valor, ct).ConfigureAwait(false),
            _ => await DeDocumentosAsync(empresaId, comando, fecha, conceptos.Valor, ct).ConfigureAwait(false),
        };
        if (hecha.EsFallo)
        {
            return Fallo(hecha.Error);
        }

        if (await _automaticas.NumerarAsync(hecha.Valor, string.IsNullOrWhiteSpace(comando.Serie) ? null : comando.Serie.Trim(), ct).ConfigureAwait(false) is { } sinSerie)
        {
            return Fallo(sinSerie);
        }

        _operaciones.Agregar(hecha.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok((await NombresAsync(empresaId, ct).ConfigureAwait(false)).Entera(hecha.Valor, null));
    }

    private async Task<Resultado<OperacionTesoreria>> DirectaAsync(Guid empresaId, RegistrarOperacionComando c, DateOnly fecha, IReadOnlyList<ConceptoAplicado> conceptos, CancellationToken ct) => c.CajaId is not null
        ? Resultado.Fallo<OperacionTesoreria>(Error.Validacion("operacion.en_caja", "Las entradas y las salidas de efectivo de una caja se registran en la propia caja."))
        : OperacionTesoreria.Directa(empresaId, fecha, new LugarDelDinero(c.CuentaBancariaId), conceptos, new DatosOperacion(c.Medio, c.Referencia, c.Notas), OrigenOperacion.Manual, null,
            await _usuarios.ActualAsync(ct).ConfigureAwait(false), _reloj.AhoraUtc);

    private async Task<Resultado<OperacionTesoreria>> TraspasarAsync(Guid empresaId, RegistrarOperacionComando c, DateOnly fecha, IReadOnlyList<ConceptoAplicado> conceptos, CancellationToken ct)
    {
        if (conceptos.Count > 0 && (c.CajaId is not null || c.DestinoCajaId is not null))
        {
            return Resultado.Fallo<OperacionTesoreria>(Error.Validacion("operacion.gastos_en_caja", "Los gastos de un traspaso con una caja se registran aparte, en la cuenta bancaria."));
        }

        // Las cajas, siempre en el mismo orden: dos traspasos cruzados no se esperan el uno al otro.
        var turnos = new Dictionary<Guid, TurnoCaja>();
        foreach (var id in new[] { c.CajaId, c.DestinoCajaId }.OfType<Guid>().Distinct().Order())
        {
            var abierta = await _mostrador.TurnoParaTraspasoAsync(empresaId, id, ct).ConfigureAwait(false);
            if (abierta.EsFallo)
            {
                return Resultado.Fallo<OperacionTesoreria>(abierta.Error);
            }

            turnos[id] = abierta.Valor;
        }

        LugarDelDinero Lugar(Guid? cuenta, Guid? caja) => caja is { } suya ? new LugarDelDinero(null, suya, turnos[suya].Id) : new LugarDelDinero(cuenta);
        var quien = await _usuarios.ActualAsync(ct).ConfigureAwait(false);
        var hecho = OperacionTesoreria.DeTraspaso(empresaId, fecha, Lugar(c.CuentaBancariaId, c.CajaId), Lugar(c.DestinoCuentaId, c.DestinoCajaId), c.Importe, conceptos, new DatosOperacion(c.Medio, c.Referencia, c.Notas),
            OrigenOperacion.Manual, null, quien, _reloj.AhoraUtc);
        if (hecho.EsFallo)
        {
            return hecho;
        }

        foreach (var (caja, turno) in turnos)
        {
            var hay = turno.EfectivoSinVentas + (await _cajas.EfectivoCobradoAsync([turno.Id], ct).ConfigureAwait(false)).GetValueOrDefault(turno.Id);
            var apunte = turno.Traspasar(caja == c.CajaId ? TipoApunteCaja.Salida : TipoApunteCaja.Entrada, c.Importe, turnos.Count > 1, Primero(c.Referencia, c.Notas), hecho.Valor.Id, hay, sinDecirlo: false, quien, _reloj.AhoraUtc);
            if (apunte.EsFallo)
            {
                return Resultado.Fallo<OperacionTesoreria>(apunte.Error);
            }
        }

        return hecho;

        static string? Primero(string? referencia, string? notas) =>
            (string.IsNullOrWhiteSpace(referencia) ? notas : referencia) is { Length: > 0 } texto ? texto.Trim()[..Math.Min(texto.Trim().Length, TurnoCaja.LongitudMaximaConcepto)] : null;
    }

    private async Task<Resultado<OperacionTesoreria>> DeDocumentosAsync(Guid empresaId, RegistrarOperacionComando c, DateOnly fecha, IReadOnlyList<ConceptoAplicado> conceptos, CancellationToken ct)
    {
        var pedidas = c.Partidas ?? [];
        if (pedidas.Count is 0 or > OperacionTesoreria.PartidasMaximas)
        {
            return Resultado.Fallo<OperacionTesoreria>(Error.Validacion("operacion.sin_partidas",
                pedidas.Count == 0 ? "Selecciona al menos un vencimiento." : $"Cada operación admite {OperacionTesoreria.PartidasMaximas} vencimientos."));
        }

        // La caja, antes que nada: mientras se apunta, nadie la cierra.
        var turno = await _mostrador.TurnoParaAsync(empresaId, c.CajaId, c.Medio, ct).ConfigureAwait(false);
        if (turno.EsFallo)
        {
            return Resultado.Fallo<OperacionTesoreria>(turno.Error);
        }

        if (turno.Valor is not null && conceptos.Count > 0)
        {
            return Resultado.Fallo<OperacionTesoreria>(Error.Validacion("operacion.gastos_en_caja", "Los gastos y los ajustes de un cobro o un pago por caja se registran aparte, en la cuenta bancaria."));
        }

        var deudas = await DeudasAsync(empresaId, c.Tipo, pedidas, fecha, ct).ConfigureAwait(false);
        if (deudas.EsFallo)
        {
            return Resultado.Fallo<OperacionTesoreria>(deudas.Error);
        }

        var hechos = new List<Movimiento>();
        foreach (var p in pedidas)
        {
            var movimiento = await SaldarAsync(empresaId, deudas.Valor[p.DocumentoId], p, fecha, c.Medio, ct).ConfigureAwait(false);
            if (movimiento.EsFallo)
            {
                return Resultado.Fallo<OperacionTesoreria>(movimiento.Error);
            }

            hechos.Add(movimiento.Valor.EnCaja(turno.Valor));
        }

        // El dinero ya está cobrado o pagado: se registra, pero se avisa.
        foreach (var aviso in RegistrarCobro.EnMetalico(c.Medio, turno.Valor) ? deudas.Valor.Values.Select(d => LimiteEfectivo.PorQueNo(d.Documento.Total)).OfType<string>().Distinct() : [])
        {
            _avisos.Avisar(aviso);
        }

        var cuentas = deudas.Valor.Values.Select(d => d.Documento.CuentaBancariaId).Distinct().ToList();
        var lugar = await _automaticas.LugarAsync(empresaId, c.CuentaBancariaId ?? (cuentas.Count == 1 ? cuentas[0] : null), turno.Valor, c.Medio, ct).ConfigureAwait(false);
        var operacion = OperacionTesoreria.DeDocumentos(empresaId, c.Tipo, fecha, lugar, hechos.ConvertAll(m => deudas.Valor[m.DocumentoId].Documento.Partida(m)), conceptos,
            new DatosOperacion(turno.Valor is null ? c.Medio : hechos[0].Metodo, c.Referencia, c.Notas), OrigenOperacion.Manual, null, await _usuarios.ActualAsync(ct).ConfigureAwait(false), _reloj.AhoraUtc);
        if (operacion.EsCorrecto)
        {
            hechos.ForEach(m => _movimientos.Agregar(m.EnOperacion(operacion.Valor.Id)));
        }

        return operacion;
    }

    /// <summary>Un documento con lo que se ha pagado de él, contando lo que se va añadiendo.</summary>
    private sealed class Deuda(DocumentoDeTesoreria documento, decimal liquidado, decimal liquidadoDivisa, PagadoPorPlazo? asignado)
    {
        private readonly Dictionary<int, decimal> _euros = new(asignado?.Euros ?? PagadoPorPlazo.Nada.Euros);
        private readonly Dictionary<int, decimal> _enDivisa = new(asignado?.EnDivisa ?? PagadoPorPlazo.Nada.EnDivisa);
        private decimal _liquidado = liquidado;
        private decimal _liquidadoDivisa = liquidadoDivisa;

        public DocumentoDeTesoreria Documento { get; } = documento;

        /// <summary>Lo que queda, en euros, de un plazo o de todos.</summary>
        public decimal Pendiente(int? plazo) => RepartoVencimientos.Calcular(Documento.Plazos, _liquidado, _euros).Where(p => plazo is null || p.Numero == plazo).Sum(p => p.Pendiente);

        /// <summary>Lo que queda en su moneda y en euros de cada plazo, o del que se diga, en positivo.</summary>
        public DeudaEnDivisa EnSuMoneda(int? plazo) => new(Documento.Divisa, RepartoVencimientos.EnDivisa(Documento.Plazos, _liquidadoDivisa, _enDivisa)
            .Zip(RepartoVencimientos.Calcular(Documento.Plazos, _liquidado, _euros), (suya, euros) => (suya.Numero, Plazo: new PlazoEnDivisa(Math.Abs(suya.Pendiente), Math.Abs(euros.Pendiente))))
            .Where(p => plazo is null || p.Numero == plazo).Select(p => p.Plazo).ToList());

        public void Sumar(Movimiento m)
        {
            _liquidado += m.Importe;
            _liquidadoDivisa += m.ImporteDivisa ?? 0m;
            if (m.NumeroVencimiento is { } plazo)
            {
                _euros[plazo] = _euros.GetValueOrDefault(plazo) + m.Importe;
                _enDivisa[plazo] = _enDivisa.GetValueOrDefault(plazo) + (m.ImporteDivisa ?? 0m);
            }
        }
    }

    /// <summary>Lee los documentos que se van a saldar, sin que nadie más los cobre o los pague mientras tanto, y comprueba que lo admiten.</summary>
    private async Task<Resultado<Dictionary<Guid, Deuda>>> DeudasAsync(Guid empresaId, TipoOperacion tipo, IReadOnlyList<PartidaPedida> pedidas, DateOnly fecha, CancellationToken ct)
    {
        foreach (var id in pedidas.Select(p => p.DocumentoId).Distinct().Order())
        {
            await _unidad.BloquearAsync(Turnos.De("saldo", id), ct).ConfigureAwait(false);
        }

        var deudas = new Dictionary<Guid, Deuda>();
        foreach (var grupo in pedidas.GroupBy(p => p.Tipo))
        {
            var ids = grupo.Select(p => p.DocumentoId).Distinct().ToList();
            var liquidado = await _saldos.LiquidadoPorDocumentosAsync(grupo.Key, ids, ct).ConfigureAwait(false);
            var enDivisa = await _saldos.LiquidadoDivisaPorDocumentosAsync(grupo.Key, ids, ct).ConfigureAwait(false);
            var asignado = await _saldos.AsignadoPorVencimientoAsync(grupo.Key, ids, ct).ConfigureAwait(false);
            foreach (var id in ids)
            {
                var leido = await _documentos.ParaSaldarAsync(empresaId, grupo.Key, id, fecha, ct).ConfigureAwait(false);
                if (leido.EsFallo)
                {
                    return Resultado.Fallo<Dictionary<Guid, Deuda>>(leido.Error);
                }

                if (leido.Valor.Sentido != (tipo == TipoOperacion.Pago ? SentidoMovimiento.Pago : SentidoMovimiento.Cobro))
                {
                    return Resultado.Fallo<Dictionary<Guid, Deuda>>(Error.Validacion("operacion.sentido_no_valido",
                        tipo == TipoOperacion.Pago ? $"{leido.Valor.Numero} es un documento por cobrar: no se puede incluir en un pago." : $"{leido.Valor.Numero} es un documento por pagar: no se puede incluir en un cobro."));
                }

                deudas[id] = new Deuda(leido.Valor, liquidado.GetValueOrDefault(id), enDivisa.GetValueOrDefault(id), asignado.GetValueOrDefault(id));
            }
        }

        // Lo que está en una remesa o en un efecto lo va a cobrar el banco: cobrarlo también por otro lado sería hacerlo dos veces.
        var enRemesa = await _remesas.LineasVivasAsync(empresaId, deudas.Keys.ToList(), ct).ConfigureAwait(false);
        var remesado = enRemesa.FirstOrDefault(l => l.PorCargar && pedidas.Any(p => p.DocumentoId == l.DocumentoId && (p.Vencimiento is null || p.Vencimiento == l.NumeroVencimiento) && !Cabe(p, l)));
        return remesado is null ? Resultado.Ok(deudas)
            : Resultado.Fallo<Dictionary<Guid, Deuda>>(Error.Conflicto("movimiento.en_remesa",
                $"El vencimiento {remesado.NumeroVencimiento} de {deudas[remesado.DocumentoId].Documento.Numero} {remesado.Situacion}: " + (remesado.Efecto is not null ? "registra su cobro o su cargo en la ficha del efecto, o anúlalo." : remesado.DePago ? "registra su pago en la remesa o quítalo de ella."
                    : "devuelve el adeudo o anula la remesa antes de registrar el cobro.")));

        // De un vencimiento documentado en parte se puede saldar el resto.
        bool Cabe(PartidaPedida p, LineaRemesaViva l) => l.Efecto is not null && p.Vencimiento is { } plazo
            && deudas[p.DocumentoId].Pendiente(plazo) - enRemesa.Where(o => o.PorCargar && o.DocumentoId == p.DocumentoId && o.NumeroVencimiento == plazo).Sum(o => o.Importe) >= p.Importe && p.Importe > 0m;
    }

    private async Task<Resultado<Movimiento>> SaldarAsync(Guid empresaId, Deuda deuda, PartidaPedida pedida, DateOnly fecha, string? medio, CancellationToken ct)
    {
        var d = deuda.Documento;
        if (pedida.Vencimiento is { } plazo && !d.Plazos.Any(v => v.Numero == plazo))
        {
            return Fallo(Error.Validacion("operacion.vencimiento_no_valido", $"{d.Numero} no tiene el vencimiento {plazo}."));
        }

        var cual = pedida.Vencimiento is { } n && d.Plazos.Count > 1 ? $"el vencimiento {n} de {d.Numero}" : d.Numero;
        var pendiente = deuda.Pendiente(pedida.Vencimiento);
        var euros = Redondeo.Dos(pedida.Importe);
        var signo = Math.Sign(pedida.ImporteDivisa is { } escrito && euros == 0m ? escrito : euros);
        if (signo == 0 || (pedida.ImporteDivisa is { } suyo && Math.Sign(Redondeo.Dos(suyo)) != signo))
        {
            return Fallo(Error.Validacion("movimiento.importe_invalido", $"Indica el importe de {cual}."));
        }

        if (d.TotalDivisa is null && pedida.ImporteDivisa is not null)
        {
            return Fallo(Error.Validacion("movimiento.no_divisa", $"{d.Numero} está en euros: indica el importe en euros."));
        }

        if (signo != Math.Sign(pendiente))
        {
            return Fallo(Error.Conflicto("movimiento.sobrepago", pendiente == 0m ? $"{Mayuscula(cual)} no tiene importe pendiente."
                : pendiente < 0m ? $"{Mayuscula(cual)} tiene un saldo a favor de {Redondeo.Formatear(-pendiente)} €: indica el importe en negativo."
                : $"{Mayuscula(cual)} está pendiente: indica el importe en positivo."));
        }

        CobroEnDivisa? enDivisa = null;
        var salda = Math.Abs(euros);
        if (d.TotalDivisa is not null)
        {
            var debe = deuda.EnSuMoneda(pedida.Vencimiento);
            var pagado = pedida.ImporteDivisa is { } dicho ? Math.Abs(Redondeo.Dos(dicho)) : debe.EnSuMoneda(salda);
            var banco = salda;
            if (euros == 0m)
            {
                if (await _cambios.AEurosAsync(empresaId, d.Divisa, pagado, fecha, ct).ConfigureAwait(false) is not { } alDia)
                {
                    return Fallo(Error.Validacion("divisa.sin_tasa", $"Sin tipo de cambio de {d.Divisa} para el {fecha:dd/MM/yyyy}: indica el importe en euros de {cual}."));
                }

                banco = alDia;
            }

            salda = pedida.ImporteDivisa is null ? banco : debe.EurosQueSalda(pagado);
            if (pagado > debe.Pendiente)
            {
                return Fallo(Error.Conflicto("movimiento.sobrepago", $"El importe supera el pendiente de {cual}: {Redondeo.Formatear(debe.Pendiente)} {d.Divisa}."));
            }

            enDivisa = new CobroEnDivisa(d.Divisa, pagado, banco - salda);
        }

        if (salda > Math.Abs(pendiente))
        {
            return Fallo(Error.Conflicto("movimiento.sobrepago", $"El importe supera el pendiente de {cual}: {Redondeo.Formatear(Math.Abs(pendiente))} €."));
        }

        var hecho = signo > 0 ? Movimiento.Crear(empresaId, d.Tipo, d.Id, d.Sentido, salda, fecha, medio, _reloj, enDivisa) : Movimiento.Devolver(empresaId, d.Id, salda, fecha, medio, _reloj, enDivisa, d.Tipo);
        if (hecho.EsCorrecto)
        {
            deuda.Sumar(hecho.Valor.Del(pedida.Vencimiento));
        }

        return hecho;

        static Resultado<Movimiento> Fallo(Error error) => Resultado.Fallo<Movimiento>(error);
    }

    private async Task<Resultado<List<ConceptoAplicado>>> ConceptosAsync(Guid empresaId, IReadOnlyList<ConceptoPedido> pedidos, CancellationToken ct)
    {
        var hechos = new List<ConceptoAplicado>();
        foreach (var p in pedidos)
        {
            if (!Enum.IsDefined(p.Concepto))
            {
                return Fallo("El concepto no es válido.");
            }

            var de = ConceptosDeOperacion.De(p.Concepto);
            var descripcion = string.IsNullOrWhiteSpace(p.Descripcion) ? de.Nombre : p.Descripcion.Trim();
            var cuenta = string.IsNullOrWhiteSpace(p.Cuenta) ? de.Cuenta : p.Cuenta.Trim();
            if (p.Importe <= 0m)
            {
                return Fallo($"Indica el importe de «{descripcion}», mayor que cero.");
            }

            if (cuenta is null || cuenta.Length is < 3 or > CuentaBancaria.LongitudMaximaSubcuenta || !cuenta.All(char.IsAsciiDigit))
            {
                return Fallo($"Indica la cuenta contable de «{descripcion}», de 3 a {CuentaBancaria.LongitudMaximaSubcuenta} dígitos.");
            }

            hechos.Add(new ConceptoAplicado(p.Concepto, descripcion, p.Cargo ?? de.Cargo ? p.Importe : -p.Importe, cuenta));
        }

        // La de cada concepto es del plan oficial: si a la empresa le falta, se da de alta al contabilizar.
        var pedidas = pedidos.Where(p => !string.IsNullOrWhiteSpace(p.Cuenta)).Select(p => p.Cuenta!.Trim()).Distinct().ToList();
        var noEstan = pedidas.Count == 0 ? [] : await _plan.NoAdmitidasAsync(empresaId, pedidas, ct).ConfigureAwait(false);
        return noEstan.Count > 0 ? Fallo($"La cuenta contable {noEstan[0]} no existe en el plan de la empresa.") : Resultado.Ok(hechos);

        static Resultado<List<ConceptoAplicado>> Fallo(string mensaje) => Resultado.Fallo<List<ConceptoAplicado>>(Error.Validacion("operacion.concepto_no_valido", mensaje));
    }

    // ------------------------------------------------------------------------------------ Corregir y anular

    /// <summary>Corrige la cuenta por la que pasó el dinero, el medio de pago, la referencia o las notas. Los importes no: se anula y se registra otra.</summary>
    public async Task<Resultado<OperacionDto>> CorregirAsync(Guid empresaId, Guid id, CorregirOperacionComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        await _unidad.BloquearAsync(Turnos.De("operacion", id), ct).ConfigureAwait(false);
        if (await _operaciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } operacion)
        {
            return Fallo(NoEncontrada);
        }

        var medio = string.IsNullOrWhiteSpace(comando.Medio) ? null : comando.Medio.Trim();
        var otroMedio = !string.Equals(medio, operacion.Medio, StringComparison.Ordinal);
        if (otroMedio && operacion.TurnoCajaId is not null)
        {
            return Fallo(Error.Conflicto("operacion.de_caja", $"{operacion.NumeroCompleto} se hizo en una caja: para cambiar el medio de pago, anúlala y regístrala de nuevo."));
        }

        if (comando.CuentaBancariaId != operacion.CuentaBancariaId)
        {
            if (NoSirve(await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false), comando.CuentaBancariaId) is { } mala)
            {
                return Fallo(mala);
            }

            if (await PeriodoAsync(operacion, ct).ConfigureAwait(false) is { } cerrado)
            {
                return Fallo(cerrado);
            }
        }

        var hecho = operacion.Corregir(new LugarDelDinero(comando.CuentaBancariaId), new DatosOperacion(medio, comando.Referencia, comando.Notas));
        if (hecho.EsFallo)
        {
            return Fallo(hecho.Error);
        }

        if (otroMedio && !DeRemesa(operacion))
        {
            foreach (var m in await _operaciones.MovimientosAsync(id, ct).ConfigureAwait(false))
            {
                m.CambiarMetodo(medio);
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
    }

    /// <summary>La anula: los documentos que saldaba vuelven a estar pendientes y su asiento se revierte.</summary>
    public async Task<Resultado<OperacionDto>> AnularAsync(Guid empresaId, Guid id, string? motivo, CancellationToken ct = default)
    {
        if (await _operaciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } operacion)
        {
            return Fallo(NoEncontrada);
        }

        if (DeRemesa(operacion) && operacion.OrigenId is { } origenId)
        {
            await _unidad.BloquearAsync(Turnos.De(operacion.Origen == OrigenOperacion.Efecto ? "efecto" : "remesa", origenId), ct).ConfigureAwait(false);
        }

        if (await NoSeAnulaAsync(operacion, ct, reservar: true).ConfigureAwait(false) is { } porQue)
        {
            return Fallo(porQue);
        }

        var movimientos = await _operaciones.MovimientosAsync(id, ct).ConfigureAwait(false);
        foreach (var documento in movimientos.Select(m => m.DocumentoId).Distinct().Order())
        {
            await _unidad.BloquearAsync(Turnos.De("saldo", documento), ct).ConfigureAwait(false);
        }

        if (DeRemesa(operacion) && await _deshacer.EjecutarAsync(operacion, movimientos, ct).ConfigureAwait(false) is { } enRemesa)
        {
            return Fallo(enRemesa);
        }

        var quien = await _usuarios.ActualAsync(ct).ConfigureAwait(false);
        var anulada = operacion.Anular(motivo, quien, _reloj.AhoraUtc);
        if (anulada.EsFallo)
        {
            return Fallo(anulada.Error);
        }

        foreach (var turnoId in new[] { operacion.TurnoCajaId, operacion.DestinoTurnoId }.OfType<Guid>())
        {
            if (operacion.Tipo == TipoOperacion.Traspaso && await _cajas.TurnoAsync(empresaId, turnoId, ct).ConfigureAwait(false) is { } turno && turno.QuitarTraspaso(id, quien, _reloj.AhoraUtc) is { EsFallo: true } no)
            {
                return Fallo(no.Error);
            }
        }

        foreach (var m in movimientos)
        {
            _movimientos.Eliminar(m);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
    }

    /// <summary>Sale de una remesa o de un efecto, que tienen que saber si se anula.</summary>
    private static bool DeRemesa(OperacionTesoreria o) => o.Origen is OrigenOperacion.Remesa or OrigenOperacion.RemesaPago or OrigenOperacion.Efecto;

    /// <summary>Por qué no se puede anular. Null si se puede.</summary>
    /// <param name="reservar">Se va a anular ya: sus cajas esperan a que se guarde.</param>
    private async Task<Error?> NoSeAnulaAsync(OperacionTesoreria o, CancellationToken ct, bool reservar = false)
    {
        if (!o.Viva)
        {
            return Error.Conflicto("operacion.anulada", $"{o.NumeroCompleto} está anulada.");
        }

        if (DeRemesa(o) && await _deshacer.NoSeDeshaceAsync(o, await _operaciones.MovimientosAsync(o.Id, ct).ConfigureAwait(false), ct).ConfigureAwait(false) is { } enRemesa)
        {
            return enRemesa;
        }

        foreach (var turnoId in new[] { o.TurnoCajaId, o.DestinoTurnoId }.OfType<Guid>().Order())
        {
            if (await _mostrador.YaCerradoAsync(o.EmpresaId, turnoId, reservar, ct).ConfigureAwait(false) is { } contada)
            {
                return contada;
            }
        }

        return await PeriodoAsync(o, ct).ConfigureAwait(false);
    }

    private Task<Error?> PeriodoAsync(OperacionTesoreria o, CancellationToken ct) =>
        _periodos.NoDejaTocarAsync(o.EmpresaId, OperacionesAutomaticas.DocumentoDe(o.Tipo), o.Fecha, "operacion", $"La operación {o.NumeroCompleto}", "abre el periodo para modificarla", ct);

    private async Task<NombresDeLugares> NombresAsync(Guid empresaId, CancellationToken ct) =>
        new(await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false), await _cajas.ListarAsync(empresaId, ct).ConfigureAwait(false));

    private static Error? NoSirve(IReadOnlyList<CuentaBancaria> cuentas, Guid? id) => id is not { } suya ? null
        : cuentas.FirstOrDefault(c => c.Id == suya) is not { } cuenta ? GestionCuentasBancarias.NoEncontrada
        : cuenta.Activa ? null : Error.Conflicto("operacion.cuenta_de_baja", $"La cuenta «{cuenta.Alias}» está de baja.");

    private static string Mayuscula(string texto) => char.ToUpperInvariant(texto[0]) + texto[1..];

    private static Resultado<OperacionDto> Fallo(Error error) => Resultado.Fallo<OperacionDto>(error);
}
