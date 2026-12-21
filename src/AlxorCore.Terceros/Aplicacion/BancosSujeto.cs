using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

// ---- DTOs ----

/// <summary>
/// Una cuenta bancaria de un sujeto. Si no tiene banco o BIC escritos se muestran los de la lista de
/// entidades; <see cref="IbanValido"/> false señala una cuenta antigua que hay que corregir.
/// </summary>
public sealed record CuentaBancariaSujetoDto(
    Guid Id,
    Guid SujetoId,
    string Iban,
    string IbanFormateado,
    string? Bic,
    string? Entidad,
    string? Titular,
    bool PredeterminadaCobros,
    bool PredeterminadaPagos,
    bool Activa,
    string? Notas,
    bool EsSepa,
    bool IbanValido = true)
{
    public static CuentaBancariaSujetoDto Desde(CuentaBancariaSujeto c) => Desde(c, null);

    /// <summary>La cuenta con el banco y el BIC guardados o, si no los tiene, los de su entidad en el directorio.</summary>
    public static CuentaBancariaSujetoDto Desde(CuentaBancariaSujeto c, IDirectorioEntidadesBancarias? directorio)
    {
        ArgumentNullException.ThrowIfNull(c);
        var conocida = (directorio ?? EntidadesBancarias.Estandar).DeIban(c.Iban);
        return new(c.Id, c.SujetoId, c.Iban, c.IbanFormateado, c.Bic ?? conocida?.Bic, c.Entidad ?? conocida?.Nombre, c.Titular,
            c.PredeterminadaCobros, c.PredeterminadaPagos, c.Activa, c.Notas, c.EsSepa, CuentaIban.EsValido(c.Iban));
    }
}

/// <summary>Las cuentas de un sujeto y las fichas que las comparten (pestaña Bancos).</summary>
public sealed record BancosSujetoDto(Guid SujetoId, IReadOnlyList<CuentaBancariaSujetoDto> Cuentas, IReadOnlyList<RolSujetoDto> Fichas);

/// <summary>La cuenta predeterminada de un sujeto para un uso (la que se usa al cobrarle o pagarle).</summary>
public sealed record CuentaPredeterminadaDto(Guid SujetoId, Guid CuentaId, string Iban, string? Bic, string? Entidad, string? Titular);

/// <summary>Resultado de comprobar un IBAN escrito en pantalla: si vale, su forma impresa, el banco y el BIC.</summary>
public sealed record ComprobacionIbanDto(bool Valido, string? Iban, string? Formateado, string? Pais, bool EsSepa, string? Entidad, string? Bic, string? Error)
{
    public static ComprobacionIbanDto Comprobar(string? valor, IDirectorioEntidadesBancarias? directorio = null)
    {
        var r = CuentaIban.Exigir(valor);
        if (r.EsFallo)
        {
            return new ComprobacionIbanDto(false, CuentaIban.Normalizar(valor), null, CuentaIban.Pais(valor), false, null, null, r.Error.Mensaje);
        }

        var entidad = (directorio ?? EntidadesBancarias.Estandar).DeIban(r.Valor);
        return new ComprobacionIbanDto(true, r.Valor, CuentaIban.Formatear(r.Valor), CuentaIban.Pais(r.Valor), CuentaIban.EsSepa(r.Valor),
            entidad?.Nombre, entidad?.Bic, null);
    }
}

// ---- Datos de entrada ----

/// <summary>
/// Datos de una cuenta bancaria. <see cref="Id"/> solo cuenta al guardar el bloque completo: identifica la
/// que se modifica (sin él, se busca una del sujeto con el mismo IBAN y, si no hay, se crea).
/// </summary>
public sealed record DatosCuentaBancariaSujeto(
    string? Iban,
    string? Bic = null,
    string? Entidad = null,
    string? Titular = null,
    bool PredeterminadaCobros = false,
    bool PredeterminadaPagos = false,
    bool Activa = true,
    string? Notas = null,
    Guid? Id = null)
{
    internal DatosCuenta ADominio() => new(Iban, Bic, Entidad, Titular, PredeterminadaCobros, PredeterminadaPagos, Activa, Notas);
}

/// <summary>La cuenta predeterminada tras aplicar el IBAN de una ficha y si la ficha la cambió.</summary>
internal sealed record CuentaDeFicha(string? Iban, CuentaBancariaSujeto? Cuenta, bool Cambiada);

/// <summary>Bloque completo de cuentas de un sujeto: el estado final (las que faltan se eliminan).</summary>
public sealed record DatosBancosSujeto(IReadOnlyList<DatosCuentaBancariaSujeto>? Cuentas);

// ---- Consultas para otros módulos ----

/// <summary>Consulta de las cuentas de los terceros para cobrarles y pagarles (la usan Tesorería y las vistas de las fichas).</summary>
public interface IConsultaCuentasTerceros
{
    /// <summary>Cuenta predeterminada (activa) de cada sujeto para ese uso; los sujetos sin ella no aparecen.</summary>
    Task<IReadOnlyDictionary<Guid, CuentaPredeterminadaDto>> PredeterminadasAsync(IReadOnlyCollection<Guid> sujetoIds, UsoCuentaBancaria uso, CancellationToken ct = default);

    /// <summary>Las cuentas indicadas que siguen existiendo y están activas, por su identificador (las condiciones por empresa eligen una).</summary>
    Task<IReadOnlyDictionary<Guid, CuentaPredeterminadaDto>> ActivasAsync(IReadOnlyCollection<Guid> cuentaIds, CancellationToken ct = default);
}

/// <summary>
/// Cuentas bancarias de un sujeto (pestaña Bancos de cliente, proveedor y agricultor). Mantiene que entre
/// las activas haya una —y solo una— predeterminada para cobros y otra para pagos: si no se marca
/// ninguna, lo es la primera activa. Los IBAN no se repiten dentro del sujeto.
/// </summary>
public sealed class CuentasBancariasSujeto
{
    private readonly IRepositorioContactabilidad _repo;
    private readonly IRepositorioSujetos _sujetos;
    private readonly IRolesSujeto _roles;
    private readonly IUnidadDeTrabajoTerceros _uow;
    private readonly IReloj _reloj;
    private readonly IRepositorioMandatos? _mandatos;
    private readonly IRepositorioCondicionesTercero? _condiciones;
    private readonly IEntidadesBancarias? _entidades;

    public CuentasBancariasSujeto(IRepositorioContactabilidad repo, IRepositorioSujetos sujetos, IRolesSujeto roles, IUnidadDeTrabajoTerceros uow, IReloj reloj,
        IRepositorioMandatos? mandatos = null, IRepositorioCondicionesTercero? condiciones = null, IEntidadesBancarias? entidades = null)
    {
        _entidades = entidades;
        _condiciones = condiciones;
        _repo = repo;
        _sujetos = sujetos;
        _roles = roles;
        _uow = uow;
        _reloj = reloj;
        _mandatos = mandatos;
    }

    public async Task<IReadOnlyList<CuentaBancariaSujetoDto>> ListarAsync(Guid sujetoId, CancellationToken ct = default)
    {
        var directorio = await DirectorioAsync(ct).ConfigureAwait(false);
        return Ordenar(await _repo.CuentasAsync(sujetoId, ct).ConfigureAwait(false)).Select(c => CuentaBancariaSujetoDto.Desde(c, directorio)).ToList();
    }

    /// <summary>Comprueba un IBAN escrito en pantalla y propone el banco y el BIC del maestro de entidades bancarias.</summary>
    public async Task<ComprobacionIbanDto> ComprobarAsync(string? iban, CancellationToken ct = default) =>
        ComprobacionIbanDto.Comprobar(iban, await DirectorioAsync(ct).ConfigureAwait(false));

    private async Task<IDirectorioEntidadesBancarias> DirectorioAsync(CancellationToken ct) =>
        _entidades is null ? EntidadesBancarias.Estandar : await _entidades.DirectorioAsync(ct).ConfigureAwait(false);

    /// <summary>Cuentas del sujeto con las fichas que las comparten.</summary>
    public async Task<Resultado<BancosSujetoDto>> ObtenerAsync(Guid sujetoId, CancellationToken ct = default)
    {
        var sujeto = await _sujetos.ObtenerPorIdAsync(sujetoId, ct).ConfigureAwait(false);
        return sujeto is null
            ? Resultado.Fallo<BancosSujetoDto>(SujetoNoEncontrado())
            : Resultado.Ok(await VistaAsync(sujetoId, ct).ConfigureAwait(false));
    }

    /// <summary>
    /// Guarda todas las cuentas del sujeto de una vez: las que traen <c>Id</c> (o un IBAN que ya tiene) se
    /// modifican, las demás se crean y las que faltan se eliminan. Si algo falla no se guarda nada.
    /// </summary>
    public async Task<Resultado<BancosSujetoDto>> GuardarAsync(Guid sujetoId, DatosBancosSujeto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var sujeto = await _sujetos.ObtenerPorIdAsync(sujetoId, ct).ConfigureAwait(false);
        if (sujeto is null)
        {
            return Resultado.Fallo<BancosSujetoDto>(SujetoNoEncontrado());
        }

        var lista = datos.Cuentas ?? [];
        if (lista.Count(c => c.PredeterminadaCobros) > 1)
        {
            return Resultado.Fallo<BancosSujetoDto>(Error.Validacion("cuenta.predeterminada_repetida", "Solo una cuenta puede ser la predeterminada para cobros."));
        }

        if (lista.Count(c => c.PredeterminadaPagos) > 1)
        {
            return Resultado.Fallo<BancosSujetoDto>(Error.Validacion("cuenta.predeterminada_repetida", "Solo una cuenta puede ser la predeterminada para pagos."));
        }

        var actuales = (await _repo.CuentasAsync(sujetoId, ct).ConfigureAwait(false)).ToList();
        var directorio = await DirectorioAsync(ct).ConfigureAwait(false);
        var conservadas = new HashSet<Guid>();
        var finales = new List<CuentaBancariaSujeto>();
        foreach (var d in lista)
        {
            var existente = (d.Id is { } id ? actuales.FirstOrDefault(c => c.Id == id) : null)
                ?? actuales.FirstOrDefault(c => !conservadas.Contains(c.Id) && c.Iban == CuentaIban.Normalizar(d.Iban));
            if (existente is not null && conservadas.Add(existente.Id))
            {
                var r = existente.Actualizar(d.ADominio(), _reloj, directorio);
                if (r.EsFallo)
                {
                    return Resultado.Fallo<BancosSujetoDto>(r.Error);
                }

                finales.Add(existente);
            }
            else
            {
                var r = CuentaBancariaSujeto.Crear(sujeto.GrupoId, sujetoId, d.ADominio(), _reloj, directorio);
                if (r.EsFallo)
                {
                    return Resultado.Fallo<BancosSujetoDto>(r.Error);
                }

                _repo.AgregarCuenta(r.Valor);
                finales.Add(r.Valor);
            }
        }

        var repetida = finales.GroupBy(c => c.Iban).FirstOrDefault(g => g.Count() > 1);
        if (repetida is not null)
        {
            return Resultado.Fallo<BancosSujetoDto>(Error.Validacion("cuenta.iban_repetido", $"La cuenta {CuentaIban.Formatear(repetida.Key)} está repetida."));
        }

        var sobrantes = actuales.Where(c => !conservadas.Contains(c.Id)).ToList();
        var libres = await MandatosSepa.ComprobarCuentasSinMandatosAsync(_mandatos, sobrantes, ct).ConfigureAwait(false);
        if (libres.EsFallo)
        {
            return Resultado.Fallo<BancosSujetoDto>(libres.Error);
        }

        foreach (var sobrante in sobrantes)
        {
            _repo.EliminarCuenta(sobrante);
        }

        await OlvidarEnCondicionesAsync(sobrantes, ct).ConfigureAwait(false);
        CompletarPredeterminadas(finales, _reloj);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(sujetoId, ct).ConfigureAwait(false));
    }

    /// <summary>Añade una cuenta. Si se marca como predeterminada, deja de serlo la que lo era.</summary>
    public async Task<Resultado<CuentaBancariaSujetoDto>> CrearAsync(Guid sujetoId, DatosCuentaBancariaSujeto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var sujeto = await _sujetos.ObtenerPorIdAsync(sujetoId, ct).ConfigureAwait(false);
        if (sujeto is null)
        {
            return Resultado.Fallo<CuentaBancariaSujetoDto>(SujetoNoEncontrado());
        }

        var actuales = (await _repo.CuentasAsync(sujetoId, ct).ConfigureAwait(false)).ToList();
        var directorio = await DirectorioAsync(ct).ConfigureAwait(false);
        var r = CuentaBancariaSujeto.Crear(sujeto.GrupoId, sujetoId, datos.ADominio(), _reloj, directorio);
        if (r.EsFallo)
        {
            return Resultado.Fallo<CuentaBancariaSujetoDto>(r.Error);
        }

        if (actuales.Any(c => c.Iban == r.Valor.Iban))
        {
            return Resultado.Fallo<CuentaBancariaSujetoDto>(Error.Conflicto("cuenta.iban_repetido", $"El sujeto ya tiene la cuenta {r.Valor.IbanFormateado}."));
        }

        _repo.AgregarCuenta(r.Valor);
        Reordenar(actuales, r.Valor);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CuentaBancariaSujetoDto.Desde(r.Valor, directorio));
    }

    /// <summary>Modifica una cuenta. Si se marca como predeterminada, deja de serlo la que lo era.</summary>
    public async Task<Resultado<CuentaBancariaSujetoDto>> ActualizarAsync(Guid id, DatosCuentaBancariaSujeto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var c = await _repo.CuentaAsync(id, ct).ConfigureAwait(false);
        if (c is null)
        {
            return Resultado.Fallo<CuentaBancariaSujetoDto>(Error.NoEncontrado("cuenta.no_encontrada", "La cuenta no existe."));
        }

        var directorio = await DirectorioAsync(ct).ConfigureAwait(false);
        var r = c.Actualizar(datos.ADominio(), _reloj, directorio);
        if (r.EsFallo)
        {
            return Resultado.Fallo<CuentaBancariaSujetoDto>(r.Error);
        }

        var otras = (await _repo.CuentasAsync(c.SujetoId, ct).ConfigureAwait(false)).Where(x => x.Id != c.Id).ToList();
        if (otras.Any(x => x.Iban == c.Iban))
        {
            return Resultado.Fallo<CuentaBancariaSujetoDto>(Error.Conflicto("cuenta.iban_repetido", $"El sujeto ya tiene la cuenta {c.IbanFormateado}."));
        }

        Reordenar(otras, c);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CuentaBancariaSujetoDto.Desde(c, directorio));
    }

    public async Task<Resultado> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        var c = await _repo.CuentaAsync(id, ct).ConfigureAwait(false);
        if (c is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("cuenta.no_encontrada", "La cuenta no existe."));
        }

        var libre = await MandatosSepa.ComprobarCuentasSinMandatosAsync(_mandatos, [c], ct).ConfigureAwait(false);
        if (libre.EsFallo)
        {
            return libre;
        }

        var otras = (await _repo.CuentasAsync(c.SujetoId, ct).ConfigureAwait(false)).Where(x => x.Id != c.Id).ToList();
        _repo.EliminarCuenta(c);
        await OlvidarEnCondicionesAsync([c], ct).ConfigureAwait(false);
        CompletarPredeterminadas(otras, _reloj);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    // Las condiciones por empresa que cobraban o pagaban por una cuenta que se quita vuelven a la predeterminada.
    private async Task OlvidarEnCondicionesAsync(IReadOnlyCollection<CuentaBancariaSujeto> quitadas, CancellationToken ct)
    {
        if (_condiciones is null || quitadas.Count == 0)
        {
            return;
        }

        foreach (var c in await _condiciones.QueUsanCuentasAsync(quitadas.Select(q => q.Id).ToList(), ct).ConfigureAwait(false))
        {
            c.OlvidarCuentaBancariaSujeto(_reloj);
        }
    }

    /// <summary>
    /// Aplica el IBAN escrito en una ficha (el «IBAN de domiciliación» del cliente o el «IBAN para
    /// pagarle» del proveedor y del agricultor): esa cuenta pasa a ser la predeterminada para el uso,
    /// creándola si el sujeto no la tenía. Vacío no cambia nada (las cuentas se quitan desde Bancos).
    /// No guarda: lo hace el caso de uso de la ficha, en la misma unidad de trabajo.
    /// Devuelve el IBAN predeterminado para ese uso tras aplicarlo.
    /// </summary>
    internal async Task<Resultado<string?>> AplicarIbanDeFichaAsync(Guid grupoId, Guid sujetoId, string? iban, UsoCuentaBancaria uso, CancellationToken ct)
    {
        var r = await AplicarCuentaDeFichaAsync(grupoId, sujetoId, iban, uso, ct).ConfigureAwait(false);
        return r.EsFallo ? Resultado.Fallo<string?>(r.Error) : Resultado.Ok(r.Valor.Iban);
    }

    /// <summary>
    /// Como <see cref="AplicarIbanDeFichaAsync"/>, pero devuelve también la cuenta predeterminada resultante y
    /// si la ficha la cambió (el IBAN escrito no era el predeterminado o era nuevo).
    /// </summary>
    internal async Task<Resultado<CuentaDeFicha>> AplicarCuentaDeFichaAsync(Guid grupoId, Guid sujetoId, string? iban, UsoCuentaBancaria uso, CancellationToken ct)
    {
        var nuevo = CuentaIban.Normalizar(iban);
        var cambiada = false;
        var cuentas = sujetoId == Guid.Empty ? [] : (await _repo.CuentasAsync(sujetoId, ct).ConfigureAwait(false)).ToList();

        // Una cuenta que el sujeto ya tiene no se vuelve a validar: un IBAN antiguo mal escrito no debe
        // impedir guardar el resto de la ficha (se corrige desde Bancos).
        var cuenta = nuevo is null ? null : cuentas.FirstOrDefault(c => c.Iban == nuevo);
        if (nuevo is not null && cuenta is null)
        {
            var creada = CuentaBancariaSujeto.Crear(grupoId, sujetoId, new DatosCuenta(nuevo), _reloj, await DirectorioAsync(ct).ConfigureAwait(false));
            if (creada.EsFallo)
            {
                return Resultado.Fallo<CuentaDeFicha>(creada.Error);
            }

            if (sujetoId == Guid.Empty)
            {
                return Resultado.Ok(new CuentaDeFicha(null, null, false));
            }

            cuenta = creada.Valor;
            _repo.AgregarCuenta(cuenta);
            cuentas.Add(cuenta);
        }

        if (cuenta is not null)
        {
            if (!cuenta.Activa)
            {
                cuenta.Reactivar(_reloj);
            }

            if (!cuenta.EsPredeterminada(uso))
            {
                cambiada = true;
                foreach (var otra in cuentas.Where(c => c.Id != cuenta.Id))
                {
                    otra.QuitarPredeterminada(uso, _reloj);
                }

                cuenta.MarcarPredeterminada(uso, _reloj);
            }

            CompletarPredeterminadas(cuentas, _reloj);
        }

        var predeterminada = cuentas.FirstOrDefault(c => c.Activa && c.EsPredeterminada(uso));
        return Resultado.Ok(new CuentaDeFicha(predeterminada?.Iban, predeterminada, cambiada));
    }

    /// <summary>
    /// Si una cuenta pasa a ser predeterminada, deja de serlo la que lo era; y si para un uso no queda
    /// ninguna, lo es la primera activa.
    /// </summary>
    private void Reordenar(IReadOnlyList<CuentaBancariaSujeto> otras, CuentaBancariaSujeto cambiada)
    {
        foreach (var uso in new[] { UsoCuentaBancaria.Cobros, UsoCuentaBancaria.Pagos })
        {
            if (cambiada.EsPredeterminada(uso))
            {
                foreach (var otra in otras)
                {
                    otra.QuitarPredeterminada(uso, _reloj);
                }
            }
        }

        CompletarPredeterminadas([.. otras, cambiada], _reloj);
    }

    /// <summary>Para cada uso sin cuenta predeterminada, marca la primera activa (por orden de alta).</summary>
    internal static void CompletarPredeterminadas(IReadOnlyList<CuentaBancariaSujeto> cuentas, IReloj reloj)
    {
        foreach (var uso in new[] { UsoCuentaBancaria.Cobros, UsoCuentaBancaria.Pagos })
        {
            if (cuentas.Any(c => c.Activa && c.EsPredeterminada(uso)))
            {
                continue;
            }

            cuentas.FirstOrDefault(c => c.Activa)?.MarcarPredeterminada(uso, reloj);
        }
    }

    private static IEnumerable<CuentaBancariaSujeto> Ordenar(IEnumerable<CuentaBancariaSujeto> cuentas) =>
        cuentas.OrderByDescending(c => c.Activa).ThenBy(c => c.CreadoEn).ThenBy(c => c.Iban, StringComparer.Ordinal);

    private async Task<BancosSujetoDto> VistaAsync(Guid sujetoId, CancellationToken ct)
    {
        var cuentas = await _repo.CuentasAsync(sujetoId, ct).ConfigureAwait(false);
        var fichas = await _roles.VistaAsync(sujetoId, ct).ConfigureAwait(false);
        var directorio = await DirectorioAsync(ct).ConfigureAwait(false);
        return new BancosSujetoDto(sujetoId, Ordenar(cuentas).Select(c => CuentaBancariaSujetoDto.Desde(c, directorio)).ToList(), fichas);
    }

    private static Error SujetoNoEncontrado() => Error.NoEncontrado("sujeto.no_encontrado", "El sujeto no existe.");
}
