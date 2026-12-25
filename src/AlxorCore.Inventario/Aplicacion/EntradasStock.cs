using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

/// <summary>Si las existencias de un artículo se distinguen y cómo.</summary>
public enum TrazabilidadArticulo
{
    Ninguna = 0,
    Lote = 1,
    Serie = 2,
}

/// <summary>Qué lote sale antes cuando no se elige uno.</summary>
public enum SalePrimero
{
    /// <summary>El que antes caduca (FEFO).</summary>
    ElQueAntesCaduca = 0,

    /// <summary>El que antes entró (FIFO).</summary>
    ElMasAntiguo = 1,
}

/// <summary>Cómo se llevan los lotes de un artículo, según su ficha.</summary>
/// <param name="VidaUtilDias">Días que dura desde que se fabrica (o desde que entra, si no se sabe cuándo se fabricó).</param>
/// <param name="DiasMinimosVida">Días que le tienen que quedar a un lote para servírselo a un cliente.</param>
public sealed record LotesArticulo(TrazabilidadArticulo Trazabilidad = TrazabilidadArticulo.Ninguna, int? VidaUtilDias = null, int? DiasMinimosVida = null,
    SalePrimero SalePrimero = SalePrimero.ElQueAntesCaduca)
{
    /// <summary>Caducidad que le toca a lo fabricado (o entrado) ese día; null si el artículo no tiene vida útil.</summary>
    public DateOnly? CaducidadDesde(DateOnly dia) => VidaUtilDias is { } dias ? dia.AddDays(dias) : null;
}

/// <summary>Un lote (o un número de serie) que entra.</summary>
/// <param name="Cantidad">Cuánto entra de él. Null con un solo lote (todo) y con números de serie (una unidad).</param>
/// <param name="Caducidad">Null = la que ya tenga el lote o, si es nuevo, la que salga de la vida útil del artículo.</param>
/// <param name="LoteProveedor">El código que le da el proveedor, si aquí se usa otro.</param>
public sealed record LoteEntrada(string Codigo, decimal? Cantidad = null, DateOnly? Caducidad = null, DateOnly? FechaFabricacion = null, string? LoteProveedor = null);

/// <summary>Un lote de una entrada ya comprobado, con su cantidad y su caducidad. Sin código, mercancía que no va por lote.</summary>
public sealed record LotePreparado(string? Codigo, decimal Cantidad, DateOnly? Caducidad = null, DateOnly? FechaFabricacion = null, string? LoteProveedor = null);

/// <summary>Una entrada de stock de un artículo.</summary>
/// <param name="UbicacionId">Null = la ubicación por defecto del artículo (o de su familia) en ese almacén o, si no tiene, la de entrada del almacén.</param>
public sealed record OrdenEntrada(
    Guid ProductoId,
    Guid AlmacenId,
    decimal Cantidad,
    TipoMovimientoInventario Tipo,
    DateOnly Fecha,
    string? Motivo,
    string? Referencia = null,
    Guid? UbicacionId = null,
    IReadOnlyList<LoteEntrada>? Lotes = null,
    decimal? CosteUnitario = null,
    string? Origen = null,
    Guid? PartidaId = null,
    Guid? ProveedorId = null,
    Guid? OperacionId = null,
    DocumentoOrigen? Documento = null)
{
    /// <summary>Lo que vale una unidad, cuando no se sabe a cuánto entra: se apunta, pero no cambia la valoración.</summary>
    public decimal? CosteEstimado { get; init; }
}

/// <summary>
/// Entradas del libro de existencias: recepción de compras, producción, clasificación y movimientos a mano. No entra nada en un
/// almacén o una ubicación de baja o bloqueados. Aplica las reglas del artículo: el que va por lote no entra sin él, cada número de serie es una unidad que no puede estar ya en el almacén,
/// y la caducidad que no se indica sale de su vida útil. No guarda: lo hace quien la usa, con su unidad de trabajo.
/// </summary>
public sealed class EntradasStock
{
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioLotes _lotes;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly UbicacionHabitual _ubicaciones;
    private readonly LugaresStock _lugares;
    private readonly IReloj _reloj;

    public EntradasStock(IRepositorioExistencias existencias, IRepositorioMovimientos movimientos, IRepositorioLotes lotes, IConsultaArticulosInventario articulos,
        UbicacionHabitual ubicaciones, LugaresStock lugares, IReloj reloj)
    {
        _lugares = lugares;
        _ubicaciones = ubicaciones;
        _existencias = existencias;
        _movimientos = movimientos;
        _lotes = lotes;
        _articulos = articulos;
        _reloj = reloj;
    }

    /// <summary>
    /// Comprueba los lotes de una entrada y los completa (cantidad y caducidad), sin registrar nada: lo usa quien tiene que
    /// saber si la mercancía podrá entrar antes de guardar su documento.
    /// </summary>
    /// <param name="vistos">Números de serie de otras líneas del mismo documento; se le añaden los de esta.</param>
    /// <param name="yaDentro">Los que están en el almacén porque entraron con el mismo documento, que se está corrigiendo.</param>
    public async Task<Resultado<IReadOnlyList<LotePreparado>>> PrepararAsync(Guid empresaId, Guid productoId, decimal cantidad, DateOnly fecha,
        IReadOnlyList<LoteEntrada>? lotes, ISet<(Guid ProductoId, string Serie)>? vistos = null, IReadOnlySet<(Guid ProductoId, string Serie)>? yaDentro = null, CancellationToken ct = default)
    {
        cantidad = ReglaReparto.Redondear(cantidad);
        if (cantidad <= 0m)
        {
            return Fallo("inventario.cantidad_invalida", "La cantidad debe ser mayor que cero.");
        }

        var articulo = await _articulos.ObtenerAsync(productoId, ct).ConfigureAwait(false);
        var indicados = (lotes ?? []).Where(l => !string.IsNullOrWhiteSpace(l.Codigo)).Select(l => l with { Codigo = l.Codigo.Trim() }).ToList();
        if (indicados.Count == 0)
        {
            return articulo.Lotes.Trazabilidad switch
            {
                TrazabilidadArticulo.Lote => Fallo("inventario.lote_obligatorio", $"«{articulo.Nombre}» se gestiona por lotes: indica el lote de entrada."),
                TrazabilidadArticulo.Serie => Fallo("inventario.serie_obligatoria", $"«{articulo.Nombre}» se gestiona por número de serie: indica el de cada unidad de entrada."),
                _ => Resultado.Ok<IReadOnlyList<LotePreparado>>([new LotePreparado(null, cantidad)]),
            };
        }

        if (indicados.Find(l => l.Codigo.Length > Lote.LongitudMaximaCodigo) is { } largo)
        {
            return Fallo("inventario.lote_largo", $"El lote «{largo.Codigo[..20]}…» pasa de {Lote.LongitudMaximaCodigo} caracteres.");
        }

        if (indicados.GroupBy(l => l.Codigo, StringComparer.Ordinal).FirstOrDefault(g => g.Skip(1).Any()) is { } repetido)
        {
            return Fallo("inventario.lote_repetido", $"«{repetido.Key}» está dos veces en la entrada de «{articulo.Nombre}».");
        }

        var enSerie = articulo.Lotes.Trazabilidad == TrazabilidadArticulo.Serie;
        var cantidades = enSerie
            ? await ComprobarSeriesAsync(empresaId, articulo, cantidad, indicados, vistos, yaDentro, ct).ConfigureAwait(false)
            : RepartirCantidad(articulo, cantidad, indicados);
        if (cantidades.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<LotePreparado>>(cantidades.Error);
        }

        var preparados = new List<LotePreparado>(indicados.Count);
        foreach (var (indicado, suya) in indicados.Zip(cantidades.Valor))
        {
            var ficha = await _lotes.ObtenerAsync(empresaId, productoId, indicado.Codigo, ct).ConfigureAwait(false);
            if (Fechas(articulo, indicado, ficha, fecha) is { } error)
            {
                return Resultado.Fallo<IReadOnlyList<LotePreparado>>(error);
            }

            var fabricacion = indicado.FechaFabricacion ?? ficha?.FechaFabricacion;
            var caducidad = indicado.Caducidad ?? ficha?.Caducidad ?? articulo.Lotes.CaducidadDesde(fabricacion ?? fecha);
            preparados.Add(new LotePreparado(indicado.Codigo, suya, caducidad, fabricacion, indicado.LoteProveedor));
        }

        return Resultado.Ok<IReadOnlyList<LotePreparado>>(preparados);
    }

    /// <summary>Registra la entrada: suma a las existencias de cada lote, deja su movimiento y da de alta (o completa) la ficha del lote.</summary>
    public Task<Resultado<IReadOnlyList<Existencia>>> EntrarAsync(Guid empresaId, OrdenEntrada orden, CancellationToken ct = default) => EntrarAsync(empresaId, orden, null, ct);

    /// <param name="yaDentro">Los números de serie que están en el almacén porque entraron con el mismo documento, que se está corrigiendo.</param>
    internal async Task<Resultado<IReadOnlyList<Existencia>>> EntrarAsync(Guid empresaId, OrdenEntrada orden, IReadOnlySet<(Guid ProductoId, string Serie)>? yaDentro, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(orden);
        if (await _lugares.AdmiteEntradaAsync(orden.AlmacenId, orden.UbicacionId, ct: ct).ConfigureAwait(false) is { } noEntra)
        {
            return Resultado.Fallo<IReadOnlyList<Existencia>>(noEntra);
        }

        var preparados = await PrepararAsync(empresaId, orden.ProductoId, orden.Cantidad, orden.Fecha, orden.Lotes, null, yaDentro, ct).ConfigureAwait(false);
        if (preparados.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<Existencia>>(preparados.Error);
        }

        var ubicacionId = orden.UbicacionId
            ?? await _ubicaciones.ResolverAsync(empresaId, orden.ProductoId, orden.AlmacenId, orden.ProveedorId, ct).ConfigureAwait(false);
        var tocadas = new List<Existencia>(preparados.Valor.Count);
        foreach (var l in preparados.Valor)
        {
            var existencia = await _existencias.ObtenerAsync(empresaId, orden.ProductoId, orden.AlmacenId, ubicacionId, l.Codigo, ct).ConfigureAwait(false);
            if (existencia is null)
            {
                existencia = Existencia.Nueva(empresaId, orden.ProductoId, orden.AlmacenId, ubicacionId, l.Codigo);
                _existencias.Agregar(existencia);
            }

            existencia.Aumentar(l.Cantidad);
            tocadas.Add(existencia);
            _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, orden.ProductoId, orden.AlmacenId, ubicacionId, orden.Tipo, l.Cantidad, orden.Fecha,
                orden.Motivo, orden.Referencia, _reloj, l.Codigo, orden.CosteUnitario ?? orden.CosteEstimado, operacionId: orden.OperacionId, origen: orden.Documento,
                costeEstimado: orden.CosteUnitario is null));
            await RegistrarLoteAsync(empresaId, orden, l, ct).ConfigureAwait(false);
        }

        return Resultado.Ok<IReadOnlyList<Existencia>>(tocadas);
    }

    /// <summary>
    /// Un recuento que deja más de lo que había de un artículo por lote tiene que decir de cuál, y de un número de serie solo
    /// puede haber uno. Da de alta la ficha del lote si no la tenía. Null si se admite.
    /// </summary>
    /// <param name="caducidad">De un lote sin ficha, cuándo caduca. Null = lo que dure el artículo.</param>
    public async Task<Error?> AdmitirRecuentoAsync(Guid empresaId, Guid productoId, string? lote, decimal contado, decimal habia, DateOnly fecha, DateOnly? caducidad = null,
        CancellationToken ct = default)
    {
        if (contado <= 0m || contado <= habia)
        {
            return null;
        }

        var articulo = await _articulos.ObtenerAsync(productoId, ct).ConfigureAwait(false);
        if (PorQueNoSeCuenta(articulo, lote, contado) is { } error)
        {
            return error;
        }

        if (string.IsNullOrWhiteSpace(lote))
        {
            return null;
        }

        var codigo = lote.Trim();
        if (await _lotes.ObtenerAsync(empresaId, productoId, codigo, ct).ConfigureAwait(false) is null)
        {
            _lotes.Agregar(Lote.Nuevo(empresaId, productoId, codigo, new FichaLote(caducidad ?? articulo.Lotes.CaducidadDesde(fecha), Origen: "Recuento"), fecha, _reloj));
        }

        return null;
    }

    /// <summary>Un artículo por lotes se cuenta lote a lote, y de un número de serie solo puede haber uno. Null si vale.</summary>
    internal static Error? PorQueNoSeCuenta(ArticuloInventario articulo, string? lote, decimal contado)
    {
        var serie = articulo.Lotes.Trazabilidad == TrazabilidadArticulo.Serie;
        return serie && contado > 1m ? Error.Validacion("inventario.series_no_cuadran", $"De un número de serie de «{articulo.Nombre}» solo puede haber una unidad.")
            : string.IsNullOrWhiteSpace(lote) && articulo.Lotes.Trazabilidad != TrazabilidadArticulo.Ninguna
                ? Error.Validacion("inventario.lote_obligatorio", $"«{articulo.Nombre}» se gestiona por {(serie ? "números de serie" : "lotes")}: indica {(serie ? "el número" : "el lote")} de la cantidad contada.")
            : null;
    }

    private async Task RegistrarLoteAsync(Guid empresaId, OrdenEntrada orden, LotePreparado l, CancellationToken ct)
    {
        if (l.Codigo is not { } codigo)
        {
            return;
        }

        var datos = new FichaLote(l.Caducidad, l.FechaFabricacion, orden.Origen, orden.PartidaId, orden.ProveedorId, l.LoteProveedor);
        if (await _lotes.ObtenerAsync(empresaId, orden.ProductoId, codigo, ct).ConfigureAwait(false) is { } ficha)
        {
            ficha.Completar(datos);
        }
        else
        {
            _lotes.Agregar(Lote.Nuevo(empresaId, orden.ProductoId, codigo, datos, orden.Fecha, _reloj));
        }
    }

    /// <summary>Lo que entra de cada lote: con uno solo, todo; con varios, lo que diga cada uno, que tiene que sumar lo que entra.</summary>
    private static Resultado<IReadOnlyList<decimal>> RepartirCantidad(ArticuloInventario articulo, decimal cantidad, List<LoteEntrada> lotes)
    {
        if (lotes is [{ Cantidad: null }])
        {
            return Resultado.Ok<IReadOnlyList<decimal>>([cantidad]);
        }

        if (lotes.Find(l => l.Cantidad is null or <= 0m) is { } sin)
        {
            return Resultado.Fallo<IReadOnlyList<decimal>>(Error.Validacion("inventario.lote_sin_cantidad", $"Indica la cantidad de entrada del lote «{sin.Codigo}» de «{articulo.Nombre}»."));
        }

        var suyas = lotes.Select(l => ReglaReparto.Redondear(l.Cantidad!.Value)).ToList();
        var suma = suyas.Sum();
        return suma == cantidad
            ? Resultado.Ok<IReadOnlyList<decimal>>(suyas)
            : Resultado.Fallo<IReadOnlyList<decimal>>(Error.Validacion("inventario.lotes_no_cuadran",
                $"Los lotes de «{articulo.Nombre}» suman {suma.EnEspanol()} y entran {cantidad.EnEspanol()}."));
    }

    private async Task<Resultado<IReadOnlyList<decimal>>> ComprobarSeriesAsync(Guid empresaId, ArticuloInventario articulo, decimal cantidad, List<LoteEntrada> series,
        ISet<(Guid, string)>? vistos, IReadOnlySet<(Guid, string)>? yaDentro, CancellationToken ct)
    {
        Resultado<IReadOnlyList<decimal>> Mal(string codigo, string mensaje) => Resultado.Fallo<IReadOnlyList<decimal>>(Error.Validacion(codigo, mensaje));
        if (series.Count != cantidad || series.Exists(s => s.Cantidad is not (null or 1m)))
        {
            return Mal("inventario.series_no_cuadran", $"Entran {cantidad.EnEspanol()} de «{articulo.Nombre}» y hay {series.Count} "
                + $"{(series.Count == 1 ? "número" : "números")} de serie: indica uno por unidad.");
        }

        if (vistos is not null && series.Find(s => !vistos.Add((articulo.Id, s.Codigo))) is { } otraLinea)
        {
            return Mal("inventario.lote_repetido", $"El número de serie «{otraLinea.Codigo}» de «{articulo.Nombre}» está dos veces.");
        }

        var dentro = (await _existencias.ListarPorProductoAsync(empresaId, articulo.Id, ct).ConfigureAwait(false)).Where(e => e.Cantidad > 0m && e.Lote is not null)
            .GroupBy(e => e.Lote!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().AlmacenNombre, StringComparer.Ordinal);
        return series.Find(s => dentro.ContainsKey(s.Codigo) && yaDentro?.Contains((articulo.Id, s.Codigo)) != true) is { } ya
            ? Mal("inventario.serie_en_almacen", $"El número de serie «{ya.Codigo}» de «{articulo.Nombre}» ya está en el almacén {dentro[ya.Codigo]}.")
            : Resultado.Ok<IReadOnlyList<decimal>>(series.ConvertAll(_ => 1m));
    }

    private Error? Fechas(ArticuloInventario articulo, LoteEntrada l, Lote? ficha, DateOnly fecha)
    {
        if (l.FechaFabricacion is { } fabricado && fabricado > (fecha > _reloj.Hoy ? fecha : _reloj.Hoy))
        {
            return Error.Validacion("lote.fechas_no_validas", $"La fecha de fabricación del lote «{l.Codigo}» es posterior a su entrada.");
        }

        if (Lote.FechasNoValidas(l.FechaFabricacion, l.Caducidad) is { } error)
        {
            return error;
        }

        // El mismo lote no puede tener dos caducidades: o es otra mercancía o una de las dos fechas está mal.
        return ficha?.Caducidad is { } suya && l.Caducidad is { } otra && suya != otra
            ? Error.Conflicto("lote.otra_caducidad", $"El lote «{l.Codigo}» de «{articulo.Nombre}» ya entró con caducidad {suya:dd/MM/yyyy}. "
                + "Si es otra mercancía, usa otro código; si la fecha estaba mal, corrígela antes en su ficha.")
            : null;
    }

    private static Resultado<IReadOnlyList<LotePreparado>> Fallo(string codigo, string mensaje) =>
        Resultado.Fallo<IReadOnlyList<LotePreparado>>(Error.Validacion(codigo, mensaje));
}
