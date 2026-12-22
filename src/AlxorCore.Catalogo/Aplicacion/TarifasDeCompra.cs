using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Cómo se calculan los precios nuevos al cambiar varios a la vez.</summary>
public enum ModoCambioPrecio
{
    /// <summary>Un tanto por ciento más o menos.</summary>
    Porcentaje = 1,

    /// <summary>Un importe más o menos, en la divisa y la unidad de cada precio.</summary>
    Importe = 2,

    /// <summary>El mismo precio de tarifa con otros descuentos.</summary>
    Descuentos = 3,
}

/// <summary>Las condiciones de un proveedor en un artículo.</summary>
public sealed record CondicionElegida(Guid ProductoId, Guid ProveedorId);

/// <summary>Cambia los precios de varios artículos a la vez.</summary>
/// <param name="Valor">El porcentaje, el importe o el primer descuento.</param>
/// <param name="Valor2">El segundo descuento.</param>
/// <param name="Desde">Primer día del precio nuevo. Si hay una oferta en curso, empieza cuando acaba.</param>
/// <param name="Hasta">Con fecha de fin es una oferta: al acabar vuelve la tarifa.</param>
/// <param name="Redondeo">A múltiplos de cuánto se redondea el precio (0,05…). 0 = cuatro decimales.</param>
/// <param name="CosteFicha">Poner también el precio de compra de la ficha, si es el proveedor habitual y el precio ya vale hoy.</param>
public sealed record ModificarPreciosComando(IReadOnlyList<CondicionElegida> Condiciones, ModoCambioPrecio Modo, decimal Valor, DateOnly Desde, DateOnly? Hasta = null, decimal Valor2 = 0m,
    decimal Redondeo = 0m, bool CosteFicha = false, bool Previsualizar = true);

/// <summary>Un precio con sus descuentos.</summary>
public sealed record PrecioConDescuentosDto(decimal Precio, decimal Descuento, decimal Descuento2, decimal Neto);

/// <summary>Un tramo por cantidad antes y después de un cambio de precios.</summary>
public sealed record TramoCambiadoDto(decimal CantidadDesde, PrecioConDescuentosDto Antes, PrecioConDescuentosDto Despues);

/// <summary>Cómo quedan los precios de un proveedor en un artículo.</summary>
/// <param name="Desde">Día en el que empiezan. Null = no cambian.</param>
/// <param name="Error">Por qué no se pueden cambiar. Null = se pueden.</param>
public sealed record CambioDePreciosDto(Guid ProductoId, Guid ProveedorId, string? Referencia, string Articulo, string Unidad, decimal PrecioPor, string Divisa, DateOnly? Desde,
    IReadOnlyList<TramoCambiadoDto> Tramos, IReadOnlyList<string> Avisos, string? Error);

/// <param name="Cambian">Condiciones (un proveedor en un artículo) a las que cambia el precio.</param>
/// <param name="CostesFicha">Artículos a los que cambia además el precio de compra de la ficha.</param>
public sealed record PreciosModificadosDto(IReadOnlyList<CambioDePreciosDto> Lineas, int Cambian, int ConError, int CostesFicha, bool Aplicado);

/// <summary>Una fila de la tarifa del proveedor. Lo que no trae el fichero va a null y conserva lo que ya hubiera.</summary>
/// <param name="Referencia">La del proveedor.</param>
/// <param name="Codigo">El código propio del artículo.</param>
/// <param name="Unidad">Aquella a la que se refiere el precio.</param>
/// <param name="PvpRecomendado">Por esa misma unidad.</param>
/// <param name="Error">Lo que no se ha podido leer de la fila.</param>
public sealed record FilaTarifa(int Numero, string? Referencia = null, string? Codigo = null, string? CodigoBarras = null, string? Descripcion = null, decimal? Precio = null,
    decimal? Descuento = null, decimal? Descuento2 = null, string? Unidad = null, decimal? PrecioPor = null, decimal? CantidadDesde = null, decimal? CantidadMinima = null,
    decimal? Multiplo = null, int? PlazoEntregaDias = null, decimal? PvpRecomendado = null, string? Divisa = null, string? Error = null);

/// <summary>Cómo se importa la tarifa de un proveedor.</summary>
/// <param name="Documento">De dónde sale: el nombre del fichero.</param>
/// <param name="AnadirNuevos">Añadir el proveedor a los artículos que aún no lo tienen.</param>
public sealed record OpcionesTarifa(Guid ProveedorId, DateOnly Desde, DateOnly? Hasta, string? Documento, string? Divisa = null, bool AnadirNuevos = true, bool CosteFicha = false,
    bool Previsualizar = true);

/// <summary>Qué pasa con una fila de la tarifa.</summary>
public enum EstadoFilaTarifa
{
    Sube = 1,
    Baja = 2,

    /// <summary>El precio es el que ya tenía.</summary>
    Igual = 3,

    /// <summary>El proveedor no tenía precio en el artículo.</summary>
    Nuevo = 4,

    /// <summary>El artículo existe, pero no es suyo y no se ha pedido añadírselo, o está de baja.</summary>
    Omitida = 5,

    /// <summary>Ningún artículo tiene esos códigos.</summary>
    SinArticulo = 6,

    Error = 7,
}

/// <summary>Una fila de la tarifa y lo que cambia. Los precios van con descuentos, por <paramref name="PrecioPor"/> <paramref name="Unidad"/> y en su divisa.</summary>
/// <param name="Codigo">El código que trae el fichero.</param>
/// <param name="Desde">Día en el que empieza el precio. Null = no cambia.</param>
/// <param name="Variacion">Tanto por ciento. Null = no tenía precio.</param>
public sealed record LineaTarifaDto(int Fila, string? Codigo, string? Descripcion, EstadoFilaTarifa Estado, Guid? ProductoId, string? Referencia, string? Articulo, string? Unidad,
    decimal PrecioPor, string? Divisa, decimal CantidadDesde, decimal? Anterior, decimal? Nuevo, decimal? Variacion, DateOnly? Desde, IReadOnlyList<string> Avisos);

/// <summary>Un artículo que se le compra al proveedor y no viene en su tarifa.</summary>
public sealed record ArticuloAusenteDto(Guid ProductoId, string? Referencia, string Articulo, string? ReferenciaProveedor);

public sealed record TarifaImportadaDto(IReadOnlyList<LineaTarifaDto> Lineas, IReadOnlyList<ArticuloAusenteDto> NoVienen, int CostesFicha, bool Aplicada);

/// <summary>Los precios de compra de muchos artículos a la vez: subirlos o bajarlos en bloque y leer la tarifa que manda un proveedor.</summary>
public sealed class TarifasDeCompra
{
    /// <summary>A partir de este tanto por ciento se avisa: suele ser que el precio viene en otra unidad.</summary>
    public const decimal VariacionLlamativa = 50m;

    public const int LongitudMaximaDocumento = 60;

    private readonly IRepositorioProductos _productos;
    private readonly IRepositorioProveedoresArticulo _proveedores;
    private readonly IRepositorioHistoricoPrecios _historico;
    private readonly MaestroUnidades _unidades;
    private readonly IConversorDivisa _divisas;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    public TarifasDeCompra(IRepositorioProductos productos, IRepositorioProveedoresArticulo proveedores, IRepositorioHistoricoPrecios historico, MaestroUnidades unidades,
        IConversorDivisa divisas, IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _productos = productos;
        _proveedores = proveedores;
        _historico = historico;
        _unidades = unidades;
        _divisas = divisas;
        _unidad = unidad;
        _reloj = reloj;
    }

    private DateOnly Hoy => DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);

    /// <summary>
    /// Cambia los precios de las condiciones elegidas, con todos sus tramos, desde un día. Las que no se puedan cambiar quedan como
    /// están y se dice por qué. Con <see cref="ModificarPreciosComando.Previsualizar"/> no se guarda nada.
    /// </summary>
    public async Task<Resultado<PreciosModificadosDto>> ModificarAsync(Guid empresaId, ModificarPreciosComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (Comprobar(c) is { } error)
        {
            return Resultado.Fallo<PreciosModificadosDto>(error);
        }

        var elegidas = c.Condiciones.Select(x => (x.ProductoId, x.ProveedorId)).ToHashSet();
        var ids = elegidas.Select(x => x.ProductoId).Distinct().ToList();
        var articulos = (await _productos.PorVariosIdsAsync(ids, ct).ConfigureAwait(false)).ToDictionary(p => p.Id);
        var lineas = new List<CambioDePreciosDto>();
        var cambiadas = new List<(Producto, ProveedorArticulo)>();
        foreach (var suyas in (await _proveedores.DeArticulosAsync(ids, ct).ConfigureAwait(false)).Where(s => elegidas.Contains((s.ProductoId, s.ProveedorId))))
        {
            var articulo = articulos[suyas.ProductoId];
            var (inicio, anterior) = suyas.ListaAnterior(c.Desde, c.Hasta);
            var antes = anterior.Select(p => p.Datos).ToList();
            var despues = antes.Select(p => Cambiar(p, c)).ToList();
            var fechas = AvisosDeFechas(suyas, c.Desde, inicio, c.Hasta);
            var puesta = antes.Count == 0
                ? Resultado.Fallo<DateOnly?>(Error.Validacion("proveedores.sin_precio", "No tiene ningún precio que cambiar."))
                : suyas.PonerLista(c.Desde, c.Hasta, despues, OrigenPrecioCompra.Modificacion, null, _reloj);
            if (puesta is { EsCorrecto: true, Valor: not null })
            {
                cambiadas.Add((articulo, suyas));
            }

            lineas.Add(new CambioDePreciosDto(articulo.Id, suyas.ProveedorId, articulo.Referencia, articulo.Nombre, suyas.UnidadPrecio, suyas.PrecioPor, suyas.Divisa,
                puesta.EsCorrecto ? puesta.Valor : null, antes.Zip(despues, (a, d) => new TramoCambiadoDto(a.CantidadDesde, ConDescuentos(a), ConDescuentos(d))).ToList(),
                puesta is { EsCorrecto: true, Valor: not null } ? fechas : [],
                puesta.EsFallo ? puesta.Error.Mensaje : null));
        }

        var costes = c.CosteFicha ? await PonerCostesAsync(empresaId, cambiadas, ct).ConfigureAwait(false) : 0;
        if (!c.Previsualizar)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return Resultado.Ok(new PreciosModificadosDto(lineas.OrderBy(l => l.Articulo, StringComparer.OrdinalIgnoreCase).ToList(), cambiadas.Count, lineas.Count(l => l.Error is not null), costes, !c.Previsualizar));
    }

    /// <summary>
    /// Pone en los artículos los precios de la tarifa de un proveedor. Cada fila se busca por la referencia del proveedor, el código
    /// de barras y el código propio, en ese orden; varias filas del mismo artículo son sus tramos por cantidad. Lo que el fichero no
    /// trae (descuentos, mínimo, plazo…) se queda como estaba.
    /// </summary>
    public async Task<Resultado<TarifaImportadaDto>> ImportarAsync(Guid grupoId, Guid empresaId, IReadOnlyList<FilaTarifa> filas, OpcionesTarifa o, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filas);
        ArgumentNullException.ThrowIfNull(o);
        if (o.Hasta < o.Desde)
        {
            return Resultado.Fallo<TarifaImportadaDto>(FechasAlReves());
        }

        if (filas.Count == 0)
        {
            return Resultado.Fallo<TarifaImportadaDto>(Error.Validacion("tarifa.sin_filas", "El fichero no tiene ninguna fila con precios."));
        }

        var suyas = (await _proveedores.DeProveedorAsync(o.ProveedorId, ct).ConfigureAwait(false)).ToDictionary(s => s.ProductoId);
        var unidades = await _unidades.UnidadesAsync(grupoId, ct).ConfigureAwait(false);
        var buscador = await BuscadorAsync(filas, suyas, ct).ConfigureAwait(false);
        var lineas = new List<LineaTarifaDto>();
        var delArticulo = new Dictionary<Guid, List<(FilaTarifa Fila, string? UnidadCodigo)>>();
        var vienen = new HashSet<Guid>();
        foreach (var f in filas)
        {
            var (articulo, unidadCodigo, motivo) = buscador.Buscar(f);
            if (articulo is not null)
            {
                vienen.Add(articulo.Id);
            }

            if (articulo is null || f.Error is not null)
            {
                lineas.Add(Sola(f, f.Error is not null || motivo is not null ? EstadoFilaTarifa.Error : EstadoFilaTarifa.SinArticulo, articulo, f.Error ?? motivo));
            }
            else if (delArticulo.TryGetValue(articulo.Id, out var otras))
            {
                otras.Add((f, unidadCodigo));
            }
            else
            {
                delArticulo[articulo.Id] = [(f, unidadCodigo)];
            }
        }

        var cambiadas = new List<(Producto, ProveedorArticulo)>();
        foreach (var (id, suyasFilas) in delArticulo)
        {
            var (nuevas, condiciones) = Tarifar(buscador.Articulos[id], suyas.GetValueOrDefault(id), suyasFilas, unidades, o);
            lineas.AddRange(nuevas);
            if (condiciones is not null)
            {
                cambiadas.Add((buscador.Articulos[id], condiciones));
            }
        }

        var costes = o.CosteFicha ? await PonerCostesAsync(empresaId, cambiadas, ct).ConfigureAwait(false) : 0;
        if (!o.Previsualizar)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        var noVienen = suyas.Values.Where(s => s.Activo && !vienen.Contains(s.ProductoId) && buscador.Articulos[s.ProductoId].Activo)
            .Select(s => new ArticuloAusenteDto(s.ProductoId, buscador.Articulos[s.ProductoId].Referencia, buscador.Articulos[s.ProductoId].Nombre, s.Referencia))
            .OrderBy(a => a.Articulo, StringComparer.OrdinalIgnoreCase).ToList();
        return Resultado.Ok(new TarifaImportadaDto(lineas.OrderBy(l => l.Fila).ToList(), noVienen, costes, !o.Previsualizar));
    }

    private static Error? Comprobar(ModificarPreciosComando c) =>
        c.Condiciones is not { Count: > 0 } ? Error.Validacion("precios.sin_articulos", "Elige al menos un artículo.")
        : c.Hasta < c.Desde ? FechasAlReves()
        : c.Redondeo < 0m ? Error.Validacion("precios.redondeo_no_valido", "El redondeo no puede ser negativo.")
        : c.Modo == ModoCambioPrecio.Descuentos ? (c.Valor is < 0m or >= 100m || c.Valor2 is < 0m or >= 100m
            ? Error.Validacion("proveedores.descuento_no_valido", "Los descuentos del proveedor van de 0 a menos de 100.") : null)
        : c.Valor == 0m && c.Redondeo == 0m ? Error.Validacion("precios.sin_cambio", "Indica cuánto cambian los precios.")
        : c.Modo == ModoCambioPrecio.Porcentaje && c.Valor <= -100m ? Error.Validacion("precios.porcentaje_no_valido", "Un precio no puede bajar un 100 % o más.")
        : Enum.IsDefined(c.Modo) ? null : Error.Validacion("precios.modo_no_valido", "Indica cómo cambian los precios.");

    private static Error FechasAlReves() => Error.Validacion("proveedores.vigencia_no_valida", "La fecha de fin es anterior a la de inicio.");

    private static DatosPrecioProveedor Cambiar(DatosPrecioProveedor p, ModificarPreciosComando c)
    {
        var precio = c.Modo switch
        {
            ModoCambioPrecio.Porcentaje => p.Precio * (1m + (c.Valor / 100m)),
            ModoCambioPrecio.Importe => p.Precio + c.Valor,
            _ => p.Precio,
        };
        precio = Redondeo.Precio(c.Redondeo > 0m ? Math.Round(precio / c.Redondeo, MidpointRounding.AwayFromZero) * c.Redondeo : precio);
        return c.Modo == ModoCambioPrecio.Descuentos ? p with { Precio = precio, Descuento = Redondeo.Dos(c.Valor), Descuento2 = Redondeo.Dos(c.Valor2) } : p with { Precio = precio };
    }

    private static decimal Neto(DatosPrecioProveedor p) => Redondeo.Precio(PreciosDeCompra.Neto(p.Precio, p.Descuento, p.Descuento2));

    private static PrecioConDescuentosDto ConDescuentos(DatosPrecioProveedor p) => new(p.Precio, p.Descuento, p.Descuento2, Neto(p));

    private static List<string> AvisosDeFechas(ProveedorArticulo suyas, DateOnly pedido, DateOnly inicio, DateOnly? hasta)
    {
        var avisos = new List<string>();
        if (inicio > pedido)
        {
            avisos.Add($"Está de oferta hasta el {inicio.AddDays(-1):dd/MM/yyyy}: el precio nuevo empieza después.");
        }

        if (hasta is null && suyas.SiguienteLista(inicio) is { } otra)
        {
            avisos.Add($"Ya tiene puesto otro precio desde el {otra:dd/MM/yyyy}.");
        }

        return avisos;
    }

    // El coste de la ficha es el del proveedor habitual pidiéndole lo mínimo, y el que vale hoy: un precio futuro no lo cambia.
    private async Task<int> PonerCostesAsync(Guid empresaId, List<(Producto Articulo, ProveedorArticulo Suyas)> cambiadas, CancellationToken ct)
    {
        var cambian = 0;
        foreach (var (articulo, suyas) in cambiadas.Where(x => x.Articulo.ProveedorHabitualId is null || x.Articulo.ProveedorHabitualId == x.Suyas.ProveedorId))
        {
            if (suyas.PrecioPara(Hoy, suyas.CantidadAPedir(0m)) is { } hoy
                && await _divisas.AEurosAsync(empresaId, suyas.Divisa, suyas.NetoPorBase(hoy, articulo.FactorDe(suyas.UnidadPrecio) ?? 1m), Hoy, ct).ConfigureAwait(false) is { } euros
                && articulo.CambiarPrecioCompra(euros, _reloj))
            {
                _historico.Agregar(HistoricoPrecio.Registrar(articulo.GrupoId, articulo.Id, articulo.PrecioUnitario, articulo.PrecioCompra, _reloj.AhoraUtc));
                cambian++;
            }
        }

        return cambian;
    }

    /// <summary>Los precios de un artículo según sus filas. Devuelve las condiciones solo si cambia algún precio.</summary>
    private (IReadOnlyList<LineaTarifaDto> Lineas, ProveedorArticulo? Cambiadas) Tarifar(Producto articulo, ProveedorArticulo? suyas, List<(FilaTarifa Fila, string? UnidadCodigo)> filas,
        IReadOnlyList<UnidadMedida> unidades, OpcionesTarifa o)
    {
        List<LineaTarifaDto> Todas(EstadoFilaTarifa estado, string motivo) => filas.Select(x => Sola(x.Fila, estado, articulo, motivo)).ToList();
        if (suyas is null && (!articulo.Activo || !o.AnadirNuevos))
        {
            return (Todas(EstadoFilaTarifa.Omitida, articulo.Activo ? "No se le compra a este proveedor." : "El artículo está de baja."), null);
        }

        var lineas = new List<LineaTarifaDto>();
        var leidas = new List<(FilaTarifa Fila, string? Unidad)>();
        foreach (var (f, unidadCodigo) in filas)
        {
            var unidad = string.IsNullOrWhiteSpace(f.Unidad) ? unidadCodigo : articulo.UnidadPropia(UnidadMedida.Buscar(unidades, f.Unidad)?.Codigo ?? f.Unidad);
            var motivo = f.Precio is null ? "La fila no tiene precio."
                : unidad is null && !string.IsNullOrWhiteSpace(f.Unidad) ? $"El artículo no se maneja en «{f.Unidad.Trim()}»: añádela a sus unidades."
                : f.PrecioPor <= 0m ? "El precio tiene que ser por una cantidad mayor que cero."
                : f.CantidadMinima < 0m || f.Multiplo < 0m || f.PlazoEntregaDias < 0 ? "El plazo, el mínimo y el múltiplo no pueden ser negativos."
                : f.Referencia?.Trim().Length > ProveedorArticulo.LongitudMaximaReferencia ? $"La referencia tiene más de {ProveedorArticulo.LongitudMaximaReferencia} caracteres."
                : leidas.Find(x => (x.Fila.CantidadDesde ?? 0m) == (f.CantidadDesde ?? 0m)).Fila is { } repetida ? $"El artículo ya sale en la fila {repetida.Numero}."
                : null;
            if (motivo is not null)
            {
                lineas.Add(Sola(f, EstadoFilaTarifa.Error, articulo, motivo));
            }
            else
            {
                leidas.Add((f, unidad));
            }
        }

        if (leidas.Count == 0)
        {
            return (lineas, null);
        }

        var primera = leidas[0].Fila;
        var divisa = (primera.Divisa ?? o.Divisa)?.Trim().ToUpperInvariant() is { Length: > 0 } d ? d : suyas?.Divisa ?? "EUR";
        if (suyas is { Precios.Count: > 0 } && suyas.Divisa != divisa)
        {
            return ([.. lineas, .. leidas.Select(x => Sola(x.Fila, EstadoFilaTarifa.Error, articulo, $"Sus precios están en {suyas.Divisa} y la tarifa, en {divisa}."))], null);
        }

        var nuevas = suyas is null;
        var avisos = new List<string>();
        if (suyas is null)
        {
            var creadas = ProveedorArticulo.Crear(articulo, o.ProveedorId, Condiciones(null, leidas, divisa), _reloj);
            if (creadas.EsFallo)
            {
                return ([.. lineas, .. leidas.Select(x => Sola(x.Fila, EstadoFilaTarifa.Error, articulo, creadas.Error.Mensaje))], null);
            }

            suyas = creadas.Valor;
        }

        foreach (var (f, unidad) in leidas)
        {
            suyas.AmpliarUnidadPrecio(articulo, unidad ?? suyas.UnidadPrecio, Por(f, unidad, suyas), _reloj);
        }

        var (inicio, anterior) = suyas.ListaAnterior(o.Desde, o.Hasta);
        var fechas = AvisosDeFechas(suyas, o.Desde, inicio, o.Hasta);
        var antes = anterior.Select(p => p.Datos).ToList();
        var tramos = leidas.ConvertAll(x => Tramo(articulo, suyas, x.Fila, x.Unidad, antes, o.Desde));
        var puesta = suyas.PonerLista(o.Desde, o.Hasta, tramos, OrigenPrecioCompra.Importacion, Recortar(o.Documento, LongitudMaximaDocumento), _reloj);
        if (puesta.EsFallo)
        {
            return ([.. lineas, .. leidas.Select(x => Sola(x.Fila, EstadoFilaTarifa.Error, articulo, puesta.Error.Mensaje))], null);
        }

        avisos.AddRange(puesta.Valor is null ? [] : fechas);
        if (nuevas)
        {
            _proveedores.Agregar(suyas);
        }
        else
        {
            if (primera.Referencia?.Trim() is { Length: > 0 } referencia && suyas.Referencia is { } vieja && !string.Equals(vieja, referencia, StringComparison.OrdinalIgnoreCase))
            {
                avisos.Add($"Su referencia era {vieja}.");
            }

            if (antes.Count > tramos.Count)
            {
                avisos.Add($"Tenía {antes.Count} precios por cantidad.");
            }

            suyas.Actualizar(articulo, Condiciones(suyas, leidas, divisa), _reloj);
        }

        if (!articulo.Activo)
        {
            avisos.Add("El artículo está de baja.");
        }
        else if (!suyas.Activo)
        {
            avisos.Add("Está marcado para no comprárselo.");
        }

        for (var i = 0; i < leidas.Count; i++)
        {
            var f = leidas[i].Fila;
            var previo = TramoPara(antes, tramos[i].CantidadDesde);
            var (viejo, nuevo) = (previo is null ? (decimal?)null : Neto(previo), Neto(tramos[i]));
            var variacion = viejo > 0m ? Math.Round((nuevo / viejo.Value - 1m) * 100m, 2, MidpointRounding.AwayFromZero) : (decimal?)null;
            var suyos = i == 0 ? avisos : [];
            lineas.Add(new LineaTarifaDto(f.Numero, CodigoDe(f), f.Descripcion, viejo is null ? EstadoFilaTarifa.Nuevo : nuevo > viejo ? EstadoFilaTarifa.Sube : nuevo < viejo ? EstadoFilaTarifa.Baja : EstadoFilaTarifa.Igual,
                articulo.Id, articulo.Referencia, articulo.Nombre, suyas.UnidadPrecio, suyas.PrecioPor, suyas.Divisa, tramos[i].CantidadDesde, viejo, nuevo, variacion, puesta.Valor,
                Math.Abs(variacion ?? 0m) > VariacionLlamativa ? [.. suyos, "Cambia mucho: comprueba a qué unidad se refiere el precio."] : suyos));
        }

        return (lineas, puesta.Valor is null ? null : suyas);
    }

    // Por cuántas unidades es el precio de la fila. Sin decirlo, por las de siempre si es la misma unidad, y si no, por una.
    private static decimal Por(FilaTarifa f, string? unidad, ProveedorArticulo suyas) =>
        f.PrecioPor ?? (unidad is null || string.Equals(unidad, suyas.UnidadPrecio, StringComparison.OrdinalIgnoreCase) ? suyas.PrecioPor : 1m);

    private static CondicionesProveedor Condiciones(ProveedorArticulo? suyas, List<(FilaTarifa Fila, string? Unidad)> filas, string divisa)
    {
        // Cada dato, de la primera fila que lo trae.
        T? Primero<T>(Func<FilaTarifa, T?> dato) => filas.Select(x => dato(x.Fila)).FirstOrDefault(v => v is not null && (v as string)?.Trim() != "");
        var f = filas[0];
        return new CondicionesProveedor(Primero(x => x.Referencia) ?? suyas?.Referencia, Recortar(Primero(x => x.Descripcion), ProveedorArticulo.LongitudMaximaDescripcion) ?? suyas?.Descripcion,
            suyas?.Activo ?? true, suyas?.UnidadPedido ?? f.Unidad, Primero(x => x.CantidadMinima) ?? suyas?.CantidadMinima ?? 0m, Primero(x => x.Multiplo) ?? suyas?.Multiplo ?? 0m,
            Primero(x => x.PlazoEntregaDias) ?? suyas?.PlazoEntregaDias ?? 0, suyas?.UnidadPrecio ?? f.Unidad, suyas?.PrecioPor ?? f.Fila.PrecioPor ?? 1m, divisa, suyas?.Observaciones);
    }

    // El precio de la fila en la unidad y la cantidad de las condiciones; lo que no trae, del tramo que valía para esa cantidad.
    private static DatosPrecioProveedor Tramo(Producto articulo, ProveedorArticulo suyas, FilaTarifa f, string? unidad, List<DatosPrecioProveedor> antes, DateOnly desde)
    {
        var factor = articulo.FactorDe(unidad ?? suyas.UnidadPrecio) ?? 1m;
        var veces = suyas.PrecioPor * (articulo.FactorDe(suyas.UnidadPrecio) ?? 1m) / (Por(f, unidad, suyas) * factor);
        var cantidad = (f.CantidadDesde ?? 0m) * (unidad is null ? 1m : factor / (articulo.FactorDe(suyas.UnidadPedido) ?? 1m));
        var previo = TramoPara(antes, cantidad);
        return new DatosPrecioProveedor(desde, Redondeo.Precio(f.Precio!.Value * veces), cantidad, null, f.Descuento ?? previo?.Descuento ?? 0m,
            f.Descuento2 ?? (f.Descuento is null ? previo?.Descuento2 : null) ?? 0m, f.PvpRecomendado / factor ?? previo?.PvpRecomendado);
    }

    private static DatosPrecioProveedor? TramoPara(List<DatosPrecioProveedor> tramos, decimal cantidad) => tramos.FindLast(p => p.CantidadDesde <= cantidad) ?? tramos.FirstOrDefault();

    private static LineaTarifaDto Sola(FilaTarifa f, EstadoFilaTarifa estado, Producto? articulo, string? motivo) =>
        new(f.Numero, CodigoDe(f), f.Descripcion, estado, articulo?.Id, articulo?.Referencia, articulo?.Nombre, f.Unidad, f.PrecioPor ?? 1m, f.Divisa, f.CantidadDesde ?? 0m, null, f.Precio, null, null,
            motivo is null ? [] : [motivo]);

    private static string? CodigoDe(FilaTarifa f) => new[] { f.Referencia, f.CodigoBarras, f.Codigo }.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))?.Trim();

    private static string? Recortar(string? texto, int maximo) => texto?.Trim() is not { Length: > 0 } t ? null : t.Length <= maximo ? t : t[..maximo].TrimEnd();

    private async Task<Buscador> BuscadorAsync(IReadOnlyList<FilaTarifa> filas, Dictionary<Guid, ProveedorArticulo> suyas, CancellationToken ct)
    {
        var claves = filas.SelectMany(f => CodigosBarras.Claves(f.CodigoBarras)).Distinct().ToList();
        var codigos = filas.Where(f => !string.IsNullOrWhiteSpace(f.Codigo)).Select(f => f.Codigo!.Trim().ToUpperInvariant()).Distinct().ToList();
        var encontrados = await _productos.PorCodigosAsync(codigos, claves, ct).ConfigureAwait(false);
        var suyos = await _productos.PorVariosIdsAsync(suyas.Keys, ct).ConfigureAwait(false);
        return new Buscador(suyos.Concat(encontrados).DistinctBy(p => p.Id).ToDictionary(p => p.Id), suyas.Values);
    }

    /// <summary>Encuentra el artículo de cada fila.</summary>
    private sealed class Buscador
    {
        private readonly ILookup<string, Guid> _porReferencia;
        private readonly Dictionary<string, (Producto Articulo, string? Unidad)> _porBarras = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Producto> _porCodigo = new(StringComparer.OrdinalIgnoreCase);

        public Buscador(Dictionary<Guid, Producto> articulos, IEnumerable<ProveedorArticulo> suyas)
        {
            Articulos = articulos;
            _porReferencia = suyas.Where(s => s.Referencia is not null).ToLookup(s => s.Referencia!, s => s.ProductoId, StringComparer.OrdinalIgnoreCase);
            foreach (var p in articulos.Values)
            {
                if (p.Referencia is not null)
                {
                    _porCodigo[p.Referencia] = p;
                }

                foreach (var c in p.CodigosBarras)
                {
                    _porBarras[c.Clave] = (p, c.Unidad);
                }
            }
        }

        public Dictionary<Guid, Producto> Articulos { get; }

        /// <summary>El artículo, la unidad de su código de barras (la caja) si es por la que se ha encontrado, o por qué no se sabe cuál es.</summary>
        public (Producto? Articulo, string? Unidad, string? Motivo) Buscar(FilaTarifa f)
        {
            var barras = CodigosBarras.Claves(f.CodigoBarras).Select(c => _porBarras.TryGetValue(c, out var x) ? x : default).FirstOrDefault(x => x.Articulo is not null);
            var referidos = string.IsNullOrWhiteSpace(f.Referencia) ? [] : _porReferencia[f.Referencia.Trim()].ToList();
            if (referidos.Count == 1)
            {
                return (Articulos[referidos[0]], null, null);
            }

            if (barras.Articulo is not null && (referidos.Count == 0 || referidos.Contains(barras.Articulo.Id)))
            {
                return (barras.Articulo, barras.Unidad, null);
            }

            if (referidos.Count > 1)
            {
                return (null, null, $"Varios artículos tienen la referencia {f.Referencia!.Trim()}: {string.Join(", ", referidos.Take(3).Select(id => Articulos[id].Nombre))}.");
            }

            var codigo = f.Codigo?.Trim();
            return codigo is { Length: > 0 } && _porCodigo.TryGetValue(codigo, out var propio) ? (propio, null, null)
                : CodigoDe(f) is null ? (null, null, "La fila no tiene ningún código.") : (null, null, null);
        }
    }
}
