using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Vista de un movimiento de tesorería.</summary>
/// <param name="Importe">Lo que salda del documento, en euros.</param>
public sealed record MovimientoDto(Guid Id, string Sentido, decimal Importe, DateOnly Fecha, string? Metodo)
{
    /// <summary>La moneda en la que se ha pagado y cuánto. Null si es el euro.</summary>
    public string? Divisa { get; init; }

    public decimal? ImporteDivisa { get; init; }

    public decimal DiferenciaCambio { get; init; }

    /// <summary>Los euros que han entrado o salido de verdad.</summary>
    public decimal ImporteBanco => Importe + DiferenciaCambio;

    /// <summary>Se ha descontado de otra factura: no ha entrado ni salido dinero.</summary>
    public bool EsCompensacion { get; init; }

    /// <summary>El turno de la caja en la que se hizo.</summary>
    public Guid? TurnoCajaId { get; init; }

    public static MovimientoDto Desde(Movimiento m)
    {
        ArgumentNullException.ThrowIfNull(m);
        return new MovimientoDto(m.Id, m.Sentido.ToString(), m.Importe, m.Fecha, m.Metodo) 
        {
            Divisa = m.Divisa,
            ImporteDivisa = m.ImporteDivisa,
            DiferenciaCambio = m.DiferenciaCambio,
            EsCompensacion = m.CompensacionId is not null,
            TurnoCajaId = m.TurnoCajaId,
        };
    }
}

/// <summary>Saldo de un documento en euros (total, liquidado, pendiente y estado derivado).</summary>
public sealed record SaldoDto(
    string TipoDocumento, Guid DocumentoId, decimal Total, decimal Liquidado, decimal Pendiente, string Estado,
    IReadOnlyList<MovimientoDto> Movimientos)
{
    /// <summary>La moneda del documento y lo que falta por pagar en ella. Null si es el euro.</summary>
    public string? Divisa { get; init; }

    public decimal? PendienteDivisa { get; init; }
}

/// <summary>Repositorio y consultas de movimientos de tesorería.</summary>
public interface IRepositorioMovimientos
{
    void Agregar(Movimiento movimiento);

    Task<decimal> SumaAsync(TipoDocumentoTesoreria tipo, Guid documentoId, CancellationToken ct = default);

    /// <summary>Lo que se ha pagado de un documento en su moneda, si no es el euro.</summary>
    Task<decimal> SumaDivisaAsync(TipoDocumentoTesoreria tipo, Guid documentoId, CancellationToken ct = default);

    /// <summary>Los cobros y pagos de un periodo con diferencia de cambio, del más reciente al más antiguo.</summary>
    Task<IReadOnlyList<Movimiento>> ConDiferenciaCambioAsync(Guid empresaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default);

    Task<IReadOnlyList<Movimiento>> ListarAsync(TipoDocumentoTesoreria tipo, Guid documentoId, CancellationToken ct = default);

    Task<Movimiento?> ObtenerAsync(Guid id, CancellationToken ct = default);

    /// <summary>Los movimientos de unas compensaciones: los dos de cada una.</summary>
    Task<IReadOnlyList<Movimiento>> DeCompensacionesAsync(IReadOnlyCollection<Guid> compensaciones, CancellationToken ct = default);

    void Eliminar(Movimiento movimiento);
}

/// <summary>Unidad de trabajo del módulo Tesorería.</summary>
public interface IUnidadDeTrabajoTesoreria : IUnidadDeTrabajo;

/// <summary>Consultas agregadas de tesorería (las usa Informes).</summary>
public interface IConsultaTesoreria
{
    /// <summary>Total liquidado (cobrado o pagado) de todos los documentos de un tipo en la empresa activa.</summary>
    Task<decimal> TotalLiquidadoAsync(TipoDocumentoTesoreria tipo, CancellationToken ct = default);

    /// <summary>Euros que han entrado (o salido) del banco: lo liquidado con sus diferencias de cambio.</summary>
    Task<decimal> TotalEnBancoAsync(TipoDocumentoTesoreria tipo, CancellationToken ct = default);

    /// <summary>Movimientos (cobros y pagos) de la empresa en un rango de fechas (para el cierre de caja).</summary>
    Task<IReadOnlyList<MovimientoDto>> ListarPorPeriodoAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default);

    /// <summary>
    /// Total liquidado por cada documento de un conjunto (un solo GROUP BY). Devuelve un diccionario
    /// documento→importe liquidado; los documentos sin movimientos no aparecen. Lo usan los informes
    /// de cartera (aging) y los extractos de tercero para calcular el pendiente sin N consultas.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, decimal>> LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, CancellationToken ct = default);

    /// <summary>
    /// Como <see cref="LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria, IReadOnlyCollection{Guid}, CancellationToken)"/>,
    /// pero solo con los movimientos fechados hasta ese día (incluido): lo cobrado a una fecha de corte (comisiones al cobro).
    /// </summary>
    Task<IReadOnlyDictionary<Guid, decimal>> LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, DateOnly hasta, CancellationToken ct = default);

    /// <summary>Lo pagado de cada documento en su moneda. Los que van en euros no aparecen.</summary>
    Task<IReadOnlyDictionary<Guid, decimal>> LiquidadoDivisaPorDocumentosAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, CancellationToken ct = default);
}

/// <summary>Datos para registrar un cobro contra una factura.</summary>
/// <param name="Importe">
/// Los euros que han entrado en el banco. Con <paramref name="ImporteDivisa"/> puede ir a cero: se toman al cambio del día del cobro.
/// </param>
/// <param name="ImporteDivisa">
/// Lo que ha pagado el cliente en la moneda de la factura: es lo que la salda, y lo que haya entrado en euros de más o de menos es la diferencia
/// de cambio. Null: lo que salda son los euros, al cambio de la factura.
/// </param>
/// <param name="CajaId">En qué caja se cobra, que tiene que estar abierta. Null = en ninguna.</param>
public sealed record RegistrarCobroComando(Guid FacturaId, decimal Importe, DateOnly? Fecha = null, string? Metodo = null, decimal? ImporteDivisa = null, Guid? CajaId = null);

/// <summary>Datos para registrar un pago contra un gasto.</summary>
/// <param name="CajaId">De qué caja sale el dinero, que tiene que estar abierta. Null = de ninguna.</param>
public sealed record RegistrarPagoComando(Guid GastoId, decimal Importe, DateOnly? Fecha = null, string? Metodo = null, Guid? CajaId = null);

/// <summary>Caso de uso: registrar un cobro contra una factura (total o parcial, sin sobrepago).</summary>
public sealed class RegistrarCobro
{
    private readonly IConsultaFacturas _facturas;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IUnidadDeTrabajoTesoreria _unidadDeTrabajo;
    private readonly IConversorDivisa _cambios;
    private readonly GestionCajas _cajas;
    private readonly IAvisosPeticion _avisos;
    private readonly IReloj _reloj;

    public RegistrarCobro(IConsultaFacturas facturas, IRepositorioMovimientos movimientos, IUnidadDeTrabajoTesoreria unidadDeTrabajo, IConversorDivisa cambios, GestionCajas cajas, IAvisosPeticion avisos, IReloj reloj)
    {
        _cajas = cajas;
        _avisos = avisos;
        _facturas = facturas;
        _cambios = cambios;
        _movimientos = movimientos;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado<SaldoDto>> EjecutarAsync(Guid empresaId, RegistrarCobroComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var factura = await _facturas.ObtenerAsync(comando.FacturaId, ct).ConfigureAwait(false);
        if (factura is null)
        {
            return Resultado.Fallo<SaldoDto>(Error.NoEncontrado("factura.no_encontrada", "La factura no existe."));
        }

        // Solo se cobra la factura vigente: la anulada no se debe y la rectificada se cobra en su rectificativa. La que se hizo a cambio de tickets, en ellos.
        if (factura.EsCanje)
        {
            return Resultado.Fallo<SaldoDto>(ReglasCanje.SeCobraEnSusTickets(factura.NumeroCompleto));
        }

        if (!string.Equals(factura.Estado, "Emitida", StringComparison.OrdinalIgnoreCase))
        {
            return Resultado.Fallo<SaldoDto>(Error.Conflicto("factura.no_cobrable",
                $"La factura {factura.NumeroCompleto} está {factura.Estado.ToLowerInvariant()}: no admite cobros."));
        }

        // La caja, antes que nada: mientras se apunta, nadie la cierra.
        var caja = await _cajas.TurnoParaAsync(empresaId, comando.CajaId, comando.Metodo, ct).ConfigureAwait(false);
        if (caja.EsFallo)
        {
            return Resultado.Fallo<SaldoDto>(caja.Error);
        }

        // El dinero ya está cobrado: se apunta, pero se dice.
        if (EnMetalico(comando.Metodo, caja.Valor) && LimiteEfectivo.PorQueNo(factura.Total) is { } noSePuede)
        {
            _avisos.Avisar(noSePuede);
        }

        if (factura.EnDivisa is { } enSuMoneda)
        {
            return await EnDivisaAsync(empresaId, factura, enSuMoneda.Total, comando, caja.Valor, ct).ConfigureAwait(false);
        }

        if (comando.ImporteDivisa is not null)
        {
            return Resultado.Fallo<SaldoDto>(Error.Validacion("movimiento.no_divisa", $"La factura {factura.NumeroCompleto} está en euros: se cobra en euros."));
        }

        return await RegistrarAsync(empresaId, TipoDocumentoTesoreria.Factura, comando.FacturaId, SentidoMovimiento.Cobro,
            comando.Importe, factura.Total, comando.Fecha, comando.Metodo, caja.Valor, _movimientos, _unidadDeTrabajo, _reloj, ct).ConfigureAwait(false);
    }

    /// <summary>Apunta lo que se ha cobrado al vender en el mostrador, cada parte con lo que se ha pagado: todas o ninguna.</summary>
    /// <param name="turnoCajaId">El de la caja en la que se ha vendido. Null si la empresa no las lleva.</param>
    public async Task<Resultado> AlVenderAsync(Guid empresaId, Guid facturaId, IReadOnlyList<(string Metodo, decimal Importe)> cobros, DateOnly fecha, Guid? turnoCajaId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cobros);
        await _unidadDeTrabajo.BloquearAsync(Turnos.De("saldo", facturaId), ct).ConfigureAwait(false);
        foreach (var (metodo, importe) in cobros)
        {
            var movimiento = Movimiento.Crear(empresaId, TipoDocumentoTesoreria.Factura, facturaId, SentidoMovimiento.Cobro, importe, fecha, metodo, _reloj);
            if (movimiento.EsFallo)
            {
                return Resultado.Fallo(movimiento.Error);
            }

            _movimientos.Agregar(movimiento.Valor.EnCaja(turnoCajaId));
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>El cobro de una factura que no va en euros: salda lo que se paga en su moneda, y aparte queda la diferencia de cambio.</summary>
    private async Task<Resultado<SaldoDto>> EnDivisaAsync(Guid empresaId, FacturaDto factura, decimal totalDivisa, RegistrarCobroComando comando, Guid? turnoCajaId, CancellationToken ct)
    {
        var fecha = comando.Fecha ?? _reloj.Hoy;
        var euros = Redondeo.Dos(comando.Importe);
        if (euros < 0m || (comando.ImporteDivisa is { } escrito ? Redondeo.Dos(escrito) <= 0m : euros == 0m))
        {
            return Resultado.Fallo<SaldoDto>(Error.Validacion("movimiento.importe_invalido", "El importe debe ser mayor que cero."));
        }

        if (comando.ImporteDivisa is { } pagado && euros == 0m)
        {
            if (await _cambios.AEurosAsync(empresaId, factura.Divisa, pagado, fecha, ct).ConfigureAwait(false) is not { } alDia)
            {
                return Resultado.Fallo<SaldoDto>(Error.Validacion("divisa.sin_tasa",
                    $"No hay un tipo de cambio de {factura.Divisa} para el {fecha:dd/MM/yyyy}: di cuántos euros han entrado en el banco."));
            }

            euros = alDia;
        }

        await _unidadDeTrabajo.BloquearAsync(Turnos.De("saldo", factura.Id), ct).ConfigureAwait(false);
        var liquidado = await _movimientos.SumaAsync(TipoDocumentoTesoreria.Factura, factura.Id, ct).ConfigureAwait(false);
        var liquidadoDivisa = await _movimientos.SumaDivisaAsync(TipoDocumentoTesoreria.Factura, factura.Id, ct).ConfigureAwait(false);
        IReadOnlyList<VencimientoFacturaDto> plazos = factura.Vencimientos is { Count: > 0 } suyos ? suyos : [new VencimientoFacturaDto(1, factura.FechaVencimiento, factura.Total, totalDivisa)];
        var deuda = new DeudaEnDivisa(factura.Divisa, RepartoVencimientos.EnDivisa(plazos, liquidadoDivisa)
            .Zip(RepartoVencimientos.Calcular(plazos, liquidado), (suya, euros) => new PlazoEnDivisa(suya.Pendiente, euros.Pendiente)).ToList());
        var enDivisa = comando.ImporteDivisa is { } suyo ? Redondeo.Dos(suyo) : deuda.EnSuMoneda(euros);
        var salda = comando.ImporteDivisa is null ? euros : deuda.EurosQueSalda(enDivisa);
        if (enDivisa > deuda.Pendiente || salda > deuda.PendienteEuros)
        {
            return Resultado.Fallo<SaldoDto>(Error.Conflicto("movimiento.sobrepago",
                $"El importe supera lo pendiente de la factura {factura.NumeroCompleto}: quedan {Redondeo.Formatear(Math.Max(0m, deuda.Pendiente))} {factura.Divisa}."));
        }

        var movimiento = Movimiento.Crear(empresaId, TipoDocumentoTesoreria.Factura, factura.Id, SentidoMovimiento.Cobro, salda, fecha, comando.Metodo, _reloj,
            new CobroEnDivisa(factura.Divisa, enDivisa, euros - salda));
        if (movimiento.EsFallo)
        {
            return Resultado.Fallo<SaldoDto>(movimiento.Error);
        }

        _movimientos.Agregar(movimiento.Valor.EnCaja(turnoCajaId));
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);

        var saldado = Redondeo.Dos(liquidado + salda);
        return Resultado.Ok(new SaldoDto(nameof(TipoDocumentoTesoreria.Factura), factura.Id, factura.Total, saldado, Redondeo.Dos(factura.Total - saldado),
            Movimiento.DerivarEstado(factura.Total, saldado).ToString(), [MovimientoDto.Desde(movimiento.Valor)])
        {
            Divisa = factura.Divisa,
            PendienteDivisa = Redondeo.Dos(deuda.Pendiente - enDivisa),
        });
    }

    /// <summary>Si lo que se apunta es dinero en efectivo: porque se dice, o porque entra en una caja sin decir con qué.</summary>
    internal static bool EnMetalico(string? metodo, Guid? turnoCajaId) =>
        string.IsNullOrWhiteSpace(metodo) ? turnoCajaId is not null : LimiteEfectivo.EsEfectivo(metodo);

    internal static async Task<Resultado<SaldoDto>> RegistrarAsync(
        Guid empresaId, TipoDocumentoTesoreria tipo, Guid documentoId, SentidoMovimiento sentido, decimal importe, decimal totalDocumento,
        DateOnly? fecha, string? metodo, Guid? turnoCajaId, IRepositorioMovimientos movimientos, IUnidadDeTrabajo unidadDeTrabajo, IReloj reloj, CancellationToken ct)
    {
        var importeRedondeado = Redondeo.Dos(importe);
        if (importeRedondeado <= 0)
        {
            return Resultado.Fallo<SaldoDto>(Error.Validacion("movimiento.importe_invalido", "El importe debe ser mayor que cero."));
        }

        // Dos cobros a la vez no pueden pasar los dos por el mismo pendiente.
        await unidadDeTrabajo.BloquearAsync(Turnos.De("saldo", documentoId), ct).ConfigureAwait(false);
        var liquidado = await movimientos.SumaAsync(tipo, documentoId, ct).ConfigureAwait(false);
        if (liquidado + importeRedondeado > totalDocumento)
        {
            return Resultado.Fallo<SaldoDto>(Error.Conflicto("movimiento.sobrepago", "El importe supera el pendiente del documento."));
        }

        var fechaMovimiento = fecha ?? reloj.Hoy;
        var movimiento = Movimiento.Crear(empresaId, tipo, documentoId, sentido, importeRedondeado, fechaMovimiento, metodo, reloj);
        if (movimiento.EsFallo)
        {
            return Resultado.Fallo<SaldoDto>(movimiento.Error);
        }

        movimientos.Agregar(movimiento.Valor.EnCaja(turnoCajaId));
        await unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);

        var nuevoLiquidado = Redondeo.Dos(liquidado + importeRedondeado);
        var pendiente = Redondeo.Dos(totalDocumento - nuevoLiquidado);
        var estado = Movimiento.DerivarEstado(totalDocumento, nuevoLiquidado);
        return Resultado.Ok(new SaldoDto(tipo.ToString(), documentoId, totalDocumento, nuevoLiquidado, pendiente, estado.ToString(), []));
    }
}

/// <summary>Caso de uso: registrar un pago contra un gasto (total o parcial, sin sobrepago).</summary>
public sealed class RegistrarPago
{
    private readonly IConsultaGastos _gastos;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IUnidadDeTrabajoTesoreria _unidadDeTrabajo;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly GestionCajas _cajas;
    private readonly IAvisosPeticion _avisos;
    private readonly IReloj _reloj;

    public RegistrarPago(IConsultaGastos gastos, IRepositorioMovimientos movimientos, IUnidadDeTrabajoTesoreria unidadDeTrabajo, ControlBloqueosTercero bloqueos, GestionCajas cajas, IAvisosPeticion avisos, IReloj reloj)
    {
        _cajas = cajas;
        _avisos = avisos;
        _bloqueos = bloqueos;
        _gastos = gastos;
        _movimientos = movimientos;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado<SaldoDto>> EjecutarAsync(Guid empresaId, RegistrarPagoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var gasto = await _gastos.ObtenerAsync(comando.GastoId, ct).ConfigureAwait(false);
        if (gasto is null)
        {
            return Resultado.Fallo<SaldoDto>(Error.NoEncontrado("gasto.no_encontrado", "El gasto no existe."));
        }

        // Pagos retenidos al proveedor (bloqueo de pagos o total): no se le paga hasta levantarlo.
        if (gasto.ProveedorId is { } proveedorId
            && await _bloqueos.ProveedorAsync(proveedorId, ProcesoBloqueado.Pagos, comando.Fecha, ct).ConfigureAwait(false) is { } bloqueo)
        {
            return Resultado.Fallo<SaldoDto>(bloqueo);
        }

        var caja = await _cajas.TurnoParaAsync(empresaId, comando.CajaId, comando.Metodo, ct).ConfigureAwait(false);
        if (caja.EsFallo)
        {
            return Resultado.Fallo<SaldoDto>(caja.Error);
        }

        if (RegistrarCobro.EnMetalico(comando.Metodo, caja.Valor) && LimiteEfectivo.PorQueNo(gasto.Total) is { } noSePuede)
        {
            _avisos.Avisar(noSePuede);
        }

        return await RegistrarCobro.RegistrarAsync(empresaId, TipoDocumentoTesoreria.Gasto, comando.GastoId, SentidoMovimiento.Pago,
            comando.Importe, gasto.Total, comando.Fecha, comando.Metodo, caja.Valor, _movimientos, _unidadDeTrabajo, _reloj, ct).ConfigureAwait(false);
    }
}

/// <summary>Lo que falta por cobrar de un vencimiento.</summary>
/// <param name="Vencido">Ha pasado su día y le falta algo.</param>
/// <param name="RemesaNumero">La remesa de recibos en la que va, si va en una.</param>
/// <param name="RemesaCobrada">El banco ya ha cargado su recibo.</param>
public sealed record CobroVencimientoDto(int Numero, DateOnly Fecha, decimal Importe, decimal Pendiente, bool Vencido, Guid? RemesaId, int? RemesaNumero, bool RemesaCobrada)
{
    /// <summary>Lo que falta en la moneda de la factura. Null si es el euro.</summary>
    public decimal? PendienteDivisa { get; init; }
}

/// <summary>Una factura con la que se ha compensado otra.</summary>
public sealed record FacturaCompensadaDto(Guid Id, string NumeroCompleto);

/// <summary>Un cobro que se ha hecho de la factura. En negativo, dinero que se le ha devuelto al cliente.</summary>
/// <param name="RemesaNumero">La remesa con la que se cobró: para deshacerlo se devuelve su recibo.</param>
public sealed record CobroHechoDto(Guid Id, DateOnly Fecha, decimal Importe, string? Metodo, int? RemesaNumero)
{
    /// <summary>Lo que se pagó en la moneda de la factura. Null si es el euro.</summary>
    public decimal? ImporteDivisa { get; init; }

    /// <summary>Los euros que entraron en el banco de más o de menos que los que salda.</summary>
    public decimal DiferenciaCambio { get; init; }

    /// <summary>La factura de la que se ha descontado. Null si es dinero que ha entrado o salido.</summary>
    public FacturaCompensadaDto? CompensadaCon { get; init; }

    /// <summary>El turno de la caja en la que se cobró. Null si no fue en una caja.</summary>
    public Guid? TurnoCajaId { get; init; }
}

/// <summary>Cómo va el cobro de una factura, en euros.</summary>
/// <param name="Pendiente">Lo que falta por cobrar. En negativo, lo que el cliente tiene a favor.</param>
public sealed record CobroFacturaDto(decimal Total, decimal Cobrado, decimal Pendiente, SituacionFactura Situacion, IReadOnlyList<CobroVencimientoDto> Vencimientos, IReadOnlyList<CobroHechoDto> Cobros)
{
    /// <summary>La moneda de la factura.</summary>
    public string Divisa { get; init; } = DivisasConocidas.Euro;

    /// <summary>Lo que falta en ella. Null si es el euro.</summary>
    public decimal? PendienteDivisa { get; init; }

    /// <summary>Lo que se ha ganado o perdido con el cambio en sus cobros.</summary>
    public decimal DiferenciaCambio { get; init; }

    /// <summary>De una factura que se hizo a cambio de tickets, cómo va el cobro de cada uno: es en ellos donde se cobra. Vacío en las demás.</summary>
    public IReadOnlyList<CobroDeTicketDto> Tickets { get; init; } = [];
}

/// <summary>Lo que se ha cobrado de un ticket que se cambió por una factura.</summary>
public sealed record CobroDeTicketDto(Guid Id, string Numero, decimal Total, decimal Cobrado, decimal Pendiente);

/// <summary>Caso de uso: consultar el saldo (y los movimientos) de un documento.</summary>
public sealed class ConsultarSaldo
{
    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaGastos _gastos;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioRemesas _remesas;
    private readonly IReloj _reloj;

    public ConsultarSaldo(IConsultaFacturas facturas, IConsultaGastos gastos, IRepositorioMovimientos movimientos, IRepositorioRemesas remesas, IReloj reloj)
    {
        _facturas = facturas;
        _gastos = gastos;
        _movimientos = movimientos;
        _remesas = remesas;
        _reloj = reloj;
    }

    public async Task<Resultado<CobroFacturaDto>> CobroDeFacturaAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default)
    {
        if (await _facturas.ObtenerAsync(facturaId, ct).ConfigureAwait(false) is not { } factura)
        {
            return Resultado.Fallo<CobroFacturaDto>(Error.NoEncontrado("factura.no_encontrada", "La factura no existe."));
        }

        if (factura.EsCanje)
        {
            return Resultado.Ok(await CobroDeCanjeAsync(factura, ct).ConfigureAwait(false));
        }

        var cobros = await _movimientos.ListarAsync(TipoDocumentoTesoreria.Factura, facturaId, ct).ConfigureAwait(false);
        var recibos = (await _remesas.LineasVivasAsync(empresaId, [facturaId], ct).ConfigureAwait(false))
            .Where(l => l.Tipo == TipoDocumentoTesoreria.Factura && l.EstadoRemesa != EstadoRemesa.Anulada).ToList();
        var cobrado = Redondeo.Dos(cobros.Sum(m => m.Importe));
        IReadOnlyList<VencimientoFacturaDto> plazos = factura.Vencimientos is { Count: > 0 } suyos ? suyos : [new VencimientoFacturaDto(1, factura.FechaVencimiento, factura.Total, factura.EnDivisa?.Total)];
        var porRemesa = recibos.Where(l => l.MovimientoId is not null).GroupBy(l => l.NumeroVencimiento).ToDictionary(g => g.Key, g => g.Sum(l => l.Importe));

        // En su moneda se reparte igual: lo pagado salda antes lo que vence antes.
        var cobradoDivisa = Redondeo.Dos(cobros.Sum(m => m.ImporteDivisa ?? 0m));
        var enDivisa = factura.EnDivisa is null ? null : RepartoVencimientos.EnDivisa(plazos, cobradoDivisa).ToDictionary(p => p.Numero, p => p.Pendiente);

        // De lo que ya no vale no se espera cobrar nada.
        var vale = EstadosVentaFactura.Cuenta(factura.Estado);
        var vencimientos = RepartoVencimientos.Calcular(plazos, cobrado, porRemesa).Select(p =>
        {
            var recibo = recibos.Where(l => l.NumeroVencimiento == p.Numero).OrderByDescending(l => l.RemesaNumero).FirstOrDefault();
            var pendiente = vale ? p.Pendiente : 0m;
            return new CobroVencimientoDto(p.Numero, p.Fecha, p.Importe, pendiente, pendiente > 0m && p.Fecha < _reloj.Hoy, recibo?.RemesaId, recibo?.RemesaNumero, recibo?.MovimientoId is not null)
            {
                PendienteDivisa = enDivisa is null ? null : vale ? enDivisa[p.Numero] : 0m,
            };
        }).ToList();
        var faltaDivisa = factura.EnDivisa is not { } deEsta ? (decimal?)null : vale ? Redondeo.Dos(deEsta.Total - cobradoDivisa) : 0m;
        // En otra moneda está pagada cuando lo está en la suya, aunque en euros baile un céntimo.
        var falta = !vale || faltaDivisa == 0m ? 0m : Redondeo.Dos(factura.Total - cobrado);
        var compensadas = await CompensadasAsync(facturaId, cobros, ct).ConfigureAwait(false);
        return Resultado.Ok(new CobroFacturaDto(factura.Total, cobrado, falta, CobroDeFactura.Situacion(factura.Estado, falta, vencimientos.Exists(v => v.Vencido)), vencimientos,
            cobros.OrderBy(m => m.Fecha).Select(m => new CobroHechoDto(m.Id, m.Fecha, m.Importe, m.Metodo, recibos.Find(l => l.MovimientoId == m.Id)?.RemesaNumero)
            {
                ImporteDivisa = m.ImporteDivisa,
                DiferenciaCambio = m.DiferenciaCambio,
                CompensadaCon = m.CompensacionId is { } c ? compensadas.GetValueOrDefault(c) : null,
                TurnoCajaId = m.TurnoCajaId,
            }).ToList())
        {
            Divisa = factura.Divisa,
            PendienteDivisa = faltaDivisa,
            DiferenciaCambio = Redondeo.Dos(cobros.Sum(m => m.DiferenciaCambio)),
        });
    }

    /// <summary>De la que se hizo a cambio de tickets, lo que se ha cobrado de ellos. Lo que se descontaron entre sí no es dinero.</summary>
    private async Task<CobroFacturaDto> CobroDeCanjeAsync(FacturaDto factura, CancellationToken ct)
    {
        var tickets = new List<CobroDeTicketDto>();
        var cobros = new List<Movimiento>();
        foreach (var t in factura.Canjeados)
        {
            var suyos = await _movimientos.ListarAsync(TipoDocumentoTesoreria.Factura, t.Id, ct).ConfigureAwait(false);
            var cobrado = Redondeo.Dos(suyos.Sum(m => m.Importe));
            tickets.Add(new CobroDeTicketDto(t.Id, t.Numero, t.Total, cobrado, Redondeo.Dos(t.Total - cobrado)));
            cobros.AddRange(suyos.Where(m => m.CompensacionId is null));
        }

        var vale = EstadosVentaFactura.Cuenta(factura.Estado);
        return new CobroFacturaDto(factura.Total, tickets.Sum(t => t.Cobrado), vale ? tickets.Sum(t => t.Pendiente) : 0m, vale ? SituacionFactura.EnTickets : CobroDeFactura.Situacion(factura.Estado, 0m, false), [],
            cobros.OrderBy(m => m.Fecha).Select(m => new CobroHechoDto(m.Id, m.Fecha, m.Importe, m.Metodo, null) { TurnoCajaId = m.TurnoCajaId }).ToList())
        {
            Tickets = tickets,
        };
    }

    /// <summary>La otra factura de cada compensación.</summary>
    private async Task<Dictionary<Guid, FacturaCompensadaDto>> CompensadasAsync(Guid facturaId, IReadOnlyList<Movimiento> cobros, CancellationToken ct)
    {
        var compensaciones = cobros.Select(m => m.CompensacionId).OfType<Guid>().Distinct().ToList();
        var resultado = new Dictionary<Guid, FacturaCompensadaDto>();
        foreach (var otro in compensaciones.Count == 0 ? [] : await _movimientos.DeCompensacionesAsync(compensaciones, ct).ConfigureAwait(false))
        {
            if (otro.DocumentoId != facturaId && await _facturas.ObtenerAsync(otro.DocumentoId, ct).ConfigureAwait(false) is { } factura)
            {
                resultado[otro.CompensacionId!.Value] = new FacturaCompensadaDto(factura.Id, factura.NumeroCompleto);
            }
        }

        return resultado;
    }

    public async Task<Resultado<SaldoDto>> DeFacturaAsync(Guid facturaId, CancellationToken ct = default)
    {
        var factura = await _facturas.ObtenerAsync(facturaId, ct).ConfigureAwait(false);
        if (factura is null)
        {
            return Resultado.Fallo<SaldoDto>(Error.NoEncontrado("factura.no_encontrada", "La factura no existe."));
        }

        return await ConstruirAsync(TipoDocumentoTesoreria.Factura, facturaId, factura.Total, factura.EnDivisa is { } suya ? (factura.Divisa, suya.Total) : null, ct).ConfigureAwait(false);
    }

    public async Task<Resultado<SaldoDto>> DeGastoAsync(Guid gastoId, CancellationToken ct = default)
    {
        var gasto = await _gastos.ObtenerAsync(gastoId, ct).ConfigureAwait(false);
        if (gasto is null)
        {
            return Resultado.Fallo<SaldoDto>(Error.NoEncontrado("gasto.no_encontrado", "El gasto no existe."));
        }

        return await ConstruirAsync(TipoDocumentoTesoreria.Gasto, gastoId, gasto.Total, null, ct).ConfigureAwait(false);
    }

    private async Task<Resultado<SaldoDto>> ConstruirAsync(TipoDocumentoTesoreria tipo, Guid documentoId, decimal total, (string Divisa, decimal Total)? enDivisa, CancellationToken ct)
    {
        var movimientos = await _movimientos.ListarAsync(tipo, documentoId, ct).ConfigureAwait(false);
        var liquidado = Redondeo.Dos(movimientos.Sum(m => m.Importe));
        var pendiente = Redondeo.Dos(total - liquidado);
        var estado = Movimiento.DerivarEstado(total, liquidado);
        return Resultado.Ok(new SaldoDto(
            tipo.ToString(), documentoId, total, liquidado, pendiente, estado.ToString(),
            movimientos.Select(MovimientoDto.Desde).ToList())
        {
            Divisa = enDivisa?.Divisa,
            PendienteDivisa = enDivisa is { } d ? Redondeo.Dos(d.Total - movimientos.Sum(m => m.ImporteDivisa ?? 0m)) : null,
        });
    }
}

/// <summary>
/// Caso de uso: deshacer un cobro, una devolución, una compensación o un pago registrado por error (o para poder anular su documento).
/// Borra el movimiento; el saldo y el estado del documento se recalculan solos porque se derivan de
/// los movimientos que quedan.
/// </summary>
public sealed class DeshacerMovimiento
{
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioRemesas _remesas;
    private readonly GestionCajas _cajas;
    private readonly IUnidadDeTrabajoTesoreria _unidadDeTrabajo;

    public DeshacerMovimiento(IRepositorioMovimientos movimientos, IRepositorioRemesas remesas, GestionCajas cajas, IUnidadDeTrabajoTesoreria unidadDeTrabajo)
    {
        _cajas = cajas;
        _movimientos = movimientos;
        _remesas = remesas;
        _unidadDeTrabajo = unidadDeTrabajo;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid movimientoId, CancellationToken ct = default)
    {
        var movimiento = await _movimientos.ObtenerAsync(movimientoId, ct).ConfigureAwait(false);
        if (movimiento is null || movimiento.EmpresaId != empresaId)
        {
            return Resultado.Fallo(Error.NoEncontrado("movimiento.no_encontrado", "El cobro o pago no existe."));
        }

        // El cobro de un adeudo remesado se deshace devolviendo el adeudo, para que la remesa lo sepa.
        if (await _remesas.LineaDelCobroAsync(empresaId, movimientoId, ct).ConfigureAwait(false) is { } linea)
        {
            return Resultado.Fallo(Error.Conflicto("movimiento.de_remesa",
                $"Este cobro es de la remesa de adeudos nº {linea.RemesaNumero}: devuelve el adeudo desde la remesa."));
        }

        if (movimiento.EsDeImpago)
        {
            return Resultado.Fallo(Error.Conflicto("movimiento.de_impago",
                "Lo ha apuntado la rectificativa con la que se recuperó el IVA de un impago: si ya no procede, vuelve a repercutirlo desde «IVA de impagados»."));
        }

        if (await _cajas.YaCerradoAsync(empresaId, movimiento, ct).ConfigureAwait(false) is { } contada)
        {
            return Resultado.Fallo(contada);
        }

        // Una compensación se deshace en las dos facturas.
        foreach (var suyo in movimiento.CompensacionId is { } compensacion ? await _movimientos.DeCompensacionesAsync([compensacion], ct).ConfigureAwait(false) : [movimiento])
        {
            _movimientos.Eliminar(suyo);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

// ---------------------------------------------------------------------------- Previsiones (ingresos/gastos previstos)

/// <summary>Vista de una previsión de tesorería.</summary>
public sealed record PrevisionDto(Guid Id, string Sentido, string Concepto, decimal Importe, DateOnly Fecha)
{
    public static PrevisionDto Desde(PrevisionTesoreria p) => new(p.Id, p.Sentido.ToString(), p.Concepto, p.Importe, p.Fecha);
}

/// <summary>Datos para crear una previsión.</summary>
public sealed record CrearPrevisionComando(SentidoPrevision Sentido, string Concepto, decimal Importe, DateOnly Fecha);

/// <summary>Repositorio de previsiones de tesorería.</summary>
public interface IRepositorioPrevisiones
{
    void Agregar(PrevisionTesoreria prevision);
    Task<PrevisionTesoreria?> ObtenerAsync(Guid id, CancellationToken ct = default);
    void Eliminar(PrevisionTesoreria prevision);
    Task<IReadOnlyList<PrevisionDto>> ListarAsync(Guid empresaId, CancellationToken ct = default);
}

/// <summary>Caso de uso: añadir una previsión (ingreso o gasto previsto).</summary>
public sealed class CrearPrevision
{
    private readonly IRepositorioPrevisiones _repo;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IReloj _reloj;

    public CrearPrevision(IRepositorioPrevisiones repo, IUnidadDeTrabajoTesoreria unidad, IReloj reloj)
    {
        _repo = repo; _unidad = unidad; _reloj = reloj;
    }

    public async Task<Resultado<PrevisionDto>> EjecutarAsync(Guid empresaId, CrearPrevisionComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var prevision = PrevisionTesoreria.Crear(empresaId, comando.Sentido, comando.Concepto, comando.Importe, comando.Fecha, _reloj);
        if (prevision.EsFallo)
        {
            return Resultado.Fallo<PrevisionDto>(prevision.Error);
        }

        _repo.Agregar(prevision.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(PrevisionDto.Desde(prevision.Valor));
    }
}

/// <summary>Caso de uso: listar las previsiones de la empresa activa (más próximas primero).</summary>
public sealed class ListarPrevisiones
{
    private readonly IRepositorioPrevisiones _repo;
    public ListarPrevisiones(IRepositorioPrevisiones repo) => _repo = repo;
    public Task<IReadOnlyList<PrevisionDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default) => _repo.ListarAsync(empresaId, ct);
}

/// <summary>Caso de uso: eliminar una previsión.</summary>
public sealed class EliminarPrevision
{
    private readonly IRepositorioPrevisiones _repo;
    private readonly IUnidadDeTrabajoTesoreria _unidad;

    public EliminarPrevision(IRepositorioPrevisiones repo, IUnidadDeTrabajoTesoreria unidad) { _repo = repo; _unidad = unidad; }

    public async Task<Resultado> EjecutarAsync(Guid id, CancellationToken ct = default)
    {
        var prevision = await _repo.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (prevision is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("prevision.no_encontrada", "No se encontró la previsión."));
        }

        _repo.Eliminar(prevision);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
