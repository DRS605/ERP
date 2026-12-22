using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Inventario.Tests;

/// <summary>A7a: qué se exige a una entrada según se lleve el artículo por lote, por número de serie o sin nada, y qué caducidad toma.</summary>
public class EntradasStockTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Central = Guid.NewGuid();
    private static readonly DateOnly Hoy = new(2027, 3, 10);

    private readonly Libro _libro = new();
    private readonly EntradasStock _entradas;

    public EntradasStockTests() => _entradas = new EntradasStock(_libro, _libro, _libro, _libro, new UbicacionHabitual(_libro, _libro), new RelojFijo());

    private Guid Articulo(TrazabilidadArticulo trazabilidad, int? vidaUtil = null)
    {
        var id = Guid.NewGuid();
        _libro.Articulos[id] = new ArticuloInventario(id, "ZUMO", "Zumo", null) { Lotes = new LotesArticulo(trazabilidad, vidaUtil) };
        return id;
    }

    private Task<Nucleo.Resultados.Resultado<IReadOnlyList<Existencia>>> EntrarAsync(Guid articulo, decimal cantidad, params LoteEntrada[] lotes) =>
        _entradas.EntrarAsync(Empresa, new OrdenEntrada(articulo, Central, cantidad, TipoMovimientoInventario.Entrada, Hoy, "Prueba", Lotes: lotes, Origen: "AC/1"));

    [Fact]
    public async Task Un_articulo_por_lote_no_entra_sin_el_y_uno_sin_trazabilidad_si()
    {
        (await EntrarAsync(Articulo(TrazabilidadArticulo.Lote), 5m)).Error.Codigo.Should().Be("inventario.lote_obligatorio");
        (await EntrarAsync(Articulo(TrazabilidadArticulo.Serie), 5m)).Error.Codigo.Should().Be("inventario.serie_obligatoria");
        _libro.Movimientos.Should().BeEmpty();

        (await EntrarAsync(Articulo(TrazabilidadArticulo.Ninguna), 5m)).Valor.Should().ContainSingle(e => e.Lote == null && e.Cantidad == 5m);
        (await EntrarAsync(Articulo(TrazabilidadArticulo.Ninguna), 5m, new LoteEntrada("L1"))).Valor.Should().ContainSingle(e => e.Lote == "L1");
    }

    [Fact]
    public async Task La_caducidad_que_no_se_indica_sale_de_la_vida_util_desde_que_se_fabrico()
    {
        var zumo = Articulo(TrazabilidadArticulo.Lote, vidaUtil: 90);
        await EntrarAsync(zumo, 30m, new LoteEntrada(" L1 ", 10m), new LoteEntrada("L2", 10m, FechaFabricacion: Hoy.AddDays(-30)), new LoteEntrada("L3", 10m, Hoy.AddDays(15)));

        _libro.Lotes.Select(l => (l.Codigo, l.Caducidad, l.Origen)).Should().Equal(
            ("L1", Hoy.AddDays(90), "AC/1"), ("L2", Hoy.AddDays(60), "AC/1"), ("L3", Hoy.AddDays(15), "AC/1"));

        await EntrarAsync(Articulo(TrazabilidadArticulo.Lote), 1m, new LoteEntrada("SIN-VIDA"));
        _libro.Lotes[^1].Caducidad.Should().BeNull();
    }

    [Fact]
    public async Task Un_lote_que_ya_se_conoce_conserva_su_caducidad_y_no_admite_otra()
    {
        var zumo = Articulo(TrazabilidadArticulo.Lote, vidaUtil: 90);
        await EntrarAsync(zumo, 4m, new LoteEntrada("L1", Caducidad: Hoy.AddDays(20)));

        (await EntrarAsync(zumo, 6m, new LoteEntrada("L1"))).Valor.Should().ContainSingle(e => e.Cantidad == 10m);
        _libro.Lotes.Should().ContainSingle(l => l.Caducidad == Hoy.AddDays(20));
        (await EntrarAsync(zumo, 6m, new LoteEntrada("L1", Caducidad: Hoy.AddDays(21)))).Error.Codigo.Should().Be("lote.otra_caducidad");
    }

    [Fact]
    public async Task Los_lotes_de_una_entrada_tienen_que_sumar_lo_que_entra()
    {
        var zumo = Articulo(TrazabilidadArticulo.Lote);

        var mal = await EntrarAsync(zumo, 10m, new LoteEntrada("A", 6m), new LoteEntrada("B", 3.5m));
        (mal.Error.Codigo, mal.Error.Mensaje).Should().Be(("inventario.lotes_no_cuadran", "Los lotes de «Zumo» suman 9,5 y entran 10."));
        (await EntrarAsync(zumo, 10m, new LoteEntrada("A", 6m), new LoteEntrada("B"))).Error.Codigo.Should().Be("inventario.lote_sin_cantidad");
        (await EntrarAsync(zumo, 10m, new LoteEntrada("A", 6m), new LoteEntrada("A", 4m))).Error.Codigo.Should().Be("inventario.lote_repetido");
        (await EntrarAsync(zumo, 10m, new LoteEntrada(new string('X', 81)))).Error.Codigo.Should().Be("inventario.lote_largo");
        (await EntrarAsync(zumo, 0m, new LoteEntrada("A"))).Error.Codigo.Should().Be("inventario.cantidad_invalida");
        _libro.Movimientos.Should().BeEmpty();

        (await EntrarAsync(zumo, 10m, new LoteEntrada("A", 6m), new LoteEntrada("B", 4m))).Valor.Select(e => (e.Lote, e.Cantidad)).Should().Equal(("A", 6m), ("B", 4m));
    }

    [Fact]
    public async Task Cada_numero_de_serie_es_una_unidad_que_no_esta_ya_en_el_almacen()
    {
        var bascula = Articulo(TrazabilidadArticulo.Serie);

        (await EntrarAsync(bascula, 2m, new LoteEntrada("S1"))).Error.Codigo.Should().Be("inventario.series_no_cuadran");
        (await EntrarAsync(bascula, 1.5m, new LoteEntrada("S1"), new LoteEntrada("S2"))).Error.Codigo.Should().Be("inventario.series_no_cuadran");
        (await EntrarAsync(bascula, 2m, new LoteEntrada("S1"), new LoteEntrada("S2"))).Valor.Should().HaveCount(2).And.OnlyContain(e => e.Cantidad == 1m);
        (await EntrarAsync(bascula, 1m, new LoteEntrada("S2"))).Error.Codigo.Should().Be("inventario.serie_en_almacen");

        // Una que salió puede volver a entrar (una devolución).
        _libro.Existencias.Single(e => e.Lote == "S2").Disminuir(1m);
        (await EntrarAsync(bascula, 1m, new LoteEntrada("S2"))).EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public async Task El_mismo_numero_de_serie_en_dos_lineas_de_un_documento_se_detecta_antes_de_guardar()
    {
        var bascula = Articulo(TrazabilidadArticulo.Serie);
        var vistos = new HashSet<(Guid, string)>();

        (await _entradas.PrepararAsync(Empresa, bascula, 1m, Hoy, [new LoteEntrada("S1")], vistos)).EsCorrecto.Should().BeTrue();
        (await _entradas.PrepararAsync(Empresa, bascula, 1m, Hoy, [new LoteEntrada("S1")], vistos)).Error.Codigo.Should().Be("inventario.lote_repetido");
        _libro.Movimientos.Should().BeEmpty("preparar no registra nada");
    }

    [Fact]
    public async Task Las_fechas_de_un_lote_tienen_que_tener_sentido()
    {
        var zumo = Articulo(TrazabilidadArticulo.Lote);

        (await EntrarAsync(zumo, 1m, new LoteEntrada("A", FechaFabricacion: Hoy.AddDays(1)))).Error.Codigo.Should().Be("lote.fechas_no_validas");
        (await EntrarAsync(zumo, 1m, new LoteEntrada("A", Caducidad: Hoy.AddDays(-20), FechaFabricacion: Hoy.AddDays(-10)))).Error.Codigo.Should().Be("lote.fechas_no_validas");
        (await EntrarAsync(zumo, 1m, new LoteEntrada("A", Caducidad: Hoy.AddDays(-5)))).EsCorrecto.Should().BeTrue("puede entrar una devolución ya caducada, para retirarla");
    }

    [Fact]
    public async Task Un_recuento_que_encuentra_de_mas_tiene_que_decir_de_que_lote()
    {
        var zumo = Articulo(TrazabilidadArticulo.Lote, vidaUtil: 10);
        var bascula = Articulo(TrazabilidadArticulo.Serie);

        (await _entradas.AdmitirRecuentoAsync(Empresa, zumo, null, 5m, 3m, Hoy))!.Codigo.Should().Be("inventario.lote_obligatorio");
        (await _entradas.AdmitirRecuentoAsync(Empresa, zumo, null, 2m, 3m, Hoy)).Should().BeNull("de menos siempre se puede contar");
        (await _entradas.AdmitirRecuentoAsync(Empresa, bascula, "S1", 2m, 1m, Hoy))!.Codigo.Should().Be("inventario.series_no_cuadran");
        (await _entradas.AdmitirRecuentoAsync(Empresa, Articulo(TrazabilidadArticulo.Ninguna), null, 5m, 3m, Hoy)).Should().BeNull();
        _libro.Lotes.Should().BeEmpty();

        (await _entradas.AdmitirRecuentoAsync(Empresa, zumo, "NUEVO", 5m, 0m, Hoy)).Should().BeNull();
        _libro.Lotes.Should().ContainSingle(l => l.Codigo == "NUEVO" && l.Origen == "Recuento" && l.Caducidad == Hoy.AddDays(10));
    }

    [Fact]
    public async Task Lo_que_entra_sin_ubicacion_va_a_la_habitual_y_lo_que_la_dice_a_la_suya()
    {
        var zumo = Articulo(TrazabilidadArticulo.Lote);
        var proveedor = Guid.NewGuid();
        var (estanteria, muelle, otra) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        _libro.Reglas.Add(UbicacionDefecto.DeArticulo(Empresa, zumo, Central, null, estanteria));
        _libro.Reglas.Add(UbicacionDefecto.DeArticulo(Empresa, zumo, Central, proveedor, muelle));
        OrdenEntrada Orden(Guid? ubicacion, Guid? de) =>
            new(zumo, Central, 5m, TipoMovimientoInventario.Entrada, Hoy, "Prueba", UbicacionId: ubicacion, Lotes: [new LoteEntrada("L1")], ProveedorId: de);

        await _entradas.EntrarAsync(Empresa, Orden(null, null));
        await _entradas.EntrarAsync(Empresa, Orden(null, proveedor));
        await _entradas.EntrarAsync(Empresa, Orden(otra, proveedor));

        _libro.Movimientos.Select(m => m.UbicacionId).Should().Equal(estanteria, muelle, otra);
        _libro.Existencias.Select(e => e.UbicacionId).Should().BeEquivalentTo(new Guid?[] { estanteria, muelle, otra });
    }

    private sealed class RelojFijo : IReloj
    {
        public DateTimeOffset AhoraUtc { get; } = new(2027, 3, 10, 9, 0, 0, TimeSpan.Zero);
    }

    /// <summary>El libro de existencias en memoria.</summary>
    private sealed class Libro : IRepositorioExistencias, IRepositorioMovimientos, IRepositorioLotes, IConsultaArticulosInventario, IRepositorioUbicacionesDefecto
    {
        public List<UbicacionDefecto> Reglas { get; } = [];
        public Dictionary<Guid, ArticuloInventario> Articulos { get; } = [];
        public List<Existencia> Existencias { get; } = [];
        public List<MovimientoInventario> Movimientos { get; } = [];
        public List<Lote> Lotes { get; } = [];

        public Task<IReadOnlyDictionary<Guid, ArticuloInventario>> PorIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, ArticuloInventario>>(Articulos.Where(a => ids.Contains(a.Key)).ToDictionary(a => a.Key, a => a.Value));

        public Task<IReadOnlyList<Guid>> FamiliasDeArticuloAsync(Guid productoId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Guid>>([]);
        public Task<IReadOnlyList<Guid>> FamiliasDesdeAsync(Guid familiaId, CancellationToken ct = default) => throw new NotSupportedException();

        public void Agregar(UbicacionDefecto regla) => Reglas.Add(regla);
        public void Quitar(UbicacionDefecto regla) => Reglas.Remove(regla);
        public Task<IReadOnlyList<UbicacionDefecto>> CargarAsync(Guid empresaId, Guid? productoId, Guid? familiaId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<UbicacionDefecto>> DeAlmacenAsync(Guid empresaId, Guid almacenId, Guid productoId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<UbicacionDefecto>>(Reglas.Where(r => r.AlmacenId == almacenId && (r.ProductoId == productoId || r.ProductoId is null)).ToList());
        public Task<IReadOnlyList<UbicacionDefectoDto>> ListarAsync(Guid empresaId, Guid? productoId, IReadOnlyCollection<Guid> familiaIds, CancellationToken ct = default) => throw new NotSupportedException();

        public void Agregar(Existencia existencia) => Existencias.Add(existencia);

        public Task<Existencia?> ObtenerAsync(Guid empresaId, Guid productoId, Guid almacenId, Guid? ubicacionId, string? lote, CancellationToken ct = default) =>
            Task.FromResult(Existencias.Find(e => e.ProductoId == productoId && e.AlmacenId == almacenId && e.UbicacionId == ubicacionId && e.Lote == lote));

        public Task<IReadOnlyList<Existencia>> CargarPorProductoAsync(Guid empresaId, Guid productoId, Guid? almacenId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<ExistenciaDto>> ListarPorProductoAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ExistenciaDto>>(Existencias.Where(e => e.ProductoId == productoId)
                .Select(e => new ExistenciaDto(e.ProductoId, e.AlmacenId, "Central", e.UbicacionId, null, e.Cantidad, e.Lote)).ToList());

        public Task<IReadOnlyList<ExistenciaDto>> ListarPorAlmacenAsync(Guid empresaId, Guid almacenId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<ExistenciaDto>> ListarPorLoteAsync(Guid empresaId, Guid productoId, string lote, CancellationToken ct = default) => throw new NotSupportedException();

        public void Agregar(MovimientoInventario movimiento) => Movimientos.Add(movimiento);
        Task<IReadOnlyList<MovimientoDto>> IRepositorioMovimientos.ListarPorProductoAsync(Guid empresaId, Guid productoId, CancellationToken ct) => throw new NotSupportedException();
        Task<IReadOnlyList<MovimientoDto>> IRepositorioMovimientos.ListarPorLoteAsync(Guid empresaId, Guid productoId, string lote, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<MovimientoDto>> ListarParaKardexAsync(Guid empresaId, Guid productoId, Guid? almacenId, string? lote, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<MovimientoDto>> ListarVentasPorReferenciaAsync(Guid empresaId, Guid productoId, string referencia, CancellationToken ct = default) => throw new NotSupportedException();

        public void Agregar(Lote lote) => Lotes.Add(lote);
        public Task<Lote?> ObtenerAsync(Guid empresaId, Guid productoId, string codigo, CancellationToken ct = default) => Task.FromResult(Lotes.Find(l => l.ProductoId == productoId && l.Codigo == codigo));
        public Task<Lote?> ObtenerPorIdAsync(Guid empresaId, Guid id, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<LoteStockDto>> ListarConStockAsync(Guid empresaId, Guid? productoId, Guid? almacenId, DateOnly? caducaHasta, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<string, FechasLote>> FechasAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
