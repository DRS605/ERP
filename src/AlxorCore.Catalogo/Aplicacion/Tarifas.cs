using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Vista de una tarifa (lista de precios) con el número de líneas que contiene.</summary>
public sealed record TarifaDto(Guid Id, string Nombre, string? Codigo, bool EsDefecto, DateOnly? FechaInicio, DateOnly? FechaFin, bool Activa, int NumeroLineas)
{
    public static TarifaDto Desde(Tarifa t, int numeroLineas) => new(t.Id, t.Nombre, t.Codigo, t.EsDefecto, t.FechaInicio, t.FechaFin, t.Activa, numeroLineas);
}

/// <summary>Línea de precio de una tarifa, con los datos del producto para mostrarla.</summary>
public sealed record PrecioTarifaDto(Guid Id, Guid ProductoId, string ProductoNombre, string? ProductoCodigo, decimal Precio, decimal DescuentoPorcentaje, decimal PrecioNeto);

/// <summary>Datos para crear o editar una tarifa.</summary>
public sealed record DatosTarifa(string Nombre, string? Codigo = null, bool EsDefecto = false, DateOnly? FechaInicio = null, DateOnly? FechaFin = null, bool Activa = true);

/// <summary>Datos para fijar el precio de un producto en una tarifa.</summary>
public sealed record DatosPrecioTarifa(Guid ProductoId, decimal Precio, decimal DescuentoPorcentaje = 0m);

/// <summary>Precio de venta resuelto para un producto y su procedencia.</summary>
public sealed record PrecioResuelto(Guid ProductoId, decimal Precio, string Origen, Guid? TarifaId, string? TarifaNombre);

/// <summary>Repositorio de tarifas y de sus líneas de precio.</summary>
public interface IRepositorioTarifas
{
    Task<Tarifa?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<Tarifa>> ListarAsync(Guid grupoId, bool soloActivas, CancellationToken ct = default);

    Task<Tarifa?> ObtenerDefectoAsync(Guid grupoId, CancellationToken ct = default);

    Task<bool> ExisteNombreAsync(Guid grupoId, string nombre, Guid? exceptoId, CancellationToken ct = default);

    Task<bool> ExisteCodigoAsync(Guid grupoId, string codigo, Guid? exceptoId, CancellationToken ct = default);

    /// <summary>Quita la marca de «por defecto» a todas las tarifas del grupo salvo, opcionalmente, una.</summary>
    Task QuitarDefectoAsync(Guid grupoId, Guid? exceptoId, CancellationToken ct = default);

    void Agregar(Tarifa tarifa);

    void Eliminar(Tarifa tarifa);

    Task<int> ContarLineasAsync(Guid tarifaId, CancellationToken ct = default);

    Task<IReadOnlyList<PrecioTarifaDto>> ListarPreciosAsync(Guid tarifaId, CancellationToken ct = default);

    Task<PrecioTarifa?> ObtenerPrecioAsync(Guid tarifaId, Guid productoId, CancellationToken ct = default);

    Task<PrecioTarifa?> ObtenerPrecioPorIdAsync(Guid precioId, CancellationToken ct = default);

    void AgregarPrecio(PrecioTarifa precio);

    void EliminarPrecio(PrecioTarifa precio);
}

/// <summary>Caso de uso: listar las tarifas del grupo.</summary>
public sealed class ListarTarifas
{
    private readonly IRepositorioTarifas _repo;

    public ListarTarifas(IRepositorioTarifas repo) => _repo = repo;

    public async Task<IReadOnlyList<TarifaDto>> EjecutarAsync(Guid grupoId, bool soloActivas = false, CancellationToken ct = default)
    {
        var tarifas = await _repo.ListarAsync(grupoId, soloActivas, ct).ConfigureAwait(false);
        var lista = new List<TarifaDto>(tarifas.Count);
        foreach (var t in tarifas.OrderBy(t => t.Nombre, StringComparer.OrdinalIgnoreCase))
        {
            lista.Add(TarifaDto.Desde(t, await _repo.ContarLineasAsync(t.Id, ct).ConfigureAwait(false)));
        }

        return lista;
    }
}

/// <summary>Caso de uso: crear una tarifa.</summary>
public sealed class CrearTarifa
{
    private readonly IRepositorioTarifas _repo;
    private readonly IUnidadDeTrabajoCatalogo _uow;
    private readonly IReloj _reloj;

    public CrearTarifa(IRepositorioTarifas repo, IUnidadDeTrabajoCatalogo uow, IReloj reloj)
    {
        _repo = repo;
        _uow = uow;
        _reloj = reloj;
    }

    public async Task<Resultado<TarifaDto>> EjecutarAsync(Guid grupoId, DatosTarifa datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var creada = Tarifa.Crear(grupoId, datos.Nombre, datos.Codigo, datos.EsDefecto, datos.FechaInicio, datos.FechaFin, _reloj);
        if (creada.EsFallo)
        {
            return Resultado.Fallo<TarifaDto>(creada.Error);
        }

        if (await _repo.ExisteNombreAsync(grupoId, creada.Valor.Nombre, null, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<TarifaDto>(Error.Validacion("tarifa.nombre_duplicado", $"Ya existe una tarifa «{creada.Valor.Nombre}»."));
        }

        if (creada.Valor.Codigo is { } cod && await _repo.ExisteCodigoAsync(grupoId, cod, null, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<TarifaDto>(Error.Validacion("tarifa.codigo_duplicado", $"Ya existe una tarifa con el código «{cod}»."));
        }

        if (creada.Valor.EsDefecto)
        {
            await _repo.QuitarDefectoAsync(grupoId, null, ct).ConfigureAwait(false);
        }

        _repo.Agregar(creada.Valor);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(TarifaDto.Desde(creada.Valor, 0));
    }
}

/// <summary>Caso de uso: actualizar una tarifa.</summary>
public sealed class ActualizarTarifa
{
    private readonly IRepositorioTarifas _repo;
    private readonly IUnidadDeTrabajoCatalogo _uow;
    private readonly IReloj _reloj;

    public ActualizarTarifa(IRepositorioTarifas repo, IUnidadDeTrabajoCatalogo uow, IReloj reloj)
    {
        _repo = repo;
        _uow = uow;
        _reloj = reloj;
    }

    public async Task<Resultado<TarifaDto>> EjecutarAsync(Guid id, DatosTarifa datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var tarifa = await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (tarifa is null)
        {
            return Resultado.Fallo<TarifaDto>(Error.NoEncontrado("tarifa.no_encontrada", "La tarifa no existe."));
        }

        var nombre = datos.Nombre?.Trim();
        if (!string.IsNullOrWhiteSpace(nombre) && await _repo.ExisteNombreAsync(tarifa.GrupoId, nombre, id, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<TarifaDto>(Error.Validacion("tarifa.nombre_duplicado", $"Ya existe una tarifa «{nombre}»."));
        }

        var r = tarifa.Actualizar(datos.Nombre, datos.Codigo, datos.EsDefecto, datos.FechaInicio, datos.FechaFin, datos.Activa, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<TarifaDto>(r.Error);
        }

        if (tarifa.Codigo is { } cod && await _repo.ExisteCodigoAsync(tarifa.GrupoId, cod, id, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<TarifaDto>(Error.Validacion("tarifa.codigo_duplicado", $"Ya existe una tarifa con el código «{cod}»."));
        }

        if (tarifa.EsDefecto)
        {
            await _repo.QuitarDefectoAsync(tarifa.GrupoId, id, ct).ConfigureAwait(false);
        }

        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        var lineas = await _repo.ContarLineasAsync(id, ct).ConfigureAwait(false);
        return Resultado.Ok(TarifaDto.Desde(tarifa, lineas));
    }
}

/// <summary>Caso de uso: eliminar una tarifa (con sus líneas de precio).</summary>
public sealed class EliminarTarifa
{
    private readonly IRepositorioTarifas _repo;
    private readonly IUnidadDeTrabajoCatalogo _uow;

    public EliminarTarifa(IRepositorioTarifas repo, IUnidadDeTrabajoCatalogo uow)
    {
        _repo = repo;
        _uow = uow;
    }

    public async Task<Resultado> EjecutarAsync(Guid id, CancellationToken ct = default)
    {
        var tarifa = await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (tarifa is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("tarifa.no_encontrada", "La tarifa no existe."));
        }

        foreach (var linea in await _repo.ListarPreciosAsync(id, ct).ConfigureAwait(false))
        {
            var p = await _repo.ObtenerPrecioPorIdAsync(linea.Id, ct).ConfigureAwait(false);
            if (p is not null)
            {
                _repo.EliminarPrecio(p);
            }
        }

        _repo.Eliminar(tarifa);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>Caso de uso: listar las líneas de precio de una tarifa.</summary>
public sealed class ListarPreciosTarifa
{
    private readonly IRepositorioTarifas _repo;

    public ListarPreciosTarifa(IRepositorioTarifas repo) => _repo = repo;

    public Task<IReadOnlyList<PrecioTarifaDto>> EjecutarAsync(Guid tarifaId, CancellationToken ct = default) =>
        _repo.ListarPreciosAsync(tarifaId, ct);
}

/// <summary>Caso de uso: fijar (crear o actualizar) el precio de un producto en una tarifa.</summary>
public sealed class EstablecerPrecioTarifa
{
    private readonly IRepositorioTarifas _repo;
    private readonly IUnidadDeTrabajoCatalogo _uow;
    private readonly IReloj _reloj;

    public EstablecerPrecioTarifa(IRepositorioTarifas repo, IUnidadDeTrabajoCatalogo uow, IReloj reloj)
    {
        _repo = repo;
        _uow = uow;
        _reloj = reloj;
    }

    public async Task<Resultado> EjecutarAsync(Guid tarifaId, DatosPrecioTarifa datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var tarifa = await _repo.ObtenerPorIdAsync(tarifaId, ct).ConfigureAwait(false);
        if (tarifa is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("tarifa.no_encontrada", "La tarifa no existe."));
        }

        var existente = await _repo.ObtenerPrecioAsync(tarifaId, datos.ProductoId, ct).ConfigureAwait(false);
        if (existente is not null)
        {
            var r = existente.Actualizar(datos.Precio, datos.DescuentoPorcentaje, _reloj);
            if (r.EsFallo)
            {
                return r;
            }
        }
        else
        {
            var creado = PrecioTarifa.Crear(tarifa.GrupoId, tarifaId, datos.ProductoId, datos.Precio, datos.DescuentoPorcentaje, _reloj);
            if (creado.EsFallo)
            {
                return Resultado.Fallo(creado.Error);
            }

            _repo.AgregarPrecio(creado.Valor);
        }

        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>Caso de uso: quitar un producto de una tarifa.</summary>
public sealed class EliminarPrecioTarifa
{
    private readonly IRepositorioTarifas _repo;
    private readonly IUnidadDeTrabajoCatalogo _uow;

    public EliminarPrecioTarifa(IRepositorioTarifas repo, IUnidadDeTrabajoCatalogo uow)
    {
        _repo = repo;
        _uow = uow;
    }

    public async Task<Resultado> EjecutarAsync(Guid precioId, CancellationToken ct = default)
    {
        var precio = await _repo.ObtenerPrecioPorIdAsync(precioId, ct).ConfigureAwait(false);
        if (precio is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("precio_tarifa.no_encontrado", "Esa línea de precio no existe."));
        }

        _repo.EliminarPrecio(precio);
        await _uow.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>
/// Caso de uso: resolver el precio de venta de un producto. Si se indica una tarifa vigente con línea
/// para el producto, devuelve su precio neto; si no, prueba la tarifa por defecto vigente; y en último
/// término, el precio de catálogo del producto.
/// </summary>
public sealed class ResolverPrecioVenta
{
    private readonly IRepositorioTarifas _repo;
    private readonly IRepositorioProductos _productos;
    private readonly IReloj _reloj;

    public ResolverPrecioVenta(IRepositorioTarifas repo, IRepositorioProductos productos, IReloj reloj)
    {
        _repo = repo;
        _productos = productos;
        _reloj = reloj;
    }

    public async Task<Resultado<PrecioResuelto>> EjecutarAsync(Guid grupoId, Guid productoId, Guid? tarifaId, DateOnly? fecha = null, CancellationToken ct = default)
    {
        var producto = await _productos.ObtenerPorIdAsync(productoId, ct).ConfigureAwait(false);
        if (producto is null)
        {
            return Resultado.Fallo<PrecioResuelto>(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
        }

        var dia = fecha ?? DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);

        var resuelto = await ResolverConTarifaAsync(grupoId, productoId, tarifaId, dia, ct).ConfigureAwait(false);
        return Resultado.Ok(resuelto ?? new PrecioResuelto(productoId, producto.PrecioUnitario, "Catalogo", null, null));
    }

    private async Task<PrecioResuelto?> ResolverConTarifaAsync(Guid grupoId, Guid productoId, Guid? tarifaId, DateOnly dia, CancellationToken ct)
    {
        var aplicable = await SelectorTarifa.ResolverAsync(_repo, grupoId, productoId, tarifaId, dia, ct).ConfigureAwait(false);
        if (aplicable is not { } a) { return null; }
        return new PrecioResuelto(
            productoId, a.Linea.PrecioNeto, a.EsDefecto ? "TarifaDefecto" : "Tarifa", a.Tarifa.Id, a.Tarifa.Nombre);
    }
}

/// <summary>
/// Selección canónica de la línea de tarifa aplicable a un producto en una fecha: primero la tarifa
/// indicada (si está vigente y tiene línea para el producto) y, en su defecto, la tarifa por defecto
/// del grupo. Compartida por el caso de uso <see cref="ResolverPrecioVenta"/> y por el adaptador del
/// puerto de Núcleo, para que ambos apliquen exactamente el mismo algoritmo de prelación.
/// </summary>
public static class SelectorTarifa
{
    /// <summary>Línea de tarifa resuelta y la tarifa de la que procede (y si es la tarifa por defecto).</summary>
    public readonly record struct LineaAplicable(PrecioTarifa Linea, Tarifa Tarifa, bool EsDefecto);

    public static async Task<LineaAplicable?> ResolverAsync(
        IRepositorioTarifas repo, Guid grupoId, Guid productoId, Guid? tarifaId, DateOnly dia, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(repo);

        if (tarifaId is { } tid)
        {
            var tarifa = await repo.ObtenerPorIdAsync(tid, ct).ConfigureAwait(false);
            if (tarifa is not null && tarifa.EstaVigente(dia))
            {
                var linea = await repo.ObtenerPrecioAsync(tid, productoId, ct).ConfigureAwait(false);
                if (linea is not null) { return new LineaAplicable(linea, tarifa, false); }
            }
        }

        var defecto = await repo.ObtenerDefectoAsync(grupoId, ct).ConfigureAwait(false);
        if (defecto is not null && defecto.Id != tarifaId && defecto.EstaVigente(dia))
        {
            var linea = await repo.ObtenerPrecioAsync(defecto.Id, productoId, ct).ConfigureAwait(false);
            if (linea is not null) { return new LineaAplicable(linea, defecto, true); }
        }

        return null;
    }
}
