using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Repositorio de las partidas de cartera inicial.</summary>
public interface IRepositorioCarteraInicial
{
    void Agregar(PartidaCarteraInicial partida);

    void Eliminar(PartidaCarteraInicial partida);

    Task<PartidaCarteraInicial?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<PartidaCarteraInicial>> ListarAsync(Guid empresaId, SentidoMovimiento? sentido, CancellationToken ct = default);

    Task<IReadOnlyList<PartidaCarteraInicial>> ListarPorTerceroAsync(Guid empresaId, SentidoMovimiento sentido, Guid terceroId, CancellationToken ct = default);
}

/// <summary>Una partida de cartera inicial con su pendiente ya calculado.</summary>
public sealed record PartidaCarteraDto(
    Guid Id, string Sentido, Guid? TerceroId, string TerceroNombre, string? Referencia,
    decimal Importe, decimal Liquidado, decimal Pendiente, string Estado, DateOnly FechaEmision, DateOnly Vencimiento);

/// <summary>Datos para dar de alta una partida de cartera inicial.</summary>
public sealed record DatosPartidaCartera(
    string Sentido, Guid? TerceroId, string TerceroNombre, string? Referencia, decimal Importe, DateOnly FechaEmision, DateOnly Vencimiento);

/// <summary>Caso de uso: dar de alta una partida de cartera inicial (cobro de cliente o pago a proveedor).</summary>
public sealed class CrearPartidaCartera
{
    private readonly IRepositorioCarteraInicial _repositorio;
    private readonly IPermisosUsuario _permisos;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IReloj _reloj;

    public CrearPartidaCartera(IRepositorioCarteraInicial repositorio, IPermisosUsuario permisos, IUnidadDeTrabajoTesoreria unidad, IReloj reloj)
    {
        _permisos = permisos;
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<PartidaCarteraDto>> EjecutarAsync(Guid empresaId, DatosPartidaCartera datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        if (!Enum.TryParse<SentidoMovimiento>(datos.Sentido, ignoreCase: true, out var sentido))
        {
            return Resultado.Fallo<PartidaCarteraDto>(Error.Validacion("cartera.sentido_invalido", "El sentido debe ser «Cobro» o «Pago»."));
        }

        if (_permisos.NoGestiona(sentido) is { } sinPermiso)
        {
            return Resultado.Fallo<PartidaCarteraDto>(sinPermiso);
        }

        var partida = PartidaCarteraInicial.Crear(
            empresaId, sentido, datos.TerceroId, datos.TerceroNombre, datos.Referencia, datos.Importe, datos.FechaEmision, datos.Vencimiento, _reloj);
        if (partida.EsFallo)
        {
            return Resultado.Fallo<PartidaCarteraDto>(partida.Error);
        }

        _repositorio.Agregar(partida.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);

        var p = partida.Valor;
        return Resultado.Ok(new PartidaCarteraDto(
            p.Id, p.Sentido.ToString(), p.TerceroId, p.TerceroNombre, p.Referencia,
            p.Importe, 0m, p.Importe, EstadoSaldo.Pendiente.ToString(), p.FechaEmision, p.Vencimiento));
    }
}

/// <summary>Caso de uso: listar la cartera inicial con el pendiente de cada partida (derivado de sus movimientos).</summary>
public sealed class ListarCarteraInicial
{
    private readonly IRepositorioCarteraInicial _repositorio;
    private readonly IConsultaTesoreria _consulta;

    public ListarCarteraInicial(IRepositorioCarteraInicial repositorio, IConsultaTesoreria consulta)
    {
        _repositorio = repositorio;
        _consulta = consulta;
    }

    public async Task<IReadOnlyList<PartidaCarteraDto>> EjecutarAsync(Guid empresaId, string? sentido, bool soloVivas, CancellationToken ct = default)
    {
        SentidoMovimiento? filtro = null;
        if (!string.IsNullOrWhiteSpace(sentido) && Enum.TryParse<SentidoMovimiento>(sentido, ignoreCase: true, out var s))
        {
            filtro = s;
        }

        // Los gastos de devolución están en la cartera de cobros, con el resto de lo pendiente.
        var partidas = (await _repositorio.ListarAsync(empresaId, filtro, ct).ConfigureAwait(false)).Where(p => p.Origen == OrigenCartera.SaldoInicial).ToList();
        if (partidas.Count == 0)
        {
            return [];
        }

        var liquidados = await _consulta.LiquidadoPorDocumentosAsync(
            TipoDocumentoTesoreria.CarteraInicial, partidas.Select(p => p.Id).ToList(), ct).ConfigureAwait(false);

        var resultado = new List<PartidaCarteraDto>(partidas.Count);
        foreach (var p in partidas)
        {
            var liquidado = liquidados.TryGetValue(p.Id, out var l) ? l : 0m;
            var pendiente = Redondeo.Dos(p.Importe - liquidado);
            if (soloVivas && pendiente <= 0m)
            {
                continue;
            }

            resultado.Add(new PartidaCarteraDto(
                p.Id, p.Sentido.ToString(), p.TerceroId, p.TerceroNombre, p.Referencia,
                p.Importe, Redondeo.Dos(liquidado), pendiente, Movimiento.DerivarEstado(p.Importe, liquidado).ToString(), p.FechaEmision, p.Vencimiento));
        }

        return resultado;
    }
}

/// <summary>Datos para registrar un cobro o pago contra una partida de cartera inicial.</summary>
public sealed record MovimientoCarteraComando(decimal Importe, DateOnly? Fecha = null, string? Metodo = null, Guid? CuentaBancariaId = null);

/// <summary>Caso de uso: registrar un cobro o pago contra una partida de cartera inicial (total o parcial, sin sobrepago).</summary>
public sealed class RegistrarMovimientoCartera
{
    private readonly IRepositorioCarteraInicial _repositorio;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IControlBloqueoDocumentos _periodos;
    private readonly IRepositorioRemesas _remesas;
    private readonly IPermisosUsuario _permisos;
    private readonly IReloj _reloj;

    public RegistrarMovimientoCartera(IRepositorioCarteraInicial repositorio, IRepositorioMovimientos movimientos, IUnidadDeTrabajoTesoreria unidad, IControlBloqueoDocumentos periodos,
        IRepositorioRemesas remesas, IPermisosUsuario permisos, IReloj reloj)
    {
        _permisos = permisos;
        _remesas = remesas;
        _periodos = periodos;
        _repositorio = repositorio;
        _movimientos = movimientos;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<SaldoDto>> EjecutarAsync(Guid empresaId, Guid partidaId, MovimientoCarteraComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var partida = await _repositorio.ObtenerAsync(empresaId, partidaId, ct).ConfigureAwait(false);
        if (partida is null)
        {
            return Resultado.Fallo<SaldoDto>(Error.NoEncontrado("cartera.no_encontrada", "La partida de cartera no existe."));
        }

        if (_permisos.NoGestiona(partida.Sentido) is { } sinPermiso)
        {
            return Resultado.Fallo<SaldoDto>(sinPermiso);
        }

        if (await _periodos.NoAdmiteMovimientoAsync(empresaId, partida.Sentido, comando.Fecha ?? _reloj.Hoy, ct).ConfigureAwait(false) is { } cerrado)
        {
            return Resultado.Fallo<SaldoDto>(cerrado);
        }

        // Reutiliza el registro de movimientos (control de sobrepago incluido), con el sentido de la partida.
        return await RegistrarCobro.RegistrarAsync(
            empresaId, TipoDocumentoTesoreria.CarteraInicial, partida.Id, partida.Sentido,
            comando.Importe, partida.Importe, comando.Fecha, comando.Metodo, null, comando.CuentaBancariaId, _movimientos, _remesas, _unidad, _reloj, ct).ConfigureAwait(false);
    }
}

/// <summary>Caso de uso: eliminar una partida de cartera inicial (solo si no tiene cobros/pagos registrados).</summary>
public sealed class EliminarPartidaCartera
{
    private readonly IRepositorioCarteraInicial _repositorio;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioRemesas _remesas;
    private readonly IPermisosUsuario _permisos;
    private readonly IUnidadDeTrabajoTesoreria _unidad;

    public EliminarPartidaCartera(IRepositorioCarteraInicial repositorio, IRepositorioMovimientos movimientos, IRepositorioRemesas remesas, IPermisosUsuario permisos, IUnidadDeTrabajoTesoreria unidad)
    {
        _permisos = permisos;
        _remesas = remesas;
        _repositorio = repositorio;
        _movimientos = movimientos;
        _unidad = unidad;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid partidaId, CancellationToken ct = default)
    {
        var partida = await _repositorio.ObtenerAsync(empresaId, partidaId, ct).ConfigureAwait(false);
        if (partida is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("cartera.no_encontrada", "La partida de cartera no existe."));
        }

        if (_permisos.NoGestiona(partida.Sentido) is { } sinPermiso)
        {
            return Resultado.Fallo(sinPermiso);
        }

        if (partida.Origen == OrigenCartera.GastosDevolucion)
        {
            return Resultado.Fallo(Error.Conflicto("cartera.de_devolucion", $"«{partida.Referencia}» procede de una devolución: anula la devolución o regístralo como importe no recuperado."));
        }

        var liquidado = await _movimientos.SumaAsync(TipoDocumentoTesoreria.CarteraInicial, partida.Id, ct).ConfigureAwait(false);
        if (liquidado > 0m)
        {
            return Resultado.Fallo(Error.Conflicto("cartera.con_movimientos", "No se puede eliminar una partida con cobros o pagos registrados."));
        }

        if ((await _remesas.LineasVivasAsync(empresaId, [partida.Id], ct).ConfigureAwait(false)).FirstOrDefault(l => l.PorCargar) is { } remesada)
        {
            return Resultado.Fallo(Error.Conflicto("cartera.en_remesa", $"«{partida.Referencia}» tiene un cobro o un pago en curso con {remesada.Donde}: anúlalo antes de eliminarla."));
        }

        _repositorio.Eliminar(partida);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
