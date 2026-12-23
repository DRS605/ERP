using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>
/// Vista de una familia, con su ruta completa y su nivel. Los valores sueltos son los que fija ella (null = los hereda) y
/// <see cref="Efectivos"/>, los que reciben sus artículos nuevos: los suyos o los de la familia más cercana de la que cuelga.
/// </summary>
/// <param name="Articulos">Artículos de la propia familia, sin los de sus subfamilias (solo en las consultas de la pantalla de familias).</param>
/// <param name="Caracteristicas">Las que añade ella.</param>
/// <param name="CaracteristicasEfectivas">Las que llevan sus artículos: las de las familias de las que cuelga, de arriba abajo, y las suyas.</param>
public sealed record FamiliaDto(
    Guid Id,
    string Nombre,
    string? Codigo,
    Guid? PadreId,
    bool Activo,
    string RutaCompleta,
    int Nivel,
    ValoresFamilia Efectivos,
    string? Observaciones = null,
    string? CodigoIvaDefecto = null,
    string? CodigoIvaCompraDefecto = null,
    Guid? ProveedorHabitualId = null,
    decimal? MargenObjetivo = null,
    string? PrefijoArticulos = null,
    ClaseArticulo? Clase = null,
    string? Unidad = null,
    bool? ControlarStock = null,
    SeguimientoArticulo? Seguimiento = null,
    bool? SeVende = null,
    bool? SeCompra = null,
    string? CodigoIntrastat = null,
    string? PaisOrigen = null,
    int Articulos = 0,
    DateTimeOffset CreadoEn = default,
    DateTimeOffset ActualizadoEn = default,
    IReadOnlyList<CaracteristicaDeFamilia>? Caracteristicas = null,
    IReadOnlyList<CaracteristicaHeredadaDto>? CaracteristicasEfectivas = null,
    int? VidaUtilDias = null,
    int? DiasMinimosVida = null,
    OrdenSalidaLote? SalidaLotes = null,
    decimal? ComisionVenta = null)
{
    public static FamiliaDto Desde(Familia familia, IReadOnlyDictionary<Guid, Familia> porId, int articulos = 0)
    {
        ArgumentNullException.ThrowIfNull(familia);
        var (ruta, nivel) = ArbolFamilias.RutaYNivel(familia, porId);
        return new FamiliaDto(familia.Id, familia.Nombre, familia.Codigo, familia.PadreId, familia.Activo, ruta, nivel,
            ValoresFamilia.Heredar(ArbolFamilias.Rama(familia, porId).Select(f => f.Valores)),
            familia.Observaciones, familia.CodigoIvaDefecto, familia.CodigoIvaCompraDefecto, familia.ProveedorHabitualId, familia.MargenObjetivo,
            familia.PrefijoArticulos, familia.Clase, familia.Unidad, familia.ControlarStock, familia.Seguimiento, familia.SeVende, familia.SeCompra,
            familia.CodigoIntrastat, familia.PaisOrigen, articulos, familia.CreadoEn, familia.ActualizadoEn,
            familia.Caracteristicas, ArbolFamilias.Caracteristicas(familia, porId), familia.VidaUtilDias, familia.DiasMinimosVida, familia.SalidaLotes, familia.ComisionVenta);
    }
}

/// <summary>Una característica que llevan los artículos de una familia y la familia que la pone.</summary>
public sealed record CaracteristicaHeredadaDto(Guid CaracteristicaId, bool Obligatoria, Guid FamiliaId);

/// <summary>Nodo del árbol de familias (una familia con sus subfamilias anidadas).</summary>
public sealed record FamiliaArbolDto(
    Guid Id,
    string Nombre,
    string? Codigo,
    bool Activo,
    IReadOnlyList<FamiliaArbolDto> Hijos);

/// <summary>Datos para crear o actualizar una familia. Sin código, toma el siguiente libre al crearla y conserva el suyo al actualizarla.</summary>
/// <param name="Caracteristicas">Las que añade a las heredadas, en su orden. Null = ninguna.</param>
public sealed record DatosFamilia(string Nombre, string? Codigo = null, Guid? PadreId = null, string? Observaciones = null, ValoresFamilia? Valores = null,
    IReadOnlyList<CaracteristicaDeFamilia>? Caracteristicas = null);

/// <summary>Repositorio de familias (escritura y carga completa del árbol).</summary>
public interface IRepositorioFamilias
{
    Task<Familia?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Carga todas las familias del grupo (para construir el árbol y detectar ciclos).</summary>
    Task<IReadOnlyList<Familia>> ListarTodasAsync(Guid grupoId, CancellationToken ct = default);

    void Agregar(Familia familia);

    void Eliminar(Familia familia);

    /// <summary>Cuántos artículos (también de baja) tiene cada familia, sin contar los de sus subfamilias.</summary>
    Task<IReadOnlyDictionary<Guid, int>> ArticulosPorFamiliaAsync(CancellationToken ct = default);

    /// <summary>
    /// Lleva el nombre nuevo de una familia a donde se guarda escrito: sus artículos y, en todas las empresas del grupo, las
    /// reglas de contabilización y los documentos pendientes de contabilizar. Si <paramref name="quedaOtra"/> (otra familia
    /// se sigue llamando como antes), las reglas se copian en vez de cambiarse. Se confirma con el siguiente guardado.
    /// </summary>
    Task RenombrarAsync(Guid familiaId, string anterior, string nuevo, bool quedaOtra, CancellationToken ct = default);

    /// <summary>Cuántas reglas de contabilización, en todas las empresas del grupo, son para una familia con ese nombre.</summary>
    Task<int> ReglasConNombreAsync(string nombre, CancellationToken ct = default);
}

/// <summary>Consulta de lectura de familias (la usan la API y otros casos de uso).</summary>
public interface IConsultaFamilias
{
    Task<FamiliaDto?> ObtenerAsync(Guid familiaId, CancellationToken ct = default);

    /// <summary>Todas las familias del grupo, también las de baja.</summary>
    Task<IReadOnlyList<FamiliaDto>> ListarAsync(CancellationToken ct = default);
}

/// <summary>Utilidades para trabajar con el árbol de familias en memoria.</summary>
public static class ArbolFamilias
{
    private static readonly char[] SeparadoresRuta = ['>', '/', '›', '\\'];

    /// <summary>La familia y sus antecesoras, de abajo arriba: el orden en que se busca un valor heredado.</summary>
    public static IEnumerable<Familia> Rama(Familia? familia, IReadOnlyDictionary<Guid, Familia> porId)
    {
        ArgumentNullException.ThrowIfNull(porId);
        var visitados = new HashSet<Guid>();
        for (var actual = familia; actual is not null && visitados.Add(actual.Id);)
        {
            yield return actual;
            actual = actual.PadreId is { } p && porId.TryGetValue(p, out var padre) ? padre : null;
        }
    }

    /// <summary>
    /// Las características que llevan los artículos de una familia: las de la raíz primero, bajando hasta las suyas. Si una se
    /// repite más abajo, sigue en su sitio y manda lo que diga la de más abajo sobre si es obligatoria.
    /// </summary>
    public static IReadOnlyList<CaracteristicaHeredadaDto> Caracteristicas(Familia? familia, IReadOnlyDictionary<Guid, Familia> porId)
    {
        var lista = new List<CaracteristicaHeredadaDto>();
        foreach (var f in Rama(familia, porId).Reverse())
        {
            foreach (var c in f.Caracteristicas)
            {
                var sitio = lista.FindIndex(x => x.CaracteristicaId == c.CaracteristicaId);
                if (sitio < 0)
                {
                    lista.Add(new CaracteristicaHeredadaDto(c.CaracteristicaId, c.Obligatoria, f.Id));
                }
                else
                {
                    lista[sitio] = lista[sitio] with { Obligatoria = c.Obligatoria };
                }
            }
        }

        return lista;
    }

    /// <summary>Construye la ruta completa de una familia («Padre &gt; Hija &gt; Nieta») y su nivel.</summary>
    public static (string Ruta, int Nivel) RutaYNivel(Familia familia, IReadOnlyDictionary<Guid, Familia> porId)
    {
        var nombres = new List<string>();
        var actual = familia;
        var visitados = new HashSet<Guid>();
        while (actual is not null && visitados.Add(actual.Id))
        {
            nombres.Insert(0, actual.Nombre);
            actual = actual.PadreId is Guid p && porId.TryGetValue(p, out var padre) ? padre : null;
        }

        return (string.Join(" > ", nombres), nombres.Count - 1);
    }

    /// <summary>¿Es <paramref name="posibleAncestro"/> ancestro (o el mismo) de <paramref name="familiaId"/>?</summary>
    public static bool EsAncestro(Guid posibleAncestro, Guid familiaId, IReadOnlyDictionary<Guid, Familia> porId)
    {
        var actual = porId.TryGetValue(familiaId, out var f) ? f : null;
        var visitados = new HashSet<Guid>();
        while (actual is not null && visitados.Add(actual.Id))
        {
            if (actual.Id == posibleAncestro)
            {
                return true;
            }

            actual = actual.PadreId is Guid p && porId.TryGetValue(p, out var padre) ? padre : null;
        }

        return false;
    }

    /// <summary>La familia y todas las que cuelgan de ella, a cualquier nivel.</summary>
    public static IReadOnlyList<Familia> ConSubfamilias(Guid familiaId, IEnumerable<Familia> todas)
    {
        ArgumentNullException.ThrowIfNull(todas);
        var lista = todas as IReadOnlyCollection<Familia> ?? todas.ToList();
        var porPadre = lista.Where(f => f.PadreId is not null).ToLookup(f => f.PadreId!.Value);
        var resultado = lista.Where(f => f.Id == familiaId).ToList();
        var vistas = resultado.Select(f => f.Id).ToHashSet();
        for (var i = 0; i < resultado.Count; i++)
        {
            resultado.AddRange(porPadre[resultado[i].Id].Where(f => vistas.Add(f.Id)));
        }

        return resultado;
    }

    /// <summary>
    /// La familia que alguien ha escrito en un fichero: por su código, por su ruta («Fruta &gt; Cítricos», también con «/» o «›»)
    /// o por su nombre si solo la tiene una. Null si no hay ninguna o si el nombre es de varias.
    /// </summary>
    public static FamiliaDto? Buscar(IReadOnlyCollection<FamiliaDto> familias, string? texto)
    {
        ArgumentNullException.ThrowIfNull(familias);
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var limpio = texto.Trim();
        bool Igual(string? a, string b) => string.Equals(TextoPlano.SinAcentos(a ?? ""), TextoPlano.SinAcentos(b), StringComparison.OrdinalIgnoreCase);
        if (familias.FirstOrDefault(f => Igual(f.Codigo, limpio)) is { } porCodigo)
        {
            return porCodigo;
        }

        var ruta = string.Join(" > ", limpio.Split(SeparadoresRuta, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        if (familias.FirstOrDefault(f => Igual(f.RutaCompleta, ruta)) is { } porRuta)
        {
            return porRuta;
        }

        var porNombre = familias.Where(f => Igual(f.Nombre, limpio)).ToList();
        return porNombre.Count == 1 ? porNombre[0] : null;
    }
}

/// <summary>Lo que se comprueba al dar de alta o cambiar una familia.</summary>
internal static class ReglasFamilia
{
    public static readonly Error NoEncontrada = Error.NoEncontrado("familia.no_encontrada", "La familia no existe.");

    /// <summary>El siguiente código libre: el mayor de los numéricos más uno, con tres cifras como poco («001»).</summary>
    public static string SiguienteCodigo(IEnumerable<string?> existentes) =>
        CodigosArticulo.Siguiente(existentes.OfType<string>(), "").PadLeft(3, '0');

    /// <summary>El código no lo tiene otra familia del grupo, ni el nombre otra de las que cuelgan del mismo sitio.</summary>
    public static Error? Unica(IReadOnlyList<Familia> todas, Guid? actual, string? codigo, string nombre, Guid? padreId, bool mirarNombre)
    {
        var otras = todas.Where(f => f.Id != actual).ToList();
        if (!string.IsNullOrWhiteSpace(codigo) && otras.Find(f => string.Equals(f.Codigo, codigo.Trim(), StringComparison.OrdinalIgnoreCase)) is { } conCodigo)
        {
            return Error.Conflicto("familia.codigo_duplicado", $"El código «{codigo.Trim()}» ya lo tiene la familia «{conCodigo.Nombre}».");
        }

        return mirarNombre && otras.Exists(f => f.PadreId == padreId && string.Equals(f.Nombre, nombre?.Trim(), StringComparison.OrdinalIgnoreCase))
            ? Error.Conflicto("familia.nombre_duplicado", padreId is { } p && todas.FirstOrDefault(f => f.Id == p) is { } padre
                ? $"«{padre.Nombre}» ya tiene una subfamilia «{nombre!.Trim()}»."
                : $"Ya hay una familia «{nombre!.Trim()}».")
            : null;
    }

    /// <summary>La familia de la que se cuelga existe y, si la que cuelga está activa, también lo está.</summary>
    public static Error? Padre(Guid? padreId, bool activa, IReadOnlyDictionary<Guid, Familia> porId)
    {
        if (padreId is not { } id)
        {
            return null;
        }

        return !porId.TryGetValue(id, out var padre) ? Error.Validacion("familia.padre_no_encontrado", "La familia de la que cuelga no existe.")
            : activa && !padre.Activo ? Error.Validacion("familia.padre_de_baja", $"«{padre.Nombre}» está de baja: reactívala antes o cuelga la familia de otra.")
            : null;
    }

    /// <summary>Las características que añade existen en el catálogo y no están de baja, salvo las que ya tenía.</summary>
    public static async Task<Error?> CaracteristicasAsync(IRepositorioCaracteristicas repositorio, Guid grupoId, IReadOnlyList<CaracteristicaDeFamilia>? pedidas,
        Familia? actual, CancellationToken ct)
    {
        var tenia = actual?.Caracteristicas.Select(c => c.CaracteristicaId).ToHashSet() ?? [];
        var nuevas = (pedidas ?? []).Where(c => !tenia.Contains(c.CaracteristicaId)).ToList();
        if (nuevas.Count == 0)
        {
            return null;
        }

        var porId = (await repositorio.ListarAsync(grupoId, ct).ConfigureAwait(false)).ToDictionary(c => c.Id);
        foreach (var nueva in nuevas)
        {
            if (!porId.TryGetValue(nueva.CaracteristicaId, out var c))
            {
                return Error.Validacion("familia.caracteristica_desconocida", "Una de las características no existe: vuelve a elegirla.");
            }

            if (!c.Activa)
            {
                return Error.Validacion("familia.caracteristica_de_baja", $"La característica «{c.Nombre}» está de baja: reactívala para usarla.");
            }
        }

        return null;
    }

    /// <summary>
    /// Los IVA de la familia existen en el catálogo de la empresa, su unidad en el maestro y su código de mercancía es de los que valen. Lo que ya tenía se conserva
    /// aunque en esta empresa no exista o esté de baja: la familia es de todo el grupo.
    /// </summary>
    public static async Task<Resultado<ValoresFamilia>> ValoresAsync(ICatalogoIvaEmpresa catalogo, MaestroUnidades unidades, MaestroMercancias mercancias, Guid grupoId,
        ValoresFamilia? valores, Familia? actual, CancellationToken ct)
    {
        var normales = (valores ?? new ValoresFamilia()).Normalizar();
        if (normales.EsFallo)
        {
            return normales;
        }

        var v = normales.Valor;
        if (v.CodigoIva is not null || v.CodigoIvaCompra is not null)
        {
            var iva = await catalogo.ObtenerAsync(ct).ConfigureAwait(false);
            if (v.CodigoIva is not null && iva.ParaVenta(v.CodigoIva, actual?.CodigoIvaDefecto) is { EsFallo: true } venta)
            {
                return Resultado.Fallo<ValoresFamilia>(venta.Error);
            }

            if (v.CodigoIvaCompra is not null && iva.ParaCompra(v.CodigoIvaCompra, actual?.CodigoIvaCompraDefecto) is { EsFallo: true } compra)
            {
                return Resultado.Fallo<ValoresFamilia>(compra.Error);
            }
        }

        if (v.CodigoIntrastat != actual?.CodigoIntrastat && await mercancias.RevisarAsync(grupoId, v.CodigoIntrastat, ct: ct).ConfigureAwait(false) is { EsFallo: true } mercancia)
        {
            return Resultado.Fallo<ValoresFamilia>(mercancia.Error);
        }

        var unidad = await unidades.DeFamiliaAsync(grupoId, v.Unidad, actual?.Unidad, ct).ConfigureAwait(false);
        return unidad.EsFallo ? Resultado.Fallo<ValoresFamilia>(unidad.Error) : Resultado.Ok(v with { Unidad = unidad.Valor });
    }
}

/// <summary>Caso de uso: crear una familia (o subfamilia si se indica padre).</summary>
public sealed class CrearFamilia
{
    private readonly IRepositorioFamilias _familias;
    private readonly ICatalogoIvaEmpresa _iva;
    private readonly MaestroUnidades _unidades;
    private readonly MaestroMercancias _mercancias;
    private readonly IRepositorioCaracteristicas _caracteristicas;
    private readonly IUnidadDeTrabajoCatalogo _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public CrearFamilia(IRepositorioFamilias familias, ICatalogoIvaEmpresa iva, MaestroUnidades unidades, MaestroMercancias mercancias, IRepositorioCaracteristicas caracteristicas,
        IUnidadDeTrabajoCatalogo unidadDeTrabajo, IReloj reloj)
    {
        _caracteristicas = caracteristicas;
        _iva = iva;
        _familias = familias;
        _unidades = unidades;
        _mercancias = mercancias;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado<FamiliaDto>> EjecutarAsync(Guid grupoId, DatosFamilia datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        await _unidadDeTrabajo.BloquearAsync(Turnos.De("familia", grupoId), ct).ConfigureAwait(false);
        var todas = await _familias.ListarTodasAsync(grupoId, ct).ConfigureAwait(false);
        var porId = todas.ToDictionary(f => f.Id);
        if ((ReglasFamilia.Padre(datos.PadreId, true, porId) ?? ReglasFamilia.Unica(todas, null, datos.Codigo, datos.Nombre, datos.PadreId, true)
            ?? await ReglasFamilia.CaracteristicasAsync(_caracteristicas, grupoId, datos.Caracteristicas, null, ct).ConfigureAwait(false)) is { } error)
        {
            return Resultado.Fallo<FamiliaDto>(error);
        }

        var valores = await ReglasFamilia.ValoresAsync(_iva, _unidades, _mercancias, grupoId, datos.Valores, null, ct).ConfigureAwait(false);
        if (valores.EsFallo)
        {
            return Resultado.Fallo<FamiliaDto>(valores.Error);
        }

        var codigo = string.IsNullOrWhiteSpace(datos.Codigo) ? ReglasFamilia.SiguienteCodigo(todas.Select(f => f.Codigo)) : datos.Codigo;
        var familia = Familia.Crear(grupoId, datos.Nombre, datos.PadreId, codigo, _reloj);
        var resto = familia.EsFallo ? familia : familia.Valor.Actualizar(datos.Nombre, codigo, datos.Observaciones, _reloj);
        if (resto.EsCorrecto)
        {
            resto = familia.Valor.EstablecerValores(valores.Valor, _reloj);
        }

        if (resto.EsCorrecto)
        {
            resto = familia.Valor.EstablecerCaracteristicas(datos.Caracteristicas, _reloj);
        }

        if (resto.EsFallo)
        {
            return Resultado.Fallo<FamiliaDto>(resto.Error);
        }

        await _mercancias.GuardarNuevosAsync([familia.Valor.CodigoIntrastat], ct).ConfigureAwait(false);
        _familias.Agregar(familia.Valor);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        porId[familia.Valor.Id] = familia.Valor;
        return Resultado.Ok(FamiliaDto.Desde(familia.Valor, porId));
    }
}

/// <summary>
/// Caso de uso: actualizar una familia. Si cambia su nombre, cambia también donde está escrito (artículos, reglas de
/// contabilización y documentos pendientes de contabilizar de todas las empresas).
/// </summary>
public sealed class ActualizarFamilia
{
    private readonly IRepositorioFamilias _familias;
    private readonly ICatalogoIvaEmpresa _iva;
    private readonly MaestroUnidades _unidades;
    private readonly MaestroMercancias _mercancias;
    private readonly IRepositorioCaracteristicas _caracteristicas;
    private readonly IUnidadDeTrabajoCatalogo _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public ActualizarFamilia(IRepositorioFamilias familias, ICatalogoIvaEmpresa iva, MaestroUnidades unidades, MaestroMercancias mercancias, IRepositorioCaracteristicas caracteristicas,
        IUnidadDeTrabajoCatalogo unidadDeTrabajo, IReloj reloj)
    {
        _caracteristicas = caracteristicas;
        _iva = iva;
        _familias = familias;
        _unidades = unidades;
        _mercancias = mercancias;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado<FamiliaDto>> EjecutarAsync(Guid familiaId, DatosFamilia datos, bool activo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var familia = await _familias.ObtenerPorIdAsync(familiaId, ct).ConfigureAwait(false);
        if (familia is null)
        {
            return Resultado.Fallo<FamiliaDto>(ReglasFamilia.NoEncontrada);
        }

        await _unidadDeTrabajo.BloquearAsync(Turnos.De("familia", familia.GrupoId), ct).ConfigureAwait(false);
        var todas = await _familias.ListarTodasAsync(familia.GrupoId, ct).ConfigureAwait(false);
        var porId = todas.ToDictionary(f => f.Id);
        var anterior = familia.Nombre;
        var cambiaNombre = !string.Equals(anterior, datos.Nombre?.Trim(), StringComparison.Ordinal);
        var cambiaDeSitio = datos.PadreId != familia.PadreId;
        if (cambiaDeSitio && datos.PadreId is { } nuevoPadre && ArbolFamilias.EsAncestro(familiaId, nuevoPadre, porId))
        {
            return Resultado.Fallo<FamiliaDto>(Error.Validacion("familia.ciclo", "No se puede mover una familia dentro de una de sus subfamilias."));
        }

        // Lo que ya estaba así (dos hermanas con el mismo nombre, activa bajo una de baja) no impide guardar el resto.
        var error = cambiaDeSitio || (activo && !familia.Activo) ? ReglasFamilia.Padre(datos.PadreId, activo, porId) : null;
        error ??= ReglasFamilia.Unica(todas, familiaId, datos.Codigo, datos.Nombre!, datos.PadreId,
            cambiaDeSitio || !string.Equals(anterior, datos.Nombre?.Trim(), StringComparison.OrdinalIgnoreCase));
        error ??= await ReglasFamilia.CaracteristicasAsync(_caracteristicas, familia.GrupoId, datos.Caracteristicas, familia, ct).ConfigureAwait(false);
        if (error is not null)
        {
            return Resultado.Fallo<FamiliaDto>(error);
        }

        var valores = await ReglasFamilia.ValoresAsync(_iva, _unidades, _mercancias, familia.GrupoId, datos.Valores, familia, ct).ConfigureAwait(false);
        if (valores.EsFallo)
        {
            return Resultado.Fallo<FamiliaDto>(valores.Error);
        }

        var r = familia.Actualizar(datos.Nombre, datos.Codigo, datos.Observaciones, _reloj);
        if (r.EsCorrecto)
        {
            r = familia.EstablecerValores(valores.Valor, _reloj);
        }

        if (r.EsCorrecto)
        {
            r = familia.EstablecerCaracteristicas(datos.Caracteristicas, _reloj);
        }

        if (r.EsCorrecto && cambiaDeSitio)
        {
            r = familia.Reubicar(datos.PadreId, _reloj);
        }

        if (r.EsFallo)
        {
            return Resultado.Fallo<FamiliaDto>(r.Error);
        }

        if (activo)
        {
            familia.Activar(_reloj);
        }
        else if (familia.Activo)
        {
            BajasFamilias.DarDeBaja(familiaId, todas, _reloj);
        }

        if (cambiaNombre)
        {
            var quedaOtra = todas.Any(f => f.Id != familiaId && string.Equals(f.Nombre, anterior, StringComparison.OrdinalIgnoreCase));
            await _familias.RenombrarAsync(familiaId, anterior, familia.Nombre, quedaOtra, ct).ConfigureAwait(false);
        }

        await _mercancias.GuardarNuevosAsync([familia.CodigoIntrastat], ct).ConfigureAwait(false);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(FamiliaDto.Desde(familia, porId));
    }
}

/// <summary>
/// Dar de baja, reactivar o eliminar familias. De baja, no se ofrece a los artículos nuevos y los que la tienen la
/// conservan; sus subfamilias van con ella. Solo se elimina la que no se usa.
/// </summary>
public sealed class BajasFamilias
{
    private readonly IRepositorioFamilias _familias;
    private readonly IComprobadorUso _uso;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    public BajasFamilias(IRepositorioFamilias familias, IComprobadorUso uso, IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _familias = familias;
        _uso = uso;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <param name="activo">False = de baja, con todas sus subfamilias; true = reactivar.</param>
    /// <param name="conSubfamilias">Al reactivar, reactivar también las que cuelgan de ella.</param>
    public async Task<Resultado<BajaDto>> CambiarEstadoAsync(Guid id, bool activo, bool conSubfamilias = false, CancellationToken ct = default)
    {
        var familia = await _familias.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (familia is null)
        {
            return Resultado.Fallo<BajaDto>(ReglasFamilia.NoEncontrada);
        }

        var todas = await _familias.ListarTodasAsync(familia.GrupoId, ct).ConfigureAwait(false);
        if (!activo)
        {
            DarDeBaja(id, todas, _reloj);
        }
        else
        {
            if (ReglasFamilia.Padre(familia.PadreId, true, todas.ToDictionary(f => f.Id)) is { } error)
            {
                return Resultado.Fallo<BajaDto>(error);
            }

            foreach (var f in conSubfamilias ? ArbolFamilias.ConSubfamilias(id, todas) : [familia])
            {
                f.Activar(_reloj);
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new BajaDto(id, false, familia.Activo));
    }

    public async Task<Resultado<BajaDto>> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        var familia = await _familias.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (familia is null)
        {
            return Resultado.Fallo<BajaDto>(ReglasFamilia.NoEncontrada);
        }

        var uso = await _uso.BuscarUsoAsync(TiposRegistro.Familia, id, ct).ConfigureAwait(false);
        if (uso is null && await _familias.ReglasConNombreAsync(familia.Nombre, ct).ConfigureAwait(false) > 0)
        {
            // Las reglas van por el nombre: si otra familia se llama igual, siguen siendo suyas.
            var todas = await _familias.ListarTodasAsync(familia.GrupoId, ct).ConfigureAwait(false);
            uso = todas.Any(f => f.Id != id && string.Equals(f.Nombre, familia.Nombre, StringComparison.OrdinalIgnoreCase)) ? null : "reglas de contabilización";
        }

        if (uso is not null)
        {
            return Resultado.Fallo<BajaDto>(Error.Conflicto("familia" + Bajas.SufijoEnUso,
                $"No se puede eliminar la familia porque tiene {uso}. Puedes darla de baja: deja de ofrecerse a los artículos nuevos y los que la tienen la conservan."));
        }

        // Sus cuentas contables y su centro de coste en cada empresa van con ella.
        _familias.Eliminar(familia);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _uso.SoltarArticuloAsync(id, ct).ConfigureAwait(false);
        return Resultado.Ok(new BajaDto(id, true, false));
    }

    internal static void DarDeBaja(Guid id, IReadOnlyList<Familia> todas, IReloj reloj)
    {
        foreach (var f in ArbolFamilias.ConSubfamilias(id, todas).Where(f => f.Activo))
        {
            f.Desactivar(reloj);
        }
    }
}

/// <summary>Caso de uso: leer familias con sus artículos contados (todas, en plano y ordenadas por su ruta, o una).</summary>
public sealed class ListarFamilias
{
    private readonly IRepositorioFamilias _familias;

    public ListarFamilias(IRepositorioFamilias familias) => _familias = familias;

    public async Task<IReadOnlyList<FamiliaDto>> EjecutarAsync(Guid grupoId, CancellationToken ct = default)
    {
        var porId = (await _familias.ListarTodasAsync(grupoId, ct).ConfigureAwait(false)).ToDictionary(f => f.Id);
        var articulos = await _familias.ArticulosPorFamiliaAsync(ct).ConfigureAwait(false);
        return porId.Values
            .Select(f => FamiliaDto.Desde(f, porId, articulos.GetValueOrDefault(f.Id)))
            .OrderBy(f => f.RutaCompleta, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<Resultado<FamiliaDto>> UnaAsync(Guid grupoId, Guid id, CancellationToken ct = default) =>
        (await EjecutarAsync(grupoId, ct).ConfigureAwait(false)).FirstOrDefault(f => f.Id == id) is { } familia
            ? Resultado.Ok(familia)
            : Resultado.Fallo<FamiliaDto>(ReglasFamilia.NoEncontrada);
}

/// <summary>Caso de uso: obtener el árbol de familias (raíces con sus subfamilias anidadas).</summary>
public sealed class ListarArbolFamilias
{
    private readonly IRepositorioFamilias _familias;

    public ListarArbolFamilias(IRepositorioFamilias familias) => _familias = familias;

    public async Task<IReadOnlyList<FamiliaArbolDto>> EjecutarAsync(Guid grupoId, CancellationToken ct = default)
    {
        var todas = await _familias.ListarTodasAsync(grupoId, ct).ConfigureAwait(false);
        var porPadre = todas.ToLookup(f => f.PadreId);

        List<FamiliaArbolDto> Hijos(Guid? padreId) =>
            porPadre[padreId]
                .OrderBy(f => f.Nombre, StringComparer.OrdinalIgnoreCase)
                .Select(f => new FamiliaArbolDto(f.Id, f.Nombre, f.Codigo, f.Activo, Hijos(f.Id)))
                .ToList();

        return Hijos(null);
    }
}
