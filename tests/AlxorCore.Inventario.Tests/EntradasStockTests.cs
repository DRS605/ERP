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
    private readonly AlmacenesEnMemoria _almacenes = new();
    private readonly Almacen _central;
    private static readonly DateOnly Hoy = new(2027, 3, 10);

    private readonly Libro _libro = new();
    public EntradasStockTests() => _central = _almacenes.Nuevo("CENTRAL");

    private Guid Central => _central.Id;

    // Una por operación, como en cada petición: los almacenes se leen una vez.
    private EntradasStock Entradas
    {
        get
        {
            var lugares = new LugaresStock(_almacenes);
            return new EntradasStock(_libro, _libro, _libro, _libro, new UbicacionHabitual(_libro, _libro, lugares), lugares, new RelojFijo());
        }
    }

    private Guid Articulo(TrazabilidadArticulo trazabilidad, int? vidaUtil = null)
    {
        var id = Guid.NewGuid();
        _libro.Articulos[id] = new ArticuloInventario(id, "ZUMO", "Zumo", null) { Lotes = new LotesArticulo(trazabilidad, vidaUtil) };
        return id;
    }

    private Task<Nucleo.Resultados.Resultado<IReadOnlyList<Existencia>>> EntrarAsync(Guid articulo, decimal cantidad, params LoteEntrada[] lotes) =>
        Entradas.EntrarAsync(Empresa, new OrdenEntrada(articulo, Central, cantidad, TipoMovimientoInventario.Entrada, Hoy, "Prueba", Lotes: lotes, Origen: "AC/1"));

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

        (await Entradas.PrepararAsync(Empresa, bascula, 1m, Hoy, [new LoteEntrada("S1")], vistos)).EsCorrecto.Should().BeTrue();
        (await Entradas.PrepararAsync(Empresa, bascula, 1m, Hoy, [new LoteEntrada("S1")], vistos)).Error.Codigo.Should().Be("inventario.lote_repetido");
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

        (await Entradas.AdmitirRecuentoAsync(Empresa, zumo, null, 5m, 3m, Hoy))!.Codigo.Should().Be("inventario.lote_obligatorio");
        (await Entradas.AdmitirRecuentoAsync(Empresa, zumo, null, 2m, 3m, Hoy)).Should().BeNull("de menos siempre se puede contar");
        (await Entradas.AdmitirRecuentoAsync(Empresa, bascula, "S1", 2m, 1m, Hoy))!.Codigo.Should().Be("inventario.series_no_cuadran");
        (await Entradas.AdmitirRecuentoAsync(Empresa, Articulo(TrazabilidadArticulo.Ninguna), null, 5m, 3m, Hoy)).Should().BeNull();
        _libro.Lotes.Should().BeEmpty();

        (await Entradas.AdmitirRecuentoAsync(Empresa, zumo, "NUEVO", 5m, 0m, Hoy)).Should().BeNull();
        _libro.Lotes.Should().ContainSingle(l => l.Codigo == "NUEVO" && l.Origen == "Recuento" && l.Caducidad == Hoy.AddDays(10));
    }

    [Fact]
    public async Task Lo_que_entra_sin_ubicacion_va_a_la_habitual_y_lo_que_la_dice_a_la_suya()
    {
        var zumo = Articulo(TrazabilidadArticulo.Lote);
        var proveedor = Guid.NewGuid();
        var (estanteria, muelle, otra) = (_almacenes.Ubicacion(_central, "A-01").Id, _almacenes.Ubicacion(_central, "MUELLE").Id, _almacenes.Ubicacion(_central, "B-01").Id);
        _libro.Reglas.Add(UbicacionDefecto.DeArticulo(Empresa, zumo, Central, null, estanteria));
        _libro.Reglas.Add(UbicacionDefecto.DeArticulo(Empresa, zumo, Central, proveedor, muelle));
        OrdenEntrada Orden(Guid? ubicacion, Guid? de) =>
            new(zumo, Central, 5m, TipoMovimientoInventario.Entrada, Hoy, "Prueba", UbicacionId: ubicacion, Lotes: [new LoteEntrada("L1")], ProveedorId: de);

        await Entradas.EntrarAsync(Empresa, Orden(null, null));
        await Entradas.EntrarAsync(Empresa, Orden(null, proveedor));
        await Entradas.EntrarAsync(Empresa, Orden(otra, proveedor));

        _libro.Movimientos.Select(m => m.UbicacionId).Should().Equal(estanteria, muelle, otra);
        _libro.Existencias.Select(e => e.UbicacionId).Should().BeEquivalentTo(new Guid?[] { estanteria, muelle, otra });
    }

    [Fact]
    public async Task Lo_que_no_tiene_ubicacion_habitual_o_la_tiene_bloqueada_va_a_la_de_entrada_del_almacen()
    {
        var zumo = Articulo(TrazabilidadArticulo.Ninguna);
        var (estanteria, muelle) = (_almacenes.Ubicacion(_central, "A-01"), _almacenes.Ubicacion(_central, "MUELLE"));
        _central.Actualizar(new DatosAlmacen(_central.Codigo, _central.Nombre) { UbicacionEntradaId = muelle.Id });

        await EntrarAsync(zumo, 1m);
        _libro.Reglas.Add(UbicacionDefecto.DeArticulo(Empresa, zumo, Central, null, estanteria.Id));
        await EntrarAsync(zumo, 1m);
        estanteria.Bloquear("Estante roto", Hoy);
        await EntrarAsync(zumo, 1m);
        muelle.Desactivar();
        await EntrarAsync(zumo, 1m);

        _libro.Movimientos.Select(m => m.UbicacionId).Should().Equal(muelle.Id, estanteria.Id, muelle.Id, null);
    }

    [Fact]
    public async Task En_lo_bloqueado_o_de_baja_no_entra_nada_y_al_de_transito_solo_se_traspasa()
    {
        var zumo = Articulo(TrazabilidadArticulo.Ninguna);
        async Task<string> EntrarEnAsync(Guid almacen, Guid? ubicacion = null) =>
            (await Entradas.EntrarAsync(Empresa, new OrdenEntrada(zumo, almacen, 1m, TipoMovimientoInventario.Entrada, Hoy, "Prueba", UbicacionId: ubicacion))).Error.Codigo;
        var estanteria = _almacenes.Ubicacion(_central, "A-01");
        var otro = _almacenes.Nuevo("OTRO");

        (await EntrarEnAsync(otro.Id, estanteria.Id)).Should().Be("ubicacion.otro_almacen");
        estanteria.Bloquear("Estante roto", Hoy);
        (await EntrarEnAsync(Central, estanteria.Id)).Should().Be("ubicacion.bloqueada");
        estanteria.Desbloquear();
        estanteria.Desactivar();
        (await EntrarEnAsync(Central, estanteria.Id)).Should().Be("ubicacion.inactiva");
        otro.Bloquear("Obras", Hoy);
        (await EntrarEnAsync(otro.Id)).Should().Be("almacen.bloqueado");
        (await EntrarEnAsync(Guid.NewGuid())).Should().Be("almacen.no_encontrado");
        (await EntrarEnAsync(_almacenes.Nuevo("CAMINO", TipoAlmacen.Transito).Id)).Should().Be("almacen.transito");
        _libro.Movimientos.Should().BeEmpty();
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

        public Task<IReadOnlyList<Guid>> QueCoincidenAsync(string texto, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Guid>>([]);
        public Task<IReadOnlyList<Guid>> FamiliasDeArticuloAsync(Guid productoId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<Guid>>([]);
        public Task<IReadOnlyList<Guid>> FamiliasDesdeAsync(Guid familiaId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<(IReadOnlyList<Guid> Articulos, IReadOnlyList<string> Familias)> DeFamiliasAsync(IReadOnlyCollection<Guid> familias, CancellationToken ct = default) => throw new NotSupportedException();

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

        public Task<IReadOnlyList<ExistenciaDto>> ListarPorProductosAsync(Guid empresaId, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<ExistenciaDto>> ListarPorAlmacenAsync(Guid empresaId, Guid almacenId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<ExistenciaDto>> ListarPorLoteAsync(Guid empresaId, Guid productoId, string lote, CancellationToken ct = default) => throw new NotSupportedException();

        public void Agregar(MovimientoInventario movimiento) => Movimientos.Add(movimiento);
        Task<IReadOnlyList<MovimientoDto>> IRepositorioMovimientos.ListarPorProductoAsync(Guid empresaId, Guid productoId, CancellationToken ct) => throw new NotSupportedException();
        Task<IReadOnlyList<MovimientoDto>> IRepositorioMovimientos.ListarPorLoteAsync(Guid empresaId, Guid productoId, string lote, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<MovimientoDto>> ListarPorOperacionesAsync(Guid empresaId, IReadOnlyCollection<Guid> operaciones, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<MovimientoDto>> ListarVentasPorReferenciaAsync(Guid empresaId, Guid productoId, string referencia, CancellationToken ct = default) => throw new NotSupportedException();

        public void Agregar(Lote lote) => Lotes.Add(lote);
        public Task<Lote?> ObtenerAsync(Guid empresaId, Guid productoId, string codigo, CancellationToken ct = default) => Task.FromResult(Lotes.Find(l => l.ProductoId == productoId && l.Codigo == codigo));
        public Task<Lote?> ObtenerPorIdAsync(Guid empresaId, Guid id, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<LoteStockDto>> ListarConStockAsync(Guid empresaId, Guid? productoId, Guid? almacenId, DateOnly? caducaHasta, DateOnly hoy, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<string, FechasLote>> FechasAsync(Guid empresaId, Guid productoId, DateOnly hoy, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<(Guid ProductoId, string Lote), FechasLote>> FechasDeVariosAsync(Guid empresaId, IReadOnlyCollection<Guid> productoIds, DateOnly hoy, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<(IReadOnlyList<FilaLote> Lotes, bool HayMas)> BuscarAsync(Guid empresaId, FiltroLotes filtro, DateOnly hoy, int maximo, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<FilaLote>> ConStockAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<Lote>> PorIdsAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<(Guid ProductoId, string Codigo), Lote>> PorCodigosAsync(Guid empresaId, IReadOnlyCollection<(Guid ProductoId, string Codigo)> lotes, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
