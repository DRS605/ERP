using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests;

/// <summary>Con qué serie va cada documento, el repaso de los números y lo que se puede cambiar de una serie.</summary>
public sealed class GestionSeriesTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Cliente = Guid.NewGuid();
    private static readonly Guid Centro = Guid.NewGuid();
    private readonly Almacen _almacen = new();

    public GestionSeriesTests() => _almacen.Series.AddRange(SerieNumeracion.PorDefecto(Empresa, _almacen));

    private GestionSeries Gestion => new(_almacen, _almacen, [_almacen], [_almacen], _almacen, _almacen);

    private ResolverSerie Resolver => new(_almacen, _almacen, _almacen, _almacen);

    private SerieNumeracion Serie(string prefijo, TipoDocumento tipo = TipoDocumento.Factura) => _almacen.Series.Single(s => s.TipoDocumento == tipo && s.Prefijo == prefijo);

    private async Task CrearAsync(string prefijo, bool seElige = true, TipoDocumento tipo = TipoDocumento.Factura) =>
        (await Gestion.CrearAsync(Empresa, new DatosSerie(tipo, prefijo, SeElige: seElige))).EsCorrecto.Should().BeTrue();

    private async Task PonerAsync(string prefijo, AmbitoSerie ambito, Guid quien) =>
        (await Gestion.AsignarAsync(Empresa, new AsignarSerieComando(TipoDocumento.Factura, ambito, quien, prefijo), cambiar: true)).EsCorrecto.Should().BeTrue();

    private async Task<string> ConQueSerieAsync(string? pedida = null, Guid? cliente = null, Guid? centro = null)
    {
        var suya = await Resolver.ParaAsync(Empresa, TipoDocumento.Factura, 2026, pedida, cliente, centro);
        return suya.EsCorrecto ? suya.Valor.Prefijo : suya.Error.Codigo;
    }

    [Fact]
    public async Task Manda_la_elegida_luego_la_del_cliente_la_del_centro_y_la_general()
    {
        (await ConQueSerieAsync()).Should().Be("FA");
        foreach (var prefijo in new[] { "GEN", "CLI", "CEN", "OTRA" })
        {
            await CrearAsync(prefijo);
        }

        await PonerAsync("GEN", AmbitoSerie.Empresa, Guid.Empty);
        await PonerAsync("CLI", AmbitoSerie.Cliente, Cliente);
        await PonerAsync("CEN", AmbitoSerie.Centro, Centro);

        (await ConQueSerieAsync()).Should().Be("GEN");
        (await ConQueSerieAsync(centro: Centro)).Should().Be("CEN");
        (await ConQueSerieAsync(cliente: Cliente, centro: Centro)).Should().Be("CLI");
        (await ConQueSerieAsync(" otra ", Cliente, Centro)).Should().Be("OTRA");
        (await ConQueSerieAsync("T")).Should().Be("serie.de_otro_documento", "los tickets no van con las facturas");
        (await ConQueSerieAsync("NADA")).Should().Be("serie.no_existe");
    }

    [Fact]
    public async Task La_que_se_da_de_baja_deja_de_numerar_aunque_alguien_la_tuviera_puesta()
    {
        await CrearAsync("CLI");
        await PonerAsync("CLI", AmbitoSerie.Cliente, Cliente);
        Serie("CLI").Configurar(reiniciaCadaAnio: true, seElige: true, activa: false);
        (await ConQueSerieAsync(cliente: Cliente)).Should().Be("FA");
        (await ConQueSerieAsync("CLI")).Should().Be("serie.de_baja");

        Serie("FA").Configurar(reiniciaCadaAnio: true, seElige: true, activa: false);
        (await ConQueSerieAsync()).Should().Be("serie.ninguna");
    }

    [Fact]
    public async Task Las_que_no_se_eligen_solo_salen_a_quien_las_tiene()
    {
        await CrearAsync("INT", seElige: false);
        await PonerAsync("INT", AmbitoSerie.Cliente, Cliente);
        var deTodos = await Resolver.ParaElegirAsync(Empresa, TipoDocumento.Factura);
        deTodos.PorDefecto.Should().Be("FA");
        deTodos.Series.Select(s => s.Prefijo).Should().Equal("FA");
        var suyas = await Resolver.ParaElegirAsync(Empresa, TipoDocumento.Factura, Cliente);
        suyas.PorDefecto.Should().Be("INT");
        suyas.Series.Select(s => s.Prefijo).Should().Equal("FA", "INT");
    }

    [Fact]
    public async Task El_repaso_dice_lo_que_falta_lo_repetido_y_las_fechas_desordenadas()
    {
        _almacen.Usar("FA", 2026, (1, 5), (2, 6), (5, 9), (5, 9), (6, 7), (7, 8), (8, 10));
        var repaso = (await Gestion.RepasarAsync(Empresa, Serie("FA").Id)).Valor.Should().ContainSingle().Subject;
        repaso.Should().BeEquivalentTo(new { Ejercicio = 2026, Primero = "FA2026/000001", Ultimo = "FA2026/000008", Documentos = 7, Faltan = 2L, TotalDesordenados = 2 }, o => o.ExcludingMissingMembers());
        repaso.Huecos.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Desde = "FA2026/000003", Hasta = "FA2026/000004", Cuantos = 2L });
        repaso.Repetidos.Should().Equal("FA2026/000005");
        repaso.Desordenados.Select(d => (d.Numero, d.Anterior)).Should().Equal(("FA2026/000006", "FA2026/000005"), ("FA2026/000007", "FA2026/000005"));
        (await Gestion.ListarAsync(Empresa)).Single(s => s.Prefijo == "FA" && s.TipoDocumento == TipoDocumento.Factura).Should()
            .BeEquivalentTo(new { Siguiente = "FA2026/000009", Documentos = 7, Faltan = 2L, General = true, Numerada = true }, o => o.ExcludingMissingMembers());
    }

    [Fact]
    public async Task Un_anio_puede_empezar_por_otro_numero_pero_no_por_uno_mas_alto_que_los_usados()
    {
        _almacen.Usar("FA", 2026, (100, 5), (101, 6));
        var fa = Serie("FA");
        DatosSerie Con(long primero) => new(TipoDocumento.Factura, "FA", Inicios: [new InicioSerie(2026, primero)]);
        (await Gestion.ListarAsync(Empresa)).Single(s => s.Id == fa.Id).Faltan.Should().Be(99);
        (await Gestion.ModificarAsync(Empresa, fa.Id, Con(101))).Error.Codigo.Should().Be("serie.ya_empezada");
        var cambiada = await Gestion.ModificarAsync(Empresa, fa.Id, Con(100));
        cambiada.Valor.Faltan.Should().Be(0);
        (await Gestion.RepasarAsync(Empresa, fa.Id)).Valor.Single().Huecos.Should().BeEmpty();
    }

    [Fact]
    public async Task La_que_sigue_de_un_anio_a_otro_no_echa_en_falta_los_del_anterior()
    {
        _almacen.Usar("FA", 2025, (1, 5), (2, 6), (3, 7));
        var fa = Serie("FA");
        (await Gestion.ModificarAsync(Empresa, fa.Id, new DatosSerie(TipoDocumento.Factura, "FA", ReiniciaCadaAnio: false))).Valor.Siguiente.Should().Be("FA2026/000004");
        _almacen.Usar("FA", 2026, (4, 5), (5, 6));
        (await Gestion.ListarAsync(Empresa)).Single(s => s.Id == fa.Id).Faltan.Should().Be(0);
        (await Gestion.RepasarAsync(Empresa, fa.Id)).Valor.Select(e => (e.Ejercicio, e.Faltan)).Should().Equal((2026, 0L), (2025, 0L));
    }

    [Fact]
    public async Task La_general_la_que_tiene_alguien_y_la_que_ya_ha_numerado_no_se_van()
    {
        await CrearAsync("CLI");
        await CrearAsync("FER");
        await CrearAsync("OLD");
        await PonerAsync("CLI", AmbitoSerie.Cliente, Cliente);
        _almacen.Usar("OLD", 2026, (1, 5));
        _almacen.Usos.Add((TipoDocumento.Factura, "FER", new UsoDeSerie("Caja", "Feria")));

        (await Gestion.EliminarAsync(Empresa, Serie("FA").Id)).Error.Codigo.Should().Be("serie.es_la_general");
        (await Gestion.EliminarAsync(Empresa, Serie("CLI").Id)).Error.Codigo.Should().Be("serie.en_uso");
        (await Gestion.EliminarAsync(Empresa, Serie("FER").Id)).Error.Mensaje.Should().Contain("caja «Feria»");
        (await Gestion.EliminarAsync(Empresa, Serie("OLD").Id)).Error.Codigo.Should().Be("serie.con_documentos");
        (await Gestion.ModificarAsync(Empresa, Serie("OLD").Id, new DatosSerie(TipoDocumento.Factura, "NEW"))).Error.Codigo.Should().Be("serie.con_documentos");
        (await Gestion.ModificarAsync(Empresa, Serie("OLD").Id, new DatosSerie(TipoDocumento.Factura, "OLD", Activa: false))).Valor.Activa.Should().BeFalse();

        // Pasados los suyos a otra, ya se puede borrar.
        (await Gestion.PasarAsync(Empresa, Serie("CLI").Id, Serie("FA").Id)).Valor.Should().Be(1);
        (await Gestion.EliminarAsync(Empresa, Serie("CLI").Id)).EsCorrecto.Should().BeTrue();
        (await ConQueSerieAsync(cliente: Cliente)).Should().Be("FA");
    }

    [Fact]
    public async Task Un_prefijo_no_se_repite_ni_entre_facturas_tickets_y_rectificativas()
    {
        (await Gestion.CrearAsync(Empresa, new DatosSerie(TipoDocumento.Factura, "fa"))).Error.Codigo.Should().Be("serie.duplicada");
        (await Gestion.CrearAsync(Empresa, new DatosSerie(TipoDocumento.Rectificativa, "FA"))).Error.Codigo.Should().Be("serie.de_otro_documento");
        (await Gestion.CrearAsync(Empresa, new DatosSerie(TipoDocumento.PedidoVenta, "FA"))).EsCorrecto.Should().BeTrue("los pedidos llevan su cuenta aparte");
        (await Gestion.CrearAsync(Empresa, new DatosSerie(TipoDocumento.Factura, " "))).Error.Codigo.Should().Be("serie.prefijo_vacio");
        (await Gestion.CrearAsync(Empresa, new DatosSerie(TipoDocumento.AlbaranVenta, " "))).EsCorrecto.Should().BeTrue();
    }

    /// <summary>Las series, sus dueños, los números usados y el reloj, en memoria.</summary>
    private sealed class Almacen : IRepositorioSeries, IRepositorioAsignacionesSerie, INumerosUsados, IUsosDeSerie, IUnidadDeTrabajoOrganizacion, IReloj
    {
        public List<SerieNumeracion> Series { get; } = [];

        public List<AsignacionSerie> Asignaciones { get; } = [];

        public List<(TipoDocumento Tipo, string Prefijo, UsoDeSerie Uso)> Usos { get; } = [];

        private readonly Dictionary<(string Prefijo, int Ejercicio), List<NumeroUsado>> _numeros = [];

        public DateTimeOffset AhoraUtc { get; } = new(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);

        /// <summary>Facturas de enero de ese año: su número y el día.</summary>
        public void Usar(string prefijo, int ejercicio, params (long Numero, int Dia)[] numeros) =>
            _numeros[(prefijo, ejercicio)] = numeros.Select(n => new NumeroUsado(n.Numero, new DateOnly(ejercicio, 1, n.Dia))).ToList();

        public void Agregar(SerieNumeracion serie) => Series.Add(serie);

        public void Eliminar(SerieNumeracion serie) => Series.Remove(serie);

        Task<SerieNumeracion?> IRepositorioSeries.ObtenerAsync(Guid id, CancellationToken ct) => Task.FromResult(Series.Find(s => s.Id == id));

        Task<IReadOnlyList<SerieNumeracion>> IRepositorioSeries.ListarAsync(Guid empresaId, CancellationToken ct) => Task.FromResult<IReadOnlyList<SerieNumeracion>>(Series.ToList());

        public void Agregar(AsignacionSerie asignacion) => Asignaciones.Add(asignacion);

        public void Eliminar(AsignacionSerie asignacion) => Asignaciones.Remove(asignacion);

        Task<AsignacionSerie?> IRepositorioAsignacionesSerie.ObtenerAsync(Guid id, CancellationToken ct) => Task.FromResult(Asignaciones.Find(a => a.Id == id));

        Task<IReadOnlyList<AsignacionSerie>> IRepositorioAsignacionesSerie.ListarAsync(Guid empresaId, CancellationToken ct) => Task.FromResult<IReadOnlyList<AsignacionSerie>>(Asignaciones.ToList());

        public Task<IReadOnlyList<AsignacionSerie>> DeAsync(Guid empresaId, TipoDocumento tipo, IReadOnlyCollection<Guid> quienes, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AsignacionSerie>>(Asignaciones.Where(a => a.TipoDocumento == tipo && (a.Ambito == AmbitoSerie.Empresa || quienes.Contains(a.TerceroId))).ToList());

        public Task<IReadOnlyList<UsoDeNumeros>> ResumenAsync(Guid empresaId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<UsoDeNumeros>>(_numeros.Select(n =>
            new UsoDeNumeros(TipoDocumento.Factura, n.Key.Prefijo, n.Key.Ejercicio, n.Value.Min(x => x.Numero), n.Value.Max(x => x.Numero), n.Value.Count, n.Value.Select(x => x.Numero).Distinct().Count(),
                n.Value.Max(x => x.Fecha))).ToList());

        public Task<IReadOnlyList<NumeroUsado>?> NumerosAsync(Guid empresaId, TipoDocumento contador, string prefijo, int ejercicio, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<NumeroUsado>?>(contador == TipoDocumento.Factura ? _numeros.GetValueOrDefault((prefijo, ejercicio), []) : null);

        public Task<IReadOnlyList<UsoDeSerie>> DeAsync(Guid empresaId, TipoDocumento tipo, string prefijo, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<UsoDeSerie>>(Usos.Where(u => u.Tipo == tipo && u.Prefijo == prefijo).Select(u => u.Uso).ToList());

        public Task<int> GuardarCambiosAsync(CancellationToken ct = default) => Task.FromResult(1);

        public Task BloquearAsync(string clave, CancellationToken ct = default) => Task.CompletedTask;
    }
}
