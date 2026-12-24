using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Cómo se importan los precios de una tarifa de venta.</summary>
/// <param name="Documento">De dónde salen: el nombre del fichero.</param>
/// <param name="AnadirNuevos">Poner precio también a los artículos que no lo tienen en la tarifa.</param>
public sealed record OpcionesImportarTarifa(DateOnly Desde, DateOnly? Hasta = null, string? Documento = null, bool AnadirNuevos = true, bool Previsualizar = true);

/// <summary>
/// Pone los precios de una tarifa de venta, o los especiales de un cliente, leídos de un fichero. Cada fila se busca por el código de
/// barras y el código del artículo; varias filas del mismo son sus precios por cantidad.
/// </summary>
public sealed class ImportacionDeTarifa
{
    private readonly IRepositorioTarifas _tarifas;
    private readonly IRepositorioProductos _productos;
    private readonly MaestroUnidades _unidades;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    public ImportacionDeTarifa(IRepositorioTarifas tarifas, IRepositorioProductos productos, MaestroUnidades unidades, IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _tarifas = tarifas;
        _productos = productos;
        _unidades = unidades;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>Dice qué pasa con cada fila y, si no es una previsualización, pone los precios y los anota en el histórico.</summary>
    public async Task<Resultado<TarifaImportadaDto>> EjecutarAsync(Guid tarifaId, IReadOnlyList<FilaTarifa> filas, OpcionesImportarTarifa o, AutorCambio autor, CancellationToken ct = default) =>
        await _tarifas.ObtenerPorIdAsync(tarifaId, ct).ConfigureAwait(false) is { } tarifa ? await EjecutarAsync(tarifa, filas, o, autor, ct).ConfigureAwait(false)
            : Resultado.Fallo<TarifaImportadaDto>(Error.NoEncontrado("tarifa.no_encontrada", "La tarifa no existe."));

    internal async Task<Resultado<TarifaImportadaDto>> EjecutarAsync(Tarifa tarifa, IReadOnlyList<FilaTarifa> filas, OpcionesImportarTarifa o, AutorCambio autor, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filas);
        ArgumentNullException.ThrowIfNull(o);
        ArgumentNullException.ThrowIfNull(autor);
        if (o.Hasta < o.Desde)
        {
            return Resultado.Fallo<TarifaImportadaDto>(Error.Validacion("precio_venta.vigencia_no_valida", "La fecha de fin es anterior a la de inicio."));
        }

        if (filas.Count == 0)
        {
            return Resultado.Fallo<TarifaImportadaDto>(Error.Validacion("tarifa.sin_filas", "El fichero no tiene ninguna fila con precios."));
        }

        var suyas = (await _tarifas.LineasParaCambiarAsync(tarifa.Id, ct).ConfigureAwait(false)).Where(l => l.ProductoId is not null).ToDictionary(l => l.ProductoId!.Value);
        var unidades = await _unidades.UnidadesAsync(tarifa.GrupoId, ct).ConfigureAwait(false);
        var buscador = await BuscadorArticulos.AbrirAsync(_productos, filas, suyas.Keys, [], ct).ConfigureAwait(false);
        var lineas = new List<LineaTarifaDto>();
        var delArticulo = new Dictionary<Guid, List<(FilaTarifa Fila, string? Unidad)>>();
        var vienen = new HashSet<Guid>();
        foreach (var f in filas)
        {
            var (articulo, unidadCodigo, motivo) = buscador.Buscar(f);
            if (articulo is not null)
            {
                vienen.Add(articulo.Id);
            }

            motivo = f.Error ?? motivo ?? (articulo is null ? null : Motivo(tarifa, articulo, f, unidades));
            if (articulo is null || motivo is not null)
            {
                lineas.Add(LineaTarifaDto.SinPoner(f, motivo is null ? EstadoFilaTarifa.SinArticulo : EstadoFilaTarifa.Error, articulo, motivo));
                continue;
            }

            var unidad = string.IsNullOrWhiteSpace(f.Unidad) ? unidadCodigo : Propia(articulo, f.Unidad, unidades);
            if (delArticulo.TryGetValue(articulo.Id, out var otras))
            {
                otras.Add((f, unidad));
            }
            else
            {
                delArticulo[articulo.Id] = [(f, unidad)];
            }
        }

        foreach (var (id, susFilas) in delArticulo)
        {
            lineas.AddRange(Tarifar(tarifa, buscador.Articulos[id], suyas.GetValueOrDefault(id), susFilas, o, autor));
        }

        if (!o.Previsualizar && lineas.Exists(l => l.Desde is not null))
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        var noVienen = suyas.Keys.Where(id => !vienen.Contains(id)).Select(id => buscador.Articulos.GetValueOrDefault(id)).OfType<Producto>().Where(a => a.Activo)
            .Select(a => new ArticuloAusenteDto(a.Id, a.Referencia, a.Nombre, null)).OrderBy(a => a.Articulo, StringComparer.OrdinalIgnoreCase).ToList();
        return Resultado.Ok(new TarifaImportadaDto(lineas.OrderBy(l => l.Fila).ToList(), noVienen, 0, !o.Previsualizar));
    }

    private static string? Propia(Producto articulo, string unidad, IReadOnlyList<UnidadMedida> unidades) => articulo.UnidadPropia(UnidadMedida.Buscar(unidades, unidad)?.Codigo ?? unidad);

    // Por qué no vale una fila. Null = vale.
    private static string? Motivo(Tarifa tarifa, Producto articulo, FilaTarifa f, IReadOnlyList<UnidadMedida> unidades) =>
        f.Precio is null ? "La fila no tiene precio."
        : f.Divisa?.Trim() is { Length: > 0 } divisa && !divisa.Equals(tarifa.Divisa, StringComparison.OrdinalIgnoreCase) ? $"Está en {divisa.ToUpperInvariant()} y la tarifa, en {tarifa.Divisa}."
        : !string.IsNullOrWhiteSpace(f.Unidad) && Propia(articulo, f.Unidad, unidades) is null ? $"El artículo no se maneja en «{f.Unidad.Trim()}»: añádela a sus unidades."
        : f.PrecioPor <= 0m ? "El precio tiene que ser por una cantidad mayor que cero."
        : null;

    private List<LineaTarifaDto> Tarifar(Tarifa tarifa, Producto articulo, LineaPrecioVenta? linea, List<(FilaTarifa Fila, string? Unidad)> filas, OpcionesImportarTarifa o, AutorCambio autor)
    {
        List<LineaTarifaDto> Todas(IEnumerable<FilaTarifa> cuales, EstadoFilaTarifa estado, string motivo) => cuales.Select(f => LineaTarifaDto.SinPoner(f, estado, articulo, motivo)).ToList();
        if (linea is null && (!articulo.Activo || !articulo.SeVende || !o.AnadirNuevos))
        {
            return Todas(filas.Select(x => x.Fila), EstadoFilaTarifa.Omitida,
                !articulo.Activo ? "El artículo está de baja." : !articulo.SeVende ? "El artículo no se vende." : "Sin precio en la tarifa.");
        }

        var nueva = linea is null;
        var foto = linea is null ? FotoPrecios.Vacia : FotoPrecios.De(linea);
        if (linea is null)
        {
            linea = LineaPrecioVenta.DeArticulo(tarifa, articulo, _reloj);
            linea.EstablecerUnidad(articulo, filas[0].Unidad, filas[0].Fila.PrecioPor ?? 1m, _reloj);
        }

        foreach (var (f, unidad) in filas)
        {
            // Si el precio no cabe con cuatro decimales en la unidad de la tarifa, se pasa a la del fichero.
            var exacto = f.Precio!.Value * Veces(articulo, linea, f, unidad);
            if (exacto != Redondeo.Precio(exacto))
            {
                linea.AmpliarUnidad(unidad ?? linea.Unidad, articulo.FactorDe(unidad ?? linea.Unidad) ?? 1m, Por(linea, f, unidad), articulo.FactorDe(linea.Unidad) ?? 1m, _reloj);
            }
        }

        var (inicio, anterior) = linea.ListaAnterior(o.Desde, o.Hasta);
        var siguiente = linea.SiguienteLista(inicio);
        var antes = anterior.Select(p => p.Datos).ToList();
        var resultado = new List<LineaTarifaDto>();
        var tramos = new List<(FilaTarifa Fila, DatosPrecioVenta Precio)>();
        foreach (var (f, unidad) in filas)
        {
            var cantidad = Math.Round((f.CantidadDesde ?? 0m) * (articulo.FactorDe(unidad ?? linea.Unidad) ?? 1m) / (articulo.FactorDe(linea.Unidad) ?? 1m), 3, MidpointRounding.AwayFromZero);
            if (tramos.Find(t => t.Precio.CantidadDesde == cantidad).Fila is { } repetida)
            {
                resultado.Add(LineaTarifaDto.SinPoner(f, EstadoFilaTarifa.Error, articulo, $"El artículo ya está en la fila {repetida.Numero}."));
                continue;
            }

            // Lo que no trae el fichero se queda como estaba.
            var descuento = f.Descuento ?? (TramoPara(antes, cantidad) is { Precio: not null } previo ? previo.Descuento : 0m);
            tramos.Add((f, new DatosPrecioVenta(Redondeo.Precio(f.Precio!.Value * Veces(articulo, linea, f, unidad)), descuento, CantidadDesde: cantidad)));
        }

        var puesta = linea.PonerLista(o.Desde, o.Hasta, tramos.ConvertAll(t => t.Precio), ProcesoPrecio.Importacion, _reloj);
        if (puesta.EsFallo)
        {
            return [.. resultado, .. Todas(tramos.Select(t => t.Fila), EstadoFilaTarifa.Error, puesta.Error.Mensaje)];
        }

        if (nueva)
        {
            _tarifas.AgregarLinea(linea);
        }

        _tarifas.Registrar(CambioPrecioVenta.Entre(linea, foto, FotoPrecios.De(linea), ProcesoPrecio.Importacion, autor, _reloj.AhoraUtc, o.Documento));
        var avisos = puesta.Valor is null ? [] : CalculoDeTarifa.AvisosDeFechas(o.Desde, inicio, o.Hasta, siguiente);
        if (antes.Count > tramos.Count)
        {
            avisos.Add($"Tenía {antes.Count} precios por cantidad.");
        }

        if (antes.Exists(p => p.Precio is null))
        {
            avisos.Add("Salía del precio de su ficha: pasa a ser fijo.");
        }

        if (!articulo.Activo)
        {
            avisos.Add("El artículo está de baja.");
        }

        for (var i = 0; i < tramos.Count; i++)
        {
            var (f, precio) = tramos[i];
            var (viejo, nuevo) = (Neto(TramoPara(antes, precio.CantidadDesde)), Neto(precio)!.Value);
            var variacion = viejo > 0m ? Redondeo.Dos(((nuevo / viejo.Value) - 1m) * 100m) : (decimal?)null;
            var suyos = i == 0 ? avisos : [];
            resultado.Add(new LineaTarifaDto(f.Numero, BuscadorArticulos.CodigoDe(f), f.Descripcion,
                viejo is null ? EstadoFilaTarifa.Nuevo : nuevo > viejo ? EstadoFilaTarifa.Sube : nuevo < viejo ? EstadoFilaTarifa.Baja : EstadoFilaTarifa.Igual,
                articulo.Id, articulo.Referencia, articulo.Nombre, linea.Unidad, linea.PrecioPor, tarifa.Divisa, precio.CantidadDesde, viejo, nuevo, variacion, puesta.Valor,
                Math.Abs(variacion ?? 0m) > CalculoDeTarifa.VariacionLlamativa ? [.. suyos, "Variación elevada: comprueba la unidad a la que se refiere el precio."] : suyos));
        }

        return resultado;
    }

    // Por cuántas unidades es el precio de la fila. Sin decirlo, por las de la línea si es la misma unidad, y si no, por una.
    private static decimal Por(LineaPrecioVenta linea, FilaTarifa f, string? unidad) =>
        f.PrecioPor ?? (unidad is null || string.Equals(unidad, linea.Unidad, StringComparison.OrdinalIgnoreCase) ? linea.PrecioPor : 1m);

    // Por cuánto se multiplica el precio de la fila para dejarlo en la unidad y la cantidad de la línea.
    private static decimal Veces(Producto articulo, LineaPrecioVenta linea, FilaTarifa f, string? unidad) =>
        linea.PrecioPor * (articulo.FactorDe(linea.Unidad) ?? 1m) / (Por(linea, f, unidad) * (articulo.FactorDe(unidad ?? linea.Unidad) ?? 1m));

    private static DatosPrecioVenta? TramoPara(List<DatosPrecioVenta> tramos, decimal cantidad) => tramos.FindLast(p => p.CantidadDesde <= cantidad) ?? tramos.FirstOrDefault();

    private static decimal? Neto(DatosPrecioVenta? p) => p?.Precio is { } v ? Redondeo.Precio(v * (1m - (p.Descuento / 100m))) : null;
}
