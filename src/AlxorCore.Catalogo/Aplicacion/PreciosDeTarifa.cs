using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Un precio de una línea de tarifa.</summary>
/// <param name="Desde">Null = desde siempre.</param>
/// <param name="Precio">En la divisa, la unidad y la cantidad de la línea. Null = el de la ficha del artículo.</param>
/// <param name="Vigente">Es de la lista que vale hoy.</param>
public sealed record PrecioVentaDto(DateOnly? Desde, DateOnly? Hasta, decimal CantidadDesde, decimal? Precio, decimal Descuento, decimal Variacion, bool Vigente, ProcesoPrecio Proceso, DateTimeOffset ActualizadoEn);

/// <summary>Lo que cuesta hoy un artículo en una tarifa vendiendo la primera cantidad que tiene precio.</summary>
/// <param name="Precio">Sin el descuento, en la divisa, la unidad y la cantidad de la línea.</param>
/// <param name="Neto">Con el descuento.</param>
/// <param name="SinIva">El neto de una unidad base, en euros y sin IVA. Null = falta el tipo de cambio.</param>
/// <param name="Margen">Sobre el precio de venta, en %, con el coste de la ficha. Null = sin coste o sin precio.</param>
public sealed record PrecioHoyDto(decimal Precio, decimal Descuento, decimal Neto, decimal CantidadDesde, DateOnly? Hasta, decimal? SinIva, decimal? ConIva, decimal? Margen);

/// <summary>Los precios de un artículo, de una familia o de todos en una tarifa, del último al primero.</summary>
/// <param name="Unidad">Unidad de sus precios y sus tramos. Vacía en las de familia o de todos: la de cada artículo.</param>
/// <param name="PrecioPor">Cuántas de esas unidades cuestan el precio.</param>
/// <param name="Factor">Unidades base que contiene la unidad.</param>
/// <param name="PrecioFicha">Precio de venta de la ficha por unidad base, en euros y sin IVA.</param>
/// <param name="Hoy">Null = hoy no tiene precio o la línea es de familia o de todos.</param>
public sealed record PreciosEnTarifaDto(Guid Id, AmbitoPrecio Ambito, Guid? ProductoId, Guid? FamiliaId, string Nombre, string? Codigo, string? Familia, bool Activo, string Unidad, decimal PrecioPor,
    decimal Factor, string? UnidadBase, decimal? PrecioFicha, decimal? Coste, decimal? PorcentajeIva, IReadOnlyList<PrecioVentaDto> Precios, PrecioHoyDto? Hoy, DateTimeOffset ActualizadoEn);

/// <summary>Los precios de un artículo, de una familia o, sin decir ninguno, de todos, para guardarlos en una tarifa.</summary>
/// <param name="Unidad">Solo para un artículo. Null = su unidad base.</param>
/// <param name="Precios">Todos sus precios: los que no vengan se borran.</param>
/// <param name="Precio">Atajo para quien solo lleva un precio, sin fechas ni tramos. Solo cuenta sin <paramref name="Precios"/>.</param>
/// <param name="DescuentoPorcentaje">El descuento de ese precio o, sin precio, sobre el de la ficha.</param>
public sealed record DatosLineaTarifa(Guid? ProductoId = null, Guid? FamiliaId = null, string? Unidad = null, decimal PrecioPor = 1m, IReadOnlyList<DatosPrecioVenta>? Precios = null, decimal? Precio = null,
    decimal DescuentoPorcentaje = 0m);

/// <summary>El precio de un artículo en una de las tarifas: el de su línea o, si no tiene, el que le toca.</summary>
/// <param name="Linea">Su línea. Null = no tiene una propia en la tarifa.</param>
/// <param name="Aplicado">El precio que le toca hoy en ella, por unidad base. Null = la tarifa no le pone precio.</param>
public sealed record ArticuloEnTarifaDto(Guid TarifaId, string Tarifa, string? Codigo, string Divisa, bool PreciosConIva, bool Vigente, bool EsDefecto, PreciosEnTarifaDto? Linea, PrecioVentaResuelto? Aplicado);

/// <summary>Un cambio de precio del histórico.</summary>
/// <param name="Anterior">Null = no lo había: se puso.</param>
/// <param name="Nuevo">Null = se quitó.</param>
public sealed record CambioPrecioDto(DateTimeOffset RegistradoEn, string? Usuario, ProcesoPrecio Proceso, AmbitoPrecio Ambito, Guid? ProductoId, Guid? FamiliaId, string Nombre, string? Codigo,
    DateOnly? Desde, DateOnly? Hasta, decimal CantidadDesde, PrecioRegistradoDto? Anterior, PrecioRegistradoDto? Nuevo);

/// <summary>Un precio tal como estaba en el histórico.</summary>
public sealed record PrecioRegistradoDto(decimal? Precio, decimal Variacion, decimal Descuento, string Unidad, decimal PrecioPor);

/// <summary>El histórico pedido y cuántos cambios hay en total.</summary>
public sealed record HistoricoTarifaDto(int Total, IReadOnlyList<CambioPrecioDto> Cambios);

/// <summary>Los precios de las tarifas: ponerlos, quitarlos y consultarlos.</summary>
public sealed class PreciosDeTarifa
{
    private readonly IRepositorioTarifas _tarifas;
    private readonly IRepositorioProductos _productos;
    private readonly IConsultaProductos _consulta;
    private readonly IRepositorioFamilias _familias;
    private readonly PreciosDeVenta _precios;
    private readonly MaestroUnidades _unidades;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    public PreciosDeTarifa(IRepositorioTarifas tarifas, IRepositorioProductos productos, IConsultaProductos consulta, IRepositorioFamilias familias, PreciosDeVenta precios, MaestroUnidades unidades,
        IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _tarifas = tarifas;
        _productos = productos;
        _consulta = consulta;
        _familias = familias;
        _precios = precios;
        _unidades = unidades;
        _unidad = unidad;
        _reloj = reloj;
    }

    private DateOnly Hoy => DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);

    /// <summary>Las líneas de una tarifa: la de todos, las de familias y las de artículos, por nombre.</summary>
    public async Task<Resultado<IReadOnlyList<PreciosEnTarifaDto>>> LineasAsync(Guid empresaId, Guid tarifaId, CancellationToken ct = default)
    {
        if (await _tarifas.ObtenerPorIdAsync(tarifaId, ct).ConfigureAwait(false) is not { } tarifa)
        {
            return Resultado.Fallo<IReadOnlyList<PreciosEnTarifaDto>>(NoExisteTarifa);
        }

        var lineas = await _tarifas.LineasAsync(tarifaId, ct).ConfigureAwait(false);
        var articulos = lineas.Any(l => l.ProductoId is not null)
            ? (await _consulta.ListarAsync(tarifa.GrupoId, incluirInactivos: true, ct: ct).ConfigureAwait(false)).ToDictionary(a => a.Id) : [];
        var familias = await FamiliasAsync(tarifa.GrupoId, ct).ConfigureAwait(false);
        var tasa = (await _precios.TasasAsync(empresaId, [tarifa.Divisa], Hoy, ct).ConfigureAwait(false))[tarifa.Divisa];
        return Resultado.Ok<IReadOnlyList<PreciosEnTarifaDto>>(lineas
            .Select(l => Vista(tarifa, tasa, l, l.ProductoId is { } p ? articulos.GetValueOrDefault(p) : null, familias))
            .OrderByDescending(l => l.Ambito).ThenBy(l => l.Nombre, StringComparer.OrdinalIgnoreCase)
            .ToList());
    }

    /// <summary>Deja en la tarifa estos precios para el artículo, la familia o todos, y ninguno más.</summary>
    public async Task<Resultado<PreciosEnTarifaDto>> FijarAsync(Guid empresaId, Guid tarifaId, DatosLineaTarifa datos, AutorCambio autor, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(autor);
        if (await _tarifas.ObtenerPorIdAsync(tarifaId, ct).ConfigureAwait(false) is not { } tarifa)
        {
            return Resultado.Fallo<PreciosEnTarifaDto>(NoExisteTarifa);
        }

        if (datos.ProductoId is not null && datos.FamiliaId is not null)
        {
            return Resultado.Fallo<PreciosEnTarifaDto>(Error.Validacion("precio_venta.ambito", "Los precios son de un artículo o de una familia, no de los dos."));
        }

        var articulo = datos.ProductoId is { } p ? await _productos.ObtenerPorIdAsync(p, ct).ConfigureAwait(false) : null;
        if (datos.ProductoId is not null && articulo is null)
        {
            return Resultado.Fallo<PreciosEnTarifaDto>(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
        }

        if (datos.FamiliaId is { } f && await _familias.ObtenerPorIdAsync(f, ct).ConfigureAwait(false) is null)
        {
            return Resultado.Fallo<PreciosEnTarifaDto>(Error.NoEncontrado("familia.no_encontrada", "La familia no existe."));
        }

        var linea = await _tarifas.LineaAsync(tarifaId, datos.ProductoId, datos.FamiliaId, ct).ConfigureAwait(false);
        var antes = linea is null ? FotoPrecios.Vacia : FotoPrecios.De(linea);
        if (linea is null)
        {
            linea = articulo is null ? LineaPrecioVenta.DeFamilia(tarifa, datos.FamiliaId, _reloj) : LineaPrecioVenta.DeArticulo(tarifa, articulo, _reloj);
            _tarifas.AgregarLinea(linea);
        }

        if (articulo is not null)
        {
            var unidades = await _unidades.UnidadesAsync(articulo.GrupoId, ct).ConfigureAwait(false);
            var unidad = linea.EstablecerUnidad(articulo, UnidadMedida.Buscar(unidades, datos.Unidad)?.Codigo ?? datos.Unidad, datos.PrecioPor, _reloj);
            if (unidad.EsFallo)
            {
                return Resultado.Fallo<PreciosEnTarifaDto>(unidad.Error);
            }
        }

        var r = linea.EstablecerPrecios(datos.Precios ?? [new DatosPrecioVenta(datos.Precio, datos.DescuentoPorcentaje)], ProcesoPrecio.Manual, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<PreciosEnTarifaDto>(r.Error);
        }

        _tarifas.Registrar(CambioPrecioVenta.Entre(linea, antes, FotoPrecios.De(linea), ProcesoPrecio.Manual, autor, _reloj.AhoraUtc));
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(empresaId, tarifa, linea, ct).ConfigureAwait(false));
    }

    /// <summary>Quita de la tarifa los precios de un artículo, de una familia o de todos.</summary>
    public async Task<Resultado> QuitarAsync(Guid lineaId, AutorCambio autor, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (await _tarifas.LineaPorIdAsync(lineaId, ct).ConfigureAwait(false) is not { } linea)
        {
            return Resultado.Fallo(Error.NoEncontrado("precio_venta.no_encontrado", "Esa línea de precios no existe."));
        }

        _tarifas.Registrar(CambioPrecioVenta.Entre(linea, FotoPrecios.De(linea), FotoPrecios.Vacia, ProcesoPrecio.Manual, autor, _reloj.AhoraUtc));
        _tarifas.EliminarLinea(linea);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Los precios de un artículo en todas las tarifas activas que usa la empresa.</summary>
    public async Task<Resultado<IReadOnlyList<ArticuloEnTarifaDto>>> DeArticuloAsync(Guid empresaId, Guid productoId, CancellationToken ct = default)
    {
        if (await _consulta.ObtenerAsync(productoId, ct).ConfigureAwait(false) is not { } articulo)
        {
            return Resultado.Fallo<IReadOnlyList<ArticuloEnTarifaDto>>(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
        }

        var tarifas = (await _tarifas.ListarAsync(ct).ConfigureAwait(false)).Where(t => t.Activa && t.LaUsa(empresaId)).OrderBy(t => t.Nombre, StringComparer.OrdinalIgnoreCase).ToList();
        if (tarifas.Count == 0)
        {
            return Resultado.Ok<IReadOnlyList<ArticuloEnTarifaDto>>([]);
        }

        var libro = await _precios.AbrirAsync(empresaId, tarifas.Select(t => (t, OrigenPrecioVenta.Tarifa)).ToList(), Hoy, [articulo], ct).ConfigureAwait(false);
        var suyas = (await _tarifas.LineasDeArticulosAsync([productoId], ct).ConfigureAwait(false)).ToDictionary(l => l.TarifaId);
        var tasas = await _precios.TasasAsync(empresaId, tarifas.Select(t => t.Divisa), Hoy, ct).ConfigureAwait(false);
        var familias = await FamiliasAsync(tarifas[0].GrupoId, ct).ConfigureAwait(false);
        return Resultado.Ok<IReadOnlyList<ArticuloEnTarifaDto>>(tarifas.Select(t =>
        {
            var (aplicado, falta) = libro.EnTarifa(t.Id, articulo, 1m);
            return new ArticuloEnTarifaDto(t.Id, t.Nombre, t.Codigo, t.Divisa, t.PreciosConIva, t.EstaVigente(Hoy), t.EsDefecto,
                suyas.TryGetValue(t.Id, out var linea) ? Vista(t, tasas[t.Divisa], linea, articulo, familias) : null,
                falta is null ? aplicado : new PrecioVentaResuelto(articulo.Id, 0m, 0m, 0m, 0m, OrigenPrecioVenta.Tarifa, t.Id, t.Nombre, FaltaCambio: falta));
        }).ToList());
    }

    /// <summary>Quién cambió los precios de una tarifa, cuándo y cómo, del último cambio al primero.</summary>
    public async Task<Resultado<HistoricoTarifaDto>> HistoricoAsync(Guid tarifaId, FiltroHistoricoTarifa filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (await _tarifas.ObtenerPorIdAsync(tarifaId, ct).ConfigureAwait(false) is not { } tarifa)
        {
            return Resultado.Fallo<HistoricoTarifaDto>(NoExisteTarifa);
        }

        var (cambios, total) = await _tarifas.HistoricoAsync(tarifaId, filtro, ct).ConfigureAwait(false);
        var ids = cambios.Select(c => c.ProductoId).OfType<Guid>().Distinct().ToList();
        var articulos = (await _productos.PorVariosIdsAsync(ids, ct).ConfigureAwait(false)).ToDictionary(a => a.Id);
        var familias = await FamiliasAsync(tarifa.GrupoId, ct).ConfigureAwait(false);
        return Resultado.Ok(new HistoricoTarifaDto(total, cambios.Select(c =>
        {
            var articulo = c.ProductoId is { } p ? articulos.GetValueOrDefault(p) : null;
            var ambito = c.ProductoId is not null ? AmbitoPrecio.Articulo : c.FamiliaId is not null ? AmbitoPrecio.Familia : AmbitoPrecio.Todos;
            return new CambioPrecioDto(c.RegistradoEn, c.Usuario, c.Proceso, ambito, c.ProductoId, c.FamiliaId, Nombre(ambito, articulo?.Nombre, c.FamiliaId, familias), articulo?.Referencia, c.Desde, c.Hasta,
                c.CantidadDesde,
                c.DescuentoAnterior is { } da ? new PrecioRegistradoDto(c.PrecioAnterior, c.VariacionAnterior ?? 0m, da, c.UnidadAnterior ?? "", c.PrecioPorAnterior ?? 1m) : null,
                c.DescuentoNuevo is { } dn ? new PrecioRegistradoDto(c.PrecioNuevo, c.VariacionNueva ?? 0m, dn, c.UnidadNueva ?? "", c.PrecioPorNuevo ?? 1m) : null);
        }).ToList()));
    }

    private async Task<PreciosEnTarifaDto> VistaAsync(Guid empresaId, Tarifa tarifa, LineaPrecioVenta linea, CancellationToken ct)
    {
        var articulo = linea.ProductoId is { } p ? await _consulta.ObtenerAsync(p, ct).ConfigureAwait(false) : null;
        var tasa = (await _precios.TasasAsync(empresaId, [tarifa.Divisa], Hoy, ct).ConfigureAwait(false))[tarifa.Divisa];
        return Vista(tarifa, tasa, linea, articulo, await FamiliasAsync(tarifa.GrupoId, ct).ConfigureAwait(false));
    }

    private PreciosEnTarifaDto Vista(Tarifa tarifa, decimal? tasa, LineaPrecioVenta l, ProductoDto? articulo, IReadOnlyDictionary<Guid, FamiliaDto> familias)
    {
        var lista = l.ListaDe(Hoy);
        var factor = articulo?.FactorDe(l.Unidad) ?? 1m;
        return new PreciosEnTarifaDto(l.Id, l.Ambito, l.ProductoId, l.FamiliaId, Nombre(l.Ambito, articulo?.Nombre, l.FamiliaId, familias),
            articulo?.Referencia ?? (l.FamiliaId is { } f ? familias.GetValueOrDefault(f)?.Codigo : null), articulo?.Familia, articulo?.Activo ?? true, l.Unidad, l.PrecioPor, factor, articulo?.Unidad,
            articulo?.PrecioUnitario, articulo?.PrecioCompra, articulo?.PorcentajeIva,
            l.Precios.OrderByDescending(p => p.Desde).ThenBy(p => p.CantidadDesde)
                .Select(p => new PrecioVentaDto(p.Datos.Desde, p.Hasta, p.CantidadDesde, p.Precio, p.Descuento, p.Variacion, lista.Contains(p), p.Proceso, p.ActualizadoEn)).ToList(),
            articulo is null || lista.Count == 0 ? null : PrecioHoy(tarifa, tasa, l, lista[0], articulo, factor), l.ActualizadoEn);
    }

    private static PrecioHoyDto PrecioHoy(Tarifa tarifa, decimal? tasa, LineaPrecioVenta linea, PrecioVenta precio, ProductoDto articulo, decimal factor)
    {
        var unidades = linea.PrecioPor * factor;
        var iva = 1m + (articulo.PorcentajeIva / 100m);
        var partida = tasa is > 0m ? articulo.PrecioUnitario * unidades * (tarifa.PreciosConIva ? iva : 1m) / tasa.Value : 0m;
        var (enSuUnidad, descuento) = precio.Aplicar(partida);
        var aplicado = LibroPrecios.Aplicar(tarifa, tasa, linea, precio, articulo, factor);
        var sinIva = aplicado is { } a ? a.Precio * (1m - (a.Descuento / 100m)) : (decimal?)null;
        return new PrecioHoyDto(Redondeo.Precio(enSuUnidad), descuento, Redondeo.Precio(enSuUnidad * (1m - (descuento / 100m))), precio.CantidadDesde, precio.Hasta,
            sinIva is { } n ? Redondeo.Precio(n) : null, sinIva is { } c ? Redondeo.Precio(c * iva) : null,
            sinIva is > 0m && articulo.PrecioCompra > 0m ? Redondeo.Dos((sinIva.Value - articulo.PrecioCompra) / sinIva.Value * 100m) : null);
    }

    private async Task<IReadOnlyDictionary<Guid, FamiliaDto>> FamiliasAsync(Guid grupoId, CancellationToken ct)
    {
        var porId = (await _familias.ListarTodasAsync(grupoId, ct).ConfigureAwait(false)).ToDictionary(f => f.Id);
        return porId.Values.ToDictionary(f => f.Id, f => FamiliaDto.Desde(f, porId));
    }

    private static string Nombre(AmbitoPrecio ambito, string? articulo, Guid? familiaId, IReadOnlyDictionary<Guid, FamiliaDto> familias) => ambito switch
    {
        AmbitoPrecio.Articulo => articulo ?? "(artículo eliminado)",
        AmbitoPrecio.Familia => familiaId is { } f && familias.TryGetValue(f, out var familia) ? familia.RutaCompleta : "(familia eliminada)",
        _ => "Todos los artículos",
    };

    private static Error NoExisteTarifa => Error.NoEncontrado("tarifa.no_encontrada", "La tarifa no existe.");
}
