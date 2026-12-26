using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Lo que se busca en la lista de cobros, pagos y movimientos.</summary>
/// <param name="CuentaBancariaId">Los que han entrado o salido por ella.</param>
/// <param name="Texto">Parte del número, de la referencia, del cliente o proveedor o del número de uno de sus documentos.</param>
public sealed record FiltroOperaciones(TipoOperacion? Tipo = null, DateOnly? Desde = null, DateOnly? Hasta = null, Guid? CuentaBancariaId = null, Guid? CajaId = null, Guid? TerceroId = null, string? Texto = null,
    EstadoOperacion? Estado = null, OrigenOperacion? Origen = null);

public interface IRepositorioOperaciones
{
    void Agregar(OperacionTesoreria operacion);

    Task<OperacionTesoreria?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>Las de unos cobros o pagos, para cambiarlas.</summary>
    Task<IReadOnlyList<OperacionTesoreria>> PorIdAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    Task<int> SiguienteNumeroAsync(TipoOperacion tipo, Guid empresaId, NumeracionSerie serie, CancellationToken ct = default);

    /// <summary>Los cobros o pagos de documentos que forman una operación.</summary>
    Task<IReadOnlyList<Movimiento>> MovimientosAsync(Guid operacionId, CancellationToken ct = default);

    /// <summary>Las que se han hecho en un turno de una caja, o las que han entrado en él desde otra.</summary>
    Task<IReadOnlyList<OperacionTesoreria>> DeTurnoAsync(Guid turnoId, CancellationToken ct = default);

    /// <summary>La lista, las más recientes primero.</summary>
    Task<IReadOnlyList<OperacionTesoreria>> ListarAsync(Guid empresaId, FiltroOperaciones filtro, int maximo, CancellationToken ct = default);

    /// <summary>El número de cada una.</summary>
    Task<IReadOnlyDictionary<Guid, string>> NumerosAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>Lo que ha entrado menos lo que ha salido por cada cuenta desde el día siguiente al de su saldo inicial.</summary>
    /// <param name="antesDe">Solo lo anterior a ese día. Null = todo.</param>
    Task<IReadOnlyDictionary<Guid, decimal>> VariacionPorCuentaAsync(Guid empresaId, DateOnly? antesDe = null, CancellationToken ct = default);

    /// <summary>Las de una cuenta en un periodo, por fecha y orden de registro.</summary>
    Task<IReadOnlyList<OperacionTesoreria>> DeCuentaAsync(Guid empresaId, Guid cuentaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default);
}

/// <summary>
/// Da número, cuenta y asiento a los cobros y los pagos de un documento que registra cualquier parte del programa: cada uno es una operación. Los de una remesa y los de varios documentos a la vez los
/// registra quien los hace, ya en la suya.
/// </summary>
public sealed class OperacionesAutomaticas
{
    private readonly IRepositorioOperaciones _operaciones;
    private readonly LectorDocumentos _documentos;
    private readonly IRepositorioCuentasBancarias _cuentas;
    private readonly IRepositorioCajas _cajas;
    private readonly IResolverSerie _series;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IReloj _reloj;

    public OperacionesAutomaticas(IRepositorioOperaciones operaciones, LectorDocumentos documentos, IRepositorioCuentasBancarias cuentas, IRepositorioCajas cajas, IResolverSerie series, IUsuariosDeEmpresa usuarios,
        IReloj reloj) =>
        (_operaciones, _documentos, _cuentas, _cajas, _series, _usuarios, _reloj) = (operaciones, documentos, cuentas, cajas, series, usuarios, reloj);

    /// <summary>Registra la operación de cada movimiento nuevo.</summary>
    public async Task RegistrarAsync(IReadOnlyList<Movimiento> nuevos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(nuevos);
        var quien = await _usuarios.ActualAsync(ct).ConfigureAwait(false);
        var leidos = new Dictionary<Guid, DocumentoDeTesoreria?>();
        foreach (var m in nuevos)
        {
            if (!leidos.TryGetValue(m.DocumentoId, out var documento))
            {
                leidos[m.DocumentoId] = documento = await _documentos.LeerAsync(m.EmpresaId, m.TipoDocumento, m.DocumentoId, ct).ConfigureAwait(false);
            }

            documento ??= new DocumentoDeTesoreria(m.TipoDocumento, m.DocumentoId, string.Empty, m.Sentido, null, null, DivisasConocidas.Euro, m.Importe, null, []);
            var tipo = m.Sentido == SentidoMovimiento.Pago ? TipoOperacion.Pago : TipoOperacion.Cobro;
            var lugar = await LugarAsync(m.EmpresaId, m.CuentaPedida ?? documento.CuentaBancariaId, m.TurnoCajaId, m.Metodo, ct).ConfigureAwait(false);
            var operacion = OperacionTesoreria.DeDocumentos(m.EmpresaId, tipo, m.Fecha, lugar, [documento.Partida(m)], [], new DatosOperacion(m.Metodo),
                m.TurnoCajaId is null ? OrigenOperacion.Manual : OrigenOperacion.Mostrador, null, quien, _reloj.AhoraUtc);
            if (operacion.EsFallo)
            {
                throw new InvalidOperationException(operacion.Error.Mensaje);
            }

            await NumerarAsync(operacion.Valor, null, ct).ConfigureAwait(false);
            _operaciones.Agregar(operacion.Valor);
            m.EnOperacion(operacion.Valor.Id);
        }
    }

    /// <summary>Quita de sus operaciones los movimientos que se borran: el cobro deshecho o el adeudo devuelto.</summary>
    public async Task QuitarAsync(IReadOnlyList<Movimiento> quitados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(quitados);
        var suyas = (await _operaciones.PorIdAsync(quitados.Select(m => m.OperacionId).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false)).ToDictionary(o => o.Id);
        var quien = await _usuarios.ActualAsync(ct).ConfigureAwait(false);
        foreach (var m in quitados)
        {
            if (m.OperacionId is { } id && suyas.TryGetValue(id, out var operacion))
            {
                operacion.Quitar(m.DocumentoId, m.NumeroVencimiento, m.Importe,
                    operacion.Origen == OrigenOperacion.Remesa ? "Adeudos devueltos" : operacion.Origen == OrigenOperacion.RemesaPago ? "Pagos rechazados" : m.Sentido == SentidoMovimiento.Pago ? "Pago deshecho" : "Cobro deshecho", quien, _reloj.AhoraUtc);
            }
        }
    }

    /// <summary>Le da el número que le toca.</summary>
    /// <param name="serie">La que se ha elegido. Null = la de la empresa.</param>
    internal async Task<Nucleo.Resultados.Error?> NumerarAsync(OperacionTesoreria operacion, string? serie, CancellationToken ct)
    {
        var tipo = DocumentoDe(operacion.Tipo);
        var suya = await _series.ParaAsync(operacion.EmpresaId, tipo, operacion.Fecha.Year, serie, ct: ct).ConfigureAwait(false);
        if (suya.EsFallo && serie is not null)
        {
            return suya.Error;
        }

        // Sin serie utilizable, el dinero que ya se ha movido se registra igual, con la de siempre.
        var numeracion = suya.EsCorrecto ? suya.Valor : new NumeracionSerie(DocumentosDeSerie.PrefijoDe(tipo), operacion.Fecha.Year);
        var numero = await _operaciones.SiguienteNumeroAsync(operacion.Tipo, operacion.EmpresaId, numeracion, ct).ConfigureAwait(false);
        operacion.Numerar(numeracion.Prefijo, numeracion.Ejercicio, numero, DocumentosDeSerie.De(tipo).Numero(numeracion.Prefijo, numeracion.Ejercicio, numero));
        return null;
    }

    /// <summary>El tipo de documento con el que se numeran y se cierran las de cada clase.</summary>
    internal static TipoDocumento DocumentoDe(TipoOperacion tipo) => tipo switch
    {
        TipoOperacion.Cobro => TipoDocumento.Cobro,
        TipoOperacion.Pago => TipoDocumento.Pago,
        _ => TipoDocumento.MovimientoTesoreria,
    };

    /// <summary>Por dónde pasa el dinero: el efectivo, por la caja; lo demás, por el banco que se diga, el del documento o el predeterminado.</summary>
    /// <param name="cuenta">La pedida o la del documento.</param>
    internal async Task<LugarDelDinero> LugarAsync(Guid empresaId, Guid? cuenta, Guid? turnoId, string? medio, CancellationToken ct)
    {
        if (RegistrarCobro.EnMetalico(medio, turnoId))
        {
            return turnoId is { } turno && await _cajas.CajaDelTurnoAsync(empresaId, turno, ct).ConfigureAwait(false) is { } caja ? new LugarDelDinero(null, caja, turno) : new LugarDelDinero();
        }

        var activas = (await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false)).Where(c => c.Activa).ToList();
        var suya = activas.Find(c => c.Id == cuenta) ?? activas.Find(c => c.Predeterminada) ?? (activas.Count == 1 ? activas[0] : null);
        return new LugarDelDinero(suya?.Id, null, turnoId);
    }
}
