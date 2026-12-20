using AlxorCore.Facturacion.Aplicacion;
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
public sealed record MovimientoDto(Guid Id, string Sentido, decimal Importe, DateOnly Fecha, string? Metodo)
{
    public static MovimientoDto Desde(Movimiento m) => new(m.Id, m.Sentido.ToString(), m.Importe, m.Fecha, m.Metodo);
}

/// <summary>Saldo de un documento (total, liquidado, pendiente y estado derivado).</summary>
public sealed record SaldoDto(
    string TipoDocumento, Guid DocumentoId, decimal Total, decimal Liquidado, decimal Pendiente, string Estado,
    IReadOnlyList<MovimientoDto> Movimientos);

/// <summary>Repositorio y consultas de movimientos de tesorería.</summary>
public interface IRepositorioMovimientos
{
    void Agregar(Movimiento movimiento);

    Task<decimal> SumaAsync(TipoDocumentoTesoreria tipo, Guid documentoId, CancellationToken ct = default);

    Task<IReadOnlyList<Movimiento>> ListarAsync(TipoDocumentoTesoreria tipo, Guid documentoId, CancellationToken ct = default);

    Task<Movimiento?> ObtenerAsync(Guid id, CancellationToken ct = default);

    void Eliminar(Movimiento movimiento);
}

/// <summary>Unidad de trabajo del módulo Tesorería.</summary>
public interface IUnidadDeTrabajoTesoreria : IUnidadDeTrabajo;

/// <summary>Consultas agregadas de tesorería (las usa Informes).</summary>
public interface IConsultaTesoreria
{
    /// <summary>Total liquidado (cobrado o pagado) de todos los documentos de un tipo en la empresa activa.</summary>
    Task<decimal> TotalLiquidadoAsync(TipoDocumentoTesoreria tipo, CancellationToken ct = default);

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
}

/// <summary>Datos para registrar un cobro contra una factura.</summary>
public sealed record RegistrarCobroComando(Guid FacturaId, decimal Importe, DateOnly? Fecha = null, string? Metodo = null);

/// <summary>Datos para registrar un pago contra un gasto.</summary>
public sealed record RegistrarPagoComando(Guid GastoId, decimal Importe, DateOnly? Fecha = null, string? Metodo = null);

/// <summary>Caso de uso: registrar un cobro contra una factura (total o parcial, sin sobrepago).</summary>
public sealed class RegistrarCobro
{
    private readonly IConsultaFacturas _facturas;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IUnidadDeTrabajoTesoreria _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public RegistrarCobro(IConsultaFacturas facturas, IRepositorioMovimientos movimientos, IUnidadDeTrabajoTesoreria unidadDeTrabajo, IReloj reloj)
    {
        _facturas = facturas;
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

        // Solo se cobra la factura vigente: la anulada no se debe y la rectificada se cobra en su rectificativa.
        if (!string.Equals(factura.Estado, "Emitida", StringComparison.OrdinalIgnoreCase))
        {
            return Resultado.Fallo<SaldoDto>(Error.Conflicto("factura.no_cobrable",
                $"La factura {factura.NumeroCompleto} está {factura.Estado.ToLowerInvariant()}: no admite cobros."));
        }

        return await RegistrarAsync(empresaId, TipoDocumentoTesoreria.Factura, comando.FacturaId, SentidoMovimiento.Cobro,
            comando.Importe, factura.Total, comando.Fecha, comando.Metodo, _movimientos, _unidadDeTrabajo, _reloj, ct).ConfigureAwait(false);
    }

    internal static async Task<Resultado<SaldoDto>> RegistrarAsync(
        Guid empresaId, TipoDocumentoTesoreria tipo, Guid documentoId, SentidoMovimiento sentido, decimal importe, decimal totalDocumento,
        DateOnly? fecha, string? metodo, IRepositorioMovimientos movimientos, IUnidadDeTrabajo unidadDeTrabajo, IReloj reloj, CancellationToken ct)
    {
        var importeRedondeado = Redondeo.Dos(importe);
        if (importeRedondeado <= 0)
        {
            return Resultado.Fallo<SaldoDto>(Error.Validacion("movimiento.importe_invalido", "El importe debe ser mayor que cero."));
        }

        var liquidado = await movimientos.SumaAsync(tipo, documentoId, ct).ConfigureAwait(false);
        if (liquidado + importeRedondeado > totalDocumento)
        {
            return Resultado.Fallo<SaldoDto>(Error.Conflicto("movimiento.sobrepago", "El importe supera el pendiente del documento."));
        }

        var fechaMovimiento = fecha ?? DateOnly.FromDateTime(reloj.AhoraUtc.UtcDateTime);
        var movimiento = Movimiento.Crear(empresaId, tipo, documentoId, sentido, importeRedondeado, fechaMovimiento, metodo, reloj);
        if (movimiento.EsFallo)
        {
            return Resultado.Fallo<SaldoDto>(movimiento.Error);
        }

        movimientos.Agregar(movimiento.Valor);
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
    private readonly IReloj _reloj;

    public RegistrarPago(IConsultaGastos gastos, IRepositorioMovimientos movimientos, IUnidadDeTrabajoTesoreria unidadDeTrabajo, ControlBloqueosTercero bloqueos, IReloj reloj)
    {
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

        return await RegistrarCobro.RegistrarAsync(empresaId, TipoDocumentoTesoreria.Gasto, comando.GastoId, SentidoMovimiento.Pago,
            comando.Importe, gasto.Total, comando.Fecha, comando.Metodo, _movimientos, _unidadDeTrabajo, _reloj, ct).ConfigureAwait(false);
    }
}

/// <summary>Caso de uso: consultar el saldo (y los movimientos) de un documento.</summary>
public sealed class ConsultarSaldo
{
    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaGastos _gastos;
    private readonly IRepositorioMovimientos _movimientos;

    public ConsultarSaldo(IConsultaFacturas facturas, IConsultaGastos gastos, IRepositorioMovimientos movimientos)
    {
        _facturas = facturas;
        _gastos = gastos;
        _movimientos = movimientos;
    }

    public async Task<Resultado<SaldoDto>> DeFacturaAsync(Guid facturaId, CancellationToken ct = default)
    {
        var factura = await _facturas.ObtenerAsync(facturaId, ct).ConfigureAwait(false);
        if (factura is null)
        {
            return Resultado.Fallo<SaldoDto>(Error.NoEncontrado("factura.no_encontrada", "La factura no existe."));
        }

        return await ConstruirAsync(TipoDocumentoTesoreria.Factura, facturaId, factura.Total, ct).ConfigureAwait(false);
    }

    public async Task<Resultado<SaldoDto>> DeGastoAsync(Guid gastoId, CancellationToken ct = default)
    {
        var gasto = await _gastos.ObtenerAsync(gastoId, ct).ConfigureAwait(false);
        if (gasto is null)
        {
            return Resultado.Fallo<SaldoDto>(Error.NoEncontrado("gasto.no_encontrado", "El gasto no existe."));
        }

        return await ConstruirAsync(TipoDocumentoTesoreria.Gasto, gastoId, gasto.Total, ct).ConfigureAwait(false);
    }

    private async Task<Resultado<SaldoDto>> ConstruirAsync(TipoDocumentoTesoreria tipo, Guid documentoId, decimal total, CancellationToken ct)
    {
        var movimientos = await _movimientos.ListarAsync(tipo, documentoId, ct).ConfigureAwait(false);
        var liquidado = Redondeo.Dos(movimientos.Sum(m => m.Importe));
        var pendiente = Redondeo.Dos(total - liquidado);
        var estado = Movimiento.DerivarEstado(total, liquidado);
        return Resultado.Ok(new SaldoDto(
            tipo.ToString(), documentoId, total, liquidado, pendiente, estado.ToString(),
            movimientos.Select(MovimientoDto.Desde).ToList()));
    }
}

/// <summary>
/// Caso de uso: deshacer un cobro o un pago registrado por error (o para poder anular su documento).
/// Borra el movimiento; el saldo y el estado del documento se recalculan solos porque se derivan de
/// los movimientos que quedan.
/// </summary>
public sealed class DeshacerMovimiento
{
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioRemesas _remesas;
    private readonly IUnidadDeTrabajoTesoreria _unidadDeTrabajo;

    public DeshacerMovimiento(IRepositorioMovimientos movimientos, IRepositorioRemesas remesas, IUnidadDeTrabajoTesoreria unidadDeTrabajo)
    {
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

        _movimientos.Eliminar(movimiento);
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
