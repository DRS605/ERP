using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Los pagarés, los cheques y las letras: consulta, registro, renovación y anulación.</summary>
public sealed class GestionEfectos
{
    public const int MaximoEnLista = 2000;

    private readonly IRepositorioEfectos _efectos;
    private readonly IRepositorioCuentasBancarias _cuentas;
    private readonly IRepositorioOperaciones _operaciones;
    private readonly IRepositorioCarteraInicial _cartera;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly CoberturaDeEfectos _cobertura;
    private readonly DeshacerRemesas _deshacer;
    private readonly IEntidadesBancarias _entidades;
    private readonly IControlBloqueoDocumentos _periodos;
    private readonly IPermisosUsuario _permisos;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IReloj _reloj;

    public GestionEfectos(IRepositorioEfectos efectos, IRepositorioCuentasBancarias cuentas, IRepositorioOperaciones operaciones, IRepositorioCarteraInicial cartera, IRepositorioMovimientos movimientos,
        CoberturaDeEfectos cobertura, DeshacerRemesas deshacer, IEntidadesBancarias entidades, IControlBloqueoDocumentos periodos, IPermisosUsuario permisos, IUsuariosDeEmpresa usuarios, IUnidadDeTrabajoTesoreria unidad,
        IReloj reloj)
    {
        (_efectos, _cuentas, _operaciones, _cartera, _movimientos, _cobertura, _deshacer) = (efectos, cuentas, operaciones, cartera, movimientos, cobertura, deshacer);
        (_entidades, _periodos, _permisos, _usuarios, _unidad, _reloj) = (entidades, periodos, permisos, usuarios, unidad, reloj);
    }

    internal static readonly Error NoEncontrado = Error.NoEncontrado("efecto.no_encontrado", "El efecto no existe.");

    // ---------------------------------------------------------------------------------- Consultar

    public async Task<EfectosDto> ListarAsync(Guid empresaId, FiltroEfectos filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var nombres = (await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Alias);
        var leidos = await _efectos.ListarAsync(empresaId, filtro, MaximoEnLista + 1, ct).ConfigureAwait(false);
        var filas = leidos.Take(MaximoEnLista).Select(e => EfectoDto.Desde(e, e.CuentaBancariaId is { } cuenta ? nombres.GetValueOrDefault(cuenta) : null, _reloj.Hoy)).ToList();
        return new EfectosDto(filas, filas.Where(f => f.Estado == EstadoEfecto.EnCartera).Sum(f => f.Importe), filas.Where(f => f.DiasVencido > 0).Sum(f => f.Importe), leidos.Count > MaximoEnLista);
    }

    public async Task<Resultado<EfectoDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _efectos.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } efecto ? Resultado.Ok(await FichaAsync(efecto, ct).ConfigureAwait(false)) : Resultado.Fallo<EfectoDto>(NoEncontrado);

    /// <summary>El identificador de su asiento. Null si no lo tiene.</summary>
    public async Task<Guid?> AsientoAsync(Guid empresaId, Guid id, CancellationToken ct = default) => (await _efectos.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false))?.ContableId;

    internal async Task<EfectoDto> FichaAsync(Efecto e, CancellationToken ct)
    {
        var cuentas = await _cuentas.ListarAsync(e.EmpresaId, ct).ConfigureAwait(false);
        var numeros = await _operaciones.NumerosAsync(new[] { e.OperacionId, e.OperacionDevolucionId }.OfType<Guid>().ToList(), ct).ConfigureAwait(false);
        var cuenta = cuentas.FirstOrDefault(c => c.Id == e.CuentaBancariaId);
        var suya = cuenta ?? cuentas.FirstOrDefault(c => c.Predeterminada);
        var condiciones = suya?.Condiciones ?? CondicionesBancarias.Ninguna;
        return EfectoDto.Desde(e, cuenta?.Alias, _reloj.Hoy) with
        {
            Partidas = e.Partidas.OrderBy(p => p.Importe >= 0m).ThenBy(p => p.Referencia, StringComparer.Ordinal).ThenBy(p => p.NumeroVencimiento)
                .Select(p => new PartidaEfectoDto(p.Id, p.TipoDocumento, p.DocumentoId, p.NumeroVencimiento, p.Referencia, p.Descripcion, p.Importe)).ToList(),
            Renueva = e.Renueva, RenovadoPor = e.RenovadoPor,
            Operacion = Operacion(e.OperacionId), OperacionDevolucion = Operacion(e.OperacionDevolucionId), GastosRepercutidos = e.CargoGastosId is not null,
            GastosPropuestos = CalculoLiquidacion.Devolucion(condiciones, e.Importe), IvaComisiones = condiciones.IvaComisiones, EntidadConFicha = suya?.AcreedorId is not null,
        };

        OperacionDeEfecto? Operacion(Guid? id) => id is { } o ? new OperacionDeEfecto(o, numeros.GetValueOrDefault(o)) : null;
    }

    // ---------------------------------------------------------------------------------- Registrar

    public async Task<Resultado<IReadOnlyList<EfectoDto>>> RegistrarAsync(Guid empresaId, RegistrarEfectosComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var fecha = comando.Fecha ?? _reloj.Hoy;
        if ((_permisos.NoGestiona(comando.Sentido) ?? Futura(fecha) ?? await _periodos.NoAdmiteMovimientoAsync(empresaId, comando.Sentido, fecha, ct).ConfigureAwait(false)
                ?? await SinCuentaAsync(empresaId, comando.CuentaBancariaId, ct).ConfigureAwait(false)) is { } no)
        {
            return Fallo(no);
        }

        var pedidos = comando.Vencimientos ?? [];
        await BloquearAsync(pedidos.Select(p => p.DocumentoId), ct).ConfigureAwait(false);
        var cubiertos = await _cobertura.CubrirAsync(empresaId, comando.Sentido, pedidos, fecha, [], ct).ConfigureAwait(false);
        if (cubiertos.EsFallo)
        {
            return Fallo(cubiertos.Error);
        }

        var cuentas = cubiertos.Valor.Select(c => c.CuentaBancariaId).Distinct().ToList();
        var nuevos = await CrearAsync(empresaId, comando.Sentido, cubiertos.Valor, comando.Efectos ?? [], fecha, comando.CuentaBancariaId ?? (cuentas.Count == 1 ? cuentas[0] : null), comando.Notas, [], ct).ConfigureAwait(false);
        if (nuevos.EsFallo)
        {
            return Fallo(nuevos.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await FichasAsync(nuevos.Valor, ct).ConfigureAwait(false));
    }

    /// <summary>Crea los efectos con los que se documentan unos vencimientos y los añade, sin guardar.</summary>
    /// <param name="salvo">Los que dejan de estar en vigor: su número se puede volver a usar.</param>
    private async Task<Resultado<List<Efecto>>> CrearAsync(Guid empresaId, SentidoMovimiento sentido, List<VencimientoCubierto> cubiertos, IReadOnlyList<EfectoNuevo> pedidos, DateOnly fecha, Guid? cuenta, string? notas,
        IReadOnlyCollection<Guid> salvo, CancellationToken ct)
    {
        if (pedidos.Count is 0 or > 60)
        {
            return Mal("efecto.sin_efectos", pedidos.Count == 0 ? "Indica los datos del pagaré, del cheque o de la letra." : "Se pueden registrar hasta 60 efectos a la vez.");
        }

        var total = Redondeo.Dos(cubiertos.Sum(c => c.Partida.Importe));
        var importes = pedidos.Select(p => Redondeo.Dos(p.Importe ?? (pedidos.Count == 1 ? total : 0m))).ToList();
        if (total <= 0m)
        {
            return Mal("efecto.importe_no_valido", "Los abonos seleccionados superan los importes pendientes.");
        }

        if (importes.Any(i => i <= 0m))
        {
            return Mal("efecto.importe_no_valido", "Indica el importe de cada efecto, mayor que cero.");
        }

        if (importes.Sum() != total)
        {
            return Mal("efecto.importe_distinto", $"Los efectos suman {Redondeo.Formatear(importes.Sum())} € y los vencimientos, {Redondeo.Formatear(total)} €.");
        }

        var quien = await _usuarios.ActualAsync(ct).ConfigureAwait(false);
        var directorio = await _entidades.DirectorioAsync(ct).ConfigureAwait(false);
        var reparto = RepartoEfectos.Repartir(cubiertos.Select(c => (c.Partida, c.Vence)), importes);
        var (tercero, registro) = (cubiertos[0], await _efectos.SiguienteRegistroAsync(empresaId, sentido, ct).ConfigureAwait(false));
        var hechos = new List<Efecto>();
        for (var i = 0; i < pedidos.Count; i++)
        {
            var p = pedidos[i];
            var suyas = reparto[i].Select(x => (x.TipoDocumento, x.DocumentoId, x.NumeroVencimiento)).ToHashSet();
            var ultimo = cubiertos.Where(c => suyas.Contains((c.Partida.TipoDocumento, c.Partida.DocumentoId, c.Partida.NumeroVencimiento))).Max(c => c.Vence);
            var vence = p.Vencimiento ?? (p.Clase == ClaseEfecto.Cheque || ultimo < fecha ? fecha : ultimo);
            var entidad = !string.IsNullOrWhiteSpace(p.Entidad) || sentido == SentidoMovimiento.Pago ? p.Entidad : directorio.DeIban(CuentaIban.Normalizar(p.Iban))?.Nombre;
            var efecto = Efecto.Crear(empresaId, sentido, registro + i, tercero.TerceroId, tercero.Tercero, new DatosEfecto(p.Clase, p.Numero, fecha, vence, p.ALaOrden, p.Cruzado, entidad, p.Iban, cuenta, notas), reparto[i], quien,
                _reloj.AhoraUtc);
            if (efecto.EsFallo)
            {
                return Resultado.Fallo<List<Efecto>>(efecto.Error);
            }

            if (hechos.Exists(h => h.Clase == efecto.Valor.Clase && h.Numero == efecto.Valor.Numero) || await RepetidoAsync(efecto.Valor, salvo, ct).ConfigureAwait(false))
            {
                return Resultado.Fallo<List<Efecto>>(Repetido(efecto.Valor));
            }

            hechos.Add(efecto.Valor);
        }

        hechos.ForEach(_efectos.Agregar);
        return Resultado.Ok(hechos);

        static Resultado<List<Efecto>> Mal(string codigo, string mensaje) => Resultado.Fallo<List<Efecto>>(Error.Validacion(codigo, mensaje));
    }

    private async Task<bool> RepetidoAsync(Efecto e, IReadOnlyCollection<Guid> salvo, CancellationToken ct) =>
        await _efectos.RepetidoAsync(e.EmpresaId, e.Sentido, e.Clase, e.Numero, e.TerceroId, e.Tercero, salvo, ct).ConfigureAwait(false);

    private static Error Repetido(Efecto e) => Error.Conflicto("efecto.repetido", $"{e.Nombre} de {e.Tercero} ya está registrado.");

    public Task<Resultado<EfectoDto>> ModificarAsync(Guid empresaId, Guid id, ModificarEfectoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        return CambiarAsync(empresaId, id, async e =>
        {
            var datos = new DatosEfecto(e.Clase, comando.Numero, comando.Fecha, comando.Vencimiento, comando.ALaOrden, comando.Cruzado, comando.Entidad, comando.Iban, comando.CuentaBancariaId, comando.Notas);
            if (e.Estado == EstadoEfecto.EnCartera && comando.Fecha != e.Fecha
                && (Futura(comando.Fecha) ?? await PeriodoAsync(e, e.Fecha, ct).ConfigureAwait(false) ?? await PeriodoAsync(e, comando.Fecha, ct).ConfigureAwait(false)) is { } cerrado)
            {
                return cerrado;
            }

            if (comando.CuentaBancariaId != e.CuentaBancariaId && await SinCuentaAsync(empresaId, comando.CuentaBancariaId, ct).ConfigureAwait(false) is { } sinCuenta)
            {
                return sinCuenta;
            }

            var hecho = e.Modificar(datos);
            return hecho.EsFallo ? hecho.Error : e.Vivo && await RepetidoAsync(e, [e.Id], ct).ConfigureAwait(false) ? Repetido(e) : null;
        }, ct);
    }

    /// <summary>Anota cuándo se entregó al proveedor un efecto emitido.</summary>
    public Task<Resultado<EfectoDto>> EntregarAsync(Guid empresaId, Guid id, EntregarEfectoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        return CambiarAsync(empresaId, id, e =>
        {
            var hecho = e.Entregar(comando.Quitar ? null : _reloj.NoFutura(comando.Fecha));
            return Task.FromResult(hecho.EsFallo ? hecho.Error : null);
        }, ct);
    }

    /// <summary>Lo anula: sus vencimientos vuelven a estar pendientes de cobrar o de pagar por otro medio.</summary>
    public Task<Resultado<EfectoDto>> AnularAsync(Guid empresaId, Guid id, AnularEfectoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        return CambiarAsync(empresaId, id, async e =>
        {
            if (await PeriodoAsync(e, e.FechaContable, ct).ConfigureAwait(false) is { } cerrado)
            {
                return cerrado;
            }

            var hecho = e.Anular(comando.Motivo, _reloj.AhoraUtc);
            if (hecho.EsFallo)
            {
                return hecho.Error;
            }

            await QuitarInteresesAsync(e, ct).ConfigureAwait(false);
            return null;
        }, ct);
    }

    /// <summary>Los intereses de una renovación que se anula no se deben, si no los documenta otro efecto ni se han cobrado.</summary>
    private async Task QuitarInteresesAsync(Efecto efecto, CancellationToken ct)
    {
        foreach (var p in efecto.Partidas.Where(p => p.TipoDocumento == TipoDocumentoTesoreria.CarteraInicial))
        {
            if (await _cartera.ObtenerAsync(efecto.EmpresaId, p.DocumentoId, ct).ConfigureAwait(false) is { Origen: OrigenCartera.Intereses } intereses
                && await _movimientos.SumaAsync(p.TipoDocumento, p.DocumentoId, ct).ConfigureAwait(false) == 0m
                && !await _cobertura.OcupadoAsync(efecto.EmpresaId, p.DocumentoId, efecto.Id, ct).ConfigureAwait(false))
            {
                _cartera.Eliminar(intereses);
            }
        }
    }

    /// <summary>Vuelve a la cartera un efecto devuelto cuya devolución no llegó a pasar por la cuenta.</summary>
    public Task<Resultado<EfectoDto>> RestituirAsync(Guid empresaId, Guid id, CancellationToken ct = default) => CambiarAsync(empresaId, id, async e =>
    {
        var cargo = e.CargoGastosId;
        var hecho = e.Restituir(_reloj.Hoy);
        return hecho.EsFallo ? hecho.Error
            : await _cobertura.NoVuelveAsync(e, ct).ConfigureAwait(false) ?? (cargo is { } suyo ? await _deshacer.QuitarCargoAsync(empresaId, suyo, ct).ConfigureAwait(false) : null);
    }, ct);

    // ------------------------------------------------------------------------------------ Renovar

    /// <summary>Sustituye unos efectos por otros con vencimientos nuevos. Los intereses del aplazamiento se añaden a la deuda.</summary>
    public async Task<Resultado<IReadOnlyList<EfectoDto>>> RenovarAsync(Guid empresaId, RenovarEfectosComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var ids = (comando.Efectos ?? []).Distinct().Order().ToList();
        if (ids.Count == 0)
        {
            return Fallo(Error.Validacion("efecto.sin_efectos", "Selecciona los efectos que se renuevan."));
        }

        var leidos = await _efectos.LeerBloqueadosAsync(_unidad, empresaId, ids, ct).ConfigureAwait(false);
        if (leidos.EsFallo)
        {
            return Fallo(leidos.Error);
        }

        var viejos = leidos.Valor;
        var (primero, fecha, intereses) = (viejos[0], comando.Fecha ?? _reloj.Hoy, Redondeo.Dos(comando.Intereses));
        if (viejos.Any(e => e.Sentido != primero.Sentido || e.TerceroId != primero.TerceroId || (e.TerceroId is null && e.Tercero != primero.Tercero)))
        {
            return Fallo(Error.Validacion("efecto.varios_terceros", "Los efectos que se renuevan juntos deben ser del mismo cliente o proveedor."));
        }

        if ((_permisos.NoGestiona(primero.Sentido) ?? viejos.Select(e => e.NoSeRenueva()).FirstOrDefault(e => e is not null) ?? Futura(fecha)
                ?? (intereses < 0m ? Error.Validacion("efecto.intereses_no_validos", "Los intereses no pueden ser negativos.") : null)
                ?? await _periodos.NoAdmiteMovimientoAsync(empresaId, primero.Sentido, fecha, ct).ConfigureAwait(false)) is { } no)
        {
            return Fallo(no);
        }

        var vencimientos = viejos.SelectMany(e => e.Partidas).GroupBy(p => (p.TipoDocumento, p.DocumentoId, p.NumeroVencimiento))
            .Select(g => new VencimientoDeEfecto(g.Key.TipoDocumento, g.Key.DocumentoId, g.Key.NumeroVencimiento, g.Sum(p => p.Importe))).Where(v => v.Importe != 0m).ToList();
        await BloquearAsync(vencimientos.Select(v => v.DocumentoId), ct).ConfigureAwait(false);
        var cubiertos = await _cobertura.CubrirAsync(empresaId, primero.Sentido, vencimientos, fecha, ids, ct).ConfigureAwait(false);
        if (cubiertos.EsFallo)
        {
            return Fallo(cubiertos.Error);
        }

        if (intereses > 0m)
        {
            var cargo = PartidaCarteraInicial.DeIntereses(empresaId, primero.Sentido, primero.TerceroId, primero.Tercero, string.Join(", ", viejos.Select(e => e.Numero)), intereses, fecha, _reloj);
            if (cargo.EsFallo)
            {
                return Fallo(cargo.Error);
            }

            _cartera.Agregar(cargo.Valor);
            cubiertos.Valor.Add(new VencimientoCubierto(new DatosPartidaEfecto(TipoDocumentoTesoreria.CarteraInicial, cargo.Valor.Id, 1, 1, cargo.Valor.Referencia!, intereses), DateOnly.MaxValue, primero.TerceroId, primero.Tercero, null));
        }

        var nuevos = await CrearAsync(empresaId, primero.Sentido, cubiertos.Valor, comando.Nuevos ?? [], fecha, primero.CuentaBancariaId, comando.Notas, ids, ct).ConfigureAwait(false);
        if (nuevos.EsFallo)
        {
            return Fallo(nuevos.Error);
        }

        var (antes, despues) = (viejos.Select(e => e.Resumen()).ToList(), nuevos.Valor.ConvertAll(e => e.Resumen()));
        foreach (var viejo in viejos)
        {
            viejo.Renovar(fecha, despues);
        }

        nuevos.Valor.ForEach(e => e.Sustituye(antes));
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await FichasAsync(nuevos.Valor, ct).ConfigureAwait(false));
    }

    // --------------------------------------------------------------------------------------- Común

    private async Task<Resultado<EfectoDto>> CambiarAsync(Guid empresaId, Guid id, Func<Efecto, Task<Error?>> cambio, CancellationToken ct)
    {
        var leido = await _efectos.LeerBloqueadosAsync(_unidad, empresaId, [id], ct).ConfigureAwait(false);
        if (leido.EsFallo)
        {
            return Resultado.Fallo<EfectoDto>(leido.Error);
        }

        var efecto = leido.Valor[0];
        if ((_permisos.NoGestiona(efecto.Sentido) ?? await cambio(efecto).ConfigureAwait(false)) is { } error)
        {
            return Resultado.Fallo<EfectoDto>(error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await FichaAsync(efecto, ct).ConfigureAwait(false));
    }

    internal async Task<IReadOnlyList<EfectoDto>> FichasAsync(IEnumerable<Efecto> efectos, CancellationToken ct)
    {
        var fichas = new List<EfectoDto>();
        foreach (var e in efectos)
        {
            fichas.Add(await FichaAsync(e, ct).ConfigureAwait(false));
        }

        return fichas;
    }

    private async Task BloquearAsync(IEnumerable<Guid> documentos, CancellationToken ct)
    {
        foreach (var id in documentos.Distinct().Order())
        {
            await _unidad.BloquearAsync(Turnos.De("saldo", id), ct).ConfigureAwait(false);
        }
    }

    private async Task<Error?> SinCuentaAsync(Guid empresaId, Guid? cuentaId, CancellationToken ct) => cuentaId is not { } id ? null
        : (await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false)).FirstOrDefault(c => c.Id == id) is not { } cuenta ? GestionCuentasBancarias.NoEncontrada
        : cuenta.Activa ? null : Error.Conflicto("operacion.cuenta_de_baja", $"La cuenta «{cuenta.Alias}» está de baja.");

    private Task<Error?> PeriodoAsync(Efecto e, DateOnly fecha, CancellationToken ct) => _periodos.NoAdmiteMovimientoAsync(e.EmpresaId, e.Sentido, fecha, ct);

    private Error? Futura(DateOnly fecha) => fecha > _reloj.Hoy ? FechaFutura : null;

    internal static readonly Error FechaFutura = Error.Validacion("efecto.fecha_futura", "La fecha no puede ser posterior a hoy.");

    private static Resultado<IReadOnlyList<EfectoDto>> Fallo(Error error) => Resultado.Fallo<IReadOnlyList<EfectoDto>>(error);
}

internal static class LecturaDeEfectos
{
    /// <summary>Los lee para cambiarlos después de esperar a quien los esté cambiando, siempre en el mismo orden.</summary>
    public static async Task<Resultado<List<Efecto>>> LeerBloqueadosAsync(this IRepositorioEfectos efectos, IUnidadDeTrabajoTesoreria unidad, Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        foreach (var id in ids.Order())
        {
            await unidad.BloquearAsync(Turnos.De("efecto", id), ct).ConfigureAwait(false);
        }

        var leidos = (await efectos.VariosAsync(empresaId, ids, ct).ConfigureAwait(false)).OrderBy(e => e.Vencimiento).ThenBy(e => e.Registro).ToList();
        return leidos.Count == ids.Count ? Resultado.Ok(leidos) : Resultado.Fallo<List<Efecto>>(GestionEfectos.NoEncontrado);
    }
}
