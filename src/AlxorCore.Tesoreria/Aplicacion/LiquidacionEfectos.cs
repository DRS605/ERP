using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>El cobro de los efectos recibidos, el cargo de los emitidos y sus devoluciones. Cada uno tiene su propia operación en la cuenta.</summary>
public sealed class LiquidacionEfectos
{
    private readonly IRepositorioEfectos _efectos;
    private readonly GestionEfectos _gestion;
    private readonly OperacionesDeRemesa _banco;
    private readonly OperacionesAutomaticas _automaticas;
    private readonly IRepositorioOperaciones _operaciones;
    private readonly IRepositorioCarteraInicial _cartera;
    private readonly FacturasDeEntidad _facturas;
    private readonly IControlBloqueoDocumentos _periodos;
    private readonly IPermisosUsuario _permisos;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IReloj _reloj;

    public LiquidacionEfectos(IRepositorioEfectos efectos, GestionEfectos gestion, OperacionesDeRemesa banco, OperacionesAutomaticas automaticas, IRepositorioOperaciones operaciones, IRepositorioCarteraInicial cartera,
        FacturasDeEntidad facturas, IControlBloqueoDocumentos periodos, IPermisosUsuario permisos, IUnidadDeTrabajoTesoreria unidad, IReloj reloj)
    {
        (_efectos, _gestion, _banco, _automaticas, _operaciones, _cartera, _facturas) = (efectos, gestion, banco, automaticas, operaciones, cartera, facturas);
        (_periodos, _permisos, _unidad, _reloj) = (periodos, permisos, unidad, reloj);
    }

    // ------------------------------------------------------------------------------------- Cobrar

    /// <summary>Registra el cobro de unos efectos recibidos o el cargo de unos emitidos: sus vencimientos quedan saldados.</summary>
    public async Task<Resultado<IReadOnlyList<EfectoDto>>> LiquidarAsync(Guid empresaId, LiquidarEfectosComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var leidos = await LeerAsync(empresaId, comando.Efectos ?? [], ct).ConfigureAwait(false);
        if (leidos.EsFallo)
        {
            return Fallo(leidos.Error);
        }

        var efectos = leidos.Valor;
        var (sentido, gastos) = (efectos[0].Sentido, comando.Gastos ?? new GastosDelBanco());
        foreach (var e in efectos)
        {
            var fecha = FechaDe(e, comando.Fecha);
            if ((e.NoSeLiquida() ?? Futura(fecha)
                    ?? (fecha < e.Fecha ? Error.Validacion("efecto.fecha_no_valida", string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{e.Nombre} es del {e.Fecha:dd/MM/yyyy}: no se puede liquidar antes.")) : null)
                    ?? await _periodos.NoAdmiteMovimientoAsync(empresaId, sentido, fecha, ct).ConfigureAwait(false)) is { } no)
            {
                return Fallo(no);
            }
        }

        await _banco.BloquearSaldosAsync(efectos.SelectMany(e => e.Partidas).Select(p => p.DocumentoId), ct).ConfigureAwait(false);
        if (await NoSeCobranAsync(empresaId, efectos, ct).ConfigureAwait(false) is { } imposible)
        {
            return Fallo(imposible);
        }

        var lugares = new Dictionary<Guid, LugarDelDinero>();
        foreach (var e in efectos)
        {
            lugares[e.Id] = await _automaticas.LugarAsync(empresaId, comando.CuentaBancariaId ?? e.CuentaBancariaId, null, null, ct).ConfigureAwait(false);
        }

        var factura = await _facturas.PrepararAsync(empresaId, lugares[efectos[0].Id].CuentaBancariaId, gastos, ct).ConfigureAwait(false);
        if (factura.EsFallo)
        {
            return Fallo(factura.Error);
        }

        var comision = factura.Valor is null ? gastos.Comisiones : 0m;
        foreach (var e in efectos)
        {
            var movimientos = new Dictionary<Guid, Guid>();
            var operacion = await _banco.DeVencimientosAsync(RemesaDeOrigen.De(e), e.Partidas.Select(p => VencimientoDeRemesa.De(e, p, devuelto: false)), FechaDe(e, comando.Fecha), e.Nombre, lugares[e.Id], movimientos,
                OperacionesDeRemesa.Conceptos((ConceptoOperacion.ComisionBancaria, comision)), ct).ConfigureAwait(false);
            if (operacion.EsFallo)
            {
                return Fallo(operacion.Error);
            }

            if (e.Liquidar(FechaDe(e, comando.Fecha), operacion.Valor.Id, movimientos) is { EsFallo: true } no)
            {
                return Fallo(no.Error);
            }

            comision = 0m;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await FacturarAsync(factura.Valor, FechaDe(efectos[0], comando.Fecha), sentido == SentidoMovimiento.Pago ? "Comisiones por el cargo de efectos" : "Comisiones por el cobro de efectos", ct).ConfigureAwait(false);
        return Resultado.Ok(await _gestion.FichasAsync(efectos, ct).ConfigureAwait(false));
    }

    private DateOnly FechaDe(Efecto e, DateOnly? pedida) => pedida ?? (e.Vencimiento < _reloj.Hoy ? e.Vencimiento : _reloj.Hoy);

    /// <summary>Lo que documentan tiene que seguir pendiente.</summary>
    private async Task<Error?> NoSeCobranAsync(Guid empresaId, List<Efecto> efectos, CancellationToken ct)
    {
        foreach (var grupo in efectos.SelectMany(e => e.Partidas.Select(p => (Efecto: e, Partida: p))).GroupBy(x => (x.Partida.TipoDocumento, x.Partida.DocumentoId)))
        {
            var (primera, importe) = (grupo.First(), Redondeo.Dos(grupo.Sum(x => x.Partida.Importe)));
            var pendiente = await _banco.PendienteAsync(empresaId, grupo.Key.TipoDocumento, grupo.Key.DocumentoId, ct).ConfigureAwait(false) ?? 0m;
            if (importe < 0m ? pendiente > importe : pendiente < importe)
            {
                return Error.Conflicto("efecto.cobro_imposible",
                    $"{primera.Partida.Referencia} tiene {Redondeo.Formatear(pendiente)} € pendientes y {primera.Efecto.ConArticulo} documenta {Redondeo.Formatear(importe)} €. Comprueba si se saldó por otro medio.");
            }
        }

        return null;
    }

    // ----------------------------------------------------------------------------------- Devolver

    /// <summary>
    /// Registra los que devuelve el banco: sus vencimientos vuelven a estar pendientes. Los que ya se habían cobrado o cargado se deshacen con una operación del día de la devolución.
    /// </summary>
    public async Task<Resultado<IReadOnlyList<EfectoDto>>> DevolverAsync(Guid empresaId, DevolverEfectosComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var pedidos = (comando.Efectos ?? []).DistinctBy(e => e.Id).ToDictionary(e => e.Id);
        var leidos = await LeerAsync(empresaId, pedidos.Keys, ct).ConfigureAwait(false);
        if (leidos.EsFallo)
        {
            return Fallo(leidos.Error);
        }

        var efectos = leidos.Valor;
        var (sentido, fecha) = (efectos[0].Sentido, comando.Fecha ?? _reloj.Hoy);
        if (efectos.Select(e => e.NoSeDevuelve() ?? (fecha < (e.FechaLiquidacion ?? e.Fecha) ? Antes(e) : null)).FirstOrDefault(e => e is not null) is { } imposible)
        {
            return Fallo(imposible);
        }

        if ((Futura(fecha) ?? (pedidos.Values.Any(p => p.Gastos < 0m) ? Error.Validacion("efecto.gastos_no_validos", "Los gastos de devolución no pueden ser negativos.") : null)
                ?? (efectos.Exists(e => e.Estado == EstadoEfecto.Liquidado) ? await _periodos.NoAdmiteMovimientoAsync(empresaId, sentido, fecha, ct).ConfigureAwait(false) : null)) is { } no)
        {
            return Fallo(no);
        }

        await _banco.BloquearSaldosAsync(efectos.SelectMany(e => e.Partidas).Select(p => p.DocumentoId), ct).ConfigureAwait(false);
        var lugares = new Dictionary<Guid, LugarDelDinero>();
        foreach (var e in efectos)
        {
            // La devolución va a la cuenta en la que se cobró.
            var suya = e.OperacionId is { } cobro ? (await _operaciones.ObtenerAsync(empresaId, cobro, ct).ConfigureAwait(false))?.CuentaBancariaId : null;
            lugares[e.Id] = await _automaticas.LugarAsync(empresaId, suya ?? e.CuentaBancariaId, null, null, ct).ConfigureAwait(false);
        }

        var gastos = new GastosDelBanco(Redondeo.Dos(pedidos.Values.Sum(p => p.Gastos) - comando.Iva), comando.Iva, comando.NumeroFactura);
        var factura = await _facturas.PrepararAsync(empresaId, lugares[efectos[0].Id].CuentaBancariaId, gastos, ct).ConfigureAwait(false);
        if (factura.EsFallo)
        {
            return Fallo(factura.Error);
        }

        foreach (var e in efectos)
        {
            var suyo = pedidos[e.Id];
            var conceptos = OperacionesDeRemesa.Conceptos((ConceptoOperacion.ComisionBancaria, factura.Valor is null ? suyo.Gastos : 0m));
            var movimientos = new Dictionary<Guid, Guid>();
            Guid? operacionId = null;
            if (e.Estado == EstadoEfecto.Liquidado)
            {
                var metodo = $"Devolución {char.ToLowerInvariant(e.Nombre[0])}{e.Nombre[1..]}";
                var operacion = await _banco.DeVencimientosAsync(RemesaDeOrigen.De(e), e.Partidas.Select(p => VencimientoDeRemesa.De(e, p, devuelto: true)), fecha,
                    metodo.Length <= Movimiento.LongitudMaximaMetodo ? metodo : metodo[..Movimiento.LongitudMaximaMetodo], lugares[e.Id], movimientos, conceptos, ct).ConfigureAwait(false);
                if (operacion.EsFallo)
                {
                    return Fallo(operacion.Error);
                }

                operacionId = operacion.Valor.Id;
            }
            else if (conceptos.Count > 0)
            {
                // Si no se había cobrado, solo mueve dinero lo que cobra el banco por devolverlo.
                if (await _periodos.NoAdmiteAsync(empresaId, TipoDocumento.MovimientoTesoreria, fecha, "movimiento", ct).ConfigureAwait(false) is { } cerrado)
                {
                    return Fallo(cerrado);
                }

                var operacion = await _banco.DirectaAsync(RemesaDeOrigen.De(e), fecha, lugares[e.Id], "Devolución", conceptos, ct).ConfigureAwait(false);
                if (operacion.EsFallo)
                {
                    return Fallo(operacion.Error);
                }

                operacionId = operacion.Valor.Id;
            }

            Guid? cargo = null;
            if (comando.Repercutir && sentido == SentidoMovimiento.Cobro && suyo.Gastos > 0m)
            {
                var partida = PartidaCarteraInicial.DeGastos(empresaId, e.TerceroId, e.Tercero, char.ToLowerInvariant(e.Nombre[0]) + e.Nombre[1..], Redondeo.Dos(suyo.Gastos), fecha, _reloj);
                if (partida.EsFallo)
                {
                    return Fallo(partida.Error);
                }

                _cartera.Agregar(partida.Valor);
                cargo = partida.Valor.Id;
            }

            if (e.Devolver(fecha, suyo.Motivo, suyo.Gastos, operacionId, movimientos, cargo) is { EsFallo: true } mal)
            {
                return Fallo(mal.Error);
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await FacturarAsync(factura.Valor, fecha, "Gastos por la devolución de efectos", ct).ConfigureAwait(false);
        return Resultado.Ok(await _gestion.FichasAsync(efectos, ct).ConfigureAwait(false));

        static Error Antes(Efecto e) => Error.Validacion("efecto.devolucion_antes_del_cobro",
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"La devolución de {e.ConArticulo} no puede ser anterior al {e.FechaLiquidacion ?? e.Fecha:dd/MM/yyyy}."));
    }

    // --------------------------------------------------------------------------------------- Común

    /// <summary>Los lee, bloqueados, si son del mismo tipo y el usuario los puede gestionar.</summary>
    private async Task<Resultado<List<Efecto>>> LeerAsync(Guid empresaId, IEnumerable<Guid> pedidos, CancellationToken ct)
    {
        var ids = pedidos.Distinct().ToList();
        if (ids.Count == 0)
        {
            return Resultado.Fallo<List<Efecto>>(Error.Validacion("efecto.sin_efectos", "Selecciona al menos un efecto."));
        }

        var leidos = await _efectos.LeerBloqueadosAsync(_unidad, empresaId, ids, ct).ConfigureAwait(false);
        return leidos.EsFallo ? leidos : leidos.Valor.Select(e => e.Sentido).Distinct().Count() > 1
            ? Resultado.Fallo<List<Efecto>>(Error.Validacion("efecto.varios_sentidos", "Los efectos recibidos y los emitidos se registran por separado."))
            : _permisos.NoGestiona(leidos.Valor[0].Sentido) is { } sinPermiso ? Resultado.Fallo<List<Efecto>>(sinPermiso) : leidos;
    }

    private async Task FacturarAsync(FacturaPreparada? factura, DateOnly fecha, string concepto, CancellationToken ct)
    {
        if (factura is not null)
        {
            await _facturas.RegistrarAsync(factura, fecha, concepto, ct).ConfigureAwait(false);
        }
    }

    private Error? Futura(DateOnly fecha) => fecha > _reloj.Hoy ? GestionEfectos.FechaFutura : null;

    private static Resultado<IReadOnlyList<EfectoDto>> Fallo(Error error) => Resultado.Fallo<IReadOnlyList<EfectoDto>>(error);
}
