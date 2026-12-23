using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Una característica del catálogo.</summary>
/// <param name="Articulos">Artículos que tienen o han tenido un valor, y variantes que se distinguen por ella.</param>
/// <param name="Familias">Familias que la añaden a sus artículos (sin contar las que la heredan).</param>
public sealed record CaracteristicaDto(
    Guid Id,
    string Nombre,
    TipoCaracteristica Tipo,
    IReadOnlyList<string> Valores,
    bool AdmiteValoresNuevos,
    string? Unidad,
    int Decimales,
    decimal? Minimo,
    decimal? Maximo,
    string? Observaciones,
    bool Activa,
    int Articulos,
    int Familias,
    DateTimeOffset CreadoEn,
    DateTimeOffset ActualizadoEn)
{
    public static CaracteristicaDto Desde(Caracteristica c, int articulos = 0, int familias = 0)
    {
        ArgumentNullException.ThrowIfNull(c);
        return new(c.Id, c.Nombre, c.Tipo, c.Valores, c.AdmiteValoresNuevos, c.Unidad, c.Decimales, c.Minimo, c.Maximo, c.Observaciones, c.Activa,
            articulos, familias, c.CreadoEn, c.ActualizadoEn);
    }
}

/// <summary>Datos para crear o actualizar una característica.</summary>
/// <param name="Valores">Los de una lista, en su orden.</param>
/// <param name="AdmiteValoresNuevos">En una lista, un valor que no está se añade al usarlo.</param>
public sealed record DatosCaracteristica(
    string? Nombre,
    IReadOnlyList<string>? Valores = null,
    bool Activa = true,
    TipoCaracteristica Tipo = TipoCaracteristica.Lista,
    bool AdmiteValoresNuevos = false,
    string? Unidad = null,
    int Decimales = 2,
    decimal? Minimo = null,
    decimal? Maximo = null,
    string? Observaciones = null)
{
    public DefinicionCaracteristica Definicion => new(Nombre, Tipo, Valores, AdmiteValoresNuevos, Unidad, Decimales, Minimo, Maximo, Observaciones);
}

/// <summary>Dónde se usa una característica.</summary>
/// <param name="Valores">Cuántos artículos tienen o han tenido cada valor.</param>
public sealed record UsoCaracteristicaDto(int Articulos, IReadOnlyList<FamiliaConCaracteristicaDto> Familias, IReadOnlyList<UsoValorDto> Valores);

public sealed record FamiliaConCaracteristicaDto(Guid Id, string? Codigo, string RutaCompleta, bool Obligatoria, bool Activo);

public sealed record UsoValorDto(string Valor, int Articulos);

/// <summary>Un artículo y el valor que tiene hoy de una característica.</summary>
/// <param name="Texto">El valor para leerlo: con su unidad, la fecha como 31/12/2026.</param>
/// <param name="Desde">Null en una variante que se distingue por ella.</param>
public sealed record ArticuloConCaracteristicaDto(Guid ProductoId, string? Referencia, string Nombre, bool Activo, string Valor, string Texto, decimal? Numero, DateOnly? Desde);

/// <summary>Cambiar un valor de la lista por otro, también en los artículos que lo tienen.</summary>
public sealed record DatosCambioValor(string? De, string? A);

/// <summary>Cómo queda la característica y en cuántos artículos ha cambiado.</summary>
public sealed record CambioValorDto(CaracteristicaDto Caracteristica, string Valor, int Articulos);

/// <summary>Repositorio de características y de sus valores en los artículos.</summary>
public interface IRepositorioCaracteristicas
{
    Task<Caracteristica?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Todas las del grupo, por nombre, también las de baja.</summary>
    Task<IReadOnlyList<Caracteristica>> ListarAsync(Guid grupoId, CancellationToken ct = default);

    void Agregar(Caracteristica c);

    void Eliminar(Caracteristica c);

    /// <summary>Cuántos artículos tienen o han tenido un valor de cada característica, con las variantes.</summary>
    Task<IReadOnlyDictionary<Guid, int>> ArticulosPorCaracteristicaAsync(CancellationToken ct = default);

    /// <summary>Cuántos artículos tienen o han tenido cada valor de una característica, con las variantes.</summary>
    Task<IReadOnlyList<UsoValorDto>> UsoDeValoresAsync(Guid caracteristicaId, CancellationToken ct = default);

    /// <summary>Los artículos que tienen valor ese día, por nombre. El texto llega como el valor guardado.</summary>
    Task<IReadOnlyList<ArticuloConCaracteristicaDto>> ArticulosConValorAsync(Guid caracteristicaId, DateOnly dia, CancellationToken ct = default);

    /// <summary>Las variantes con ese valor y sus hermanas (las demás variantes de sus plantillas), para cambiarlas.</summary>
    Task<IReadOnlyList<Producto>> VariantesConValorAsync(Guid caracteristicaId, string valor, CancellationToken ct = default);

    /// <summary>Pone el nombre nuevo de la característica en las variantes que se distinguen por ella. Se confirma con el siguiente guardado.</summary>
    Task RenombrarEnVariantesAsync(Guid caracteristicaId, string nombre, CancellationToken ct = default);

    /// <summary>Cambia un valor por otro en los artículos, también en su histórico. Se confirma con el siguiente guardado.</summary>
    Task CambiarValorEnArticulosAsync(Guid caracteristicaId, string de, string a, CancellationToken ct = default);

    /// <summary>Los valores de un artículo, con su histórico.</summary>
    Task<IReadOnlyList<CaracteristicaArticulo>> ValoresDeArticuloAsync(Guid productoId, CancellationToken ct = default);

    /// <summary>Los de todos los artículos, con su histórico.</summary>
    Task<IReadOnlyList<CaracteristicaArticulo>> TodosLosValoresAsync(CancellationToken ct = default);

    void AgregarValor(CaracteristicaArticulo valor);

    void QuitarValor(CaracteristicaArticulo valor);
}

/// <summary>Reglas comunes de las características.</summary>
internal static class ReglasCaracteristica
{
    public static readonly Error NoEncontrada = Error.NoEncontrado("caracteristica.no_encontrada", "La característica no existe.");

    public static DateOnly Hoy(IReloj reloj) => reloj.Hoy;

    /// <summary>Dos características no se pueden llamar igual, sin distinguir mayúsculas ni acentos.</summary>
    public static Error? Unica(IEnumerable<Caracteristica> todas, Guid? actual, string? nombre) =>
        todas.FirstOrDefault(c => c.Id != actual && c.SeLlama(nombre)) is { } otra
            ? Error.Conflicto("caracteristica.nombre_duplicado", $"Ya hay una característica «{otra.Nombre}»{(otra.Activa ? "" : ", de baja")}.")
            : null;

    public static string Contar(int articulos) => articulos == 1 ? "1 artículo" : $"{articulos} artículos";
}

/// <summary>Caso de uso: listar las características del catálogo, o una con todo lo que la usa.</summary>
public sealed class ListarCaracteristicas
{
    private readonly IRepositorioCaracteristicas _repo;
    private readonly IRepositorioFamilias _familias;
    private readonly IReloj _reloj;

    public ListarCaracteristicas(IRepositorioCaracteristicas repo, IRepositorioFamilias familias, IReloj reloj)
    {
        _repo = repo;
        _familias = familias;
        _reloj = reloj;
    }

    public async Task<IReadOnlyList<CaracteristicaDto>> EjecutarAsync(Guid grupoId, CancellationToken ct = default)
    {
        var todas = await _repo.ListarAsync(grupoId, ct).ConfigureAwait(false);
        var articulos = await _repo.ArticulosPorCaracteristicaAsync(ct).ConfigureAwait(false);
        var familias = (await _familias.ListarTodasAsync(grupoId, ct).ConfigureAwait(false))
            .SelectMany(f => f.Caracteristicas).GroupBy(c => c.CaracteristicaId).ToDictionary(g => g.Key, g => g.Count());
        return todas.Select(c => CaracteristicaDto.Desde(c, articulos.GetValueOrDefault(c.Id), familias.GetValueOrDefault(c.Id))).ToList();
    }

    public async Task<Resultado<CaracteristicaDto>> UnaAsync(Guid id, CancellationToken ct = default)
    {
        var c = await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (c is null)
        {
            return Resultado.Fallo<CaracteristicaDto>(ReglasCaracteristica.NoEncontrada);
        }

        var articulos = await _repo.ArticulosPorCaracteristicaAsync(ct).ConfigureAwait(false);
        var familias = await _familias.ListarTodasAsync(c.GrupoId, ct).ConfigureAwait(false);
        return Resultado.Ok(CaracteristicaDto.Desde(c, articulos.GetValueOrDefault(id), familias.Count(f => f.Caracteristicas.Any(x => x.CaracteristicaId == id))));
    }

    public async Task<Resultado<UsoCaracteristicaDto>> UsoAsync(Guid id, CancellationToken ct = default)
    {
        var c = await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (c is null)
        {
            return Resultado.Fallo<UsoCaracteristicaDto>(ReglasCaracteristica.NoEncontrada);
        }

        var porId = (await _familias.ListarTodasAsync(c.GrupoId, ct).ConfigureAwait(false)).ToDictionary(f => f.Id);
        var familias = porId.Values
            .Select(f => (Familia: f, Lleva: f.Caracteristicas.FirstOrDefault(x => x.CaracteristicaId == id)))
            .Where(x => x.Lleva is not null)
            .Select(x => new FamiliaConCaracteristicaDto(x.Familia.Id, x.Familia.Codigo, ArbolFamilias.RutaYNivel(x.Familia, porId).Ruta, x.Lleva!.Obligatoria, x.Familia.Activo))
            .OrderBy(f => f.RutaCompleta, StringComparer.OrdinalIgnoreCase).ToList();
        var articulos = await _repo.ArticulosPorCaracteristicaAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new UsoCaracteristicaDto(articulos.GetValueOrDefault(id), familias, await _repo.UsoDeValoresAsync(id, ct).ConfigureAwait(false)));
    }

    /// <summary>Los artículos que tienen hoy un valor, y cuál.</summary>
    public async Task<Resultado<IReadOnlyList<ArticuloConCaracteristicaDto>>> ArticulosAsync(Guid id, CancellationToken ct = default)
    {
        var c = await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (c is null)
        {
            return Resultado.Fallo<IReadOnlyList<ArticuloConCaracteristicaDto>>(ReglasCaracteristica.NoEncontrada);
        }

        var articulos = await _repo.ArticulosConValorAsync(id, ReglasCaracteristica.Hoy(_reloj), ct).ConfigureAwait(false);
        return Resultado.Ok<IReadOnlyList<ArticuloConCaracteristicaDto>>(articulos.Select(a => a with { Texto = c.Texto(a.Valor) }).ToList());
    }
}

/// <summary>Caso de uso: crear una característica.</summary>
public sealed class CrearCaracteristica
{
    private readonly IRepositorioCaracteristicas _repo;
    private readonly IUnidadDeTrabajoCatalogo _uow;
    private readonly IReloj _reloj;

    public CrearCaracteristica(IRepositorioCaracteristicas repo, IUnidadDeTrabajoCatalogo uow, IReloj reloj)
    {
        _repo = repo;
        _uow = uow;
        _reloj = reloj;
    }

    public async Task<Resultado<CaracteristicaDto>> EjecutarAsync(Guid grupoId, DatosCaracteristica datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var creada = Caracteristica.Crear(grupoId, datos.Definicion, _reloj);
        if (creada.EsFallo)
        {
            return Resultado.Fallo<CaracteristicaDto>(creada.Error);
        }

        if (ReglasCaracteristica.Unica(await _repo.ListarAsync(grupoId, ct).ConfigureAwait(false), null, datos.Nombre) is { } error)
        {
            return Resultado.Fallo<CaracteristicaDto>(error);
        }

        if (!datos.Activa)
        {
            creada.Valor.CambiarEstado(false, _reloj);
        }

        _repo.Agregar(creada.Valor);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CaracteristicaDto.Desde(creada.Valor));
    }
}

/// <summary>
/// Caso de uso: actualizar una característica. Con valores en los artículos no cambia de tipo ni pierde valores que tengan: un
/// valor se cambia por otro con <see cref="CambiarValorAsync"/>, que lo lleva a los artículos.
/// </summary>
public sealed class ActualizarCaracteristica
{
    private readonly IRepositorioCaracteristicas _repo;
    private readonly IRepositorioProductos _productos;
    private readonly ListarCaracteristicas _lista;
    private readonly IUnidadDeTrabajoCatalogo _uow;
    private readonly IReloj _reloj;

    public ActualizarCaracteristica(IRepositorioCaracteristicas repo, IRepositorioProductos productos, ListarCaracteristicas lista, IUnidadDeTrabajoCatalogo uow, IReloj reloj)
    {
        _productos = productos;
        _repo = repo;
        _lista = lista;
        _uow = uow;
        _reloj = reloj;
    }

    public async Task<Resultado<CaracteristicaDto>> EjecutarAsync(Guid id, DatosCaracteristica datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var c = await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (c is null)
        {
            return Resultado.Fallo<CaracteristicaDto>(ReglasCaracteristica.NoEncontrada);
        }

        if (!c.SeLlama(datos.Nombre) && ReglasCaracteristica.Unica(await _repo.ListarAsync(c.GrupoId, ct).ConfigureAwait(false), id, datos.Nombre) is { } repetida)
        {
            return Resultado.Fallo<CaracteristicaDto>(repetida);
        }

        var usos = await _repo.UsoDeValoresAsync(id, ct).ConfigureAwait(false);
        if (usos.Count > 0 && datos.Tipo != c.Tipo)
        {
            return Resultado.Fallo<CaracteristicaDto>(Error.Conflicto("caracteristica.tipo_en_uso",
                $"No se puede cambiar el tipo de «{c.Nombre}»: hay artículos con valores del tipo que tiene."));
        }

        var anterior = c.Nombre;
        var r = c.Actualizar(datos.Definicion, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<CaracteristicaDto>(r.Error);
        }

        if (c.Tipo == TipoCaracteristica.Lista && usos.FirstOrDefault(u => !c.Valores.Contains(u.Valor)) is { } falta)
        {
            // Escrito de otra forma (mayúsculas o acentos) también es un cambio de valor: se lleva a los artículos.
            return Resultado.Fallo<CaracteristicaDto>(Error.Conflicto("caracteristica.valor_en_uso",
                $"«{falta.Valor}» no se puede quitar: {(falta.Articulos == 1 ? "lo tiene o lo ha tenido" : "lo tienen o lo han tenido")} {ReglasCaracteristica.Contar(falta.Articulos)}. Cámbialo por otro valor."));
        }

        c.CambiarEstado(datos.Activa, _reloj);
        if (c.Nombre != anterior)
        {
            await _repo.RenombrarEnVariantesAsync(id, c.Nombre, ct).ConfigureAwait(false);
        }

        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await _lista.UnaAsync(id, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Cambia un valor de la lista por otro y lo lleva a los artículos, a su histórico y a las variantes (con el nombre que
    /// tomaron de él). Si el nuevo ya está en la lista, los dos quedan en uno.
    /// </summary>
    public async Task<Resultado<CambioValorDto>> CambiarValorAsync(Guid id, DatosCambioValor datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var c = await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (c is null)
        {
            return Resultado.Fallo<CambioValorDto>(ReglasCaracteristica.NoEncontrada);
        }

        var de = c.Valores.Find(v => Caracteristica.Igual(v, datos.De)) ?? "";
        var a = c.CambiarValor(datos.De, datos.A, _reloj);
        if (a.EsFallo)
        {
            return Resultado.Fallo<CambioValorDto>(a.Error);
        }

        var cuantos = (await _repo.UsoDeValoresAsync(id, ct).ConfigureAwait(false)).FirstOrDefault(u => u.Valor == de)?.Articulos ?? 0;
        if (de != a.Valor && cuantos > 0)
        {
            var variantes = await _repo.VariantesConValorAsync(id, de, ct).ConfigureAwait(false);
            var plantillas = (await _productos.PorVariosIdsAsync(variantes.Select(v => v.ProductoPadreId!.Value).Distinct().ToList(), ct).ConfigureAwait(false))
                .ToDictionary(p => p.Id, p => p.Nombre);
            foreach (var hermanas in variantes.GroupBy(v => v.ProductoPadreId!.Value))
            {
                var lista = hermanas.ToList();
                foreach (var variante in lista)
                {
                    variante.CambiarValorVariante(id, de, a.Valor, plantillas.GetValueOrDefault(hermanas.Key), _reloj);
                }

                if (Repetida(lista) is { } repetida)
                {
                    return Resultado.Fallo<CambioValorDto>(Error.Conflicto("variante.repetida",
                        $"«{de}» y «{a.Valor}» no se pueden unir: «{repetida.Nombre}» ({repetida.Referencia}) quedaría igual que otra variante."));
                }
            }

            await _repo.CambiarValorEnArticulosAsync(id, de, a.Valor, ct).ConfigureAwait(false);
        }

        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        var queda = await _lista.UnaAsync(id, ct).ConfigureAwait(false);
        return Resultado.Ok(new CambioValorDto(queda.Valor, a.Valor, de == a.Valor ? 0 : cuantos));
    }

    private static Producto? Repetida(List<Producto> hermanas)
    {
        for (var i = 1; i < hermanas.Count; i++)
        {
            var atributos = hermanas[i].AtributosEnOrden.Select(x => new AtributoArticulo(x.Nombre, x.Valor, x.CaracteristicaId)).ToList();
            if (hermanas.Take(i).Any(h => h.EsLaVariante(atributos)))
            {
                return hermanas[i];
            }
        }

        return null;
    }
}

/// <summary>Dar de baja, reactivar o eliminar características. Solo se elimina la que no se usa.</summary>
public sealed class BajasCaracteristicas
{
    private readonly IRepositorioCaracteristicas _repo;
    private readonly ListarCaracteristicas _lista;
    private readonly IUnidadDeTrabajoCatalogo _uow;
    private readonly IReloj _reloj;

    public BajasCaracteristicas(IRepositorioCaracteristicas repo, ListarCaracteristicas lista, IUnidadDeTrabajoCatalogo uow, IReloj reloj)
    {
        _repo = repo;
        _lista = lista;
        _uow = uow;
        _reloj = reloj;
    }

    /// <summary>De baja no se ofrece y nadie está obligado a tenerla; los artículos que tienen valor lo conservan.</summary>
    public async Task<Resultado<CaracteristicaDto>> CambiarEstadoAsync(Guid id, bool activa, CancellationToken ct = default)
    {
        var c = await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (c is null)
        {
            return Resultado.Fallo<CaracteristicaDto>(ReglasCaracteristica.NoEncontrada);
        }

        c.CambiarEstado(activa, _reloj);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await _lista.UnaAsync(id, ct).ConfigureAwait(false);
    }

    public async Task<Resultado> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        var c = await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (c is null)
        {
            return Resultado.Fallo(ReglasCaracteristica.NoEncontrada);
        }

        var uso = (await _lista.UsoAsync(id, ct).ConfigureAwait(false)).Valor;
        if (uso.Articulos > 0 || uso.Familias.Count > 0)
        {
            var donde = uso.Articulos > 0 ? $"valores en {ReglasCaracteristica.Contar(uso.Articulos)}" : $"familias que la llevan ({string.Join(", ", uso.Familias.Take(3).Select(f => f.RutaCompleta))})";
            return Resultado.Fallo(Error.Conflicto("caracteristica" + Bajas.SufijoEnUso,
                $"No se puede eliminar «{c.Nombre}» porque ya tiene {donde}. Puedes darla de baja: dejará de ofrecerse y se conserva lo que hay."));
        }

        _repo.Eliminar(c);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
