using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>El turno que tiene abierto una caja.</summary>
/// <param name="ConvieneRetirar">Hay más efectivo del que se quiere tener en ella.</param>
public sealed record TurnoAbiertoDto(Guid Id, int Numero, DateTimeOffset AbiertoEn, string AbiertoPor, decimal Fondo, bool ConvieneRetirar);

/// <summary>Una caja con su ficha y cómo está ahora.</summary>
/// <param name="Turno">Null si está cerrada.</param>
/// <param name="FondoPropuesto">Con lo que se propone abrirla: lo que se dejó la última vez o, si es la primera, el cambio habitual.</param>
/// <param name="Cierres">Las veces que se ha cerrado.</param>
/// <param name="UltimoCierre">Cuándo se cerró por última vez.</param>
public sealed record CajaDto(Guid Id, string Codigo, string Nombre, Guid? AlmacenId, string? Almacen, Guid? CentroCosteId, string? SerieTickets, string? SerieFacturas, decimal FondoHabitual, decimal? EfectivoMaximo,
    IReadOnlyList<string> Metodos, bool ArqueoCiego, string? Observaciones, bool Activa, TurnoAbiertoDto? Turno, decimal FondoPropuesto, int Cierres, DateTimeOffset? UltimoCierre)
{
    /// <summary>Su cuenta en el plan contable.</summary>
    public string? Subcuenta { get; init; }
}

/// <summary>Un apunte del cajón que no es de una venta.</summary>
public sealed record ApunteCajaDto(Guid Id, TipoApunteCaja Tipo, MotivoApunteCaja Motivo, decimal Importe, string? Concepto, string Quien, DateTimeOffset En)
{
    /// <summary>El traspaso con el banco o con otra caja del que es.</summary>
    public Guid? OperacionId { get; init; }
}

/// <summary>Cómo va una forma de pago en un turno. Los importes que no puede ver quien hace el arqueo a ciegas van en null.</summary>
/// <param name="Cobrado">Lo cobrado con ella menos lo devuelto y lo pagado.</param>
/// <param name="Esperado">Lo que tendría que haber: en efectivo, además, el fondo y lo que se ha metido y sacado.</param>
/// <param name="Contado">Null si aún no se ha contado.</param>
public sealed record FormaDeCajaDto(string Metodo, int Operaciones, decimal? Cobrado, decimal? Esperado, decimal? Contado, decimal? Diferencia);

/// <summary>Un cobro o un pago hecho en la caja.</summary>
/// <param name="Importe">En negativo, lo que sale.</param>
/// <param name="EsGasto">Es el pago de un gasto. Si no, el documento es una factura o un ticket.</param>
public sealed record CobroDeCajaDto(Guid Id, DateTimeOffset En, string Metodo, decimal Importe, Guid DocumentoId, string Documento, string? Tercero, bool EsGasto);

/// <summary>Un turno entero de una caja, abierto o cerrado.</summary>
/// <param name="ACiegas">Quien lo mira no puede saber lo que debería haber hasta que lo cierre.</param>
/// <param name="SePuedeReabrir">Es el último de su caja y está cerrado.</param>
/// <param name="Ventas">Null a ciegas.</param>
public sealed record TurnoCajaDto(Guid Id, Guid CajaId, string Caja, int Numero, DateTimeOffset AbiertoEn, string AbiertoPor, decimal Fondo, decimal? FondoAnterior, decimal DiferenciaAlAbrir, DateTimeOffset? CerradoEn,
    string? CerradoPor, IReadOnlyList<ApunteCajaDto> Apuntes, IReadOnlyList<FormaDeCajaDto> Formas, IReadOnlyList<PiezaContada> Desglose, decimal? Cobrado, decimal? Diferencia, decimal FondoFinal, decimal Retirado,
    string? Nota, IReadOnlyList<AnotacionCaja> Anotaciones, bool ACiegas, bool SePuedeReabrir, VentasDeTurno? Ventas, IReadOnlyList<CobroDeCajaDto> Cobros)
{
    /// <summary>Con qué se puede cobrar en la caja. Vacía = con todo.</summary>
    public IReadOnlyList<string> Metodos { get; init; } = [];

    /// <summary>Lo que se suele dejar en el cajón para dar cambio.</summary>
    public decimal FondoHabitual { get; init; }
}

/// <summary>Un turno en la lista de cierres.</summary>
/// <param name="Cobrado">Null si sigue abierto.</param>
/// <param name="Efectivo">El que se contó.</param>
public sealed record TurnoResumenDto(Guid Id, Guid CajaId, string Caja, int Numero, DateTimeOffset AbiertoEn, string AbiertoPor, DateTimeOffset? CerradoEn, string? CerradoPor, decimal Fondo, decimal? Cobrado, decimal? Efectivo,
    decimal? Retirado, decimal? FondoFinal, decimal? Diferencia, decimal DiferenciaAlAbrir, string? Nota)
{
    public static TurnoResumenDto De(TurnoCaja t)
    {
        ArgumentNullException.ThrowIfNull(t);
        decimal? Cerrado(decimal importe) => t.Abierto ? null : importe;
        return new TurnoResumenDto(t.Id, t.CajaId, t.CajaNombre, t.Numero, t.AbiertoEn, t.AbiertoPor, t.CerradoEn, t.CerradoPor, t.Fondo, Cerrado(t.Cobrado),
            Cerrado(t.Recuento.FirstOrDefault(r => r.Metodo == TurnoCaja.Efectivo)?.Contado ?? 0m), Cerrado(t.Retirado), Cerrado(t.FondoFinal), Cerrado(t.Diferencia), t.DiferenciaAlAbrir, t.Nota);
    }
}

public sealed record FiltroTurnosCaja(Guid? CajaId = null, DateOnly? Desde = null, DateOnly? Hasta = null, bool SoloConDiferencia = false);

public sealed record AbrirCajaComando(decimal Fondo, string? Nota = null);

/// <param name="CuentaBancariaId">Lo que va al banco o viene de él, de qué cuenta. Null = la predeterminada.</param>
public sealed record ApuntarEnCajaComando(TipoApunteCaja Tipo, MotivoApunteCaja Motivo, decimal Importe, string? Concepto = null, Guid? CuentaBancariaId = null);

public sealed record ContadoEnCaja(string Metodo, decimal Importe);

/// <param name="Contado">De cada forma de pago con la que se haya cobrado, y siempre del efectivo.</param>
/// <param name="Desglose">Con qué billetes y monedas. Null = no se dice.</param>
/// <param name="FondoFinal">Lo que se deja en el cajón: el resto se lo lleva quien la cierra.</param>
public sealed record CerrarCajaComando(IReadOnlyList<ContadoEnCaja> Contado, decimal FondoFinal, IReadOnlyList<PiezaContada>? Desglose = null, string? Nota = null);

public interface IRepositorioCajas
{
    void Agregar(Caja caja);

    void Quitar(Caja caja);

    Task<Caja?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>Las de la empresa por su código, también las de baja.</summary>
    Task<IReadOnlyList<Caja>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    Task<bool> HayActivasAsync(Guid empresaId, CancellationToken ct = default);

    void Agregar(TurnoCaja turno);

    Task<TurnoCaja?> TurnoAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>De qué caja es, sin traerlo.</summary>
    Task<Guid?> CajaDelTurnoAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>El que tiene abierto la caja.</summary>
    Task<TurnoCaja?> TurnoAbiertoAsync(Guid empresaId, Guid cajaId, CancellationToken ct = default);

    /// <summary>El último de la caja, esté abierto o cerrado.</summary>
    Task<TurnoCaja?> UltimoTurnoAsync(Guid empresaId, Guid cajaId, CancellationToken ct = default);

    /// <summary>El último de cada caja y cuántos ha cerrado cada una.</summary>
    Task<IReadOnlyDictionary<Guid, (TurnoCaja Ultimo, int Cierres, DateTimeOffset? UltimoCierre)>> SituacionAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Los turnos, el más reciente primero.</summary>
    Task<IReadOnlyList<TurnoCaja>> TurnosAsync(Guid empresaId, FiltroTurnosCaja filtro, int maximo, CancellationToken ct = default);

    /// <summary>Los cobros y los pagos hechos en un turno, por orden.</summary>
    Task<IReadOnlyList<Movimiento>> MovimientosAsync(Guid turnoId, CancellationToken ct = default);

    /// <summary>El efectivo que se ha cobrado en cada turno, menos el que ha salido en pagos y devoluciones.</summary>
    Task<IReadOnlyDictionary<Guid, decimal>> EfectivoCobradoAsync(IReadOnlyCollection<Guid> turnos, CancellationToken ct = default);
}

/// <summary>Dónde se cobra: las cajas de la empresa, sus turnos y sus cierres.</summary>
public sealed class GestionCajas : ICajasMostrador
{
    /// <summary>Los que caben en la lista de cierres.</summary>
    public const int TurnosMaximos = 2000;

    private static readonly Error NoEncontrada = Error.NoEncontrado("caja.no_encontrada", "La caja no existe.");
    private static readonly Error TurnoNoEncontrado = Error.NoEncontrado("caja.turno_no_encontrado", "Ese cierre de caja no existe.");

    private readonly IRepositorioCajas _cajas;
    private readonly IConsultaAlmacenes _almacenes;
    private readonly ImputacionCentros _centros;
    private readonly IConsultaMostrador _ventas;
    private readonly IConsultaGastos _gastos;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IResolverSerie _series;
    private readonly IPlanCuentasTesoreria _plan;
    private readonly IRepositorioOperaciones _operaciones;
    private readonly OperacionesAutomaticas _automaticas;
    private readonly IRepositorioCuentasBancarias _cuentas;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IReloj _reloj;

    public GestionCajas(IRepositorioCajas cajas, IConsultaAlmacenes almacenes, ImputacionCentros centros, IConsultaMostrador ventas, IConsultaGastos gastos, IUsuariosDeEmpresa usuarios, IResolverSerie series,
        IPlanCuentasTesoreria plan, IRepositorioOperaciones operaciones, OperacionesAutomaticas automaticas, IRepositorioCuentasBancarias cuentas, IUnidadDeTrabajoTesoreria unidad, IReloj reloj)
    {
        (_operaciones, _automaticas, _cuentas) = (operaciones, automaticas, cuentas);
        _cajas = cajas;
        _plan = plan;
        _almacenes = almacenes;
        _centros = centros;
        _ventas = ventas;
        _gastos = gastos;
        _usuarios = usuarios;
        _series = series;
        _unidad = unidad;
        _reloj = reloj;
    }

    // ------------------------------------------------------------------------ La ficha
    public async Task<IReadOnlyList<CajaDto>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var cajas = await _cajas.ListarAsync(empresaId, ct).ConfigureAwait(false);
        if (cajas.Count == 0)
        {
            return [];
        }

        var situacion = await _cajas.SituacionAsync(empresaId, ct).ConfigureAwait(false);
        var abiertos = situacion.Values.Where(s => s.Ultimo.Abierto).Select(s => s.Ultimo.Id).ToList();
        var efectivo = await _cajas.EfectivoCobradoAsync(abiertos, ct).ConfigureAwait(false);
        var almacenes = new Dictionary<Guid, string?>();
        foreach (var almacen in cajas.Select(c => c.AlmacenId).OfType<Guid>().Distinct())
        {
            almacenes[almacen] = await _almacenes.NombreAsync(almacen, ct).ConfigureAwait(false);
        }

        return cajas.Select(c =>
        {
            var suya = situacion.TryGetValue(c.Id, out var s) ? s : default;
            var abierto = suya.Ultimo is { Abierto: true } t
                ? new TurnoAbiertoDto(t.Id, t.Numero, t.AbiertoEn, t.AbiertoPor, t.Fondo, t.EfectivoSinVentas + efectivo.GetValueOrDefault(t.Id) > c.EfectivoMaximo) : null;
            return new CajaDto(c.Id, c.Codigo, c.Nombre, c.AlmacenId, c.AlmacenId is { } a ? almacenes[a] : null, c.CentroCosteId, c.SerieTickets, c.SerieFacturas, c.FondoHabitual, c.EfectivoMaximo, c.Metodos,
                c.ArqueoCiego, c.Observaciones, c.Activa, abierto, suya.Ultimo is { Abierto: false } cerrado ? cerrado.FondoFinal : c.FondoHabitual, suya.Cierres, suya.UltimoCierre) { Subcuenta = c.Subcuenta };
        }).ToList();
    }

    public async Task<Resultado<CajaDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        (await ListarAsync(empresaId, ct).ConfigureAwait(false)).FirstOrDefault(c => c.Id == id) is { } caja ? Resultado.Ok(caja) : Resultado.Fallo<CajaDto>(NoEncontrada);

    public async Task<Resultado<CajaDto>> CrearAsync(Guid empresaId, DatosCaja datos, CancellationToken ct = default)
    {
        var caja = Caja.Crear(empresaId, datos, _reloj.AhoraUtc);
        if (caja.EsFallo)
        {
            return Resultado.Fallo<CajaDto>(caja.Error);
        }

        if (await ComprobarAsync(caja.Valor, null, null, ct).ConfigureAwait(false) is { } error)
        {
            return Resultado.Fallo<CajaDto>(error);
        }

        _cajas.Agregar(caja.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, caja.Valor.Id, ct).ConfigureAwait(false);
    }

    public async Task<Resultado<CajaDto>> ActualizarAsync(Guid empresaId, Guid id, DatosCaja datos, CancellationToken ct = default)
    {
        if (await _cajas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } caja)
        {
            return Resultado.Fallo<CajaDto>(NoEncontrada);
        }

        var (almacen, centro) = (caja.AlmacenId, caja.CentroCosteId);
        var puestos = caja.Actualizar(datos);
        if ((puestos.EsFallo ? puestos.Error : await ComprobarAsync(caja, almacen, centro, ct).ConfigureAwait(false)) is { } error)
        {
            return Resultado.Fallo<CajaDto>(error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
    }

    /// <summary>La da de baja, o la vuelve a poner en uso.</summary>
    public async Task<Resultado<CajaDto>> ActivarAsync(Guid empresaId, Guid id, bool activa, CancellationToken ct = default)
    {
        await TurnoDeAsync(id, ct).ConfigureAwait(false);
        if (await _cajas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } caja)
        {
            return Resultado.Fallo<CajaDto>(NoEncontrada);
        }

        if (!activa && await _cajas.TurnoAbiertoAsync(empresaId, id, ct).ConfigureAwait(false) is not null)
        {
            return Resultado.Fallo<CajaDto>(Error.Conflicto("caja.abierta", $"La caja «{caja.Nombre}» está abierta: ciérrala antes de darla de baja."));
        }

        caja.Activar(activa);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
    }

    /// <summary>La borra, si no se ha abierto nunca.</summary>
    public async Task<Resultado<BajaDto>> EliminarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        await TurnoDeAsync(id, ct).ConfigureAwait(false);
        if (await _cajas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } caja)
        {
            return Resultado.Fallo<BajaDto>(NoEncontrada);
        }

        if (await _cajas.UltimoTurnoAsync(empresaId, id, ct).ConfigureAwait(false) is not null)
        {
            return Resultado.Fallo<BajaDto>(Bajas.EnUso("caja", $"la caja «{caja.Nombre}»", "cierres"));
        }

        _cajas.Quitar(caja);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new BajaDto(id, Eliminado: true, Activo: false));
    }

    // ------------------------------------------------------------------------ El turno
    /// <summary>La abre con el dinero que se ha contado en el cajón.</summary>
    public async Task<Resultado<CajaDto>> AbrirAsync(Guid empresaId, Guid id, AbrirCajaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        await TurnoDeAsync(id, ct).ConfigureAwait(false);
        if (await _cajas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } caja)
        {
            return Resultado.Fallo<CajaDto>(NoEncontrada);
        }

        var ultimo = await _cajas.UltimoTurnoAsync(empresaId, id, ct).ConfigureAwait(false);
        if (ultimo is { Abierto: true })
        {
            return Resultado.Fallo<CajaDto>(Error.Conflicto("caja.ya_abierta", $"La caja «{caja.Nombre}» ya la ha abierto {ultimo.AbiertoPor}."));
        }

        var turno = TurnoCaja.Abrir(caja, (ultimo?.Numero ?? 0) + 1, comando.Fondo, ultimo?.FondoFinal, comando.Nota, await _usuarios.ActualAsync(ct).ConfigureAwait(false), _reloj.Hoy, _reloj.AhoraUtc);
        if (turno.EsFallo)
        {
            return Resultado.Fallo<CajaDto>(turno.Error);
        }

        _cajas.Agregar(turno.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
    }

    /// <summary>Corrige lo que se dijo que había al abrirla.</summary>
    public Task<Resultado<TurnoCajaDto>> CambiarFondoAsync(Guid empresaId, Guid cajaId, decimal fondo, bool veTodo, CancellationToken ct = default) =>
        EnTurnoAbiertoAsync(empresaId, cajaId, veTodo, (_, turno, quien) => Task.FromResult(turno.CambiarFondo(fondo, quien, _reloj.AhoraUtc)), ct);

    /// <summary>Anota dinero que entra en el cajón o sale de él sin ser de una venta.</summary>
    /// <param name="veTodo">Quien lo hace puede ver lo que debería haber aunque el arqueo sea a ciegas.</param>
    public Task<Resultado<TurnoCajaDto>> ApuntarAsync(Guid empresaId, Guid cajaId, ApuntarEnCajaComando comando, bool veTodo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        return EnTurnoAbiertoAsync(empresaId, cajaId, veTodo, async (caja, turno, quien) =>
        {
            if (comando.Motivo == MotivoApunteCaja.OtraCaja)
            {
                return Resultado.Fallo(Error.Validacion("caja.traspaso", "El movimiento entre cajas se registra como traspaso, con la caja de destino."));
            }

            var hay = turno.EfectivoSinVentas + (await _cajas.EfectivoCobradoAsync([turno.Id], ct).ConfigureAwait(false)).GetValueOrDefault(turno.Id);
            var banco = comando.Motivo == MotivoApunteCaja.Banco ? await BancoAsync(empresaId, comando.CuentaBancariaId, ct).ConfigureAwait(false) : Resultado.Ok<Guid?>(null);
            if (banco.EsFallo)
            {
                return Resultado.Fallo(banco.Error);
            }

            if (banco.Valor is not { } cuenta)
            {
                var hecho = turno.Apuntar(comando.Tipo, comando.Motivo, comando.Importe, comando.Concepto, hay, caja.ArqueoCiego && !veTodo, quien, _reloj.AhoraUtc);
                return hecho.EsFallo ? Resultado.Fallo(hecho.Error) : Resultado.Ok();
            }

            // Lo que sale de la caja entra en el banco, y al contrario: es un solo traspaso.
            var (enCaja, enBanco) = (new LugarDelDinero(null, cajaId, turno.Id), new LugarDelDinero(cuenta));
            var ingreso = comando.Tipo == TipoApunteCaja.Salida;
            var traspaso = OperacionTesoreria.DeTraspaso(empresaId, _reloj.Hoy, ingreso ? enCaja : enBanco, ingreso ? enBanco : enCaja, comando.Importe, [], new DatosOperacion(TurnoCaja.Efectivo, null, comando.Concepto),
                OrigenOperacion.Mostrador, null, quien, _reloj.AhoraUtc);
            if (traspaso.EsFallo)
            {
                return Resultado.Fallo(traspaso.Error);
            }

            var apunte = turno.Traspasar(comando.Tipo, comando.Importe, conOtraCaja: false, comando.Concepto, traspaso.Valor.Id, hay, caja.ArqueoCiego && !veTodo, quien, _reloj.AhoraUtc);
            if (apunte.EsFallo)
            {
                return Resultado.Fallo(apunte.Error);
            }

            await _automaticas.NumerarAsync(traspaso.Valor, null, ct).ConfigureAwait(false);
            _operaciones.Agregar(traspaso.Valor);
            return Resultado.Ok();
        }, ct);
    }

    /// <summary>La cuenta con la que se hace un ingreso o una retirada de la caja. Null si la empresa no tiene ninguna.</summary>
    private async Task<Resultado<Guid?>> BancoAsync(Guid empresaId, Guid? pedida, CancellationToken ct)
    {
        var activas = (await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false)).Where(c => c.Activa).ToList();
        return pedida is null || pedida == Guid.Empty ? Resultado.Ok((activas.Find(c => c.Predeterminada) ?? (activas.Count == 0 ? null : activas[0]))?.Id)
            : activas.Exists(c => c.Id == pedida) ? Resultado.Ok(pedida)
            : Resultado.Fallo<Guid?>(GestionCuentasBancarias.NoEncontrada);
    }

    public Task<Resultado<TurnoCajaDto>> QuitarApunteAsync(Guid empresaId, Guid cajaId, Guid apunteId, bool veTodo, CancellationToken ct = default) =>
        EnTurnoAbiertoAsync(empresaId, cajaId, veTodo, async (_, turno, quien) =>
        {
            var suyo = turno.Apuntes.FirstOrDefault(a => a.Id == apunteId)?.OperacionId;
            if (suyo is { } id && await _operaciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { Viva: true } traspaso)
            {
                if (traspaso is { CajaId: not null, DestinoCajaId: not null })
                {
                    return Resultado.Fallo(Error.Conflicto("caja.traspaso", $"Es el traspaso {traspaso.NumeroCompleto} entre dos cajas: anúlalo entero."));
                }

                var anulado = traspaso.Anular("Eliminado en la caja", quien, _reloj.AhoraUtc);
                if (anulado.EsFallo)
                {
                    return anulado;
                }
            }

            return turno.QuitarApunte(apunteId, quien, _reloj.AhoraUtc);
        }, ct);

    /// <summary>El turno abierto de una caja que da o recibe un traspaso. La caja queda reservada hasta que se guarda.</summary>
    internal async Task<Resultado<TurnoCaja>> TurnoParaTraspasoAsync(Guid empresaId, Guid cajaId, CancellationToken ct)
    {
        await TurnoDeAsync(cajaId, ct).ConfigureAwait(false);
        return await _cajas.ObtenerAsync(empresaId, cajaId, ct).ConfigureAwait(false) is not { } caja ? Resultado.Fallo<TurnoCaja>(NoEncontrada)
            : await _cajas.TurnoAbiertoAsync(empresaId, cajaId, ct).ConfigureAwait(false) is { } turno ? Resultado.Ok(turno) : Resultado.Fallo<TurnoCaja>(Cerrada(caja));
    }

    /// <summary>La cierra con lo que se ha contado.</summary>
    public Task<Resultado<TurnoCajaDto>> CerrarAsync(Guid empresaId, Guid cajaId, CerrarCajaComando comando, bool veTodo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        return EnTurnoAbiertoAsync(empresaId, cajaId, veTodo, async (_, turno, quien) =>
        {
            var contado = (comando.Contado ?? []).Where(c => !string.IsNullOrWhiteSpace(c.Metodo)).ToList();
            if (contado.DistinctBy(c => c.Metodo.Trim(), StringComparer.OrdinalIgnoreCase).Count() != contado.Count)
            {
                return Resultado.Fallo(Error.Validacion("caja.contado_dos_veces", "Cada forma de pago se cuenta una vez."));
            }

            var cobrado = PorMetodo(await _cajas.MovimientosAsync(turno.Id, ct).ConfigureAwait(false)).ToDictionary(m => m.Metodo, m => m.Importe);
            return turno.Cerrar(cobrado, contado.ToDictionary(c => c.Metodo, c => c.Importe), comando.Desglose, comando.FondoFinal, comando.Nota, quien, _reloj.AhoraUtc);
        }, ct);
    }

    /// <summary>Vuelve a abrir el último cierre de una caja, para corregirlo.</summary>
    public async Task<Resultado<TurnoCajaDto>> ReabrirAsync(Guid empresaId, Guid turnoId, string? motivo, CancellationToken ct = default)
    {
        if (await _cajas.CajaDelTurnoAsync(empresaId, turnoId, ct).ConfigureAwait(false) is not { } cajaId)
        {
            return Resultado.Fallo<TurnoCajaDto>(TurnoNoEncontrado);
        }

        // Se lee con la caja ya reservada: si otra persona lo está abriendo, se ve abierto.
        await TurnoDeAsync(cajaId, ct).ConfigureAwait(false);
        var ultimo = await _cajas.UltimoTurnoAsync(empresaId, cajaId, ct).ConfigureAwait(false);
        if (ultimo?.Id != turnoId)
        {
            return Resultado.Fallo<TurnoCajaDto>(Error.Conflicto("caja.no_es_el_ultimo", "Solo se puede volver a abrir el último cierre de la caja: después de este se ha abierto otra vez."));
        }

        var reabierto = ultimo.Reabrir(motivo, await _usuarios.ActualAsync(ct).ConfigureAwait(false), _reloj.AhoraUtc);
        if (reabierto.EsFallo)
        {
            return Resultado.Fallo<TurnoCajaDto>(reabierto.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await VerAsync(empresaId, turnoId, veTodo: true, ct).ConfigureAwait(false);
    }

    public async Task<Resultado<TurnoCajaDto>> AnotarAsync(Guid empresaId, Guid turnoId, string? nota, bool veTodo, CancellationToken ct = default)
    {
        if (await _cajas.TurnoAsync(empresaId, turnoId, ct).ConfigureAwait(false) is not { } turno)
        {
            return Resultado.Fallo<TurnoCajaDto>(TurnoNoEncontrado);
        }

        var anotada = turno.CambiarNota(nota);
        if (anotada.EsFallo)
        {
            return Resultado.Fallo<TurnoCajaDto>(anotada.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await VerAsync(empresaId, turnoId, veTodo, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TurnoResumenDto>> TurnosAsync(Guid empresaId, FiltroTurnosCaja filtro, CancellationToken ct = default) =>
        (await _cajas.TurnosAsync(empresaId, filtro, TurnosMaximos, ct).ConfigureAwait(false)).Select(TurnoResumenDto.De).ToList();

    /// <summary>El turno que tiene abierto una caja, con lo que debería haber en ella.</summary>
    public async Task<Resultado<TurnoCajaDto>> VerAbiertoAsync(Guid empresaId, Guid cajaId, bool veTodo, CancellationToken ct = default) =>
        await _cajas.TurnoAbiertoAsync(empresaId, cajaId, ct).ConfigureAwait(false) is { } turno ? await VerAsync(empresaId, turno.Id, veTodo, ct).ConfigureAwait(false)
            : Resultado.Fallo<TurnoCajaDto>(await _cajas.ObtenerAsync(empresaId, cajaId, ct).ConfigureAwait(false) is { } caja ? Cerrada(caja) : NoEncontrada);

    /// <summary>Un turno entero.</summary>
    /// <param name="veTodo">Puede ver lo que debería haber aunque la caja se cierre a ciegas.</param>
    public async Task<Resultado<TurnoCajaDto>> VerAsync(Guid empresaId, Guid turnoId, bool veTodo, CancellationToken ct = default)
    {
        if (await _cajas.TurnoAsync(empresaId, turnoId, ct).ConfigureAwait(false) is not { } t)
        {
            return Resultado.Fallo<TurnoCajaDto>(TurnoNoEncontrado);
        }

        var caja = await _cajas.ObtenerAsync(empresaId, t.CajaId, ct).ConfigureAwait(false);
        var aCiegas = t.Abierto && caja?.ArqueoCiego == true && !veTodo;
        var movimientos = await _cajas.MovimientosAsync(turnoId, ct).ConfigureAwait(false);
        var cobrado = PorMetodo(movimientos);
        var contado = t.Recuento.ToDictionary(r => r.Metodo, StringComparer.OrdinalIgnoreCase);
        // Cerrado, lo que debía haber es lo que se escribió al cerrarlo.
        var esperado = t.Abierto ? t.Esperado(cobrado.ToDictionary(c => c.Metodo, c => c.Importe)) : t.Recuento.Select(r => (r.Metodo, Importe: r.Esperado)).ToList();
        var formas = esperado.Select(e =>
        {
            var suyo = cobrado.FirstOrDefault(c => string.Equals(c.Metodo, e.Metodo, StringComparison.OrdinalIgnoreCase));
            var suyoContado = contado.GetValueOrDefault(e.Metodo);
            return new FormaDeCajaDto(e.Metodo, suyo.Operaciones, aCiegas ? null : suyo.Importe, aCiegas ? null : e.Importe, suyoContado?.Contado, suyoContado?.Diferencia);
        }).ToList();
        var ultimo = await _cajas.UltimoTurnoAsync(empresaId, t.CajaId, ct).ConfigureAwait(false);
        return Resultado.Ok(new TurnoCajaDto(t.Id, t.CajaId, t.CajaNombre, t.Numero, t.AbiertoEn, t.AbiertoPor, t.Fondo, t.FondoAnterior, t.DiferenciaAlAbrir, t.CerradoEn, t.CerradoPor,
            t.Apuntes.OrderBy(a => a.En).Select(a => new ApunteCajaDto(a.Id, a.Tipo, a.Motivo, a.Importe, a.Concepto, a.Quien, a.En) { OperacionId = a.OperacionId }).ToList(), formas, t.Desglose, aCiegas ? null : cobrado.Sum(c => c.Importe),
            t.Abierto ? null : t.Diferencia, t.FondoFinal, t.Retirado, t.Nota, t.Anotaciones, aCiegas, !t.Abierto && ultimo?.Id == t.Id,
            aCiegas ? null : await _ventas.DeTurnoAsync(empresaId, turnoId, ct).ConfigureAwait(false), aCiegas ? [] : await CobrosAsync(empresaId, movimientos, ct).ConfigureAwait(false))
        {
            Metodos = caja?.Metodos ?? [],
            FondoHabitual = caja?.FondoHabitual ?? 0m,
        });
    }

    // ------------------------------------------------------------------------ Vender y cobrar en ella
    public async Task<Resultado<CajaAbierta?>> EnAsync(Guid empresaId, Guid? cajaId, bool paraCobrar, CancellationToken ct = default)
    {
        if (cajaId is not { } id || id == Guid.Empty)
        {
            return paraCobrar && await _cajas.HayActivasAsync(empresaId, ct).ConfigureAwait(false)
                ? Resultado.Fallo<CajaAbierta?>(Error.Validacion("caja.sin_elegir", "Indica la caja del cobro.")) : Resultado.Ok<CajaAbierta?>(null);
        }

        if (paraCobrar)
        {
            await TurnoDeAsync(id, ct).ConfigureAwait(false);
        }

        if (await _cajas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } caja)
        {
            return Resultado.Fallo<CajaAbierta?>(NoEncontrada);
        }

        return await _cajas.TurnoAbiertoAsync(empresaId, id, ct).ConfigureAwait(false) is { } turno
            ? Resultado.Ok<CajaAbierta?>(new CajaAbierta(id, caja.Nombre, turno.Id, caja.AlmacenId, caja.CentroCosteId, caja.SerieTickets, caja.SerieFacturas, caja.Metodos))
            : Resultado.Fallo<CajaAbierta?>(Cerrada(caja));
    }

    /// <summary>El turno abierto de la caja en la que se cobra o se paga algo que no es una venta del mostrador. Null si no se dice ninguna.</summary>
    internal async Task<Resultado<Guid?>> TurnoParaAsync(Guid empresaId, Guid? cajaId, string? metodo, CancellationToken ct)
    {
        if (cajaId is null || cajaId == Guid.Empty)
        {
            return Resultado.Ok<Guid?>(null);
        }

        var caja = await EnAsync(empresaId, cajaId, paraCobrar: true, ct).ConfigureAwait(false);
        if (caja.EsFallo)
        {
            return Resultado.Fallo<Guid?>(caja.Error);
        }

        // Sin decir con qué, en una caja es en efectivo.
        var conQue = string.IsNullOrWhiteSpace(metodo) ? TurnoCaja.Efectivo : metodo.Trim();
        return caja.Valor is { Metodos.Count: > 0 } suya && !suya.Metodos.Contains(conQue, StringComparer.OrdinalIgnoreCase)
            ? Resultado.Fallo<Guid?>(Error.Validacion("caja.metodo_no_admitido", $"En la caja «{suya.Nombre}» no se cobra ni se paga con {CobroMostrador.EnFrase(conQue)}."))
            : Resultado.Ok(caja.Valor?.TurnoId);
    }

    /// <summary>Si no se puede deshacer un movimiento por ser de una caja que ya se ha cerrado, por qué. La caja queda esperando a que se guarde.</summary>
    internal Task<Error?> YaCerradoAsync(Guid empresaId, Movimiento movimiento, CancellationToken ct) =>
        movimiento.TurnoCajaId is { } id ? YaCerradoAsync(empresaId, id, reservar: true, ct) : Task.FromResult<Error?>(null);

    /// <param name="reservar">Se va a deshacer ya. Si no, solo se mira.</param>
    internal async Task<Error?> YaCerradoAsync(Guid empresaId, Guid id, bool reservar, CancellationToken ct)
    {
        if (await _cajas.CajaDelTurnoAsync(empresaId, id, ct).ConfigureAwait(false) is not { } cajaId)
        {
            return null;
        }

        if (reservar)
        {
            await TurnoDeAsync(cajaId, ct).ConfigureAwait(false);
        }

        return await _cajas.TurnoAsync(empresaId, id, ct).ConfigureAwait(false) is { Abierto: false } t
            ? Error.Conflicto("movimiento.caja_cerrada", $"Incluido en el cierre {t.Numero} de la caja «{t.CajaNombre}», ya finalizado: emite un abono y devuelve el importe, o reabre el cierre con un usuario autorizado.")
            : null;
    }

    /// <summary>Lo que tendría que haber de cada forma de pago solo por lo cobrado, devuelto y pagado.</summary>
    private static List<(string Metodo, decimal Importe, int Operaciones)> PorMetodo(IReadOnlyList<Movimiento> movimientos) =>
        movimientos.GroupBy(MetodoDe, StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, g.Sum(EnCaja), g.Count())).ToList();

    private static string MetodoDe(Movimiento m) => string.IsNullOrWhiteSpace(m.Metodo) ? TurnoCaja.Efectivo : m.Metodo;

    private static decimal EnCaja(Movimiento m) => m.Sentido == SentidoMovimiento.Cobro ? m.ImporteBanco : -m.ImporteBanco;

    private async Task<IReadOnlyList<CobroDeCajaDto>> CobrosAsync(Guid empresaId, IReadOnlyList<Movimiento> movimientos, CancellationToken ct)
    {
        var facturas = await _ventas.NombresAsync(empresaId, movimientos.Where(m => m.TipoDocumento == TipoDocumentoTesoreria.Factura).Select(m => m.DocumentoId).Distinct().ToList(), ct).ConfigureAwait(false);
        var gastos = new Dictionary<Guid, (string Numero, string? Tercero)>();
        foreach (var id in movimientos.Where(m => m.TipoDocumento == TipoDocumentoTesoreria.Gasto).Select(m => m.DocumentoId).Distinct())
        {
            if (await _gastos.ObtenerAsync(id, ct).ConfigureAwait(false) is { } gasto)
            {
                gastos[id] = (string.IsNullOrWhiteSpace(gasto.NumeroFacturaProveedor) ? gasto.Concepto : gasto.NumeroFacturaProveedor, gasto.ProveedorTexto);
            }
        }

        return movimientos.Select(m =>
        {
            var esGasto = m.TipoDocumento == TipoDocumentoTesoreria.Gasto;
            var (numero, tercero) = esGasto ? gastos.GetValueOrDefault(m.DocumentoId, ("Gasto", null)) : facturas.GetValueOrDefault(m.DocumentoId, (string.Empty, null));
            return new CobroDeCajaDto(m.Id, m.CreadoEn, MetodoDe(m), EnCaja(m), m.DocumentoId, numero, tercero, esGasto);
        }).ToList();
    }

    /// <summary>Hace algo en el turno abierto de una caja, sin que nadie venda ni la cierre mientras tanto.</summary>
    private async Task<Resultado<TurnoCajaDto>> EnTurnoAbiertoAsync(Guid empresaId, Guid cajaId, bool veTodo, Func<Caja, TurnoCaja, Autor, Task<Resultado>> hacer, CancellationToken ct)
    {
        await TurnoDeAsync(cajaId, ct).ConfigureAwait(false);
        if (await _cajas.ObtenerAsync(empresaId, cajaId, ct).ConfigureAwait(false) is not { } caja)
        {
            return Resultado.Fallo<TurnoCajaDto>(NoEncontrada);
        }

        if (await _cajas.TurnoAbiertoAsync(empresaId, cajaId, ct).ConfigureAwait(false) is not { } turno)
        {
            return Resultado.Fallo<TurnoCajaDto>(Cerrada(caja));
        }

        var hecho = await hacer(caja, turno, await _usuarios.ActualAsync(ct).ConfigureAwait(false)).ConfigureAwait(false);
        if (hecho.EsFallo)
        {
            return Resultado.Fallo<TurnoCajaDto>(hecho.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await VerAsync(empresaId, turno.Id, veTodo, ct).ConfigureAwait(false);
    }

    private Task TurnoDeAsync(Guid cajaId, CancellationToken ct) => _unidad.BloquearAsync(Turnos.De("caja", cajaId), ct);

    private static Error Cerrada(Caja caja) => Error.Conflicto("caja.cerrada", $"La caja «{caja.Nombre}» está cerrada: ábrela para cobrar en ella.");

    private async Task<Error?> ComprobarAsync(Caja caja, Guid? almacenActual, Guid? centroActual, CancellationToken ct)
    {
        await _unidad.BloquearAsync(Turnos.De("cajas", caja.EmpresaId), ct).ConfigureAwait(false);
        var otras = (await _cajas.ListarAsync(caja.EmpresaId, ct).ConfigureAwait(false)).Where(c => c.Id != caja.Id).ToList();
        if (otras.Exists(c => string.Equals(c.Codigo, caja.Codigo, StringComparison.OrdinalIgnoreCase)))
        {
            return Error.Conflicto("caja.codigo_repetido", $"Ya hay una caja con el código «{caja.Codigo}».");
        }

        if (caja.Subcuenta is { } sub && otras.Find(c => c.Subcuenta == sub) is { } mismaSubcuenta)
        {
            return Error.Conflicto("caja.subcuenta_repetida", $"La cuenta contable {sub} ya es de la caja «{mismaSubcuenta.Nombre}».");
        }

        if (caja.AlmacenId is { } almacen && almacen != almacenActual && await _almacenes.ParaServirAsync(almacen, ct).ConfigureAwait(false) is { EsFallo: true } noSirve)
        {
            return noSirve.Error;
        }

        if (await _centros.ComprobarAsync(caja.EmpresaId, caja.CentroCosteId, centroActual, ct).ConfigureAwait(false) is { } noEsElCentro)
        {
            return noEsElCentro;
        }

        // Lo último, porque la que no esté se crea ya: una caja nueva suele estrenar la suya.
        foreach (var (tipo, serie) in new[] { (TipoDocumento.Ticket, caja.SerieTickets), (TipoDocumento.Factura, caja.SerieFacturas) })
        {
            if (serie is not null && await _series.AsegurarAsync(caja.EmpresaId, tipo, serie, ct).ConfigureAwait(false) is { EsFallo: true } noVale)
            {
                return noVale.Error;
            }
        }

        var subcuenta = await _plan.AsegurarSubcuentaAsync(caja.EmpresaId, Caja.RaizContable, caja.Subcuenta, caja.Nombre, otras.Select(c => c.Subcuenta).OfType<string>().ToList(), ct).ConfigureAwait(false);
        if (subcuenta.EsFallo)
        {
            return subcuenta.Error;
        }

        caja.PonerSubcuenta(subcuenta.Valor);
        return null;
    }
}
