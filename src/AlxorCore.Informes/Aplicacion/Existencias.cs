using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Con cuánto detalle se miran las existencias.</summary>
public enum DetalleExistencias
{
    /// <summary>Un renglón por artículo.</summary>
    Articulo,

    /// <summary>Un renglón por artículo y almacén.</summary>
    Almacen,

    /// <summary>Un renglón por cada ubicación y lote.</summary>
    Sitio,
}

/// <summary>Qué existencias se miran.</summary>
public enum CualesExistencias
{
    ConExistencias,
    Todas,

    /// <summary>Los artículos que llevan existencias y no tienen.</summary>
    SinExistencias,

    /// <summary>Hay, pero no queda nada que prometer: está reservado o no se puede servir.</summary>
    SinDisponible,
    Negativas,

    /// <summary>Con menos de lo que dicen sus niveles.</summary>
    BajoMinimo,

    /// <summary>Se quedará corto cuando salga lo que está pedido, aunque llegue lo que viene.</summary>
    Faltara,
}

/// <param name="FamiliaId">Con sus subfamilias. <see cref="Guid.Empty"/> = los que no tienen familia.</param>
/// <param name="Texto">En el código, el nombre, el código de barras o, por ubicación y lote, en ellos.</param>
public sealed record FiltroExistencias(DetalleExistencias Detalle = DetalleExistencias.Articulo, CualesExistencias Cuales = CualesExistencias.ConExistencias, Guid? AlmacenId = null, Guid? FamiliaId = null,
    string? Texto = null);

/// <summary>Lo que hay de un artículo, en su unidad base: en total, en un almacén o en un sitio.</summary>
/// <param name="AlmacenId">Null = en todos.</param>
/// <param name="Reservado">Con las reservas de los pedidos. Por sitio, solo lo reservado con ese lote o esa ubicación.</param>
/// <param name="NoServible">Caducado, bloqueado, con poca vida o en un almacén que no sirve ventas.</param>
/// <param name="Disponible">Lo que se puede prometer hoy.</param>
public sealed record RenglonExistenciasDto(Guid ProductoId, string? Codigo, string Articulo, string Unidad, string? Familia, Guid? AlmacenId, string? Almacen, decimal Fisico, decimal Reservado, decimal NoServible, decimal Disponible)
{
    public Guid? UbicacionId { get; init; }

    public string? Ubicacion { get; init; }

    public string? Lote { get; init; }

    public Guid? LoteId { get; init; }

    public DateOnly? Caducidad { get; init; }

    /// <summary>De un sitio: «Servible» o por qué no se puede servir.</summary>
    public string? Estado { get; init; }

    public string? Retenido { get; init; }

    /// <summary>Pendiente de servir de los pedidos de clientes.</summary>
    public decimal PorServir { get; init; }

    /// <summary>Lo que gastarán las órdenes de fabricación abiertas.</summary>
    public decimal ParaFabricar { get; init; }

    /// <summary>Pedido a proveedores.</summary>
    public decimal PorRecibir { get; init; }

    public decimal EnFabricacion { get; init; }

    /// <summary>Lo que viene de otro almacén.</summary>
    public decimal EnTraspaso { get; init; }

    /// <summary>Lo que quedará cuando salga lo pedido y llegue lo que viene.</summary>
    public decimal Previsto { get; init; }

    /// <summary>Null = no tiene.</summary>
    public decimal? Minimo { get; init; }

    /// <summary>Por unidad, con el método de valoración de la empresa. Null = no se sabe.</summary>
    public decimal? Coste { get; init; }

    public decimal? Valor { get; init; }
}

/// <param name="Filtros">Lo que se ha elegido, escrito.</param>
/// <param name="HayMas">Hay más de las que caben.</param>
public sealed record ExistenciasDto(DateOnly Fecha, DetalleExistencias Detalle, IReadOnlyList<string> Filtros, IReadOnlyList<RenglonExistenciasDto> Filas, decimal Valor, bool HayMas);

/// <summary>Un documento que traerá o se llevará un artículo.</summary>
/// <param name="Queda">Lo que habrá después de él.</param>
public sealed record MovimientoPrevistoDto(ClasePrevision Clase, Guid DocumentoId, string Numero, DateOnly Fecha, string? Tercero, string? Almacen, decimal Cantidad, decimal Reservado, decimal Queda);

/// <summary>Lo que va a pasar con un artículo: lo que hay para servir y los documentos abiertos que lo mueven.</summary>
/// <param name="Servible">Lo que hay sin contar lo caducado, lo bloqueado ni lo que está viajando.</param>
/// <param name="ReservadoAMano">Lo apartado que no es de ningún pedido.</param>
public sealed record PrevisionArticuloDto(decimal Servible, decimal ReservadoAMano, decimal PorServir, decimal ParaFabricar, decimal PorRecibir, decimal EnFabricacion, decimal EnTraspaso, decimal Previsto,
    IReadOnlyList<MovimientoPrevistoDto> Documentos);

/// <summary>Las existencias de todos los artículos, con lo que está reservado, lo que se puede prometer, lo que va a entrar y a salir y lo que valen.</summary>
public sealed class ConsultarExistencias
{
    /// <summary>Los renglones que se enseñan de una vez.</summary>
    public const int Maximo = 5_000;

    private readonly IConsultaHuecos _huecos;
    private readonly SituacionArticulos _situacion;
    private readonly IConsultaProductos _productos;
    private readonly IRepositorioAlmacenes _almacenes;
    private readonly IConsultaFamilias _familias;
    private readonly IInformeValoracion _valoracion;
    private readonly IEnumerable<IMovimientosPrevistos> _previstos;
    private readonly IRepositorioReservas _reservas;
    private readonly IReloj _reloj;

    public ConsultarExistencias(IConsultaHuecos huecos, SituacionArticulos situacion, IConsultaProductos productos, IRepositorioAlmacenes almacenes, IConsultaFamilias familias, IInformeValoracion valoracion,
        IEnumerable<IMovimientosPrevistos> previstos, IRepositorioReservas reservas, IReloj reloj)
    {
        _huecos = huecos;
        _situacion = situacion;
        _productos = productos;
        _almacenes = almacenes;
        _familias = familias;
        _valoracion = valoracion;
        _previstos = previstos;
        _reservas = reservas;
        _reloj = reloj;
    }

    /// <param name="actividades">Actividades de los artículos que puede ver el usuario. Null = todos.</param>
    public async Task<ExistenciasDto> EjecutarAsync(Guid empresaId, Guid grupoId, FiltroExistencias f, IReadOnlyCollection<Guid>? actividades = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(f);
        var familias = await _familias.ListarAsync(ct).ConfigureAwait(false);
        var ramas = familias.ToDictionary(x => x.Id, x => x.RutaCompleta);
        var subfamilias = f.FamiliaId is { } fam && fam != Guid.Empty ? ConSubfamilias(fam, familias) : null;
        var texto = string.IsNullOrWhiteSpace(f.Texto) ? null : Plano(f.Texto);
        bool Contiene(params string?[] donde) => texto is null || donde.Any(x => x is not null && Plano(x).Contains(texto, StringComparison.Ordinal));

        var hay = (await _huecos.LeerAsync(empresaId, null, ct).ConfigureAwait(false)).ToDictionary(s => s.Articulo.Id);
        var (stock, situaciones) = await _situacion.LeerAsync(empresaId, ct).ConfigureAwait(false);
        var costes = (await _valoracion.EjecutarAsync(empresaId, null, ct).ConfigureAwait(false)).Lineas.GroupBy(l => l.ProductoId).ToDictionary(g => g.Key, g => g.First().CosteUnitario);
        var niveles = stock.Niveles.ToLookup(n => n.ProductoId);
        var enCurso = situaciones.ToLookup(s => s.Key.ProductoId, s => (s.Key.AlmacenId, Situacion: s.Value));

        var filas = new List<RenglonExistenciasDto>();
        foreach (var p in await _productos.ListarAsync(grupoId, true, actividades, ct).ConfigureAwait(false))
        {
            var suyo = hay.GetValueOrDefault(p.Id);
            var documentos = enCurso[p.Id].ToList();

            // Un servicio o una plantilla no tienen existencias; lo que está de baja solo sale si aún queda algo.
            if ((f.FamiliaId is not null && (subfamilias is null ? p.FamiliaId is not null : p.FamiliaId is not { } id || !subfamilias.Contains(id)))
                || (suyo is null && !(p is { ControlarStock: true, EsPlantilla: false, Activo: true })))
            {
                continue;
            }

            var coste = costes.TryGetValue(p.Id, out var c) ? c : (decimal?)null;
            var suyaDelTexto = Contiene(p.Referencia, ConVariante(p), p.CodigoBarras);
            var nueva = new RenglonExistenciasDto(p.Id, p.Referencia, ConVariante(p), p.Unidad, p.FamiliaId is { } fid ? ramas.GetValueOrDefault(fid) : null, null, null, 0m, 0m, 0m, 0m) { Coste = coste };
            if (f.Detalle == DetalleExistencias.Sitio)
            {
                filas.AddRange((suyo?.Huecos ?? []).Where(h => f.AlmacenId is null || h.AlmacenId == f.AlmacenId)
                    .Where(h => suyaDelTexto || Contiene(h.Lote, h.UbicacionCodigo)).Select(h => DeSitio(nueva, suyo!, h)));
                continue;
            }

            if (!suyaDelTexto)
            {
                continue;
            }

            if (f.Detalle == DetalleExistencias.Almacen || f.AlmacenId is not null)
            {
                var donde = (suyo?.Huecos.Select(h => h.AlmacenId).Concat(suyo.Reservas.Select(r => r.AlmacenId)) ?? []).Concat(documentos.Where(d => TieneAlgo(d.Situacion)).Select(d => d.AlmacenId))
                    .Concat(niveles[p.Id].Select(n => n.AlmacenId).OfType<Guid>()).Distinct().ToList();
                if (f.AlmacenId is { } solo)
                {
                    donde = [solo];
                }

                filas.AddRange(donde.Select(a => Fila(nueva with { AlmacenId = a, Almacen = stock.Almacenes.GetValueOrDefault(a, "Sin almacén") }, suyo, [a], documentos.Where(d => d.AlmacenId == a).Select(d => d.Situacion),
                    niveles[p.Id].FirstOrDefault(n => n.AlmacenId == a)?.Minimo)));
                continue;
            }

            var deEmpresa = niveles[p.Id].FirstOrDefault(n => n.AlmacenId is null)?.Minimo ?? p.StockMinimo;
            filas.Add(Fila(nueva, suyo, suyo?.Huecos.Select(h => h.AlmacenId).Concat(suyo.Reservas.Select(r => r.AlmacenId)).Distinct().ToList() ?? [], documentos.Select(d => d.Situacion), deEmpresa));
        }

        var elegidas = filas.Where(x => Entra(x, f.Cuales))
            .OrderBy(x => Plano(x.Articulo), StringComparer.Ordinal).ThenBy(x => x.Codigo, StringComparer.Ordinal).ThenBy(x => x.Almacen, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(x => x.Ubicacion, StringComparer.Ordinal).ThenBy(x => x.Caducidad ?? DateOnly.MaxValue).ThenBy(x => x.Lote, StringComparer.Ordinal).ToList();
        return new ExistenciasDto(_reloj.Hoy, f.Detalle, Filtros(f, ramas, stock.Almacenes), elegidas.Take(Maximo).ToList(), Redondeo.Dos(elegidas.Sum(x => x.Valor ?? 0m)), elegidas.Count > Maximo);
    }

    /// <summary>Los documentos abiertos que moverán un artículo, por fecha, y cómo va quedando.</summary>
    public async Task<PrevisionArticuloDto> PrevisionAsync(Guid empresaId, Guid productoId, CancellationToken ct = default)
    {
        var suyo = await _huecos.LeerAsync(empresaId, [productoId], ct).ConfigureAwait(false) is [var hay] ? hay : null;
        var almacenes = (await _almacenes.ListarAsync(ct).ConfigureAwait(false)).ToDictionary(a => a.Id, a => a.Nombre);
        var (abiertas, _) = await _reservas.BuscarAsync(empresaId, new FiltroReservas(Estado: nameof(Inventario.Dominio.EstadoReserva.Activa), ProductoId: productoId), ListarReservas.Maximo, ct).ConfigureAwait(false);
        var aMano = abiertas.Where(r => !r.Reserva.EsDePedido).Sum(r => r.Reserva.Cantidad);
        var dePedido = abiertas.Where(r => r.Reserva is { EsDePedido: true, OrigenId: not null }).GroupBy(r => r.Reserva.OrigenId!.Value).ToDictionary(g => g.Key, g => g.Sum(r => r.Reserva.Cantidad));

        var movimientos = new List<MovimientoPrevisto>();
        foreach (var de in _previstos)
        {
            movimientos.AddRange(await de.DeArticuloAsync(empresaId, productoId, ct).ConfigureAwait(false));
        }

        // Lo de los almacenes que no sirven ventas también cuenta, como en la reposición; lo que viaja, cuando llegue.
        var servible = suyo is null ? 0m
            : ReglaReparto.Redondear(suyo.Huecos.Sum(h => h.Cantidad) - ReglaReparto.Fuera(suyo.Huecos, suyo.ParaServir with { ConFueraDeVentas = true }).Total - Suma(ClasePrevision.Traspaso));
        var queda = servible - aMano;
        var documentos = new List<MovimientoPrevistoDto>();
        foreach (var m in movimientos.OrderBy(m => m.Fecha).ThenBy(m => m.Cantidad < 0m).ThenBy(m => m.Numero, StringComparer.Ordinal))
        {
            queda = ReglaReparto.Redondear(queda + m.Cantidad);
            documentos.Add(new MovimientoPrevistoDto(m.Clase, m.DocumentoId, m.Numero, m.Fecha, m.Tercero, m.AlmacenId is { } a ? almacenes.GetValueOrDefault(a) : null, m.Cantidad,
                m.Clase == ClasePrevision.PedidoVenta ? dePedido.GetValueOrDefault(m.DocumentoId) : 0m, queda));
        }

        decimal Suma(ClasePrevision clase) => ReglaReparto.Redondear(movimientos.Where(m => m.Clase == clase).Sum(m => Math.Abs(m.Cantidad)));
        return new PrevisionArticuloDto(servible, aMano, Suma(ClasePrevision.PedidoVenta), Suma(ClasePrevision.ComponenteFabricacion), Suma(ClasePrevision.PedidoCompra), Suma(ClasePrevision.Fabricacion),
            Suma(ClasePrevision.Traspaso), queda, documentos);
    }

    private static RenglonExistenciasDto Fila(RenglonExistenciasDto f, StockArticulo? stock, IReadOnlyCollection<Guid> almacenes, IEnumerable<SituacionStock> situaciones, decimal? minimo)
    {
        var s = SituacionStock.Juntar(situaciones, 0m);
        var fisico = ReglaReparto.Redondear(stock is null ? 0m : almacenes.Sum(stock.FisicoEn));
        return f with
        {
            Fisico = fisico,
            Reservado = stock is null ? 0m : almacenes.Sum(a => stock.ReservadoEn(a)),
            NoServible = stock is null ? 0m : almacenes.Sum(stock.NoServibleEn),
            Disponible = stock is null ? 0m : almacenes.Sum(a => stock.DisponibleEn(a)),
            PorServir = s.Ventas,
            ParaFabricar = s.Produccion,
            PorRecibir = s.PorRecibir,
            EnFabricacion = s.EnFabricacion,
            EnTraspaso = s.EnTraspaso,
            Previsto = s.Previsto,
            Minimo = minimo is > 0m ? minimo : null,
            Valor = f.Coste is { } c ? Redondeo.Dos(fisico * c) : null,
        };
    }

    private static RenglonExistenciasDto DeSitio(RenglonExistenciasDto f, StockArticulo stock, HuecoStock h)
    {
        var porQueNo = h.Cantidad > 0m ? stock.ParaServir.PorQueNo(h) : null;
        var servible = h.Cantidad > 0m && porQueNo is null;
        return f with
        {
            AlmacenId = h.AlmacenId,
            Almacen = stock.Almacenes.GetValueOrDefault(h.AlmacenId, "—"),
            Fisico = h.Cantidad,
            Reservado = h.Apartado,
            NoServible = servible || h.Cantidad <= 0m ? 0m : h.Cantidad,
            // De un sitio no se puede prometer más de lo que queda libre en todo su almacén, contando lo reservado sin decir de dónde.
            Disponible = servible ? Math.Min(ReglaReparto.Redondear(h.Cantidad - h.Apartado), stock.DisponibleEn(h.AlmacenId)) : 0m,
            UbicacionId = h.UbicacionId,
            Ubicacion = h.UbicacionCodigo,
            Lote = h.Lote,
            LoteId = h.LoteId,
            Caducidad = h.Caducidad,
            Estado = porQueNo?.ToString() ?? "Servible",
            Retenido = h.Retenido,
            Valor = f.Coste is { } c ? Redondeo.Dos(h.Cantidad * c) : null,
        };
    }

    private static bool TieneAlgo(SituacionStock s) => s.Ventas != 0m || s.Produccion != 0m || s.EnCamino != 0m;

    private static bool Entra(RenglonExistenciasDto x, CualesExistencias cuales) => cuales switch
    {
        CualesExistencias.ConExistencias => x.Fisico != 0m,
        CualesExistencias.SinExistencias => x.Fisico == 0m,
        CualesExistencias.SinDisponible => x.Fisico > 0m && x.Disponible <= 0m,
        CualesExistencias.Negativas => x.Fisico < 0m,
        CualesExistencias.BajoMinimo => x.Minimo is { } m && x.Fisico - x.NoServible < m,
        CualesExistencias.Faltara => x.Previsto < 0m,
        _ => true,
    };

    private static List<string> Filtros(FiltroExistencias f, Dictionary<Guid, string> familias, IReadOnlyDictionary<Guid, string> almacenes)
    {
        var filtros = new List<string>();
        if (f.AlmacenId is { } a)
        {
            filtros.Add($"Almacén: {almacenes.GetValueOrDefault(a, "?")}");
        }

        if (f.FamiliaId is { } fam)
        {
            filtros.Add(fam == Guid.Empty ? SinFamilia : $"Familia: {familias.GetValueOrDefault(fam, "?")}");
        }

        if (f.Cuales != CualesExistencias.ConExistencias)
        {
            filtros.Add(Nombre(f.Cuales));
        }

        if (!string.IsNullOrWhiteSpace(f.Texto))
        {
            filtros.Add($"Contiene: {f.Texto.Trim()}");
        }

        return filtros;
    }

    internal static string Nombre(CualesExistencias c) => c switch
    {
        CualesExistencias.SinExistencias => "Sin existencias",
        CualesExistencias.SinDisponible => "Sin disponible",
        CualesExistencias.Negativas => "En negativo",
        CualesExistencias.BajoMinimo => "Bajo el mínimo",
        CualesExistencias.Faltara => "Rotura prevista",
        CualesExistencias.Todas => "Con y sin existencias",
        _ => "Con existencias",
    };
}
