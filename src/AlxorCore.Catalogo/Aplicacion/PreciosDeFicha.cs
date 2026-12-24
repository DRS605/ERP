using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Cuál de los dos precios de la ficha.</summary>
public enum PrecioFicha
{
    Venta = 1,

    /// <summary>El precio de compra: el coste estándar.</summary>
    Compra = 2,
}

/// <summary>Cambia a la vez el precio de la ficha de muchos artículos.</summary>
/// <param name="Partida">El suyo o uno de sus costes. El de compra también puede ser el del almacén.</param>
/// <param name="Valor">El porcentaje, el importe o el margen.</param>
/// <param name="ProductoIds">Solo estos artículos; con una plantilla van sus variantes. Null = los que se venden (o se compran) de la familia y la marca.</param>
/// <param name="FamiliaId">Solo los de esa familia y sus subfamilias.</param>
/// <param name="Multiplo">A múltiplos de cuánto se redondea (0,05…). 0 = cuatro decimales.</param>
/// <param name="Menos">Lo que se quita al múltiplo: 1 menos 0,01 termina en ,99.</param>
/// <param name="ConIva">El importe y el redondeo van sobre el precio con el IVA de cada artículo.</param>
/// <param name="SoloSubir">Los que saldrían más baratos que ahora se quedan como están.</param>
public sealed record CambiarPreciosComando(PrecioFicha Precio, PartidaPrecio Partida, ModoCalculoPrecio Modo, decimal Valor, IReadOnlyList<Guid>? ProductoIds = null, Guid? FamiliaId = null,
    Guid? MarcaId = null, decimal Multiplo = 0m, decimal Menos = 0m, bool HaciaArriba = false, bool ConIva = false, bool SoloSubir = false, bool Previsualizar = true);

/// <summary>Cómo queda el precio de un artículo, por unidad base.</summary>
/// <param name="Partida">El coste o el precio del que se parte. Null = no se sabe.</param>
/// <param name="Antes">Sin IVA.</param>
/// <param name="Margen">El que deja el precio nuevo sobre la venta, en %. Null = no se sabe el coste.</param>
/// <param name="Error">Por qué no se ha podido calcular. Null = se ha podido.</param>
public sealed record PrecioCambiadoDto(Guid ProductoId, string Nombre, string? Codigo, string Unidad, decimal? Partida, decimal Antes, decimal AntesConIva, decimal Despues, decimal DespuesConIva,
    decimal? Margen, bool Cambia, IReadOnlyList<string> Avisos, string? Error);

/// <param name="ConError">Los que no se han podido calcular: se quedan como están.</param>
public sealed record PreciosCambiadosDto(PrecioFicha Precio, IReadOnlyList<PrecioCambiadoDto> Articulos, int Cambian, int ConError, bool Aplicado);

/// <summary>
/// Cambia en bloque los precios de las fichas a partir de los que tienen o de su coste, con un porcentaje, un importe o el margen que se
/// quiere. Queda en el histórico de cada artículo. Los que no se pueden calcular se quedan como están y se dice por qué.
/// </summary>
public sealed class PreciosDeFicha
{
    private readonly IRepositorioProductos _productos;
    private readonly IConsultaProductos _articulos;
    private readonly IConsultaFamilias _familias;
    private readonly IRepositorioHistoricoPrecios _historico;
    private readonly IValoracionExistencias _costes;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    public PreciosDeFicha(IRepositorioProductos productos, IConsultaProductos articulos, IConsultaFamilias familias, IRepositorioHistoricoPrecios historico, IValoracionExistencias costes,
        IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _productos = productos;
        _articulos = articulos;
        _familias = familias;
        _historico = historico;
        _costes = costes;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <param name="actividades">Actividades de los artículos que puede ver el usuario. Null = todos.</param>
    public async Task<Resultado<PreciosCambiadosDto>> EjecutarAsync(Guid empresaId, Guid grupoId, CambiarPreciosComando c, IReadOnlyCollection<Guid>? actividades = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (Comprobar(c) is { } error)
        {
            return Resultado.Fallo<PreciosCambiadosDto>(error);
        }

        var familias = (await _familias.ListarAsync(ct).ConfigureAwait(false)).ToDictionary(f => f.Id);
        var elegidos = Elegir(c, await _articulos.ListarAsync(grupoId, false, actividades, ct).ConfigureAwait(false), familias);
        // El margen se dice con el coste del que se ha partido; partiendo del precio, con el de la ficha.
        var almacen = c.Partida is PartidaPrecio.CosteMedio or PartidaPrecio.UltimaCompra
            ? await _costes.CostesAsync(empresaId, c.Partida == PartidaPrecio.CosteMedio ? MetodoValoracion.Pmp : MetodoValoracion.UltimaCompra, ct).ConfigureAwait(false) : null;
        var vistas = elegidos.Select(a => (Articulo: a, Vista: Calcular(a, familias, almacen, c)))
            // La plantilla solo da el precio a sus variantes nuevas: si no se le puede calcular no hay nada que decir.
            .Where(x => !(x.Articulo.EsPlantilla && x.Vista.Error is not null)).Select(x => x.Vista).ToList();
        var cambian = vistas.Where(v => v.Cambia).ToDictionary(v => v.ProductoId, v => v.Despues);
        if (!c.Previsualizar && cambian.Count > 0)
        {
            await AplicarAsync(c, cambian, ct).ConfigureAwait(false);
        }

        return Resultado.Ok(new PreciosCambiadosDto(c.Precio, vistas.OrderBy(v => v.Nombre, StringComparer.OrdinalIgnoreCase).ToList(), cambian.Count, vistas.Count(v => v.Error is not null),
            !c.Previsualizar));
    }

    private async Task AplicarAsync(CambiarPreciosComando c, Dictionary<Guid, decimal> precios, CancellationToken ct)
    {
        var detalle = Explicar(c);
        foreach (var p in await _productos.PorVariosIdsAsync(precios.Keys, ct).ConfigureAwait(false))
        {
            if (c.Precio == PrecioFicha.Venta ? p.CambiarPrecioVenta(precios[p.Id], _reloj) : p.CambiarPrecioCompra(precios[p.Id], _reloj))
            {
                _historico.Agregar(HistoricoPrecio.De(p, _reloj.AhoraUtc, ProcesoPrecio.Modificacion, detalle));
            }
        }

        // Al guardar se recalculan los kits cuyo precio o coste sale de estos artículos.
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }

    private static Error? Comprobar(CambiarPreciosComando c)
    {
        var deCoste = c.Partida is PartidaPrecio.Coste or PartidaPrecio.CosteMedio or PartidaPrecio.UltimaCompra;
        return !Enum.IsDefined(c.Precio) || !Enum.IsDefined(c.Partida) || !Enum.IsDefined(c.Modo) || c.Modo == ModoCalculoPrecio.Descuento
                ? No("precios.modo_no_valido", "Indica el método de cálculo de los precios.")
            : c.Partida is PartidaPrecio.Ficha or PartidaPrecio.OtraTarifa || (c.Precio == PrecioFicha.Compra && c.Partida == PartidaPrecio.Coste)
                ? No("precios.partida_no_valida", "Selecciona el precio o el coste de origen.")
            : c.ProductoIds is { Count: 0 } ? No("precios.sin_articulos", "Selecciona al menos un artículo.")
            : c.Modo is ModoCalculoPrecio.Margen or ModoCalculoPrecio.MargenFamilia && (!deCoste || c.Precio == PrecioFicha.Compra)
                ? No("precios.margen_sin_coste", "El margen se calcula sobre un coste para poner el precio de venta.")
            : c.Modo == ModoCalculoPrecio.Margen && c.Valor is >= 100m or <= -1000m ? No("precios.margen_no_valido", "El margen sobre la venta tiene que ser menor que el 100 %.")
            : c.Modo == ModoCalculoPrecio.Porcentaje && c.Valor <= -100m ? No("precios.porcentaje_no_valido", "Un precio no puede bajar un 100 % o más.")
            : !new RedondeoComercial(c.Multiplo, c.Menos).EsValido ? No("precios.redondeo_no_valido", "El redondeo no es válido.")
            : c is { Partida: PartidaPrecio.Suyo, Valor: 0m, Multiplo: 0m } ? No("precios.sin_cambio", "Indica la variación de los precios.")
            : null;

        static Error No(string codigo, string mensaje) => Error.Validacion(codigo, mensaje);
    }

    private static List<ProductoDto> Elegir(CambiarPreciosComando c, IReadOnlyList<ProductoDto> todos, Dictionary<Guid, FamiliaDto> familias)
    {
        if (c.ProductoIds is { } pedidos)
        {
            var ids = pedidos.ToHashSet();
            return todos.Where(a => ids.Contains(a.Id) || (a.ProductoPadreId is { } padre && ids.Contains(padre))).ToList();
        }

        return todos.Where(a => (c.Precio == PrecioFicha.Venta ? a.SeVende : a.SeCompra) && (c.MarcaId is null || a.MarcaId == c.MarcaId) && EnFamilia(a.FamiliaId, c.FamiliaId, familias)).ToList();
    }

    private static bool EnFamilia(Guid? familia, Guid? buscada, Dictionary<Guid, FamiliaDto> familias)
    {
        for (var nivel = 0; buscada is not null && familia != buscada; nivel++)
        {
            if (familia is not { } f || nivel > 20)
            {
                return false;
            }

            familia = familias.GetValueOrDefault(f)?.PadreId;
        }

        return true;
    }

    private static PrecioCambiadoDto Calcular(ProductoDto a, Dictionary<Guid, FamiliaDto> familias, IReadOnlyDictionary<Guid, decimal>? almacen, CambiarPreciosComando c)
    {
        var venta = c.Precio == PrecioFicha.Venta;
        var antes = venta ? a.PrecioUnitario : a.PrecioCompra;
        var nombre = a.ProductoPadreId is null || a.Variante.Length == 0 || a.Nombre.Contains(a.Variante.Replace(" · ", " / ", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase) ? a.Nombre : $"{a.Nombre} · {a.Variante}";
        decimal ConIva(decimal precio) => Redondeo.Dos(precio * (1m + (a.PorcentajeIva / 100m)));
        PrecioCambiadoDto Vista(decimal? partida, decimal despues, decimal? coste = null, IReadOnlyList<string>? avisos = null, string? error = null) =>
            new(a.Id, nombre, a.Referencia, a.Unidad, partida, antes, ConIva(antes), despues, ConIva(despues),
                venta && coste > 0m && despues > 0m ? Redondeo.Dos((despues - coste.Value) / despues * 100m) : null, error is null && despues != antes, avisos ?? [], error);

        if (venta ? a.PrecioSegunComponentes : a.CosteSegunComponentes)
        {
            return Vista(null, antes, error: venta ? "El precio se calcula a partir de sus componentes." : "El coste se calcula a partir de sus componentes.");
        }

        var avisos = new List<string>();
        decimal? delAlmacen = almacen is not null && almacen.TryGetValue(a.Id, out var k) ? k : null;
        if (almacen is not null && delAlmacen is null)
        {
            if (!venta || a.PrecioCompra <= 0m)
            {
                return Vista(null, antes, error: "Nunca ha entrado en el almacén con un coste.");
            }

            avisos.Add("Sin entradas en almacén: se usa el coste de su ficha.");
        }

        var coste = delAlmacen ?? a.PrecioCompra;
        var partida = c.Partida == PartidaPrecio.Suyo ? antes : coste;
        if (partida <= 0m)
        {
            return Vista(null, antes, error: c.Partida == PartidaPrecio.Suyo && venta ? "Sin precio." : "Sin coste.");
        }

        decimal? valor = c.Modo != ModoCalculoPrecio.MargenFamilia ? c.Valor : a.FamiliaId is { } f ? familias.GetValueOrDefault(f)?.Efectivos.MargenObjetivo : null;
        if (valor is null)
        {
            return Vista(Redondeo.Precio(partida), antes, error: a.FamiliaId is null ? "Sin familia." : "Su familia no tiene margen indicado.");
        }

        // Con IVA, el importe y el redondeo son del precio que ve el comprador; el de la ficha se guarda sin él.
        var iva = venta && c.ConIva ? 1m + (a.PorcentajeIva / 100m) : 1m;
        if (CalculoPrecioVenta.Calcular(partida * iva, c.Modo, valor.Value, new RedondeoComercial(c.Multiplo, c.Menos, c.HaciaArriba)) is not { } calculado)
        {
            return Vista(Redondeo.Precio(partida), antes, error: "El precio quedaría por debajo de cero.");
        }

        var despues = Redondeo.Precio(calculado / iva);
        // Un precio con cuatro decimales no siempre vuelve al de antes: si con IVA es el mismo, no cambia.
        if (iva != 1m && ConIva(despues) == ConIva(antes) && Math.Abs(despues - antes) < 0.0002m)
        {
            despues = antes;
        }

        if (c.SoloSubir && despues < antes)
        {
            return Vista(Redondeo.Precio(partida), antes, coste);
        }

        if (venta && coste > despues)
        {
            avisos.Add("Por debajo del coste.");
        }

        if (antes > 0m && Math.Abs((despues / antes) - 1m) * 100m > CalculoDeTarifa.VariacionLlamativa)
        {
            avisos.Add("Cambia mucho: compruébalo.");
        }

        return Vista(Redondeo.Precio(partida), despues, coste, avisos);
    }

    /// <summary>Cómo se han calculado, para el histórico: «Coste medio con un margen del 30 %».</summary>
    private static string Explicar(CambiarPreciosComando c)
    {
        var de = c.Partida switch
        {
            PartidaPrecio.Coste => "Coste de la ficha",
            PartidaPrecio.CosteMedio => "Coste medio",
            PartidaPrecio.UltimaCompra => "Última compra",
            _ => "",
        };
        return CalculoDeTarifa.Explicar(de, c.Modo, c.Valor, new RedondeoComercial(c.Multiplo, c.Menos)) + (c.ConIva && c.Multiplo > 0m ? " con IVA" : "");
    }
}
