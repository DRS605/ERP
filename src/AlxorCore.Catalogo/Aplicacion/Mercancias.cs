using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Un código de mercancía y cuánto se usa.</summary>
/// <param name="NombreUnidad">Nombre de su unidad suplementaria («Litro»).</param>
/// <param name="Articulos">Artículos que lo llevan, también los de baja.</param>
/// <param name="Familias">Familias que se lo ponen a sus artículos nuevos.</param>
public sealed record CodigoMercanciaDto(Guid Id, string Codigo, string? Descripcion, string? UnidadSuplementaria, string? NombreUnidad, DateOnly? VigenteHasta, bool Caducado, string? Observaciones,
    int Articulos, int Familias, DateTimeOffset CreadoEn, DateTimeOffset ActualizadoEn);

/// <summary>Los códigos que se han pedido: cuántos son y los primeros.</summary>
/// <param name="EnMaestro">Cuántos hay en total, sin filtrar.</param>
public sealed record ListaMercanciasDto(int EnMaestro, int Total, IReadOnlyList<CodigoMercanciaDto> Codigos);

/// <summary>Un artículo con los datos que se declaran de él en Intrastat y en la aduana.</summary>
/// <param name="Factor">Unidades suplementarias por unidad base. Null = no lleva o no se sabe.</param>
/// <param name="FactorCalculado">Sale de su unidad o de su peso; si no, se ha escrito en su ficha.</param>
/// <param name="Faltan">Lo que falta para poder declararlo.</param>
public sealed record ArticuloMercanciaDto(Guid Id, string? Codigo, string Nombre, string? Familia, bool Activo, string? CodigoMercancia, decimal? PesoNeto, string? PaisOrigen, string Unidad,
    string? UnidadSuplementaria, decimal? Factor, bool FactorCalculado, IReadOnlyList<string> Faltan);

/// <summary>Los artículos de un código o los que no están completos: cuántos son y los primeros.</summary>
public sealed record ArticulosMercanciaDto(int Total, IReadOnlyList<ArticuloMercanciaDto> Articulos);

/// <summary>Una familia que pone un código a sus artículos nuevos.</summary>
public sealed record FamiliaMercanciaDto(Guid Id, string? Codigo, string Nombre);

/// <summary>Quién usa un código de mercancía.</summary>
public sealed record UsoMercanciaDto(ArticulosMercanciaDto Articulos, IReadOnlyList<FamiliaMercanciaDto> Familias);

/// <summary>Lo que hay que saber de un código al ponerlo en un artículo.</summary>
/// <param name="Valido">Tiene 8 o 10 cifras.</param>
/// <param name="EnMaestro">Está dado de alta; si no, se da al guardar el artículo.</param>
/// <param name="FactorCalculado">Unidades suplementarias por unidad base que salen de la unidad o del peso del artículo. Null = hay que indicarlo.</param>
public sealed record MercanciaDeArticuloDto(string? Codigo, bool Valido, bool EnMaestro, string? Descripcion, string? UnidadSuplementaria, string? NombreUnidad, decimal? FactorCalculado,
    DateOnly? VigenteHasta, bool Caducado);

/// <summary>Una unidad suplementaria de la nomenclatura, para elegirla.</summary>
public sealed record UnidadSuplementariaDto(string Codigo, string Nombre);

/// <summary>Lo que hace falta de un artículo para saber si se puede declarar.</summary>
public sealed record FilaArticuloMercancia(Guid Id, string? Codigo, string Nombre, string? Familia, bool Activo, string? CodigoMercancia, decimal? PesoNeto, string? PaisOrigen, string Unidad, decimal? Factor);

/// <summary>Códigos de mercancía del grupo.</summary>
public interface IRepositorioMercancias
{
    /// <summary>Los que tienen todas las palabras (o empiezan por esas cifras), por código.</summary>
    Task<(int Total, IReadOnlyList<CodigoMercancia> Codigos)> BuscarAsync(string? texto, bool soloEnUso, int maximo, CancellationToken ct = default);

    Task<int> ContarAsync(CancellationToken ct = default);

    Task<IReadOnlyList<CodigoMercancia>> ListarAsync(CancellationToken ct = default);

    Task<IReadOnlyList<CodigoMercancia>> PorCodigosAsync(IReadOnlyCollection<string> codigos, CancellationToken ct = default);

    Task<CodigoMercancia?> ObtenerAsync(Guid id, CancellationToken ct = default);

    void Agregar(CodigoMercancia codigo);

    void Eliminar(CodigoMercancia codigo);

    /// <summary>Lo guarda si no está (otra petición puede estar creándolo a la vez).</summary>
    Task InsertarSiFaltaAsync(CodigoMercancia codigo, CancellationToken ct = default);

    /// <summary>Cuántos artículos y cuántas familias llevan cada código.</summary>
    Task<IReadOnlyDictionary<string, (int Articulos, int Familias)>> UsosAsync(CancellationToken ct = default);

    /// <summary>Los artículos con ese código, también los de baja, por nombre.</summary>
    Task<IReadOnlyList<FilaArticuloMercancia>> ArticulosAsync(string codigo, CancellationToken ct = default);

    /// <summary>Las mercancías de alta que se compran o se venden (de una plantilla, sus variantes), por nombre.</summary>
    Task<IReadOnlyList<FilaArticuloMercancia>> MercanciasAsync(CancellationToken ct = default);

    Task<IReadOnlyList<FamiliaMercanciaDto>> FamiliasAsync(string codigo, CancellationToken ct = default);

    /// <summary>Cambia un código por otro en los artículos y las familias. Se confirma con el siguiente guardado.</summary>
    /// <param name="quitarFactor">El nuevo se cuenta en otra unidad: lo escrito en los artículos ya no vale.</param>
    Task PasarAsync(string origen, string destino, bool quitarFactor, CancellationToken ct = default);

    /// <summary>Quita de los artículos de esos códigos las unidades suplementarias escritas. Se confirma con el siguiente guardado.</summary>
    Task QuitarFactorAsync(IReadOnlyCollection<string> codigos, CancellationToken ct = default);
}

/// <summary>
/// Códigos de mercancía de los artículos y las familias. Se guardan escritos en ellos; el que no esté en el maestro se da de alta
/// al guardarlos, y cambiarlo aquí lo cambia en todos.
/// </summary>
public sealed class MaestroMercancias
{
    /// <summary>Artículos que se enseñan de una vez.</summary>
    public const int MaximoArticulos = 200;

    public const int MaximoCodigos = 500;

    private readonly IRepositorioMercancias _repositorio;
    private readonly MaestroUnidades _unidades;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IContextoEmpresa _contexto;
    private readonly IReloj _reloj;

    // Los que han aparecido al resolver un artículo o una familia y se guardan con ellos (véase GuardarNuevosAsync).
    private readonly Dictionary<string, CodigoMercancia> _nuevos = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CodigoMercancia?> _vistos = new(StringComparer.Ordinal);

    public MaestroMercancias(IRepositorioMercancias repositorio, MaestroUnidades unidades, IUnidadDeTrabajoCatalogo unidad, IContextoEmpresa contexto, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidades = unidades;
        _unidad = unidad;
        _contexto = contexto;
        _reloj = reloj;
    }

    public static IReadOnlyList<UnidadSuplementariaDto> Unidades { get; } = UnidadesSuplementarias.Todas.Select(u => new UnidadSuplementariaDto(u.Codigo, u.Nombre)).ToList();

    public async Task<ListaMercanciasDto> ListarAsync(string? texto, bool soloEnUso, int? maximo, CancellationToken ct = default)
    {
        var (total, codigos) = await _repositorio.BuscarAsync(texto, soloEnUso, Math.Clamp(maximo ?? MaximoCodigos, 1, MaximoCodigos), ct).ConfigureAwait(false);
        var usos = await _repositorio.UsosAsync(ct).ConfigureAwait(false);
        return new ListaMercanciasDto(await _repositorio.ContarAsync(ct).ConfigureAwait(false), total, codigos.Select(c => Vista(c, usos)).ToList());
    }

    public async Task<Resultado<CodigoMercanciaDto>> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false) is { } c ? Resultado.Ok(await VistaAsync(c, ct).ConfigureAwait(false)) : Resultado.Fallo<CodigoMercanciaDto>(NoExiste);

    public async Task<Resultado<CodigoMercanciaDto>> CrearAsync(Guid grupoId, DatosCodigoMercancia datos, CancellationToken ct = default)
    {
        var c = CodigoMercancia.Crear(grupoId, datos, _reloj);
        if ((c.EsFallo ? c.Error : await DuplicadoAsync(c.Valor, ct).ConfigureAwait(false)) is { } error)
        {
            return Resultado.Fallo<CodigoMercanciaDto>(error);
        }

        _repositorio.Agregar(c.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(c.Valor, ct).ConfigureAwait(false));
    }

    /// <summary>
    /// Actualiza un código. Si cambian sus cifras, cambian en los artículos y las familias que lo llevan; si cambia su unidad
    /// suplementaria, se quitan las cantidades escritas en los artículos, que eran de la otra.
    /// </summary>
    public async Task<Resultado<CodigoMercanciaDto>> ActualizarAsync(Guid id, DatosCodigoMercancia datos, CancellationToken ct = default)
    {
        var c = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (c is null)
        {
            return Resultado.Fallo<CodigoMercanciaDto>(NoExiste);
        }

        var (codigo, unidad) = (c.Codigo, c.UnidadSuplementaria);
        var r = c.Actualizar(datos, _reloj);
        if ((r.EsFallo ? r.Error : c.Codigo == codigo ? null : await DuplicadoAsync(c, ct).ConfigureAwait(false)) is { } error)
        {
            return Resultado.Fallo<CodigoMercanciaDto>(error);
        }

        if (c.Codigo != codigo)
        {
            await _repositorio.PasarAsync(codigo, c.Codigo, c.UnidadSuplementaria != unidad, ct).ConfigureAwait(false);
        }
        else if (c.UnidadSuplementaria != unidad)
        {
            await _repositorio.QuitarFactorAsync([codigo], ct).ConfigureAwait(false);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(c, ct).ConfigureAwait(false));
    }

    public async Task<Resultado> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        var c = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (c is null)
        {
            return Resultado.Fallo(NoExiste);
        }

        var (articulos, familias) = (await _repositorio.UsosAsync(ct).ConfigureAwait(false)).GetValueOrDefault(c.Codigo);
        if (articulos + familias > 0)
        {
            var quien = string.Join(" y ", new[] { Cuantos(articulos, "artículo", "artículos"), Cuantos(familias, "familia", "familias") }.OfType<string>());
            return Resultado.Fallo(Error.Conflicto("mercancia.en_uso", $"El código {c.Codigo} lo {(articulos + familias == 1 ? "lleva" : "llevan")} {quien}: sustitúyelo antes por otro."));
        }

        _repositorio.Eliminar(c);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Pasa los artículos y las familias de un código a otro. El primero deja de valer desde hoy.</summary>
    public async Task<Resultado<CodigoMercanciaDto>> SustituirAsync(Guid id, Guid destinoId, CancellationToken ct = default)
    {
        var origen = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
        var destino = await _repositorio.ObtenerAsync(destinoId, ct).ConfigureAwait(false);
        if (origen is null || destino is null)
        {
            return Resultado.Fallo<CodigoMercanciaDto>(NoExiste);
        }

        if (id == destinoId)
        {
            return Resultado.Fallo<CodigoMercanciaDto>(Error.Validacion("mercancia.sustituir_mismo", "Elige otro código por el que sustituirlo."));
        }

        if (destino.Caducado(_reloj.Hoy))
        {
            return Resultado.Fallo<CodigoMercanciaDto>(Caducada(destino));
        }

        await _repositorio.PasarAsync(origen.Codigo, destino.Codigo, origen.UnidadSuplementaria != destino.UnidadSuplementaria, ct).ConfigureAwait(false);
        origen.Terminar(_reloj.Hoy.AddDays(-1), _reloj);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(destino, ct).ConfigureAwait(false));
    }

    /// <summary>Los artículos y las familias de un código.</summary>
    public async Task<Resultado<UsoMercanciaDto>> UsoAsync(Guid id, CancellationToken ct = default)
    {
        var c = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (c is null)
        {
            return Resultado.Fallo<UsoMercanciaDto>(NoExiste);
        }

        var articulos = await EvaluarAsync(await _repositorio.ArticulosAsync(c.Codigo, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        return Resultado.Ok(new UsoMercanciaDto(new ArticulosMercanciaDto(articulos.Count, articulos.Take(MaximoArticulos).ToList()), await _repositorio.FamiliasAsync(c.Codigo, ct).ConfigureAwait(false)));
    }

    /// <summary>Las mercancías de alta a las que les falta algo para poder declararlas.</summary>
    public async Task<ArticulosMercanciaDto> IncompletosAsync(CancellationToken ct = default)
    {
        var articulos = (await EvaluarAsync(await _repositorio.MercanciasAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false)).Where(a => a.Faltan.Count > 0).ToList();
        return new ArticulosMercanciaDto(articulos.Count, articulos.Take(MaximoCodigos).ToList());
    }

    /// <summary>Qué dice el maestro de un código para un artículo que se cuenta en esa unidad y pesa eso.</summary>
    public async Task<MercanciaDeArticuloDto> ComprobarAsync(string? texto, string? unidad, decimal? pesoNeto, CancellationToken ct = default)
    {
        var codigo = CodigoMercancia.Limpiar(texto);
        if (!CodigoMercancia.EsValido(codigo))
        {
            return new MercanciaDeArticuloDto(codigo, false, false, null, null, null, null, null, false);
        }

        var c = await VerAsync(codigo!, ct).ConfigureAwait(false);
        // De un TARIC sin dar de alta se sabe lo que diga su código de la nomenclatura.
        var fuente = c ?? (codigo!.Length == 10 ? await VerAsync(codigo[..8], ct).ConfigureAwait(false) : null);
        var suplementaria = UnidadesSuplementarias.Buscar(fuente?.UnidadSuplementaria, out _);
        var factor = suplementaria is null ? null
            : UnidadesSuplementarias.PorUnidadBase(suplementaria, UnidadMedida.Buscar(await UnidadesAsync(ct).ConfigureAwait(false), unidad), pesoNeto);
        return new MercanciaDeArticuloDto(codigo, true, c is not null, fuente?.Descripcion, suplementaria?.Codigo, suplementaria?.Nombre, factor, c?.VigenteHasta, c?.Caducado(_reloj.Hoy) ?? false);
    }

    // --- En los artículos y las familias ---

    /// <summary>
    /// Comprueba el código de mercancía que se le acaba de poner a un artículo. Lo que ya llevaba se conserva aunque no sea
    /// válido. Si el código nuevo se cuenta en otra unidad, las unidades suplementarias que tuviera escritas ya no valen.
    /// </summary>
    /// <param name="deFamilia">El que pone su familia: vale aunque haya caducado, para no impedir el alta por un dato que se arregla en ella.</param>
    public async Task<Resultado> AplicarAsync(Producto producto, string? deFamilia, string? codigoAnterior = null, decimal? factorAnterior = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(producto);
        var codigo = producto.CodigoIntrastat;
        if (codigo == codigoAnterior)
        {
            return Resultado.Ok();
        }

        var r = await RevisarAsync(producto.GrupoId, codigo, codigo == deFamilia, ct).ConfigureAwait(false);
        if (r.EsCorrecto && producto.FactorSuplementario is { } factor && factor == factorAnterior
            && (await UnidadAsync(codigoAnterior, ct).ConfigureAwait(false)) != (await UnidadAsync(codigo, ct).ConfigureAwait(false)))
        {
            producto.QuitarFactorSuplementario();
        }

        return r;
    }

    /// <summary>Comprueba un código que se pone en un artículo o en una familia. El que no esté se apunta para darlo de alta al guardar.</summary>
    public async Task<Resultado> RevisarAsync(Guid grupoId, string? codigo, bool valeCaducado = false, CancellationToken ct = default)
    {
        if (codigo is null)
        {
            return Resultado.Ok();
        }

        if (!CodigoMercancia.EsValido(codigo))
        {
            return Resultado.Fallo(CodigoMercancia.ErrorDeFormato(codigo));
        }

        if (await VerAsync(codigo, ct).ConfigureAwait(false) is { } actual)
        {
            return valeCaducado || !actual.Caducado(_reloj.Hoy) ? Resultado.Ok() : Resultado.Fallo(Caducada(actual));
        }

        if (!_nuevos.ContainsKey(codigo))
        {
            // Un TARIC es un código de la nomenclatura con dos cifras más: empieza con su descripción y su unidad.
            var padre = codigo.Length == 10 ? await VerAsync(codigo[..8], ct).ConfigureAwait(false) : null;
            var nuevo = CodigoMercancia.Crear(grupoId, new DatosCodigoMercancia(codigo, padre?.Descripcion, padre?.UnidadSuplementaria), _reloj);
            if (nuevo.EsFallo)
            {
                return Resultado.Fallo(nuevo.Error);
            }

            _nuevos[codigo] = nuevo.Valor;
        }

        return Resultado.Ok();
    }

    /// <summary>Da de alta los códigos nuevos de estos artículos o familias. Se llama justo antes de guardarlos.</summary>
    public async Task GuardarNuevosAsync(IEnumerable<string?> codigos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(codigos);
        foreach (var codigo in codigos.OfType<string>().Distinct(StringComparer.Ordinal))
        {
            if (_nuevos.Remove(codigo, out var nuevo))
            {
                await _repositorio.InsertarSiFaltaAsync(nuevo, ct).ConfigureAwait(false);
            }
        }

        _nuevos.Clear();
        _vistos.Clear();
    }

    private async Task<CodigoMercancia?> VerAsync(string codigo, CancellationToken ct)
    {
        if (!_vistos.TryGetValue(codigo, out var c))
        {
            _vistos[codigo] = c = (await _repositorio.PorCodigosAsync([codigo], ct).ConfigureAwait(false)).SingleOrDefault();
        }

        return c;
    }

    private async Task<string?> UnidadAsync(string? codigo, CancellationToken ct) =>
        codigo is null ? null : (await VerAsync(codigo, ct).ConfigureAwait(false) ?? _nuevos.GetValueOrDefault(codigo))?.UnidadSuplementaria;

    private async Task<List<ArticuloMercanciaDto>> EvaluarAsync(IReadOnlyList<FilaArticuloMercancia> articulos, CancellationToken ct)
    {
        var codigos = (await _repositorio.PorCodigosAsync(articulos.Select(a => a.CodigoMercancia).OfType<string>().Distinct(StringComparer.Ordinal).ToList(), ct).ConfigureAwait(false))
            .ToDictionary(c => c.Codigo, StringComparer.Ordinal);
        var unidades = (await UnidadesAsync(ct).ConfigureAwait(false)).ToDictionary(u => u.Codigo, StringComparer.OrdinalIgnoreCase);
        var hoy = _reloj.Hoy;
        return articulos.Select(a =>
        {
            var c = a.CodigoMercancia is { } codigo ? codigos.GetValueOrDefault(codigo) : null;
            var unidad = unidades.GetValueOrDefault(a.Unidad);
            var suplementaria = UnidadesSuplementarias.Buscar(c?.UnidadSuplementaria, out _);
            var calculado = suplementaria is null || a.Factor is not null ? null : UnidadesSuplementarias.PorUnidadBase(suplementaria, unidad, a.PesoNeto);
            var factor = suplementaria is null ? null : a.Factor ?? calculado;
            // El peso de lo que se cuenta en kilos o en toneladas ya se sabe.
            var peso = a.PesoNeto ?? (unidad is { Magnitud: MagnitudUnidad.Peso } ? unidad.Equivalencia : null);
            string?[] faltan =
            [
                c is null ? "código de mercancía" : c.Caducado(hoy) ? "código vigente" : null,
                peso is null ? "peso neto" : null,
                a.PaisOrigen is null ? "país de origen" : null,
                suplementaria is not null && factor is null ? $"unidades suplementarias ({suplementaria.Codigo})" : null,
            ];
            return new ArticuloMercanciaDto(a.Id, a.Codigo, a.Nombre, a.Familia, a.Activo, a.CodigoMercancia, peso, a.PaisOrigen, a.Unidad, suplementaria?.Codigo, factor, calculado is not null, faltan.OfType<string>().ToList());
        }).ToList();
    }

    private async Task<IReadOnlyList<UnidadMedida>> UnidadesAsync(CancellationToken ct) =>
        _contexto.GrupoId is { } grupoId ? await _unidades.UnidadesAsync(grupoId, ct).ConfigureAwait(false) : [];

    private async Task<Error?> DuplicadoAsync(CodigoMercancia c, CancellationToken ct) =>
        (await _repositorio.PorCodigosAsync([c.Codigo], ct).ConfigureAwait(false)).Any(x => x.Id != c.Id)
            ? Error.Conflicto("mercancia.duplicada", $"El código {c.Codigo} ya está dado de alta.") : null;

    private async Task<CodigoMercanciaDto> VistaAsync(CodigoMercancia c, CancellationToken ct) => Vista(c, await _repositorio.UsosAsync(ct).ConfigureAwait(false));

    private CodigoMercanciaDto Vista(CodigoMercancia c, IReadOnlyDictionary<string, (int Articulos, int Familias)> usos)
    {
        var (articulos, familias) = usos.GetValueOrDefault(c.Codigo);
        return new CodigoMercanciaDto(c.Id, c.Codigo, c.Descripcion, c.UnidadSuplementaria, UnidadesSuplementarias.Buscar(c.UnidadSuplementaria, out _)?.Nombre, c.VigenteHasta, c.Caducado(_reloj.Hoy),
            c.Observaciones, articulos, familias, c.CreadoEn, c.ActualizadoEn);
    }

    private static Error Caducada(CodigoMercancia c) => Error.Validacion("mercancia.caducada", $"El código {c.Codigo} dejó de valer el {c.VigenteHasta:dd/MM/yyyy}: elige uno vigente.");

    private static string? Cuantos(int n, string uno, string varios) => n == 0 ? null : n == 1 ? $"1 {uno}" : $"{n} {varios}";

    private static readonly Error NoExiste = Error.NoEncontrado("mercancia.no_encontrada", "El código de mercancía no existe.");
}
