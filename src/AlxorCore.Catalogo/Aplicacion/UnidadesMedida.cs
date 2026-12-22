using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Vista de una unidad de medida, con cuántos artículos la usan y si es la que toman los artículos nuevos.</summary>
public sealed record UnidadMedidaDto(
    Guid Id,
    string Codigo,
    string Nombre,
    string? Plural,
    string? Sinonimos,
    string? CodigoEdi,
    MagnitudUnidad Magnitud,
    decimal? Equivalencia,
    int Decimales,
    bool Estandar,
    bool Activa,
    int Articulos,
    bool PorDefecto,
    bool CambiadaRespectoDeLaLista,
    DateTimeOffset CreadoEn,
    DateTimeOffset ActualizadoEn)
{
    public static UnidadMedidaDto Desde(UnidadMedida u, int articulos, bool porDefecto)
    {
        ArgumentNullException.ThrowIfNull(u);
        return new(u.Id, u.Codigo, u.Nombre, u.Plural, u.Sinonimos, u.CodigoEdi, u.Magnitud, u.Equivalencia, u.Decimales, u.Estandar, u.Activa, articulos, porDefecto,
            u.CambiadaRespectoDeLaLista, u.CreadoEn, u.ActualizadoEn);
    }
}

/// <summary>Un artículo que usa una unidad y para qué la usa.</summary>
public sealed record ArticuloConUnidadDto(Guid Id, string? Codigo, string Nombre, bool EsBase, bool EsCompra, bool EsVenta, decimal Factor, string UnidadBase);

/// <summary>Artículos que usan una unidad (el total y los primeros) y las familias que la proponen a sus artículos nuevos.</summary>
public sealed record UsoUnidadDto(int Total, IReadOnlyList<ArticuloConUnidadDto> Articulos, IReadOnlyList<string> Familias);

/// <summary>Persistencia del maestro de unidades de medida del grupo.</summary>
public interface IRepositorioUnidadesMedida
{
    Task<IReadOnlyList<UnidadMedida>> ListarAsync(Guid grupoId, CancellationToken ct = default);

    Task<UnidadMedida?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    void Agregar(UnidadMedida unidad);

    void Eliminar(UnidadMedida unidad);

    /// <summary>
    /// Inserta en el acto las unidades cuyo código no tenga ya el grupo. Dos peticiones a la vez pueden sembrar lo mismo:
    /// la segunda no falla ni duplica.
    /// </summary>
    Task InsertarSiFaltanAsync(IReadOnlyCollection<UnidadMedida> unidades, CancellationToken ct = default);

    /// <summary>Unidades que aparecen en los artículos del grupo (tal como están escritas) y cuántos artículos usan cada una.</summary>
    Task<IReadOnlyList<UnidadEnUso>> EnUsoAsync(CancellationToken ct = default);

    /// <summary>Artículos del grupo (también de baja) que usan la unidad en su ficha, para cambiársela.</summary>
    Task<IReadOnlyList<Producto>> ArticulosConAsync(string codigo, CancellationToken ct = default);

    /// <summary>Familias que proponen la unidad a sus artículos nuevos, para cambiársela.</summary>
    Task<IReadOnlyList<Familia>> FamiliasConAsync(string codigo, CancellationToken ct = default);
}

/// <summary>Una unidad tal como está escrita en los artículos, en cuántos aparece y si en alguno es la base.</summary>
public sealed record UnidadEnUso(string Codigo, int Articulos, bool EsBase);

/// <summary>
/// Maestro de <b>unidades de medida</b> del grupo. Se siembra con la lista estándar la primera vez que hace falta, junto
/// con las que ya usen los artículos. Las estándar no se eliminan: se dan de baja, se corrigen o se restablecen; una
/// propia se elimina si ningún artículo la usa. Cambiar un código o unificar dos unidades cambia los artículos.
/// </summary>
public sealed class MaestroUnidades
{
    /// <summary>Ajuste con la unidad que toman los artículos nuevos (lo define Organización).</summary>
    public const string AjusteUnidadPorDefecto = "general.unidad_medida";

    private readonly IRepositorioUnidadesMedida _repositorio;
    private readonly IRepositorioProveedoresArticulo _proveedores;
    private readonly IRepositorioTarifas _tarifas;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IAjustes _ajustes;
    private readonly IContextoEmpresa _contexto;
    private readonly IReloj _reloj;

    // Unidades nuevas que han aparecido al resolver un artículo y que se guardan con él (véase GuardarNuevasAsync).
    private readonly List<UnidadMedida> _nuevas = [];
    private IReadOnlyList<UnidadMedida>? _cargadas;

    public MaestroUnidades(IRepositorioUnidadesMedida repositorio, IRepositorioProveedoresArticulo proveedores, IRepositorioTarifas tarifas, IUnidadDeTrabajoCatalogo unidad, IAjustes ajustes,
        IContextoEmpresa contexto, IReloj reloj)
    {
        _repositorio = repositorio;
        _proveedores = proveedores;
        _tarifas = tarifas;
        _unidad = unidad;
        _ajustes = ajustes;
        _contexto = contexto;
        _reloj = reloj;
    }

    public async Task<IReadOnlyList<UnidadMedidaDto>> ListarAsync(Guid grupoId, bool soloActivas, CancellationToken ct = default)
    {
        var unidades = await UnidadesAsync(grupoId, ct).ConfigureAwait(false);
        var uso = Contar(await _repositorio.EnUsoAsync(ct).ConfigureAwait(false));
        var defecto = await PorDefectoAsync(grupoId, unidades, ct).ConfigureAwait(false);
        return unidades
            .Where(u => !soloActivas || u.Activa)
            .OrderBy(u => u.Magnitud)
            .ThenBy(u => u.Codigo, StringComparer.OrdinalIgnoreCase)
            .Select(u => UnidadMedidaDto.Desde(u, uso.GetValueOrDefault(u.Codigo), Es(u, defecto)))
            .ToList();
    }

    public async Task<Resultado<UnidadMedidaDto>> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is { } u
            ? Resultado.Ok(await VistaAsync(u, ct).ConfigureAwait(false))
            : Resultado.Fallo<UnidadMedidaDto>(NoEncontrada());

    public async Task<Resultado<UnidadMedidaDto>> CrearAsync(Guid grupoId, DatosUnidadMedida datos, CancellationToken ct = default)
    {
        var unidades = await UnidadesAsync(grupoId, ct).ConfigureAwait(false);
        var u = UnidadMedida.Crear(grupoId, datos, _reloj);
        if (u.EsFallo)
        {
            return Resultado.Fallo<UnidadMedidaDto>(u.Error);
        }

        if (Choque(unidades, u.Valor) is { } error)
        {
            return Resultado.Fallo<UnidadMedidaDto>(error);
        }

        _repositorio.Agregar(u.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(u.Valor, ct).ConfigureAwait(false));
    }

    /// <summary>Actualiza la unidad. Si cambia su código, lo cambia en los artículos y el anterior queda como otra forma de escribirla.</summary>
    public async Task<Resultado<UnidadMedidaDto>> ActualizarAsync(Guid id, DatosUnidadMedida datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var u = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (u is null)
        {
            return Resultado.Fallo<UnidadMedidaDto>(NoEncontrada());
        }

        var anterior = u.Codigo;
        var r = u.Actualizar(datos, _reloj);
        return r.EsFallo ? Resultado.Fallo<UnidadMedidaDto>(r.Error) : await GuardarAsync(u, anterior, ct).ConfigureAwait(false);
    }

    /// <summary>Vuelve a los datos de la lista estándar.</summary>
    public async Task<Resultado<UnidadMedidaDto>> RestablecerAsync(Guid id, CancellationToken ct = default)
    {
        var u = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (u is null)
        {
            return Resultado.Fallo<UnidadMedidaDto>(NoEncontrada());
        }

        var anterior = u.Codigo;
        var r = u.Restablecer(_reloj);
        return r.EsFallo ? Resultado.Fallo<UnidadMedidaDto>(r.Error) : await GuardarAsync(u, anterior, ct).ConfigureAwait(false);
    }

    public async Task<Resultado<UnidadMedidaDto>> CambiarEstadoAsync(Guid id, bool activa, CancellationToken ct = default)
    {
        var u = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (u is null)
        {
            return Resultado.Fallo<UnidadMedidaDto>(NoEncontrada());
        }

        if (!activa && Es(u, await PorDefectoAsync(u.GrupoId, await UnidadesAsync(u.GrupoId, ct).ConfigureAwait(false), ct).ConfigureAwait(false)))
        {
            return Resultado.Fallo<UnidadMedidaDto>(Error.Conflicto("unidad.por_defecto",
                $"«{u.Codigo}» es la unidad de los artículos nuevos: elige otra en Ajustes antes de darla de baja."));
        }

        if (!activa && await _repositorio.FamiliasConAsync(u.Codigo, ct).ConfigureAwait(false) is { Count: > 0 } familias)
        {
            return Resultado.Fallo<UnidadMedidaDto>(Error.Conflicto("unidad.de_familias",
                $"«{u.Codigo}» es la unidad de los artículos nuevos de {EnFamilias(familias)}: ponles otra antes de darla de baja."));
        }

        u.CambiarEstado(activa, _reloj);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(u, ct).ConfigureAwait(false));
    }

    public async Task<Resultado> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        var u = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (u is null)
        {
            return Resultado.Fallo(NoEncontrada());
        }

        if (u.Estandar)
        {
            return Resultado.Fallo(Error.Conflicto("unidad.estandar", $"«{u.Codigo}» es de la lista estándar y no se elimina: dala de baja para que no se ofrezca."));
        }

        var uso = Contar(await _repositorio.EnUsoAsync(ct).ConfigureAwait(false)).GetValueOrDefault(u.Codigo);
        if (uso > 0)
        {
            return Resultado.Fallo(Error.Conflicto("unidad.en_uso",
                $"«{u.Codigo}» la {(uso == 1 ? "usa 1 artículo" : $"usan {uso} artículos")}: unifícala con otra o dala de baja para que no se ofrezca."));
        }

        if (await _repositorio.FamiliasConAsync(u.Codigo, ct).ConfigureAwait(false) is { Count: > 0 } familias)
        {
            return Resultado.Fallo(Error.Conflicto("unidad.en_uso", $"«{u.Codigo}» es la unidad de los artículos nuevos de {EnFamilias(familias)}: unifícala con otra o cámbiala allí."));
        }

        _repositorio.Eliminar(u);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    public async Task<Resultado<UsoUnidadDto>> UsoAsync(Guid id, CancellationToken ct = default)
    {
        var u = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (u is null)
        {
            return Resultado.Fallo<UsoUnidadDto>(NoEncontrada());
        }

        bool Igual(string? texto) => string.Equals(texto, u.Codigo, StringComparison.OrdinalIgnoreCase);
        var articulos = await _repositorio.ArticulosConAsync(u.Codigo, ct).ConfigureAwait(false);
        var familias = await _repositorio.FamiliasConAsync(u.Codigo, ct).ConfigureAwait(false);
        return Resultado.Ok(new UsoUnidadDto(articulos.Count, articulos
            .OrderBy(p => p.Nombre, StringComparer.OrdinalIgnoreCase)
            .Take(200)
            .Select(p => new ArticuloConUnidadDto(p.Id, p.Referencia, p.Nombre, Igual(p.Unidad), Igual(p.UnidadCompraEfectiva), Igual(p.UnidadVentaEfectiva), p.FactorDe(u.Codigo) ?? 1m, p.Unidad))
            .ToList(), familias.Select(f => f.Nombre).ToList()));
    }

    /// <summary>
    /// Junta una unidad propia repetida («bto») con otra («caja»): los artículos pasan a la segunda, la primera
    /// desaparece y su código queda como otra forma de escribirla. No se puede si algún artículo usa las dos.
    /// </summary>
    public async Task<Resultado<UnidadMedidaDto>> UnificarAsync(Guid id, Guid destinoId, CancellationToken ct = default)
    {
        var origen = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        var destino = await _repositorio.ObtenerPorIdAsync(destinoId, ct).ConfigureAwait(false);
        if (origen is null || destino is null)
        {
            return Resultado.Fallo<UnidadMedidaDto>(NoEncontrada());
        }

        if (origen.Id == destino.Id)
        {
            return Resultado.Fallo<UnidadMedidaDto>(Error.Validacion("unidad.unificar_misma", "Elige otra unidad con la que unificarla."));
        }

        if (origen.Estandar)
        {
            return Resultado.Fallo<UnidadMedidaDto>(Error.Conflicto("unidad.estandar",
                $"«{origen.Codigo}» es de la lista estándar: unifica «{destino.Codigo}» con ella, o cámbiale el código."));
        }

        if (await SustituirAsync(origen.Codigo, destino.Codigo, ct).ConfigureAwait(false) is { } error)
        {
            return Resultado.Fallo<UnidadMedidaDto>(error);
        }

        destino.AgregarSinonimo(origen.Codigo, _reloj);
        _repositorio.Eliminar(origen);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(destino, ct).ConfigureAwait(false));
    }

    /// <summary>
    /// Pone en los datos de un artículo las unidades del maestro («Uds.» → «ud», «Caja» → «caja»). Una que no existe se
    /// apunta para crearla al guardar (<see cref="GuardarNuevasAsync"/>); una de baja solo vale si el artículo ya la usaba.
    /// Sin unidad base, toma la de los ajustes.
    /// </summary>
    public async Task<Resultado<DatosProducto>> ResolverAsync(Guid grupoId, DatosProducto datos, Producto? actual, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var unidades = (await UnidadesAsync(grupoId, ct).ConfigureAwait(false)).Concat(_nuevas).ToList();
        Error? error = null;
        string? Resolver(string? texto, bool esBase)
        {
            if (string.IsNullOrWhiteSpace(texto) || error is not null)
            {
                return null;
            }

            var u = UnidadMedida.Buscar(unidades, texto);
            if (u is null)
            {
                var nueva = Propia(grupoId, texto.Trim(), esBase);
                if (nueva.EsFallo)
                {
                    error = nueva.Error;
                    return null;
                }

                u = nueva.Valor;
                unidades.Add(u);
                _nuevas.Add(u);
            }
            else if (!u.Activa && actual?.FactorDe(u.Codigo) is null)
            {
                error = Error.Validacion("unidad.de_baja", $"La unidad «{u.Codigo}» está de baja: reactívala en Unidades de medida o elige otra.");
            }

            return u.Codigo;
        }

        var unidadBase = string.IsNullOrWhiteSpace(datos.Unidad) ? await PorDefectoAsync(grupoId, unidades, ct).ConfigureAwait(false) : datos.Unidad;
        var resueltos = datos with
        {
            Unidad = Resolver(unidadBase, true),
            UnidadCompra = Resolver(datos.UnidadCompra, false),
            UnidadVenta = Resolver(datos.UnidadVenta, false),
            UnidadBulto = Resolver(datos.UnidadBulto, false),
            Unidades = datos.Unidades?.Select(u => u with { Unidad = Resolver(u.Unidad, false), EnUnidad = Resolver(u.EnUnidad, false) }).ToList(),
            CodigosBarras = datos.CodigosBarras?.Select(c => c with { Unidad = Resolver(c.Unidad, false) }).ToList(),
        };
        return error is null ? Resultado.Ok(resueltos) : Resultado.Fallo<DatosProducto>(error);
    }

    /// <summary>Crea las unidades propias que han aparecido al resolver y que usan estos artículos. Se llama justo antes de guardarlos.</summary>
    public async Task GuardarNuevasAsync(IReadOnlyCollection<Producto> articulos, CancellationToken ct = default)
    {
        var usadas = _nuevas.Where(u => articulos.Any(p => p.FactorDe(u.Codigo) is not null)).ToList();
        _nuevas.Clear();
        if (usadas.Count > 0)
        {
            await _repositorio.InsertarSiFaltanAsync(usadas, ct).ConfigureAwait(false);
            _cargadas = null;
        }
    }

    /// <summary>Las unidades del grupo; la primera vez siembra la lista estándar y las que ya usan los artículos.</summary>
    public async Task<IReadOnlyList<UnidadMedida>> UnidadesAsync(Guid grupoId, CancellationToken ct = default)
    {
        if (_cargadas is not null)
        {
            return _cargadas;
        }

        var unidades = await _repositorio.ListarAsync(grupoId, ct).ConfigureAwait(false);
        var primera = !unidades.Any(u => u.Estandar);
        var faltan = UnidadMedida.ListaEstandar
            .Where(e => !unidades.Any(u => u.CodigoEstandar == e.Codigo || string.Equals(u.Codigo, e.Codigo, StringComparison.OrdinalIgnoreCase)))
            .Select(e => UnidadMedida.CrearEstandar(grupoId, e, _reloj))
            .ToList();
        if (faltan.Count > 0)
        {
            await _repositorio.InsertarSiFaltanAsync(faltan, ct).ConfigureAwait(false);
            unidades = await _repositorio.ListarAsync(grupoId, ct).ConfigureAwait(false);
        }

        if (primera && await AdoptarDeArticulosAsync(grupoId, unidades, ct).ConfigureAwait(false))
        {
            unidades = await _repositorio.ListarAsync(grupoId, ct).ConfigureAwait(false);
        }

        return _cargadas = unidades;
    }

    // Los artículos anteriores al maestro llevan su unidad escrita a mano: la que corresponde a una del maestro toma su
    // código («Uds» → «ud»); la que no, entra en el maestro como propia.
    private async Task<bool> AdoptarDeArticulosAsync(Guid grupoId, IReadOnlyList<UnidadMedida> unidades, CancellationToken ct)
    {
        var propias = new List<UnidadMedida>();
        var cambios = false;
        foreach (var uso in await _repositorio.EnUsoAsync(ct).ConfigureAwait(false))
        {
            var u = UnidadMedida.Buscar(unidades.Concat(propias), uso.Codigo);
            if (u is not null && (u.Codigo == uso.Codigo || await SustituirAsync(uso.Codigo, u.Codigo, ct).ConfigureAwait(false) is null))
            {
                cambios |= u.Codigo != uso.Codigo;
                continue;
            }

            var propia = Propia(grupoId, uso.Codigo, uso.EsBase);
            if (propia.EsCorrecto)
            {
                propias.Add(propia.Valor);
            }
        }

        if (cambios)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        await _repositorio.InsertarSiFaltanAsync(propias, ct).ConfigureAwait(false);
        return propias.Count > 0;
    }

    private async Task<Resultado<UnidadMedidaDto>> GuardarAsync(UnidadMedida u, string anterior, CancellationToken ct)
    {
        var otras = (await _repositorio.ListarAsync(u.GrupoId, ct).ConfigureAwait(false)).Where(x => x.Id != u.Id).ToList();
        if (Choque(otras, u) is { } error)
        {
            return Resultado.Fallo<UnidadMedidaDto>(error);
        }

        if (u.Codigo != anterior)
        {
            if (await SustituirAsync(anterior, u.Codigo, ct).ConfigureAwait(false) is { } enLosArticulos)
            {
                return Resultado.Fallo<UnidadMedidaDto>(enLosArticulos);
            }

            if (UnidadMedida.Buscar(otras, anterior) is null)
            {
                u.AgregarSinonimo(anterior, _reloj);
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(u, ct).ConfigureAwait(false));
    }

    private async Task<Error?> SustituirAsync(string de, string a, CancellationToken ct)
    {
        var articulos = await _repositorio.ArticulosConAsync(de, ct).ConfigureAwait(false);
        var conLasDos = articulos.Where(p => !p.SustituirUnidad(de, a, _reloj)).Select(p => $"{p.Referencia} {p.Nombre}").ToList();
        foreach (var familia in conLasDos.Count > 0 ? [] : await _repositorio.FamiliasConAsync(de, ct).ConfigureAwait(false))
        {
            familia.CambiarUnidad(a, _reloj);
        }

        var ids = conLasDos.Count > 0 ? [] : articulos.Select(p => p.Id).ToList();
        foreach (var condiciones in await _proveedores.DeArticulosAsync(ids, ct).ConfigureAwait(false))
        {
            condiciones.SustituirUnidad(de, a);
        }

        foreach (var linea in await _tarifas.LineasDeArticulosAsync(ids, ct).ConfigureAwait(false))
        {
            linea.SustituirUnidad(de, a);
        }

        return conLasDos.Count == 0 ? null : Error.Conflicto("unidad.articulos_con_las_dos",
            $"{(conLasDos.Count == 1 ? "Este artículo usa" : $"{conLasDos.Count} artículos usan")} «{de}» y «{a}» como unidades distintas: {string.Join("; ", conLasDos.Take(5))}{(conLasDos.Count > 5 ? "…" : "")}. Quítales una antes.");
    }

    private static string EnFamilias(IReadOnlyList<Familia> familias) => familias.Count == 1
        ? $"la familia «{familias[0].Nombre}»"
        : $"{familias.Count} familias ({string.Join(", ", familias.Take(3).Select(f => f.Nombre))}{(familias.Count > 3 ? "…" : "")})";

    /// <summary>
    /// La unidad que propone una familia, tal como está en el maestro («Uds» → «ud»). Tiene que existir y estar activa, salvo
    /// que sea la que ya tenía. Null = no propone ninguna.
    /// </summary>
    public async Task<Resultado<string?>> DeFamiliaAsync(Guid grupoId, string? texto, string? actual, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(texto) || string.Equals(texto.Trim(), actual, StringComparison.OrdinalIgnoreCase))
        {
            return Resultado.Ok(string.IsNullOrWhiteSpace(texto) ? null : actual);
        }

        var u = UnidadMedida.Buscar(await UnidadesAsync(grupoId, ct).ConfigureAwait(false), texto);
        return u is null ? Resultado.Fallo<string?>(Error.Validacion("familia.unidad_no_valida", $"La unidad «{texto.Trim()}» no está en Unidades de medida."))
            : u.Activa ? Resultado.Ok<string?>(u.Codigo)
            : Resultado.Fallo<string?>(Error.Validacion("unidad.de_baja", $"La unidad «{u.Codigo}» está de baja: reactívala en Unidades de medida o elige otra."));
    }

    // Dos unidades no pueden escribirse igual: al leer «cj» no se sabría cuál es. El código EDI sí se comparte.
    private static Error? Choque(IEnumerable<UnidadMedida> otras, UnidadMedida u)
    {
        var formas = u.Formas().Where(f => f != u.CodigoEdi).Select(f => (Texto: f, Clave: UnidadMedida.Clave(f))).ToList();
        foreach (var otra in otras.Where(o => o.Id != u.Id))
        {
            foreach (var clave in otra.Formas().Where(f => f != otra.CodigoEdi).Select(UnidadMedida.Clave))
            {
                var igual = formas.Find(f => f.Clave == clave);
                if (igual.Texto is not null)
                {
                    return Error.Conflicto("unidad.duplicada", $"«{igual.Texto}» ya es una forma de escribir la unidad «{otra.Codigo}» ({otra.Nombre}).");
                }
            }
        }

        return null;
    }

    // Unidad que no está en el maestro: como base se cuenta con decimales; como agrupación, es un envase entero.
    private Resultado<UnidadMedida> Propia(Guid grupoId, string texto, bool esBase) =>
        UnidadMedida.Crear(grupoId, new DatosUnidadMedida(texto, texto, Magnitud: esBase ? MagnitudUnidad.Otra : MagnitudUnidad.Envase, Decimales: esBase ? UnidadMedida.DecimalesMaximos : 0), _reloj);

    private async Task<string> PorDefectoAsync(Guid grupoId, IEnumerable<UnidadMedida> unidades, CancellationToken ct)
    {
        var texto = await _ajustes.ObtenerTextoAsync(grupoId, _contexto.EmpresaId, AjusteUnidadPorDefecto, ct).ConfigureAwait(false);
        return UnidadMedida.Buscar(unidades, texto)?.Codigo ?? (string.IsNullOrWhiteSpace(texto) ? UnidadMedida.PorDefecto : texto.Trim());
    }

    private async Task<UnidadMedidaDto> VistaAsync(UnidadMedida u, CancellationToken ct)
    {
        var uso = Contar(await _repositorio.EnUsoAsync(ct).ConfigureAwait(false)).GetValueOrDefault(u.Codigo);
        var unidades = await _repositorio.ListarAsync(u.GrupoId, ct).ConfigureAwait(false);
        return UnidadMedidaDto.Desde(u, uso, Es(u, await PorDefectoAsync(u.GrupoId, unidades, ct).ConfigureAwait(false)));
    }

    private static Dictionary<string, int> Contar(IEnumerable<UnidadEnUso> uso) =>
        uso.GroupBy(u => u.Codigo, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Sum(u => u.Articulos), StringComparer.OrdinalIgnoreCase);

    private static bool Es(UnidadMedida u, string codigo) => string.Equals(u.Codigo, codigo, StringComparison.OrdinalIgnoreCase);

    private static Error NoEncontrada() => Error.NoEncontrado("unidad.no_encontrada", "La unidad de medida no existe.");
}
