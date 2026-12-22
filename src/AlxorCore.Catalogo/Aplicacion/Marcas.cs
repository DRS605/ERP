using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Una marca y cuántos artículos la llevan.</summary>
/// <param name="Fabricante">Nombre de su fabricante.</param>
public sealed record MarcaDto(Guid Id, string Nombre, string? Sinonimos, Guid? FabricanteId, string? Fabricante, bool Propia, string? Web, string? Observaciones, bool Activa, int Articulos,
    DateTimeOffset CreadoEn, DateTimeOffset ActualizadoEn);

/// <summary>Un fabricante, con lo que lleva y lo que le falta (véase <see cref="Dominio.Fabricante.DatosPendientes"/>).</summary>
public sealed record FabricanteDto(Guid Id, string Nombre, string? Sinonimos, string? Nif, string? Direccion, string? CodigoPostal, string? Poblacion, string? Provincia, string? Pais,
    string? Telefono, string? Email, string? Web, bool FueraDeLaUe, string? ResponsableNombre, string? ResponsableDireccion, string? ResponsableEmail, string? Observaciones,
    IReadOnlyList<string> DatosPendientes, bool Activo, int Articulos, IReadOnlyList<string> Marcas, DateTimeOffset CreadoEn, DateTimeOffset ActualizadoEn);

/// <summary>Un artículo de una marca o de un fabricante.</summary>
public sealed record ArticuloDeMarcaDto(Guid Id, string? Codigo, string Nombre, string? Familia, string? Marca, string? Fabricante, bool Activo);

/// <summary>Los artículos de una marca o de un fabricante: cuántos son y los primeros.</summary>
public sealed record UsoMarcaDto(int Total, IReadOnlyList<ArticuloDeMarcaDto> Articulos);

/// <summary>Marcas y fabricantes del grupo.</summary>
public interface IRepositorioMarcas
{
    Task<IReadOnlyList<Marca>> MarcasAsync(CancellationToken ct = default);

    Task<Marca?> MarcaAsync(Guid id, CancellationToken ct = default);

    void Agregar(Marca marca);

    void Eliminar(Marca marca);

    Task<IReadOnlyList<Fabricante>> FabricantesAsync(CancellationToken ct = default);

    Task<Fabricante?> FabricanteAsync(Guid id, CancellationToken ct = default);

    void Agregar(Fabricante fabricante);

    void Eliminar(Fabricante fabricante);

    /// <summary>La guarda si no hay otra con su nombre (otra petición puede estar creándola a la vez) y devuelve el id de la que queda.</summary>
    Task<Guid> InsertarSiFaltaAsync(Marca marca, CancellationToken ct = default);

    /// <summary>Lo mismo con un fabricante.</summary>
    Task<Guid> InsertarSiFaltaAsync(Fabricante fabricante, CancellationToken ct = default);

    /// <summary>Cuántos artículos lleva cada marca y cada fabricante.</summary>
    Task<IReadOnlyDictionary<Guid, int>> ArticulosPorMarcaAsync(CancellationToken ct = default);

    Task<IReadOnlyDictionary<Guid, int>> ArticulosPorFabricanteAsync(CancellationToken ct = default);

    /// <summary>Los artículos de una marca o de un fabricante, por nombre.</summary>
    Task<UsoMarcaDto> UsoAsync(Guid? marcaId, Guid? fabricanteId, int maximo, CancellationToken ct = default);

    /// <summary>Pone en los artículos de la marca <paramref name="origen"/> la marca <paramref name="destino"/> y su nombre. La misma = solo el nombre.</summary>
    Task PasarMarcaAsync(Guid origen, Guid destino, string nombre, CancellationToken ct = default);

    /// <summary>Lo mismo con un fabricante.</summary>
    Task PasarFabricanteAsync(Guid origen, Guid destino, string nombre, CancellationToken ct = default);
}

/// <summary>
/// Marcas y fabricantes de los artículos. Un artículo guarda cuál es la suya y su nombre; cambiarlo aquí lo cambia en todos.
/// La que venga escrita y no exista (un fichero, una integración) se crea al guardar el artículo.
/// </summary>
public sealed class MaestroMarcas
{
    /// <summary>Artículos que se enseñan en la ficha.</summary>
    public const int MaximoArticulos = 200;

    private readonly IRepositorioMarcas _repositorio;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    // Las que han aparecido al resolver un artículo y se guardan con él (véase GuardarNuevasAsync).
    private readonly List<Marca> _marcasNuevas = [];
    private readonly List<Fabricante> _fabricantesNuevos = [];
    private List<Marca>? _marcas;
    private List<Fabricante>? _fabricantes;

    public MaestroMarcas(IRepositorioMarcas repositorio, IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    // --- Marcas ---

    public async Task<IReadOnlyList<MarcaDto>> ListarMarcasAsync(bool soloActivas, CancellationToken ct = default)
    {
        var fabricantes = (await _repositorio.FabricantesAsync(ct).ConfigureAwait(false)).ToDictionary(f => f.Id, f => f.Nombre);
        var articulos = await _repositorio.ArticulosPorMarcaAsync(ct).ConfigureAwait(false);
        return (await _repositorio.MarcasAsync(ct).ConfigureAwait(false)).Where(m => !soloActivas || m.Activa)
            .OrderBy(m => m.Clave, StringComparer.Ordinal).Select(m => Vista(m, fabricantes, articulos)).ToList();
    }

    public async Task<Resultado<MarcaDto>> MarcaAsync(Guid id, CancellationToken ct = default) =>
        await _repositorio.MarcaAsync(id, ct).ConfigureAwait(false) is { } m ? Resultado.Ok(await VistaAsync(m, ct).ConfigureAwait(false)) : Resultado.Fallo<MarcaDto>(SinMarca());

    public async Task<Resultado<MarcaDto>> CrearMarcaAsync(Guid grupoId, DatosMarca datos, CancellationToken ct = default)
    {
        var m = Marca.Crear(grupoId, datos, _reloj);
        if ((m.EsFallo ? m.Error : await RevisarAsync(m.Valor, null, ct).ConfigureAwait(false)) is { } error)
        {
            return Resultado.Fallo<MarcaDto>(error);
        }

        _repositorio.Agregar(m.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(m.Valor, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<MarcaDto>> ActualizarMarcaAsync(Guid id, DatosMarca datos, CancellationToken ct = default)
    {
        var m = await _repositorio.MarcaAsync(id, ct).ConfigureAwait(false);
        if (m is null)
        {
            return Resultado.Fallo<MarcaDto>(SinMarca());
        }

        var (nombre, fabricante) = (m.Nombre, m.FabricanteId);
        var r = m.Actualizar(datos, _reloj);
        if ((r.EsFallo ? r.Error : await RevisarAsync(m, fabricante, ct).ConfigureAwait(false)) is { } error)
        {
            return Resultado.Fallo<MarcaDto>(error);
        }

        if (m.Nombre != nombre)
        {
            await _repositorio.PasarMarcaAsync(m.Id, m.Id, m.Nombre, ct).ConfigureAwait(false);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(m, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<MarcaDto>> CambiarEstadoMarcaAsync(Guid id, bool activa, CancellationToken ct = default)
    {
        var m = await _repositorio.MarcaAsync(id, ct).ConfigureAwait(false);
        if (m is null)
        {
            return Resultado.Fallo<MarcaDto>(SinMarca());
        }

        m.CambiarEstado(activa, _reloj);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(m, ct).ConfigureAwait(false));
    }

    public async Task<Resultado> EliminarMarcaAsync(Guid id, CancellationToken ct = default)
    {
        var m = await _repositorio.MarcaAsync(id, ct).ConfigureAwait(false);
        if (m is null)
        {
            return Resultado.Fallo(SinMarca());
        }

        var uso = (await _repositorio.ArticulosPorMarcaAsync(ct).ConfigureAwait(false)).GetValueOrDefault(id);
        if (uso > 0)
        {
            return Resultado.Fallo(Error.Conflicto("marca.en_uso", $"«{m.Nombre}» la {Llevan(uso)}: unifícala con otra o dala de baja para que no se ofrezca."));
        }

        _repositorio.Eliminar(m);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    public async Task<Resultado<UsoMarcaDto>> UsoMarcaAsync(Guid id, CancellationToken ct = default) =>
        await _repositorio.MarcaAsync(id, ct).ConfigureAwait(false) is null
            ? Resultado.Fallo<UsoMarcaDto>(SinMarca())
            : Resultado.Ok(await _repositorio.UsoAsync(id, null, MaximoArticulos, ct).ConfigureAwait(false));

    /// <summary>Junta una marca repetida con otra: sus artículos pasan a la segunda, que se reconoce también por el nombre de la primera.</summary>
    public async Task<Resultado<MarcaDto>> UnificarMarcaAsync(Guid id, Guid destinoId, CancellationToken ct = default)
    {
        var origen = await _repositorio.MarcaAsync(id, ct).ConfigureAwait(false);
        var destino = await _repositorio.MarcaAsync(destinoId, ct).ConfigureAwait(false);
        if (origen is null || destino is null)
        {
            return Resultado.Fallo<MarcaDto>(SinMarca());
        }

        if (id == destinoId)
        {
            return Resultado.Fallo<MarcaDto>(Error.Validacion("marca.unificar_misma", "Elige otra marca con la que unificarla."));
        }

        await _repositorio.PasarMarcaAsync(id, destinoId, destino.Nombre, ct).ConfigureAwait(false);
        foreach (var nombre in NombresConSinonimos.Separados(origen.Nombre, origen.Sinonimos))
        {
            destino.AgregarSinonimo(nombre, _reloj);
        }

        _repositorio.Eliminar(origen);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(destino, ct).ConfigureAwait(false));
    }

    // --- Fabricantes ---

    public async Task<IReadOnlyList<FabricanteDto>> ListarFabricantesAsync(bool soloActivos, CancellationToken ct = default)
    {
        var marcas = (await _repositorio.MarcasAsync(ct).ConfigureAwait(false)).ToLookup(m => m.FabricanteId);
        var articulos = await _repositorio.ArticulosPorFabricanteAsync(ct).ConfigureAwait(false);
        return (await _repositorio.FabricantesAsync(ct).ConfigureAwait(false)).Where(f => !soloActivos || f.Activo)
            .OrderBy(f => f.Clave, StringComparer.Ordinal).Select(f => Vista(f, marcas[f.Id], articulos)).ToList();
    }

    public async Task<Resultado<FabricanteDto>> FabricanteAsync(Guid id, CancellationToken ct = default) =>
        await _repositorio.FabricanteAsync(id, ct).ConfigureAwait(false) is { } f ? Resultado.Ok(await VistaAsync(f, ct).ConfigureAwait(false)) : Resultado.Fallo<FabricanteDto>(SinFabricante());

    public async Task<Resultado<FabricanteDto>> CrearFabricanteAsync(Guid grupoId, DatosFabricante datos, CancellationToken ct = default)
    {
        var f = Fabricante.Crear(grupoId, datos, _reloj);
        if ((f.EsFallo ? f.Error : await RevisarAsync(f.Valor, ct).ConfigureAwait(false)) is { } error)
        {
            return Resultado.Fallo<FabricanteDto>(error);
        }

        _repositorio.Agregar(f.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(f.Valor, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<FabricanteDto>> ActualizarFabricanteAsync(Guid id, DatosFabricante datos, CancellationToken ct = default)
    {
        var f = await _repositorio.FabricanteAsync(id, ct).ConfigureAwait(false);
        if (f is null)
        {
            return Resultado.Fallo<FabricanteDto>(SinFabricante());
        }

        var nombre = f.Nombre;
        var r = f.Actualizar(datos, _reloj);
        if ((r.EsFallo ? r.Error : await RevisarAsync(f, ct).ConfigureAwait(false)) is { } error)
        {
            return Resultado.Fallo<FabricanteDto>(error);
        }

        if (f.Nombre != nombre)
        {
            await _repositorio.PasarFabricanteAsync(f.Id, f.Id, f.Nombre, ct).ConfigureAwait(false);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(f, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<FabricanteDto>> CambiarEstadoFabricanteAsync(Guid id, bool activo, CancellationToken ct = default)
    {
        var f = await _repositorio.FabricanteAsync(id, ct).ConfigureAwait(false);
        if (f is null)
        {
            return Resultado.Fallo<FabricanteDto>(SinFabricante());
        }

        f.CambiarEstado(activo, _reloj);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(f, ct).ConfigureAwait(false));
    }

    public async Task<Resultado> EliminarFabricanteAsync(Guid id, CancellationToken ct = default)
    {
        var f = await _repositorio.FabricanteAsync(id, ct).ConfigureAwait(false);
        if (f is null)
        {
            return Resultado.Fallo(SinFabricante());
        }

        var uso = (await _repositorio.ArticulosPorFabricanteAsync(ct).ConfigureAwait(false)).GetValueOrDefault(id);
        var marcas = (await _repositorio.MarcasAsync(ct).ConfigureAwait(false)).Where(m => m.FabricanteId == id).Select(m => m.Nombre).ToList();
        if (uso > 0 || marcas.Count > 0)
        {
            var quien = uso > 0 ? $"lo {Llevan(uso)}" : marcas.Count == 1 ? $"es el de la marca {marcas[0]}" : $"es el de {marcas.Count} marcas";
            return Resultado.Fallo(Error.Conflicto("fabricante.en_uso", $"«{f.Nombre}» {quien}: unifícalo con otro o dalo de baja para que no se ofrezca."));
        }

        _repositorio.Eliminar(f);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    public async Task<Resultado<UsoMarcaDto>> UsoFabricanteAsync(Guid id, CancellationToken ct = default) =>
        await _repositorio.FabricanteAsync(id, ct).ConfigureAwait(false) is null
            ? Resultado.Fallo<UsoMarcaDto>(SinFabricante())
            : Resultado.Ok(await _repositorio.UsoAsync(null, id, MaximoArticulos, ct).ConfigureAwait(false));

    /// <summary>Junta un fabricante repetido con otro: sus artículos y sus marcas pasan al segundo.</summary>
    public async Task<Resultado<FabricanteDto>> UnificarFabricanteAsync(Guid id, Guid destinoId, CancellationToken ct = default)
    {
        var origen = await _repositorio.FabricanteAsync(id, ct).ConfigureAwait(false);
        var destino = await _repositorio.FabricanteAsync(destinoId, ct).ConfigureAwait(false);
        if (origen is null || destino is null)
        {
            return Resultado.Fallo<FabricanteDto>(SinFabricante());
        }

        if (id == destinoId)
        {
            return Resultado.Fallo<FabricanteDto>(Error.Validacion("fabricante.unificar_mismo", "Elige otro fabricante con el que unificarlo."));
        }

        await _repositorio.PasarFabricanteAsync(id, destinoId, destino.Nombre, ct).ConfigureAwait(false);
        foreach (var marca in (await _repositorio.MarcasAsync(ct).ConfigureAwait(false)).Where(m => m.FabricanteId == id))
        {
            marca.CambiarFabricante(destinoId, _reloj);
        }

        foreach (var nombre in NombresConSinonimos.Separados(origen.Nombre, origen.Sinonimos))
        {
            destino.AgregarSinonimo(nombre, _reloj);
        }

        _repositorio.Eliminar(origen);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(destino, ct).ConfigureAwait(false));
    }

    // --- En el artículo ---

    /// <summary>
    /// Pone en el artículo la marca y el fabricante de sus datos: por id o, si lo que cambia es el nombre, por él. Una que no
    /// existe se apunta para crearla al guardar (<see cref="GuardarNuevasAsync"/>); una de baja solo vale si ya la llevaba. Al
    /// ponerle una marca, un artículo sin fabricante toma el de ella.
    /// </summary>
    public async Task<Resultado> AplicarAsync(Producto producto, DatosProducto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(producto);
        ArgumentNullException.ThrowIfNull(datos);

        var marcaAnterior = producto.MarcaId;
        if (Cambio(datos.MarcaId, datos.Marca, producto.MarcaId, producto.Marca) is { } cambioMarca)
        {
            var marca = await ElegirMarcaAsync(producto, cambioMarca, ct).ConfigureAwait(false);
            if (marca.EsFallo)
            {
                return Resultado.Fallo(marca.Error);
            }

            producto.EstablecerMarca(marca.Valor?.Id, marca.Valor?.Nombre);
        }

        if (Cambio(datos.FabricanteId, datos.Fabricante, producto.FabricanteId, producto.Fabricante) is { } cambioFabricante)
        {
            var fabricante = await ElegirFabricanteAsync(producto, cambioFabricante, ct).ConfigureAwait(false);
            if (fabricante.EsFallo)
            {
                return Resultado.Fallo(fabricante.Error);
            }

            producto.EstablecerFabricante(fabricante.Valor?.Id, fabricante.Valor?.Nombre);
        }

        if (producto.FabricanteId is null && producto.MarcaId is { } suya && suya != marcaAnterior
            && _marcas?.Find(m => m.Id == suya)?.FabricanteId is { } deLaMarca
            && (await FabricantesAsync(ct).ConfigureAwait(false)).Find(f => f.Id == deLaMarca) is { } quien)
        {
            producto.EstablecerFabricante(quien.Id, quien.Nombre);
        }

        return Resultado.Ok();
    }

    /// <summary>Crea las marcas y los fabricantes nuevos que llevan estos artículos. Se llama justo antes de guardarlos.</summary>
    public async Task GuardarNuevasAsync(IReadOnlyCollection<Producto> articulos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(articulos);
        foreach (var nuevo in _fabricantesNuevos)
        {
            var suyos = articulos.Where(p => p.FabricanteId == nuevo.Id).ToList();
            if (suyos.Count > 0 && await _repositorio.InsertarSiFaltaAsync(nuevo, ct).ConfigureAwait(false) is var id && id != nuevo.Id)
            {
                suyos.ForEach(p => p.EstablecerFabricante(id, nuevo.Nombre));
            }
        }

        foreach (var nueva in _marcasNuevas)
        {
            var suyos = articulos.Where(p => p.MarcaId == nueva.Id).ToList();
            if (suyos.Count > 0 && await _repositorio.InsertarSiFaltaAsync(nueva, ct).ConfigureAwait(false) is var id && id != nueva.Id)
            {
                suyos.ForEach(p => p.EstablecerMarca(id, nueva.Nombre));
            }
        }

        _fabricantesNuevos.Clear();
        _marcasNuevas.Clear();
        (_marcas, _fabricantes) = (null, null);
    }

    private readonly record struct Eleccion(Guid? Id, string? Nombre);

    /// <summary>Qué ha cambiado respecto de lo que lleva el artículo: manda el id y, si es el mismo, el nombre. Null = nada.</summary>
    private static Eleccion? Cambio(Guid? id, string? nombre, Guid? idActual, string? nombreActual)
    {
        id = id == Guid.Empty ? null : id;
        var otroNombre = NombresConSinonimos.Clave(nombre) != NombresConSinonimos.Clave(nombreActual);
        return id != idActual ? new Eleccion(id, id is null && otroNombre ? nombre : null) : otroNombre ? new Eleccion(null, nombre) : null;
    }

    private async Task<Resultado<Marca?>> ElegirMarcaAsync(Producto producto, Eleccion eleccion, CancellationToken ct)
    {
        if (eleccion.Id is null && NombresConSinonimos.Limpiar(eleccion.Nombre) is null)
        {
            return Resultado.Ok<Marca?>(null);
        }

        _marcas ??= (await _repositorio.MarcasAsync(ct).ConfigureAwait(false)).ToList();
        var clave = NombresConSinonimos.Clave(eleccion.Nombre);
        var marca = eleccion.Id is { } id ? _marcas.Find(m => m.Id == id) : _marcas.Find(m => m.SeLlama(clave));
        if (marca is { Activa: false } && marca.Id != producto.MarcaId)
        {
            return Resultado.Fallo<Marca?>(Error.Validacion("marca.de_baja", $"La marca «{marca.Nombre}» está de baja: reactívala en Marcas o elige otra."));
        }

        if (marca is not null || eleccion.Id is not null)
        {
            return marca is null ? Resultado.Fallo<Marca?>(Error.Validacion("producto.marca_no_valida", "La marca indicada no existe.")) : Resultado.Ok<Marca?>(marca);
        }

        var nueva = Marca.Crear(producto.GrupoId, new DatosMarca(eleccion.Nombre), _reloj);
        if (nueva.EsCorrecto)
        {
            _marcas.Add(nueva.Valor);
            _marcasNuevas.Add(nueva.Valor);
        }

        return nueva.EsFallo ? Resultado.Fallo<Marca?>(nueva.Error) : Resultado.Ok<Marca?>(nueva.Valor);
    }

    private async Task<Resultado<Fabricante?>> ElegirFabricanteAsync(Producto producto, Eleccion eleccion, CancellationToken ct)
    {
        if (eleccion.Id is null && NombresConSinonimos.Limpiar(eleccion.Nombre) is null)
        {
            return Resultado.Ok<Fabricante?>(null);
        }

        var fabricantes = await FabricantesAsync(ct).ConfigureAwait(false);
        var clave = NombresConSinonimos.Clave(eleccion.Nombre);
        var fabricante = eleccion.Id is { } id ? fabricantes.Find(f => f.Id == id) : fabricantes.Find(f => f.SeLlama(clave));
        if (fabricante is { Activo: false } && fabricante.Id != producto.FabricanteId)
        {
            return Resultado.Fallo<Fabricante?>(Error.Validacion("fabricante.de_baja", $"El fabricante «{fabricante.Nombre}» está de baja: reactívalo en Fabricantes o elige otro."));
        }

        if (fabricante is not null || eleccion.Id is not null)
        {
            return fabricante is null ? Resultado.Fallo<Fabricante?>(Error.Validacion("producto.fabricante_no_valido", "El fabricante indicado no existe.")) : Resultado.Ok<Fabricante?>(fabricante);
        }

        var nuevo = Fabricante.Crear(producto.GrupoId, new DatosFabricante(eleccion.Nombre), _reloj);
        if (nuevo.EsCorrecto)
        {
            fabricantes.Add(nuevo.Valor);
            _fabricantesNuevos.Add(nuevo.Valor);
        }

        return nuevo.EsFallo ? Resultado.Fallo<Fabricante?>(nuevo.Error) : Resultado.Ok<Fabricante?>(nuevo.Valor);
    }

    private async Task<List<Fabricante>> FabricantesAsync(CancellationToken ct) =>
        _fabricantes ??= (await _repositorio.FabricantesAsync(ct).ConfigureAwait(false)).ToList();

    // Ninguna otra se llama así, y su fabricante existe (uno de baja, solo si ya era el suyo).
    private async Task<Error?> RevisarAsync(Marca m, Guid? fabricanteActual, CancellationToken ct)
    {
        var claves = NombresConSinonimos.Claves(m.Nombre, m.Sinonimos).ToList();
        if ((await _repositorio.MarcasAsync(ct).ConfigureAwait(false)).FirstOrDefault(o => o.Id != m.Id && claves.Exists(o.SeLlama)) is { } otra)
        {
            return Error.Conflicto("marca.duplicada", $"Ya hay una marca con ese nombre: «{otra.Nombre}»{(otra.Activa ? "" : ", de baja")}.");
        }

        if (m.FabricanteId is not { } id || id == fabricanteActual)
        {
            return null;
        }

        var fabricante = await _repositorio.FabricanteAsync(id, ct).ConfigureAwait(false);
        return fabricante is null ? Error.Validacion("marca.fabricante_no_valido", "El fabricante indicado no existe.")
            : fabricante.Activo ? null : Error.Validacion("fabricante.de_baja", $"El fabricante «{fabricante.Nombre}» está de baja: reactívalo o elige otro.");
    }

    private async Task<Error?> RevisarAsync(Fabricante f, CancellationToken ct)
    {
        var claves = NombresConSinonimos.Claves(f.Nombre, f.Sinonimos).ToList();
        return (await _repositorio.FabricantesAsync(ct).ConfigureAwait(false)).FirstOrDefault(o => o.Id != f.Id && claves.Exists(o.SeLlama)) is { } otro
            ? Error.Conflicto("fabricante.duplicado", $"Ya hay un fabricante con ese nombre: «{otro.Nombre}»{(otro.Activo ? "" : ", de baja")}.")
            : null;
    }

    private async Task<MarcaDto> VistaAsync(Marca m, CancellationToken ct)
    {
        var fabricante = m.FabricanteId is { } id ? await _repositorio.FabricanteAsync(id, ct).ConfigureAwait(false) : null;
        return Vista(m, fabricante is null ? [] : new() { [fabricante.Id] = fabricante.Nombre }, await _repositorio.ArticulosPorMarcaAsync(ct).ConfigureAwait(false));
    }

    private async Task<FabricanteDto> VistaAsync(Fabricante f, CancellationToken ct) =>
        Vista(f, (await _repositorio.MarcasAsync(ct).ConfigureAwait(false)).Where(m => m.FabricanteId == f.Id), await _repositorio.ArticulosPorFabricanteAsync(ct).ConfigureAwait(false));

    private static MarcaDto Vista(Marca m, Dictionary<Guid, string> fabricantes, IReadOnlyDictionary<Guid, int> articulos) => new(m.Id, m.Nombre, m.Sinonimos, m.FabricanteId,
        m.FabricanteId is { } f ? fabricantes.GetValueOrDefault(f) : null, m.Propia, m.Web, m.Observaciones, m.Activa, articulos.GetValueOrDefault(m.Id), m.CreadoEn, m.ActualizadoEn);

    private static FabricanteDto Vista(Fabricante f, IEnumerable<Marca> marcas, IReadOnlyDictionary<Guid, int> articulos) => new(f.Id, f.Nombre, f.Sinonimos, f.Nif, f.Direccion, f.CodigoPostal,
        f.Poblacion, f.Provincia, f.Pais, f.Telefono, f.Email, f.Web, f.FueraDeLaUe, f.ResponsableNombre, f.ResponsableDireccion, f.ResponsableEmail, f.Observaciones, f.DatosPendientes, f.Activo,
        articulos.GetValueOrDefault(f.Id), marcas.OrderBy(m => m.Clave, StringComparer.Ordinal).Select(m => m.Nombre).ToList(), f.CreadoEn, f.ActualizadoEn);

    private static string Llevan(int articulos) => articulos == 1 ? "lleva 1 artículo" : $"llevan {articulos} artículos";

    private static Error SinMarca() => Error.NoEncontrado("marca.no_encontrada", "La marca no existe.");

    private static Error SinFabricante() => Error.NoEncontrado("fabricante.no_encontrado", "El fabricante no existe.");
}
