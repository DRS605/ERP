using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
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

    /// <summary>El cobro o el pago en el que se registró.</summary>
    public Guid? OperacionId { get; init; }

    public int? Vencimiento { get; init; }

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
            OperacionId = m.OperacionId,
            Vencimiento = m.NumeroVencimiento,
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

    /// <summary>De lo pagado de unos documentos, lo que se apuntó a un vencimiento concreto. Los que no tienen nada asignado no aparecen.</summary>
    Task<IReadOnlyDictionary<Guid, PagadoPorPlazo>> AsignadoPorVencimientoAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, PagadoPorPlazo>>(new Dictionary<Guid, PagadoPorPlazo>());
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

    /// <summary>De lo pagado de unos documentos, lo que se apuntó a un vencimiento concreto. Los que no tienen nada asignado no aparecen.</summary>
    Task<IReadOnlyDictionary<Guid, PagadoPorPlazo>> AsignadoPorVencimientoAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, PagadoPorPlazo>>(new Dictionary<Guid, PagadoPorPlazo>());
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
/// <param name="CuentaBancariaId">En qué cuenta entra. Null = la de la factura o la predeterminada.</param>
public sealed record RegistrarCobroComando(Guid FacturaId, decimal Importe, DateOnly? Fecha = null, string? Metodo = null, decimal? ImporteDivisa = null, Guid? CajaId = null, Guid? CuentaBancariaId = null);

/// <summary>Datos para registrar un pago contra un gasto.</summary>
/// <param name="Importe">Los euros que han salido del banco. Con <paramref name="ImporteDivisa"/> puede ir a cero: se toman al cambio del día del pago.</param>
/// <param name="CajaId">De qué caja sale el dinero, que tiene que estar abierta. Null = de ninguna.</param>
/// <param name="ImporteDivisa">Lo que se ha pagado en la moneda de la factura: es lo que la salda. Null: lo que salda son los euros, al cambio de la factura.</param>
/// <param name="CuentaBancariaId">De qué cuenta sale. Null = la del proveedor o la predeterminada.</param>
public sealed record RegistrarPagoComando(Guid GastoId, decimal Importe, DateOnly? Fecha = null, string? Metodo = null, Guid? CajaId = null, decimal? ImporteDivisa = null, Guid? CuentaBancariaId = null);

/// <summary>Caso de uso: registrar un cobro contra una factura (total o parcial, sin sobrepago).</summary>
public sealed class RegistrarCobro
{
    private readonly IConsultaFacturas _facturas;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IUnidadDeTrabajoTesoreria _unidadDeTrabajo;
    private readonly IConversorDivisa _cambios;
    private readonly GestionCajas _cajas;
    private readonly IControlBloqueoDocumentos _periodos;
    private readonly IAvisosPeticion _avisos;
    private readonly IRepositorioRemesas _remesas;
    private readonly IReloj _reloj;

    public RegistrarCobro(IConsultaFacturas facturas, IRepositorioMovimientos movimientos, IUnidadDeTrabajoTesoreria unidadDeTrabajo, IConversorDivisa cambios, GestionCajas cajas, IControlBloqueoDocumentos periodos,
        IAvisosPeticion avisos, IRepositorioRemesas remesas, IReloj reloj)
    {
        _remesas = remesas;
        _periodos = periodos;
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

        if ((LectorDocumentos.NoSeCobra(factura) ?? await _periodos.NoAdmiteMovimientoAsync(empresaId, SentidoMovimiento.Cobro, comando.Fecha ?? _reloj.Hoy, ct).ConfigureAwait(false)) is { } porQue)
        {
            return Resultado.Fallo<SaldoDto>(porQue);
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
            comando.Importe, factura.Total, comando.Fecha, comando.Metodo, caja.Valor, comando.CuentaBancariaId, _movimientos, _remesas, _unidadDeTrabajo, _reloj, ct).ConfigureAwait(false);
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

    /// <summary>El cobro de una factura que no va en euros.</summary>
    private Task<Resultado<SaldoDto>> EnDivisaAsync(Guid empresaId, FacturaDto factura, decimal totalDivisa, RegistrarCobroComando comando, Guid? turnoCajaId, CancellationToken ct)
    {
        IReadOnlyList<VencimientoFacturaDto> plazos = factura.Vencimientos is { Count: > 0 } suyos ? suyos : [new VencimientoFacturaDto(1, factura.FechaVencimiento, factura.Total, totalDivisa)];
        var documento = new DocumentoEnDivisa(TipoDocumentoTesoreria.Factura, factura.Id, factura.NumeroCompleto, factura.Divisa, factura.Total, plazos);
        return new MovimientosEnDivisa(_movimientos, _unidadDeTrabajo, _cambios, _reloj)
            .RegistrarAsync(empresaId, documento, new DineroEnDivisa(comando.Importe, comando.ImporteDivisa, comando.Fecha, comando.Metodo, turnoCajaId, comando.CuentaBancariaId), ct);
    }

    /// <summary>Si lo que se apunta es dinero en efectivo: porque se dice, o porque entra en una caja sin decir con qué.</summary>
    internal static bool EnMetalico(string? metodo, Guid? turnoCajaId) =>
        string.IsNullOrWhiteSpace(metodo) ? turnoCajaId is not null : LimiteEfectivo.EsEfectivo(metodo);

    internal static async Task<Resultado<SaldoDto>> RegistrarAsync(
        Guid empresaId, TipoDocumentoTesoreria tipo, Guid documentoId, SentidoMovimiento sentido, decimal importe, decimal totalDocumento,
        DateOnly? fecha, string? metodo, Guid? turnoCajaId, Guid? cuentaBancariaId, IRepositorioMovimientos movimientos, IRepositorioRemesas remesas, IUnidadDeTrabajo unidadDeTrabajo,
        IReloj reloj, CancellationToken ct)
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

        // Lo que va en una remesa lo mueve el banco: por otro lado solo se salda lo que queda fuera de ella.
        var enRemesa = (await remesas.LineasVivasAsync(empresaId, [documentoId], ct).ConfigureAwait(false)).Where(l => l.Tipo == tipo && l.PorCargar).ToList();
        if (enRemesa.Count > 0 && liquidado + importeRedondeado + enRemesa.Sum(l => l.Importe) > totalDocumento)
        {
            return Resultado.Fallo<SaldoDto>(Error.Conflicto("movimiento.en_remesa", $"El importe {enRemesa[0].Situacion}: " + (enRemesa[0].Efecto is not null
                ? sentido == SentidoMovimiento.Pago ? "registra su cargo en la ficha del efecto o anúlalo." : "registra su cobro en la ficha del efecto o anúlalo."
                : enRemesa[0].DePago ? "registra su pago en la remesa o quítalo de ella." : "registra su cobro en la remesa o quítalo de ella.")));
        }

        var fechaMovimiento = fecha ?? reloj.Hoy;
        var movimiento = Movimiento.Crear(empresaId, tipo, documentoId, sentido, importeRedondeado, fechaMovimiento, metodo, reloj);
        if (movimiento.EsFallo)
        {
            return Resultado.Fallo<SaldoDto>(movimiento.Error);
        }

        movimientos.Agregar(movimiento.Valor.EnCaja(turnoCajaId).EnCuenta(cuentaBancariaId));
        await unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);

        var nuevoLiquidado = Redondeo.Dos(liquidado + importeRedondeado);
        var pendiente = Redondeo.Dos(totalDocumento - nuevoLiquidado);
        var estado = Movimiento.DerivarEstado(totalDocumento, nuevoLiquidado);
        return Resultado.Ok(new SaldoDto(tipo.ToString(), documentoId, totalDocumento, nuevoLiquidado, pendiente, estado.ToString(), [MovimientoDto.Desde(movimiento.Valor)]));
    }
}

/// <summary>Caso de uso: registrar un pago contra un gasto (total o parcial, sin sobrepago).</summary>
public sealed class RegistrarPago
{
    private readonly IConsultaGastos _gastos;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IUnidadDeTrabajoTesoreria _unidadDeTrabajo;
    private readonly IConversorDivisa _cambios;
    private readonly GestionCajas _cajas;
    private readonly LectorDocumentos _documentos;
    private readonly IControlBloqueoDocumentos _periodos;
    private readonly IAvisosPeticion _avisos;
    private readonly IRepositorioRemesas _remesas;
    private readonly IReloj _reloj;

    public RegistrarPago(IConsultaGastos gastos, IRepositorioMovimientos movimientos, IUnidadDeTrabajoTesoreria unidadDeTrabajo, LectorDocumentos documentos, IConversorDivisa cambios, GestionCajas cajas,
        IControlBloqueoDocumentos periodos, IAvisosPeticion avisos, IRepositorioRemesas remesas, IReloj reloj)
    {
        (_documentos, _periodos, _remesas) = (documentos, periodos, remesas);
        _cambios = cambios;
        _cajas = cajas;
        _avisos = avisos;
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

        if ((await _documentos.NoSePagaAsync(gasto, comando.Fecha, ct).ConfigureAwait(false)
            ?? await _periodos.NoAdmiteMovimientoAsync(empresaId, SentidoMovimiento.Pago, comando.Fecha ?? _reloj.Hoy, ct).ConfigureAwait(false)) is { } porQue)
        {
            return Resultado.Fallo<SaldoDto>(porQue);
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

        if (gasto.TotalEnOtraMoneda is { } totalDivisa)
        {
            var documento = new DocumentoEnDivisa(TipoDocumentoTesoreria.Gasto, gasto.Id, LectorDocumentos.Nombre(gasto), gasto.Divisa, gasto.Total,
                gasto.Plazos.Select(v => new VencimientoFacturaDto(v.Numero, v.Fecha, v.Importe, v.ImporteDivisa ?? totalDivisa)).ToList());
            return await new MovimientosEnDivisa(_movimientos, _unidadDeTrabajo, _cambios, _reloj)
                .RegistrarAsync(empresaId, documento, new DineroEnDivisa(comando.Importe, comando.ImporteDivisa, comando.Fecha, comando.Metodo, caja.Valor, comando.CuentaBancariaId), ct).ConfigureAwait(false);
        }

        if (comando.ImporteDivisa is not null)
        {
            return Resultado.Fallo<SaldoDto>(Error.Validacion("movimiento.no_divisa", $"La factura de compra {LectorDocumentos.Nombre(gasto)} está en euros: se paga en euros."));
        }

        return await RegistrarCobro.RegistrarAsync(empresaId, TipoDocumentoTesoreria.Gasto, comando.GastoId, SentidoMovimiento.Pago,
            comando.Importe, gasto.Total, comando.Fecha, comando.Metodo, caja.Valor, comando.CuentaBancariaId, _movimientos, _remesas, _unidadDeTrabajo, _reloj, ct).ConfigureAwait(false);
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

    /// <summary>Los pagarés, cheques o letras en cartera que lo documentan.</summary>
    public IReadOnlyList<EfectoDeVencimiento> Efectos { get; init; } = [];
}

/// <summary>Una factura con la que se ha compensado otra.</summary>
public sealed record FacturaCompensadaDto(Guid Id, string NumeroCompleto);

/// <summary>Un cobro que se ha hecho de la factura. En negativo, dinero que se le ha devuelto al cliente.</summary>
/// <param name="RemesaNumero">La remesa con la que se cobró: para deshacerlo se devuelve su recibo.</param>
public sealed record CobroHechoDto(Guid Id, DateOnly Fecha, decimal Importe, string? Metodo, int? RemesaNumero)
{
    public Guid? RemesaId { get; init; }

    /// <summary>Lo que se pagó en la moneda de la factura. Null si es el euro.</summary>
    public decimal? ImporteDivisa { get; init; }

    /// <summary>Los euros que entraron en el banco de más o de menos que los que salda.</summary>
    public decimal DiferenciaCambio { get; init; }

    /// <summary>La factura de la que se ha descontado. Null si es dinero que ha entrado o salido.</summary>
    public FacturaCompensadaDto? CompensadaCon { get; init; }

    /// <summary>El turno de la caja en la que se cobró. Null si no fue en una caja.</summary>
    public Guid? TurnoCajaId { get; init; }

    /// <summary>El cobro en el que se registró. Null en las compensaciones.</summary>
    public Guid? OperacionId { get; init; }

    public string? Operacion { get; init; }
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
    private readonly IRepositorioOperaciones _operaciones;
    private readonly IReloj _reloj;

    public ConsultarSaldo(IConsultaFacturas facturas, IConsultaGastos gastos, IRepositorioMovimientos movimientos, IRepositorioRemesas remesas, IRepositorioOperaciones operaciones, IReloj reloj)
    {
        _operaciones = operaciones;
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
        var asignado = Asignado(cobros);

        // En su moneda se reparte igual: lo pagado salda antes lo que vence antes.
        var cobradoDivisa = Redondeo.Dos(cobros.Sum(m => m.ImporteDivisa ?? 0m));
        var enDivisa = factura.EnDivisa is null ? null : RepartoVencimientos.EnDivisa(plazos, cobradoDivisa, asignado.EnDivisa).ToDictionary(p => p.Numero, p => p.Pendiente);

        // De lo que ya no vale no se espera cobrar nada.
        var vale = EstadosVentaFactura.Cuenta(factura.Estado);
        var vencimientos = RepartoVencimientos.Calcular(plazos, cobrado, asignado.Euros).Select(p =>
        {
            var recibo = recibos.Where(l => l.NumeroVencimiento == p.Numero && l.Efecto is null).OrderByDescending(l => l.RemesaNumero).FirstOrDefault();
            var pendiente = vale ? p.Pendiente : 0m;
            return new CobroVencimientoDto(p.Numero, p.Fecha, p.Importe, pendiente, pendiente > 0m && p.Fecha < _reloj.Hoy, recibo?.RemesaId, recibo?.RemesaNumero, recibo?.MovimientoId is not null)
            {
                PendienteDivisa = enDivisa is null ? null : vale ? enDivisa[p.Numero] : 0m,
                Efectos = recibos.Where(l => l.NumeroVencimiento == p.Numero).Select(l => l.Efecto).OfType<EfectoDeVencimiento>().OrderBy(e => e.Vencimiento).ToList(),
            };
        }).ToList();
        var faltaDivisa = factura.EnDivisa is not { } deEsta ? (decimal?)null : vale ? Redondeo.Dos(deEsta.Total - cobradoDivisa) : 0m;
        // En otra moneda está pagada cuando lo está en la suya, aunque en euros baile un céntimo.
        var falta = !vale || faltaDivisa == 0m ? 0m : Redondeo.Dos(factura.Total - cobrado);
        var compensadas = await CompensadasAsync(facturaId, cobros, ct).ConfigureAwait(false);
        var enRemesa = await _remesas.DeMovimientosAsync(empresaId, cobros.Select(m => m.Id).ToList(), ct).ConfigureAwait(false);
        var numeros = await _operaciones.NumerosAsync(cobros.Select(m => m.OperacionId).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false);
        return Resultado.Ok(new CobroFacturaDto(factura.Total, cobrado, falta, CobroDeFactura.Situacion(factura.Estado, falta, vencimientos.Exists(v => v.Vencido)), vencimientos,
            cobros.OrderBy(m => m.Fecha).Select(m => new CobroHechoDto(m.Id, m.Fecha, m.Importe, m.Metodo, enRemesa.GetValueOrDefault(m.Id)?.Numero)
            {
                ImporteDivisa = m.ImporteDivisa,
                DiferenciaCambio = m.DiferenciaCambio,
                CompensadaCon = m.CompensacionId is { } c ? compensadas.GetValueOrDefault(c) : null,
                TurnoCajaId = m.TurnoCajaId,
                RemesaId = enRemesa.GetValueOrDefault(m.Id)?.Id,
                OperacionId = m.OperacionId,
                Operacion = m.OperacionId is { } o ? numeros.GetValueOrDefault(o) : null,
            }).ToList())
        {
            Divisa = factura.Divisa,
            PendienteDivisa = faltaDivisa,
            DiferenciaCambio = Redondeo.Dos(cobros.Sum(m => m.DiferenciaCambio)),
        });
    }

    /// <summary>De unos cobros o pagos de un documento, los que se apuntaron a un vencimiento.</summary>
    internal static PagadoPorPlazo Asignado(IReadOnlyCollection<Movimiento> movimientos)
    {
        var suyos = movimientos.Where(m => m.NumeroVencimiento is not null).GroupBy(m => m.NumeroVencimiento!.Value).ToList();
        return suyos.Count == 0 ? PagadoPorPlazo.Nada
            : new PagadoPorPlazo(suyos.ToDictionary(g => g.Key, g => g.Sum(m => m.Importe)), suyos.ToDictionary(g => g.Key, g => g.Sum(m => m.ImporteDivisa ?? 0m)));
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

        var numeros = await _operaciones.NumerosAsync(cobros.Select(m => m.OperacionId).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false);
        var vale = EstadosVentaFactura.Cuenta(factura.Estado);
        return new CobroFacturaDto(factura.Total, tickets.Sum(t => t.Cobrado), vale ? tickets.Sum(t => t.Pendiente) : 0m, vale ? SituacionFactura.EnTickets : CobroDeFactura.Situacion(factura.Estado, 0m, false), [],
            cobros.OrderBy(m => m.Fecha).Select(m => new CobroHechoDto(m.Id, m.Fecha, m.Importe, m.Metodo, null)
            {
                TurnoCajaId = m.TurnoCajaId,
                OperacionId = m.OperacionId,
                Operacion = m.OperacionId is { } o ? numeros.GetValueOrDefault(o) : null,
            }).ToList())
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

        return await ConstruirAsync(TipoDocumentoTesoreria.Gasto, gastoId, gasto.Total, gasto.TotalEnOtraMoneda is { } suyo ? (gasto.Divisa, suyo) : null, ct).ConfigureAwait(false);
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

/// <summary>Los cobros y los pagos tienen permisos distintos: quien gestiona unos no toca los otros.</summary>
internal static class PermisosDeTesoreria
{
    public static Error? NoGestiona(this IPermisosUsuario permisos, SentidoMovimiento sentido)
    {
        var pago = sentido == SentidoMovimiento.Pago;
        return permisos.Tiene(pago ? Permisos.PagoRegistrar : Permisos.CobroRegistrar) ? null
            : Error.Prohibido("tesoreria.sin_permiso", pago ? "No tienes permiso para gestionar pagos." : "No tienes permiso para gestionar cobros.");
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
    private readonly IRepositorioOperaciones _operaciones;
    private readonly IControlBloqueoDocumentos _periodos;
    private readonly IPermisosUsuario _permisos;
    private readonly GestionCajas _cajas;
    private readonly IUnidadDeTrabajoTesoreria _unidadDeTrabajo;

    public DeshacerMovimiento(IRepositorioMovimientos movimientos, IRepositorioRemesas remesas, IRepositorioOperaciones operaciones, IControlBloqueoDocumentos periodos, IPermisosUsuario permisos, GestionCajas cajas,
        IUnidadDeTrabajoTesoreria unidadDeTrabajo)
    {
        (_operaciones, _periodos, _permisos) = (operaciones, periodos, permisos);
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

        if (_permisos.NoGestiona(movimiento.Sentido) is { } sinPermiso)
        {
            return Resultado.Fallo(sinPermiso);
        }

        // El cobro de un adeudo remesado se deshace devolviendo el adeudo, para que la remesa lo sepa.
        if (await _remesas.LineaDelCobroAsync(empresaId, movimientoId, ct).ConfigureAwait(false) is { } linea)
        {
            return Resultado.Fallo(Error.Conflicto("movimiento.de_remesa",
                linea.DePago ? $"Este pago es de {linea.Donde}: registra su rechazo desde la remesa." : $"Este cobro es de la remesa de adeudos nº {linea.RemesaNumero}: devuelve el adeudo desde la remesa."));
        }

        if (movimiento.EsDeImpago)
        {
            return Resultado.Fallo(Error.Conflicto("movimiento.de_impago",
                "Registrado por la rectificativa que recuperó el IVA de un impago: si ya no procede, vuelve a repercutirlo desde «IVA de impagados»."));
        }

        // El de un efecto lo tiene que saber el efecto, y el que salda varios vencimientos o lleva gastos se anula entero.
        if (movimiento.OperacionId is { } suya && await _operaciones.ObtenerAsync(empresaId, suya, ct).ConfigureAwait(false) is { Viva: true } operacion
            && (operacion.Origen == OrigenOperacion.Efecto || operacion.Partidas.Count + operacion.Conceptos.Count > 1))
        {
            if (operacion.Origen == OrigenOperacion.Efecto)
            {
                return Resultado.Fallo(Error.Conflicto("movimiento.de_efecto", $"{movimiento.Metodo}: anula {operacion.NumeroCompleto} o registra la devolución en la ficha del efecto."));
            }

            return Resultado.Fallo(Error.Conflicto("movimiento.de_operacion", $"Forma parte de {operacion.NumeroCompleto}, que salda varios vencimientos o incluye otros conceptos: anula la operación completa."));
        }

        if ((await _cajas.YaCerradoAsync(empresaId, movimiento, ct).ConfigureAwait(false) ?? await _periodos.NoDejaTocarMovimientoAsync(movimiento, ct).ConfigureAwait(false)) is { } contada)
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
