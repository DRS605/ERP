using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Inventario.Infraestructura;

/// <summary>
/// Valoración de artículos con el método de la empresa, repasando sus movimientos (ver <see cref="ValoradorExistencias"/>).
/// Sirve el coste de un artículo, el informe de valoración a una fecha y las existencias que regulariza Contabilidad.
/// </summary>
internal sealed class ValoracionArticulos : IValoracionArticulos, IInformeValoracion, IValoracionExistencias
{
    private readonly InventarioDbContext _ctx;
    private readonly IConsultaArticulosValorables _articulos;
    private readonly IConfiguracionEmpresa _configuracion;
    private readonly IReloj _reloj;

    public ValoracionArticulos(InventarioDbContext ctx, IConsultaArticulosValorables articulos, IConfiguracionEmpresa configuracion, IReloj reloj)
    {
        _ctx = ctx; _articulos = articulos; _configuracion = configuracion; _reloj = reloj;
    }

    public async Task<decimal> ValorUnitarioAsync(Guid empresaId, Guid productoId, MetodoValoracion? metodo = null, CancellationToken ct = default)
    {
        var m = metodo ?? await _configuracion.MetodoValoracionAsync(empresaId, ct).ConfigureAwait(false);
        var (ficha, pasos) = await FichaYPasosAsync(empresaId, productoId, m, ct).ConfigureAwait(false);
        return pasos is null ? ficha : ValoradorExistencias.Valorar(m, ficha, pasos).CosteSalida;
    }

    public async Task<decimal> CosteDeSalidaAsync(Guid empresaId, Guid productoId, decimal cantidad, CancellationToken ct = default)
    {
        var m = await _configuracion.MetodoValoracionAsync(empresaId, ct).ConfigureAwait(false);
        var (ficha, pasos) = await FichaYPasosAsync(empresaId, productoId, m, ct).ConfigureAwait(false);
        return pasos is null ? ficha : ValoradorExistencias.CosteDeSalida(m, ficha, pasos, cantidad);
    }

    public async Task<IReadOnlyDictionary<Guid, decimal>> CostesDeSalidaAsync(Guid empresaId, IReadOnlyDictionary<Guid, decimal> cantidades, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cantidades);
        var m = await _configuracion.MetodoValoracionAsync(empresaId, ct).ConfigureAwait(false);
        var pedidos = cantidades.Keys.ToList();
        var articulos = await _articulos.PorIdsAsync(pedidos, ct).ConfigureAwait(false);
        var stock = await StockAsync(empresaId, DateOnly.MaxValue, m, pedidos, ct).ConfigureAwait(false);
        return cantidades.ToDictionary(c => c.Key, c =>
        {
            var ficha = articulos.GetValueOrDefault(c.Key)?.PrecioCompra ?? 0m;
            return stock.GetValueOrDefault(c.Key) is not { } pasos ? ficha
                : c.Value == 0m ? ValoradorExistencias.Valorar(m, ficha, pasos).CosteSalida
                : ValoradorExistencias.CosteDeSalida(m, ficha, pasos, c.Value);
        });
    }

    private async Task<(decimal Ficha, List<PasoValoracion>? Pasos)> FichaYPasosAsync(Guid empresaId, Guid productoId, MetodoValoracion metodo, CancellationToken ct)
    {
        var articulos = await _articulos.PorIdsAsync([productoId], ct).ConfigureAwait(false);
        var stock = await StockAsync(empresaId, DateOnly.MaxValue, metodo, [productoId], ct).ConfigureAwait(false);
        return (articulos.GetValueOrDefault(productoId)?.PrecioCompra ?? 0m, stock.GetValueOrDefault(productoId));
    }

    public async Task<ValoracionInventarioDto> EjecutarAsync(Guid empresaId, DateOnly? fecha = null, CancellationToken ct = default)
    {
        var dia = fecha ?? _reloj.Hoy;
        // Sin fecha, las existencias de ahora mismo: también cuentan los movimientos con fecha posterior a hoy.
        var (metodo, existencias) = await PorArticuloAsync(empresaId, fecha ?? DateOnly.MaxValue, ct).ConfigureAwait(false);
        var lineas = existencias.Where(e => e.Cantidad != 0m)
            .Select(e => new ValoracionLineaDto(e.ProductoId, e.Nombre, e.Cantidad, e.CosteUnitario, e.Valor, e.Referencia))
            .OrderByDescending(l => l.Valor).ToList();
        return new ValoracionInventarioDto(metodo.ToString(), Redondeo.Dos(lineas.Sum(l => l.Valor)), lineas, dia);
    }

    public async Task<(MetodoValoracion Metodo, IReadOnlyList<ExistenciaValorada> Existencias)> ValorarAsync(Guid empresaId, DateOnly fecha, CancellationToken ct = default)
    {
        var (metodo, existencias) = await PorArticuloAsync(empresaId, fecha, ct).ConfigureAwait(false);
        var conCuenta = await AlmacenesConCuentaAsync(empresaId, ct).ConfigureAwait(false);
        if (conCuenta.Count == 0)
        {
            return (metodo, existencias.Where(e => e.Cantidad != 0m).ToList());
        }

        // Lo que hay en un almacén con su propia cuenta va aparte.
        var almacenes = conCuenta.Keys.ToList();
        var enEllos = (await _ctx.Existencias.AsNoTracking().Where(e => e.EmpresaId == empresaId && almacenes.Contains(e.AlmacenId))
                .GroupBy(e => new { e.ProductoId, e.AlmacenId }).Select(g => new { g.Key.ProductoId, g.Key.AlmacenId, Cantidad = g.Sum(e => e.Cantidad) }).ToListAsync(ct).ConfigureAwait(false))
            .Concat(await _ctx.Movimientos.AsNoTracking().Where(m => m.EmpresaId == empresaId && almacenes.Contains(m.AlmacenId) && m.Fecha > fecha)
                .GroupBy(m => new { m.ProductoId, m.AlmacenId }).Select(g => new { g.Key.ProductoId, g.Key.AlmacenId, Cantidad = -g.Sum(m => m.Cantidad) }).ToListAsync(ct).ConfigureAwait(false))
            .GroupBy(x => x.ProductoId).ToDictionary(g => g.Key, g => g.GroupBy(x => conCuenta[x.AlmacenId]).Select(c => (Cuenta: c.Key, Cantidad: c.Sum(x => x.Cantidad))).Where(c => c.Cantidad != 0m).ToList());
        return (metodo, existencias.SelectMany(e => Repartir(e, enEllos.GetValueOrDefault(e.ProductoId) ?? [])).Where(e => e.Cantidad != 0m).ToList());
    }

    /// <summary>Los almacenes de la empresa con su propia cuenta de existencias. En uno que comparte otra empresa del grupo manda la del artículo: las cuentas son de cada una.</summary>
    private async Task<Dictionary<Guid, string>> AlmacenesConCuentaAsync(Guid empresaId, CancellationToken ct) =>
        await _ctx.Almacenes.AsNoTracking().Where(a => a.EmpresaId == empresaId && a.CuentaExistencias != null).ToDictionaryAsync(a => a.Id, a => a.CuentaExistencias!, ct).ConfigureAwait(false);

    private static IEnumerable<ExistenciaValorada> Repartir(ExistenciaValorada e, List<(string Cuenta, decimal Cantidad)> aparte)
    {
        var resto = e;
        foreach (var (cuenta, cantidad) in aparte)
        {
            var valor = cantidad == resto.Cantidad ? resto.Valor : Redondeo.Dos(e.Cantidad == 0m ? cantidad * e.CosteUnitario : e.Valor * cantidad / e.Cantidad);
            yield return e with { Cantidad = cantidad, Valor = valor, CuentaDeAlmacen = cuenta };
            resto = resto with { Cantidad = resto.Cantidad - cantidad, Valor = resto.Valor - valor };
        }

        yield return resto;
    }

    /// <summary>Lo que hay de cada artículo y lo que vale, también de los que no queda nada.</summary>
    internal async Task<(MetodoValoracion Metodo, IReadOnlyDictionary<Guid, ExistenciasValoradas> Articulos)> ValoradosAsync(Guid empresaId, DateOnly fecha, CancellationToken ct)
    {
        var metodo = await _configuracion.MetodoValoracionAsync(empresaId, ct).ConfigureAwait(false);
        var stock = await StockAsync(empresaId, fecha, metodo, null, ct).ConfigureAwait(false);
        var articulos = await _articulos.PorIdsAsync(stock.Keys, ct).ConfigureAwait(false);
        return (metodo, stock.ToDictionary(s => s.Key, s => ValoradorExistencias.Valorar(metodo, articulos.GetValueOrDefault(s.Key)?.PrecioCompra ?? 0m, s.Value)));
    }

    private async Task<(MetodoValoracion Metodo, List<ExistenciaValorada> Existencias)> PorArticuloAsync(Guid empresaId, DateOnly fecha, CancellationToken ct)
    {
        var metodo = await _configuracion.MetodoValoracionAsync(empresaId, ct).ConfigureAwait(false);
        var stock = await StockAsync(empresaId, fecha, metodo, null, ct).ConfigureAwait(false);
        var articulos = await _articulos.PorIdsAsync(stock.Keys, ct).ConfigureAwait(false);
        var existencias = new List<ExistenciaValorada>();
        foreach (var (id, pasos) in stock)
        {
            var articulo = articulos.GetValueOrDefault(id);
            var valorado = ValoradorExistencias.Valorar(metodo, articulo?.PrecioCompra ?? 0m, pasos);
            existencias.Add(new ExistenciaValorada(id, articulo?.Referencia, articulo?.Nombre ?? "(artículo)", valorado.Cantidad, valorado.CosteUnitario,
                valorado.Valor, CuentaArticulo.DeExistenciasPorClase(articulo?.Clase ?? ClaseArticulo.Mercaderia)));
        }

        return (metodo, existencias.OrderBy(e => e.Nombre, StringComparer.OrdinalIgnoreCase).ToList());
    }

    public async Task<IReadOnlyDictionary<Guid, decimal>> CostesAsync(Guid empresaId, MetodoValoracion metodo, CancellationToken ct = default)
    {
        var comprados = (await StockAsync(empresaId, DateOnly.MaxValue, metodo, null, ct).ConfigureAwait(false))
            .Where(s => s.Value.Exists(p => p is { Cantidad: > 0m, Coste: not null })).ToDictionary(s => s.Key, s => s.Value);
        var articulos = await _articulos.PorIdsAsync(comprados.Keys, ct).ConfigureAwait(false);
        return comprados.ToDictionary(s => s.Key, s => ValoradorExistencias.Valorar(metodo, articulos.GetValueOrDefault(s.Key)?.PrecioCompra ?? 0m, s.Value).CosteSalida);
    }

    public async Task<CostesDeAlmacen> DeArticuloAsync(Guid empresaId, Guid productoId, CancellationToken ct = default)
    {
        var metodo = await _configuracion.MetodoValoracionAsync(empresaId, ct).ConfigureAwait(false);
        var (ficha, pasos) = await FichaYPasosAsync(empresaId, productoId, MetodoValoracion.Fifo, ct).ConfigureAwait(false);
        pasos ??= [];
        var ultima = await _ctx.Movimientos.AsNoTracking()
            .Where(m => m.EmpresaId == empresaId && m.ProductoId == productoId && m.Cantidad > 0m && m.CosteUnitario != null && !m.CosteEstimado && m.AnulaMovimientoId == null
                && !_ctx.Movimientos.Any(x => x.AnulaMovimientoId == m.Id) && m.Tipo != TipoMovimientoInventario.TraspasoEntrada)
            .OrderByDescending(m => m.Fecha).ThenByDescending(m => m.CreadoEn)
            .Select(m => new EntradaConCoste(m.Fecha, m.Cantidad, m.CosteUnitario!.Value, m.Motivo, m.Referencia))
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
        var conCoste = pasos.Exists(p => p is { Cantidad: > 0m, Coste: not null });
        // Las existencias valen según el método de la empresa; con el de última compra manda la última entrada de verdad.
        var actual = metodo == MetodoValoracion.UltimaCompra && ultima is not null
            ? ValoradorExistencias.Valorar(MetodoValoracion.Estandar, ultima.Coste, pasos)
            : ValoradorExistencias.Valorar(metodo, ficha, pasos);
        return new CostesDeAlmacen(metodo, actual.Cantidad, actual.Valor, conCoste ? ValoradorExistencias.Valorar(MetodoValoracion.Pmp, ficha, pasos).CosteSalida : null,
            conCoste ? ValoradorExistencias.Valorar(MetodoValoracion.Fifo, ficha, pasos).CosteSalida : null, ultima);
    }

    /// <summary>
    /// Los movimientos de cada artículo hasta la fecha, por orden. La cantidad manda del libro de existencias: es lo que hay
    /// ahora menos lo que se movió después de la fecha. Si los movimientos no suman eso (existencias cargadas sin movimiento),
    /// la diferencia va delante, sin coste. Los traspasos no cambian lo que tiene la empresa y no cuentan.
    /// </summary>
    private async Task<Dictionary<Guid, List<PasoValoracion>>> StockAsync(Guid empresaId, DateOnly fecha, MetodoValoracion metodo, List<Guid>? productos, CancellationToken ct)
    {
        var ahora = await _ctx.Existencias.AsNoTracking()
            .Where(e => e.EmpresaId == empresaId && (productos == null || productos.Contains(e.ProductoId)))
            .GroupBy(e => e.ProductoId)
            .Select(g => new { g.Key, Cantidad = g.Sum(x => x.Cantidad) })
            .ToDictionaryAsync(x => x.Key, x => x.Cantidad, ct).ConfigureAwait(false);

        var movimientos = _ctx.Movimientos.AsNoTracking()
            .Where(m => m.EmpresaId == empresaId && (productos == null || productos.Contains(m.ProductoId))
                && m.Tipo != TipoMovimientoInventario.TraspasoEntrada && m.Tipo != TipoMovimientoInventario.TraspasoSalida);
        var despues = fecha == DateOnly.MaxValue
            ? []
            : await movimientos.Where(m => m.Fecha > fecha).GroupBy(m => m.ProductoId)
                .Select(g => new { g.Key, Cantidad = g.Sum(x => x.Cantidad) })
                .ToDictionaryAsync(x => x.Key, x => x.Cantidad, ct).ConfigureAwait(false);

        // Lo que se ha anulado es como si no se hubiera hecho: ni el movimiento ni el que lo deshace cuentan. Si se anuló después de
        // la fecha, ese día aún contaba. Un coste estimado es lo que valía el artículo, no lo que costó: entra al que toque.
        // Al coste de la ficha solo importa cuánto hay: no hace falta leer los movimientos.
        var hasta = metodo == MetodoValoracion.Estandar
            ? []
            : (await movimientos.Where(m => m.Fecha <= fecha && m.AnulaMovimientoId == null && !_ctx.Movimientos.Any(x => x.AnulaMovimientoId == m.Id && x.Fecha <= fecha))
                    .OrderBy(m => m.Fecha).ThenBy(m => m.CreadoEn)
                    .Select(m => new { m.ProductoId, m.Tipo, m.Cantidad, CosteUnitario = m.CosteEstimado ? null : m.CosteUnitario }).ToListAsync(ct).ConfigureAwait(false))
                .GroupBy(m => m.ProductoId)
                .ToDictionary(g => g.Key, g => g.Select(m => PasoValoracion.De(m.Tipo, m.Cantidad, m.CosteUnitario)).ToList());

        var resultado = new Dictionary<Guid, List<PasoValoracion>>();
        foreach (var id in ahora.Keys.Union(hasta.Keys).Union(despues.Keys))
        {
            var pasos = hasta.GetValueOrDefault(id) ?? [];
            var sinMovimiento = ahora.GetValueOrDefault(id) - despues.GetValueOrDefault(id) - pasos.Sum(p => p.Cantidad);
            if (sinMovimiento != 0m)
            {
                pasos.Insert(0, new PasoValoracion(sinMovimiento, null));
            }

            resultado[id] = pasos;
        }

        return resultado;
    }
}
