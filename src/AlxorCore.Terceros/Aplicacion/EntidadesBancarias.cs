using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>
/// Vista de una entidad bancaria del maestro: su ficha, si es de la lista estándar (y si se ha cambiado respecto de ella,
/// con el nombre y el BIC de la lista) y cuántas cuentas de terceros están en ella.
/// </summary>
public sealed record EntidadBancariaDto(
    Guid Id,
    string Pais,
    string PaisNombre,
    string? Codigo,
    string Nombre,
    string? Bic,
    string? Telefono,
    string? Email,
    string? Web,
    string? Notas,
    bool Activa,
    bool Estandar,
    bool CambiadaRespectoDeLaLista,
    string? NombreEstandar,
    string? BicEstandar,
    int Cuentas,
    DateTimeOffset CreadoEn,
    DateTimeOffset ActualizadoEn)
{
    public static EntidadBancariaDto Desde(EntidadBancaria e, int cuentas)
    {
        ArgumentNullException.ThrowIfNull(e);
        var lista = e.DeLaListaEstandar;
        return new(e.Id, e.Pais, CuentaIban.NombrePais(e.Pais), e.Codigo, e.Nombre, e.Bic, e.Telefono, e.Email, e.Web, e.Notas, e.Activa, e.Estandar,
            e.CambiadaRespectoDeLaLista, lista?.Nombre, lista?.Bic, cuentas, e.CreadoEn, e.ActualizadoEn);
    }
}

/// <summary>
/// Datos para crear o editar una entidad bancaria. Los nombres son los de <see cref="EntidadBancariaDto"/>: un PUT solo
/// cambia lo que trae.
/// </summary>
public sealed record DatosEntidadBancaria(
    string? Pais,
    string? Codigo,
    string? Nombre,
    string? Bic = null,
    string? Telefono = null,
    string? Email = null,
    string? Web = null,
    string? Notas = null,
    bool Activa = true)
{
    internal DatosFichaEntidadBancaria Ficha() => new(Pais, Codigo, Nombre, Bic, Telefono, Email, Web, Notas, Activa);
}

/// <summary>Una cuenta de un tercero que está en la entidad, con las fichas de su titular.</summary>
public sealed record CuentaEnEntidadDto(
    Guid CuentaId,
    Guid SujetoId,
    string Sujeto,
    string? Nif,
    string Iban,
    string? Titular,
    bool PredeterminadaCobros,
    bool PredeterminadaPagos,
    bool Activa,
    IReadOnlyList<RolSujetoDto> Fichas);

/// <summary>Una cuenta de la empresa activa que está en la entidad.</summary>
public sealed record CuentaPropiaEnEntidadDto(Guid Id, string Alias, string Iban, string? Banco, bool Activa);

/// <summary>Las cuentas que están en una entidad: de los terceros del grupo y de la empresa activa.</summary>
public sealed record UsoEntidadBancariaDto(IReadOnlyList<CuentaEnEntidadDto> Terceros, IReadOnlyList<CuentaPropiaEnEntidadDto> Propias);

/// <summary>Repositorio del maestro de entidades bancarias (del grupo activo).</summary>
public interface IRepositorioEntidadesBancarias
{
    Task<IReadOnlyList<EntidadBancaria>> ListarAsync(CancellationToken ct = default);

    Task<EntidadBancaria?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    Task<bool> ExisteCodigoAsync(string pais, string codigo, Guid? exceptoId, CancellationToken ct = default);

    /// <summary>Los IBAN de todas las cuentas de los terceros del grupo (para contar cuántas hay en cada entidad).</summary>
    Task<IReadOnlyList<string>> IbanesDeTercerosAsync(CancellationToken ct = default);

    /// <summary>Las cuentas de los terceros cuyo IBAN es de la entidad, con su titular y sus fichas.</summary>
    Task<IReadOnlyList<CuentaEnEntidadDto>> CuentasDeTercerosAsync(EntidadBancaria entidad, CancellationToken ct = default);

    void Agregar(EntidadBancaria entidad);

    void Eliminar(EntidadBancaria entidad);
}

/// <summary>
/// El maestro del grupo como directorio: manda lo que el grupo tiene (una entidad de baja no se propone) y lo que no tiene
/// se busca en la lista estándar.
/// </summary>
public sealed class DirectorioEntidadesBancarias : IDirectorioEntidadesBancarias
{
    private readonly Dictionary<(string Pais, string Codigo), EntidadBancaria> _porCodigo;

    public DirectorioEntidadesBancarias(IEnumerable<EntidadBancaria> entidades)
    {
        ArgumentNullException.ThrowIfNull(entidades);
        _porCodigo = entidades
            .Where(e => e.Codigo is not null)
            .GroupBy(e => (e.Pais, e.Codigo!))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.Activa).First());
    }

    public EntidadBancariaConocida? DeIban(string? iban)
    {
        if (CuentaIban.Entidad(iban) is not { } clave)
        {
            return null;
        }

        return _porCodigo.TryGetValue(clave, out var e) ? e.Conocida : EntidadesBancarias.DeIban(iban);
    }

    /// <summary>La entidad del maestro de ese IBAN (también de baja); null si no está.</summary>
    public EntidadBancaria? Entidad(string? iban) =>
        CuentaIban.Entidad(iban) is { } clave && _porCodigo.TryGetValue(clave, out var e) ? e : null;
}

/// <summary>
/// Maestro de <b>entidades bancarias</b> del grupo: país, código en el IBAN, nombre, BIC y contacto. Se siembra con la
/// lista estándar la primera vez que se abre (y con las que la lista gane después); las estándar no se eliminan ni
/// cambian de país o código, pero se corrigen, se dan de baja y se restablecen. Una propia se elimina si ninguna cuenta
/// está en ella; si no, se da de baja.
/// </summary>
public sealed class MaestroEntidadesBancarias
{
    private readonly IRepositorioEntidadesBancarias _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;
    private readonly IConsultaCuentasPropias? _propias;

    public MaestroEntidadesBancarias(IRepositorioEntidadesBancarias repositorio, IUnidadDeTrabajoTerceros unidad, IReloj reloj, IConsultaCuentasPropias? propias = null)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
        _propias = propias;
    }

    /// <summary>Las entidades del grupo (sembrando las de la lista estándar que falten), con cuántas cuentas de terceros hay en cada una.</summary>
    public async Task<IReadOnlyList<EntidadBancariaDto>> ListarAsync(Guid grupoId, bool soloActivas, CancellationToken ct = default)
    {
        var entidades = await SembrarAsync(grupoId, ct).ConfigureAwait(false);
        var cuentas = await ContarCuentasAsync(ct).ConfigureAwait(false);
        return entidades
            .Where(e => !soloActivas || e.Activa)
            .OrderBy(e => e.Pais == "ES" ? 0 : 1)
            .ThenBy(e => e.Pais, StringComparer.Ordinal)
            .ThenBy(e => e.Codigo ?? "~", StringComparer.Ordinal)
            .ThenBy(e => e.Nombre, StringComparer.OrdinalIgnoreCase)
            .Select(e => EntidadBancariaDto.Desde(e, Contar(cuentas, e)))
            .ToList();
    }

    public async Task<Resultado<EntidadBancariaDto>> ObtenerAsync(Guid id, CancellationToken ct = default)
    {
        var e = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        return e is null ? Resultado.Fallo<EntidadBancariaDto>(NoEncontrada()) : Resultado.Ok(await VistaAsync(e, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<EntidadBancariaDto>> CrearAsync(Guid grupoId, DatosEntidadBancaria datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        await SembrarAsync(grupoId, ct).ConfigureAwait(false);
        var e = EntidadBancaria.Crear(grupoId, datos.Ficha(), _reloj);
        if (e.EsFallo)
        {
            return Resultado.Fallo<EntidadBancariaDto>(e.Error);
        }

        var repetida = await RepetidaAsync(e.Valor, null, ct).ConfigureAwait(false);
        if (repetida is not null)
        {
            return Resultado.Fallo<EntidadBancariaDto>(repetida);
        }

        _repositorio.Agregar(e.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(e.Valor, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<EntidadBancariaDto>> ActualizarAsync(Guid id, DatosEntidadBancaria datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var e = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (e is null)
        {
            return Resultado.Fallo<EntidadBancariaDto>(NoEncontrada());
        }

        var r = e.Actualizar(datos.Ficha(), _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<EntidadBancariaDto>(r.Error);
        }

        var repetida = await RepetidaAsync(e, e.Id, ct).ConfigureAwait(false);
        if (repetida is not null)
        {
            return Resultado.Fallo<EntidadBancariaDto>(repetida);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(e, ct).ConfigureAwait(false));
    }

    /// <summary>Vuelve a poner el nombre y el BIC de la lista estándar.</summary>
    public async Task<Resultado<EntidadBancariaDto>> RestablecerAsync(Guid id, CancellationToken ct = default)
    {
        var e = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (e is null)
        {
            return Resultado.Fallo<EntidadBancariaDto>(NoEncontrada());
        }

        var r = e.Restablecer(_reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<EntidadBancariaDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(e, ct).ConfigureAwait(false));
    }

    /// <summary>Elimina una entidad propia que no tiene cuentas. Las estándar y las que tienen cuentas se dan de baja.</summary>
    public async Task<Resultado> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        var e = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (e is null)
        {
            return Resultado.Fallo(NoEncontrada());
        }

        if (e.Estandar)
        {
            return Resultado.Fallo(Error.Conflicto("entidad_bancaria.estandar",
                $"«{e.Nombre}» es de la lista estándar y no se puede eliminar: dala de baja para que no se proponga."));
        }

        var uso = await UsoInternoAsync(e, ct).ConfigureAwait(false);
        var total = uso.Terceros.Count + uso.Propias.Count;
        if (total > 0)
        {
            return Resultado.Fallo(Error.Conflicto("entidad_bancaria.en_uso",
                $"«{e.Nombre}» tiene {DescribirCuentas(uso)}: dala de baja para que no se proponga en cuentas nuevas."));
        }

        _repositorio.Eliminar(e);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Las cuentas que están en la entidad: de los terceros del grupo y de la empresa activa.</summary>
    public async Task<Resultado<UsoEntidadBancariaDto>> UsoAsync(Guid id, CancellationToken ct = default)
    {
        var e = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        return e is null ? Resultado.Fallo<UsoEntidadBancariaDto>(NoEncontrada()) : Resultado.Ok(await UsoInternoAsync(e, ct).ConfigureAwait(false));
    }

    internal static string DescribirCuentas(UsoEntidadBancariaDto uso)
    {
        var partes = new List<string>();
        if (uso.Terceros.Count > 0)
        {
            partes.Add(uso.Terceros.Count == 1 ? "1 cuenta de un tercero" : $"{uso.Terceros.Count} cuentas de terceros");
        }

        if (uso.Propias.Count > 0)
        {
            partes.Add(uso.Propias.Count == 1 ? "1 cuenta de la empresa" : $"{uso.Propias.Count} cuentas de la empresa");
        }

        return string.Join(" y ", partes);
    }

    private static Error NoEncontrada() => Error.NoEncontrado("entidad_bancaria.no_encontrada", "No existe esa entidad bancaria.");

    private static int Contar(IReadOnlyDictionary<(string Pais, string Codigo), int> cuentas, EntidadBancaria e) =>
        e.Codigo is { } c ? cuentas.GetValueOrDefault((e.Pais, c)) : 0;

    private async Task<IReadOnlyDictionary<(string Pais, string Codigo), int>> ContarCuentasAsync(CancellationToken ct)
    {
        var ibanes = await _repositorio.IbanesDeTercerosAsync(ct).ConfigureAwait(false);
        return ibanes
            .Select(CuentaIban.Entidad)
            .Where(x => x is not null)
            .GroupBy(x => x!.Value)
            .ToDictionary(g => g.Key, g => g.Count());
    }

    private async Task<EntidadBancariaDto> VistaAsync(EntidadBancaria e, CancellationToken ct)
    {
        var cuentas = e.Codigo is null ? [] : await _repositorio.CuentasDeTercerosAsync(e, ct).ConfigureAwait(false);
        return EntidadBancariaDto.Desde(e, cuentas.Count);
    }

    private async Task<UsoEntidadBancariaDto> UsoInternoAsync(EntidadBancaria e, CancellationToken ct)
    {
        if (e.Codigo is null)
        {
            return new UsoEntidadBancariaDto([], []);
        }

        var terceros = await _repositorio.CuentasDeTercerosAsync(e, ct).ConfigureAwait(false);
        var propias = _propias is null
            ? []
            : (await _propias.ListarAsync(ct).ConfigureAwait(false))
                .Where(c => e.EsDeIban(c.Iban))
                .Select(c => new CuentaPropiaEnEntidadDto(c.Id, c.Alias, CuentaIban.Formatear(c.Iban), c.Banco, c.Activa))
                .ToList();
        return new UsoEntidadBancariaDto(terceros, propias);
    }

    private async Task<Error?> RepetidaAsync(EntidadBancaria e, Guid? exceptoId, CancellationToken ct) =>
        e.Codigo is { } codigo && await _repositorio.ExisteCodigoAsync(e.Pais, codigo, exceptoId, ct).ConfigureAwait(false)
            ? Error.Conflicto("entidad_bancaria.duplicada", $"Ya hay una entidad con el código {codigo} en {CuentaIban.NombrePais(e.Pais)}.")
            : null;

    /// <summary>Añade al maestro del grupo las entidades de la lista estándar que no tiene (todas, la primera vez).</summary>
    private async Task<IReadOnlyList<EntidadBancaria>> SembrarAsync(Guid grupoId, CancellationToken ct)
    {
        var actuales = (await _repositorio.ListarAsync(ct).ConfigureAwait(false)).ToList();
        var tiene = actuales.Where(e => e.Codigo is not null).Select(e => (e.Pais, e.Codigo!)).ToHashSet();
        var nuevas = EntidadesBancarias.Lista
            .Where(l => !tiene.Contains((l.Pais, l.Codigo)))
            .Select(l => EntidadBancaria.DeLista(grupoId, l, _reloj))
            .ToList();
        if (nuevas.Count == 0)
        {
            return actuales;
        }

        foreach (var n in nuevas)
        {
            _repositorio.Agregar(n);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        actuales.AddRange(nuevas);
        return actuales;
    }
}
