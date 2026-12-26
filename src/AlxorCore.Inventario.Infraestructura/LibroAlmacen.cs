using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Inventario.Infraestructura;

/// <summary>El libro del almacén (ver <see cref="ILibroAlmacen"/>), leído de los movimientos y de las existencias.</summary>
internal sealed class LibroAlmacen(InventarioDbContext ctx, AlxorCore.Catalogo.Aplicacion.IConsultaArticulosValorables articulos, IConfiguracionEmpresa configuracion, ValoracionArticulos valoracion) : ILibroAlmacen
{
    /// <param name="Coste">Null si no se sabe, o si es lo que valía el artículo y no lo que costó.</param>
    private sealed record Apunte(Guid Id, Guid ProductoId, Guid AlmacenId, Guid? UbicacionId, string? Lote, TipoMovimientoInventario Tipo, decimal Cantidad, DateOnly Fecha, decimal? Coste, string? Motivo,
        string? Referencia, string? OrigenTipo, Guid? OrigenId, Guid? UsuarioId)
    {
        public bool EsTraspaso => Tipo is TipoMovimientoInventario.TraspasoEntrada or TipoMovimientoInventario.TraspasoSalida;
    }

    /// <summary>Lo que hay ahora de un artículo en un almacén, menos lo que se movió después de la fecha.</summary>
    private sealed record Hay(Guid ProductoId, Guid AlmacenId, string? Lote, decimal Cantidad);

    public async Task<KardexDto> KardexAsync(Guid empresaId, Guid productoId, Guid? almacenId, string? lote, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default)
    {
        lote = string.IsNullOrWhiteSpace(lote) ? null : lote.Trim();
        var fin = hasta ?? DateOnly.MaxValue;
        var metodo = await configuracion.MetodoValoracionAsync(empresaId, ct).ConfigureAwait(false);
        var articulo = (await articulos.PorIdsAsync([productoId], ct).ConfigureAwait(false)).GetValueOrDefault(productoId);
        var apuntes = (await ApuntesAsync(empresaId, productoId, fin, ct).ConfigureAwait(false)).ToList();
        var hay = await HayAsync(empresaId, productoId, fin, ct).ConfigureAwait(false);
        var filtrado = almacenId is not null || lote is not null;
        bool Suyo(Guid almacen, string? suLote) => (almacenId is null || almacen == almacenId) && (lote is null || lote == suLote);

        // Lo que hay sin que ningún movimiento lo diga (de antes de llevar movimientos) va delante.
        var libro = Abrir(metodo, articulo?.PrecioCompra ?? 0m, hay.Sum(h => h.Cantidad) - apuntes.Where(a => !a.EsTraspaso).Sum(a => a.Cantidad));
        var saldo = hay.Where(h => Suyo(h.AlmacenId, h.Lote)).Sum(h => h.Cantidad) - apuntes.Where(a => Suyo(a.AlmacenId, a.Lote) && (filtrado || !a.EsTraspaso)).Sum(a => a.Cantidad);
        decimal Valor() => filtrado ? saldo * libro.Ahora.CosteUnitario : libro.Valor;

        var (saldoInicial, valorInicial) = (saldo, Valor());
        var (entradas, salidas) = (default(Movido), default(Movido));
        var lineas = new List<KardexLineaDto>();
        foreach (var a in apuntes)
        {
            var valorado = Anotar(libro, a);
            if (!Suyo(a.AlmacenId, a.Lote) || (!filtrado && a.EsTraspaso))
            {
                if (a.Fecha < desde)
                {
                    valorInicial = Valor();
                }

                continue;
            }

            saldo = ReglaReparto.Redondear(saldo + a.Cantidad);
            if (a.Fecha < desde)
            {
                (saldoInicial, valorInicial) = (saldo, Valor());
                continue;
            }

            var importe = Redondeo.Dos(valorado.Importe);
            if (a.Cantidad > 0m)
            {
                entradas += new Movido(a.Cantidad, importe);
            }
            else
            {
                salidas += new Movido(a.Cantidad, importe);
            }

            lineas.Add(new KardexLineaDto(a.Fecha, a.Tipo.ToString(), a.Cantidad, saldo, a.AlmacenId, a.Lote, a.Motivo, a.Referencia)
            {
                Id = a.Id, Clase = ClasesDeMovimiento.De(a.Tipo, a.OrigenTipo, a.Motivo), Coste = valorado.Coste, Importe = importe, Valor = Redondeo.Dos(Valor()),
                OrigenTipo = a.OrigenTipo, OrigenId = a.OrigenId, UsuarioId = a.UsuarioId,
            });
        }

        var almacenes = await ctx.Almacenes.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Nombre, ct).ConfigureAwait(false);
        var sitios = apuntes.Select(a => a.UbicacionId).OfType<Guid>().Distinct().ToList();
        var ubicaciones = await ctx.Ubicaciones.AsNoTracking().Where(u => sitios.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Codigo, ct).ConfigureAwait(false);
        var donde = apuntes.ToDictionary(a => a.Id, a => a.UbicacionId is { } u ? ubicaciones.GetValueOrDefault(u) : null);
        return new KardexDto(productoId, almacenId, lote, desde, hasta, ReglaReparto.Redondear(saldoInicial), saldo, lineas.Select(l => l with { Almacen = almacenes.GetValueOrDefault(l.AlmacenId), Ubicacion = donde[l.Id] }).ToList())
        {
            ValorInicial = Redondeo.Dos(valorInicial), ValorFinal = Redondeo.Dos(Valor()), Metodo = metodo, Entradas = entradas, Salidas = salidas,
            Codigo = articulo?.Referencia, Articulo = articulo?.Nombre, Unidad = articulo?.Unidad, Almacen = almacenId is { } id ? almacenes.GetValueOrDefault(id) : null,
        };
    }

    public async Task<(MetodoValoracion Metodo, IReadOnlyList<ResumenMovimientos> Articulos)> ResumirAsync(Guid empresaId, DateOnly desde, DateOnly hasta, Guid? almacenId, CancellationToken ct = default)
    {
        var metodo = await configuracion.MetodoValoracionAsync(empresaId, ct).ConfigureAwait(false);
        var apuntes = (await ApuntesAsync(empresaId, null, hasta, ct).ConfigureAwait(false)).ToLookup(a => a.ProductoId);
        var hay = (await HayAsync(empresaId, null, hasta, ct).ConfigureAwait(false)).ToLookup(h => h.ProductoId);
        var ids = apuntes.Select(a => a.Key).Union(hay.Select(h => h.Key)).ToList();
        var fichas = await articulos.PorIdsAsync(ids, ct).ConfigureAwait(false);
        var resumenes = new List<ResumenMovimientos>();
        foreach (var id in ids)
        {
            var resumen = Resumir(id, metodo, fichas.GetValueOrDefault(id)?.PrecioCompra ?? 0m, apuntes[id].ToList(), hay[id].ToList(), desde, hasta, almacenId);
            if (resumen.Inicial.Cantidad != 0m || resumen.Final.Cantidad != 0m || resumen.Clases.Count > 0)
            {
                resumenes.Add(resumen);
            }
        }

        return (metodo, resumenes);
    }

    public async Task<(MetodoValoracion Metodo, IReadOnlyList<SitioValorado> Sitios)> SitiosAsync(Guid empresaId, DateOnly? fecha, CancellationToken ct = default)
    {
        var fin = fecha ?? DateOnly.MaxValue;
        var (metodo, valorados) = await valoracion.ValoradosAsync(empresaId, fin, ct).ConfigureAwait(false);
        var ahora = await ctx.Existencias.AsNoTracking().Where(e => e.EmpresaId == empresaId)
            .Select(e => new { e.ProductoId, e.AlmacenId, e.UbicacionId, e.Lote, e.Cantidad }).ToListAsync(ct).ConfigureAwait(false);
        var despues = fecha is null ? [] : await ctx.Movimientos.AsNoTracking().Where(m => m.EmpresaId == empresaId && m.Fecha > fin)
            .GroupBy(m => new { m.ProductoId, m.AlmacenId, m.UbicacionId, m.Lote })
            .Select(g => new { g.Key.ProductoId, g.Key.AlmacenId, g.Key.UbicacionId, g.Key.Lote, Cantidad = -g.Sum(m => m.Cantidad) }).ToListAsync(ct).ConfigureAwait(false);
        var sitios = ahora.Concat(despues).GroupBy(x => (x.ProductoId, x.AlmacenId, x.UbicacionId, x.Lote)).Select(g => (g.Key, Cantidad: ReglaReparto.Redondear(g.Sum(x => x.Cantidad)))).Where(x => x.Cantidad != 0m).ToList();

        var codigos = await ctx.Ubicaciones.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Codigo, ct).ConfigureAwait(false);
        var lotes = await ctx.Lotes.AsNoTracking().Where(l => l.EmpresaId == empresaId).Select(l => new { l.Id, l.ProductoId, l.Codigo, l.Caducidad }).ToListAsync(ct).ConfigureAwait(false);
        var delLote = lotes.GroupBy(l => (l.ProductoId, l.Codigo)).ToDictionary(g => g.Key, g => g.First());
        var costes = (await ctx.Movimientos.AsNoTracking()
                .Where(m => m.EmpresaId == empresaId && m.Lote != null && m.Cantidad > 0m && m.CosteUnitario != null && !m.CosteEstimado && m.Fecha <= fin && m.AnulaMovimientoId == null
                    && m.Tipo != TipoMovimientoInventario.TraspasoEntrada && !ctx.Movimientos.Any(x => x.AnulaMovimientoId == m.Id))
                .GroupBy(m => new { m.ProductoId, m.Lote }).Select(g => new { g.Key.ProductoId, g.Key.Lote, Cantidad = g.Sum(m => m.Cantidad), Importe = g.Sum(m => m.Cantidad * m.CosteUnitario!.Value) }).ToListAsync(ct).ConfigureAwait(false))
            .ToDictionary(x => (x.ProductoId, x.Lote!), x => Redondeo.Precio(x.Importe / x.Cantidad));

        var resultado = new List<SitioValorado>(sitios.Count);
        foreach (var suyos in sitios.GroupBy(s => s.Key.ProductoId))
        {
            var valor = valorados.TryGetValue(suyos.Key, out var v) ? v : default;
            var filas = suyos.OrderByDescending(s => Math.Abs(s.Cantidad)).ToList();
            // Entre todos suman justo lo que vale el artículo: los céntimos que bailan van al sitio que más tiene.
            var importes = filas.Select(s => Redondeo.Dos(valor.Cantidad == 0m ? s.Cantidad * valor.CosteUnitario : valor.Valor * s.Cantidad / valor.Cantidad)).ToList();
            importes[0] += valor.Valor - importes.Sum();
            resultado.AddRange(filas.Select((s, i) =>
            {
                var lote = s.Key.Lote is { } codigo ? delLote.GetValueOrDefault((suyos.Key, codigo)) : null;
                return new SitioValorado(suyos.Key, s.Key.AlmacenId, s.Key.UbicacionId, s.Key.UbicacionId is { } u ? codigos.GetValueOrDefault(u) : null, s.Key.Lote, lote?.Id, lote?.Caducidad, s.Cantidad,
                    valor.CosteUnitario, importes[i], s.Key.Lote is { } l && costes.TryGetValue((suyos.Key, l), out var c) ? c : null);
            }));
        }

        return (metodo, resultado);
    }

    private static ResumenMovimientos Resumir(Guid id, MetodoValoracion metodo, decimal costeFicha, List<Apunte> apuntes, List<Hay> hay, DateOnly desde, DateOnly hasta, Guid? almacenId)
    {
        bool Suyo(Guid almacen) => almacenId is null || almacen == almacenId;
        var libro = Abrir(metodo, costeFicha, hay.Sum(h => h.Cantidad) - apuntes.Where(a => !a.EsTraspaso).Sum(a => a.Cantidad));
        var saldo = hay.Where(h => Suyo(h.AlmacenId)).Sum(h => h.Cantidad) - apuntes.Where(a => Suyo(a.AlmacenId) && (almacenId is not null || !a.EsTraspaso)).Sum(a => a.Cantidad);
        decimal Valor() => almacenId is null ? libro.Valor : saldo * libro.Ahora.CosteUnitario;

        Movido? inicial = null;
        var clases = new Dictionary<ClaseMovimiento, Movido>();
        // Lo que se ha movido hoy de un sitio a otro del mismo almacén no es ni entrada ni salida: cuenta lo que queda al acabar el día.
        var (traspasado, mirado, acumulado) = (default(Movido), desde, default(Movido));
        DateOnly? ultimaEntrada = null, ultimaSalida = null, primero = null;

        void Apuntar(ClaseMovimiento clase, Movido que)
        {
            if (que.Cantidad != 0m || que.Importe != 0m)
            {
                clases[clase] = clases.GetValueOrDefault(clase) + que;
            }
        }

        // Hasta ese día ha habido lo que hay ahora.
        void Avanzar(DateOnly dia)
        {
            if (dia <= mirado)
            {
                return;
            }

            Apuntar(traspasado.Cantidad > 0m ? ClaseMovimiento.TraspasoEntrada : ClaseMovimiento.TraspasoSalida, traspasado);
            traspasado = default;
            decimal dias = dia.DayNumber - mirado.DayNumber;
            acumulado += new Movido(saldo * dias, Valor() * dias);
            mirado = dia;
        }

        foreach (var a in apuntes)
        {
            if (a.Fecha >= desde)
            {
                inicial ??= new Movido(ReglaReparto.Redondear(saldo), Redondeo.Dos(Valor()));
                Avanzar(a.Fecha);
            }

            var importe = Anotar(libro, a).Importe;
            if (!Suyo(a.AlmacenId) || (almacenId is null && a.EsTraspaso))
            {
                continue;
            }

            saldo += a.Cantidad;
            var clase = ClasesDeMovimiento.De(a.Tipo, a.OrigenTipo, a.Motivo);
            if (a.Cantidad > 0m && clase is ClaseMovimiento.Compra or ClaseMovimiento.Fabricado or ClaseMovimiento.OtraEntrada or ClaseMovimiento.TraspasoEntrada)
            {
                ultimaEntrada = a.Fecha;
            }
            else if (a.Cantidad < 0m && clase is ClaseMovimiento.Venta or ClaseMovimiento.Componente or ClaseMovimiento.Consumo or ClaseMovimiento.TraspasoSalida)
            {
                ultimaSalida = a.Fecha;
            }

            if (a.Fecha < desde)
            {
                continue;
            }

            primero ??= a.Fecha;
            if (a.EsTraspaso)
            {
                traspasado += new Movido(a.Cantidad, importe);
            }
            else
            {
                Apuntar(clase, new Movido(a.Cantidad, importe));
            }
        }

        inicial ??= new Movido(ReglaReparto.Redondear(saldo), Redondeo.Dos(Valor()));
        Avanzar(hasta.AddDays(1));
        var porClase = clases.Where(c => c.Value.Cantidad != 0m || c.Value.Importe != 0m).ToDictionary(c => c.Key, c => new Movido(ReglaReparto.Redondear(c.Value.Cantidad), Redondeo.Dos(c.Value.Importe)));
        var final = new Movido(ReglaReparto.Redondear(saldo), Redondeo.Dos(Valor()));
        // Lo que empezó a haber a mitad del periodo se mide desde ese día.
        var total = hasta.DayNumber - (inicial.Value.Cantidad == 0m ? primero ?? desde : desde).DayNumber + 1;
        return new ResumenMovimientos(id, inicial.Value, porClase, final.Importe - inicial.Value.Importe - porClase.Values.Sum(c => c.Importe), final,
            new Movido(ReglaReparto.Redondear(acumulado.Cantidad / total), Redondeo.Dos(acumulado.Importe / total)), total, ultimaEntrada, ultimaSalida);
    }

    private static LibroValoracion Abrir(MetodoValoracion metodo, decimal costeFicha, decimal sinMovimiento)
    {
        var libro = new LibroValoracion(metodo, costeFicha);
        libro.Anotar(new PasoValoracion(sinMovimiento, null));
        return libro;
    }

    /// <summary>Lo que va de un almacén a otro vale lo que valga entonces, y no cambia lo que tiene la empresa.</summary>
    private static MovimientoValorado Anotar(LibroValoracion libro, Apunte a) =>
        a.EsTraspaso ? new MovimientoValorado(libro.Ahora.CosteUnitario, a.Cantidad * libro.Ahora.CosteUnitario) : libro.Anotar(PasoValoracion.De(a.Tipo, a.Cantidad, a.Coste));

    /// <summary>Los movimientos hasta la fecha, por orden, sin lo que ese día ya estaba anulado.</summary>
    private async Task<List<Apunte>> ApuntesAsync(Guid empresaId, Guid? productoId, DateOnly hasta, CancellationToken ct) =>
        await ctx.Movimientos.AsNoTracking()
            .Where(m => m.EmpresaId == empresaId && (productoId == null || m.ProductoId == productoId) && m.Fecha <= hasta && m.AnulaMovimientoId == null
                && !ctx.Movimientos.Any(x => x.AnulaMovimientoId == m.Id && x.Fecha <= hasta))
            .OrderBy(m => m.Fecha).ThenBy(m => m.CreadoEn)
            .Select(m => new Apunte(m.Id, m.ProductoId, m.AlmacenId, m.UbicacionId, m.Lote, m.Tipo, m.Cantidad, m.Fecha, m.CosteEstimado ? null : m.CosteUnitario, m.Motivo, m.Referencia, m.OrigenTipo, m.OrigenId, m.UsuarioId))
            .ToListAsync(ct).ConfigureAwait(false);

    private async Task<List<Hay>> HayAsync(Guid empresaId, Guid? productoId, DateOnly hasta, CancellationToken ct)
    {
        var hay = await ctx.Existencias.AsNoTracking().Where(e => e.EmpresaId == empresaId && (productoId == null || e.ProductoId == productoId))
            .GroupBy(e => new { e.ProductoId, e.AlmacenId, e.Lote }).Select(g => new Hay(g.Key.ProductoId, g.Key.AlmacenId, g.Key.Lote, g.Sum(e => e.Cantidad))).ToListAsync(ct).ConfigureAwait(false);
        if (hasta < DateOnly.MaxValue)
        {
            hay.AddRange(await ctx.Movimientos.AsNoTracking().Where(m => m.EmpresaId == empresaId && (productoId == null || m.ProductoId == productoId) && m.Fecha > hasta)
                .GroupBy(m => new { m.ProductoId, m.AlmacenId, m.Lote }).Select(g => new Hay(g.Key.ProductoId, g.Key.AlmacenId, g.Key.Lote, -g.Sum(m => m.Cantidad))).ToListAsync(ct).ConfigureAwait(false));
        }

        return hay;
    }
}
