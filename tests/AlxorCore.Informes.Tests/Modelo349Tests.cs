using System.Text;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

public class Modelo349Tests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid ProvIntra = Guid.NewGuid();

    private sealed class FakeFacturas(IReadOnlyList<FacturaResumen> l) : IConsultaFacturas
    {
        public Task<FacturaDto?> ObtenerAsync(Guid id, CancellationToken ct = default) => Task.FromResult<FacturaDto?>(null);
        public Task<IReadOnlyList<FacturaResumen>> ListarAsync(Guid e, CancellationToken ct = default) => Task.FromResult(l);
        public Task<PaginaResultado<FacturaResumen>> BuscarAsync(Guid e, FiltroFacturas f, Paginacion p, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<LineaMargenDto>> ListarLineasMargenAsync(Guid e, DateOnly d, DateOnly h, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<LineaMargenDto>>([]);
        public Task<IReadOnlyList<TotalCentroFactura>> TotalesPorCentroAsync(Guid e, DateOnly? d, DateOnly? h, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TotalCentroFactura>>([]);
        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<VencimientoFacturaDto>>> VencimientosPorFacturaAsync(Guid e, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) => Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyList<VencimientoFacturaDto>>>(new Dictionary<Guid, IReadOnlyList<VencimientoFacturaDto>>());
    }

    private sealed class FakeGastos(IReadOnlyList<GastoDto> l) : IConsultaGastos
    {
        public Task<GastoDto?> ObtenerAsync(Guid id, CancellationToken ct = default) => Task.FromResult<GastoDto?>(null);
        public Task<IReadOnlyList<GastoDto>> ListarAsync(Guid e, CancellationToken ct = default) => Task.FromResult(l);
        public Task<PaginaResultado<GastoDto>> BuscarAsync(Guid e, FiltroGastos f, Paginacion p, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<TotalCentroGasto>> TotalesPorCentroAsync(Guid e, DateOnly? d, DateOnly? h, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TotalCentroGasto>>([]);
    }

    private sealed class FakeClientes(IReadOnlyList<ClienteDto> l) : IConsultaClientes
    {
        public Task<ClienteDto?> ObtenerAsync(Guid id, CancellationToken ct = default) => Task.FromResult<ClienteDto?>(null);
        public Task<IReadOnlyList<ClienteDto>> ListarAsync(Guid e, bool inc = false, IReadOnlyCollection<Guid>? act = null, CancellationToken ct = default) => Task.FromResult(l);
        public Task<PaginaResultado<ClienteDto>> BuscarAsync(Guid e, FiltroTerceros f, Paginacion p, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<ClienteFacturadoAOtro>> FacturadosAAsync(Guid c, CancellationToken ct = default) => throw new NotImplementedException();
    }

    private sealed class FakeProveedores(IReadOnlyList<ProveedorDto> l) : IConsultaProveedores
    {
        public Task<ProveedorDto?> ObtenerAsync(Guid id, CancellationToken ct = default) => Task.FromResult<ProveedorDto?>(null);
        public Task<IReadOnlyList<ProveedorDto>> ListarAsync(Guid e, bool inc = false, IReadOnlyCollection<Guid>? act = null, CancellationToken ct = default) => Task.FromResult(l);
        public Task<PaginaResultado<ProveedorDto>> BuscarAsync(Guid e, FiltroTerceros f, Paginacion p, CancellationToken ct = default) => throw new NotImplementedException();
    }

    private sealed class FakeEmpresas(EmpresaDto e) : IConsultaEmpresas
    {
        public Task<EmpresaDto?> ObtenerAsync(Guid id, CancellationToken ct = default) => Task.FromResult<EmpresaDto?>(e);
    }

    private static FacturaResumen Factura(DateOnly fecha, string clienteNif, decimal baseImp) =>
        new(Guid.NewGuid(), "FA2026/0001", fecha, fecha, "Kunde GmbH", clienteNif, baseImp, 0m, 0m, baseImp, "Emitida", "Ordinaria", Guid.NewGuid());

    private static GastoDto Gasto(Guid provId, DateOnly fecha, decimal baseImp) =>
        new(Guid.NewGuid(), provId, "Fornitore", "Compra UE", fecha, baseImp, "IVA0", 0m, 0m, 0m, 0m, baseImp, "Registrado");

    private static ClienteDto ClienteIntra() =>
        new(Guid.NewGuid(), "Kunde GmbH", null, "DE-FISCAL", null, "", "", "", "", "DE", 0m, true, false, null, null, null, "DE123456789", null, null, null);

    private static ProveedorDto ProveedorIntra() =>
        new(ProvIntra, "Fornitore SRL", null, "IT-FISCAL", null, "", "", "", "", "IT", 0m, true, default, "IT99999999999", null, null, null, null);

    private static EmpresaDto EmpresaDeclarante() =>
        new(Empresa, "B12345674", "Mi Empresa SL", default(RegimenIva), "EUR", "ES", null, null, MetodoValoracion.Estandar, ControlRiesgo.Aviso, "", "", "", "", null, null, null, null, null, null);

    private static GenerarModelo349 Caso() => new(
        new FakeFacturas([Factura(new DateOnly(2026, 2, 1), "DE-FISCAL", 1000m)]),
        new FakeGastos([Gasto(ProvIntra, new DateOnly(2026, 3, 1), 500m)]),
        new FakeClientes([ClienteIntra()]),
        new FakeProveedores([ProveedorIntra()]),
        new FakeEmpresas(EmpresaDeclarante()));

    [Fact]
    public async Task El_349_separa_entregas_y_adquisiciones_intracomunitarias()
    {
        var m = await Caso().EjecutarAsync(Empresa, 2026, 1);

        m.Operadores.Should().HaveCount(2);
        m.Periodo.Should().Be("1T");
        m.Operadores.Single(o => o.Clave == "E").BaseImponible.Should().Be(1000m);
        m.Operadores.Single(o => o.Clave == "E").NifIva.Should().Be("DE123456789");
        m.Operadores.Single(o => o.Clave == "A").BaseImponible.Should().Be(500m);
        m.BaseTotal.Should().Be(1500m);
    }

    [Fact]
    public async Task Una_rectificativa_del_proveedor_corrige_el_trimestre_de_su_factura()
    {
        var original = Gasto(ProvIntra, new DateOnly(2026, 3, 1), 500m);
        GastoDto Abono(DateOnly fecha, decimal suma, params FacturaRectificada[] facturas) => Gasto(ProvIntra, fecha, suma) with
        {
            Rectificacion = new RectificacionCompra(MetodoRectificacionCompra.Diferencias, CausaRectificacionCompra.DiferenciaPrecio, ClaveRectificacionCompra.R1, null, facturas),
        };
        FacturaRectificada DeEl(GastoDto g, decimal cambia) => new(g.Id, "F-1", g.Fecha) { FechaRegistro = g.Fecha, Cambia = cambia };
        var primero = Abono(new DateOnly(2026, 5, 4), -50m, DeEl(original, -50m));
        // Corrige a la vez a la rectificativa anterior, que es del primer trimestre, y a una factura del año pasado que no está registrada.
        var segundo = Abono(new DateOnly(2026, 8, 4), -30m, DeEl(primero, -20m), new FacturaRectificada(null, "F-0", new DateOnly(2025, 11, 2)) { Cambia = -10m });
        var suelto = Abono(new DateOnly(2026, 8, 9), -7m);
        var caso = new GenerarModelo349(new FakeFacturas([]), new FakeGastos([original, primero, segundo, suelto]), new FakeClientes([]), new FakeProveedores([ProveedorIntra()]), new FakeEmpresas(EmpresaDeclarante()));

        (await caso.EjecutarAsync(Empresa, 2026, 1)).Operadores.Single().BaseImponible.Should().Be(500m);
        var mayo = await caso.EjecutarAsync(Empresa, 2026, 2);
        mayo.Operadores.Should().BeEmpty();
        mayo.Rectificaciones.Select(r => (r.Clave, r.Ejercicio, r.Periodo, r.BaseRectificada, r.BaseAnterior)).Should().Equal(("A", 2026, "1T", 450m, 500m));
        var agosto = await caso.EjecutarAsync(Empresa, 2026, 3);
        agosto.Rectificaciones.Select(r => (r.Ejercicio, r.Periodo, r.BaseRectificada, r.BaseAnterior)).Should().Equal((2025, "4T", -10m, 0m), (2026, "1T", 430m, 450m));
        agosto.Negativos!.Single().BaseImponible.Should().Be(-7m, "sin saber de qué factura es, cuenta en su trimestre");
    }

    [Fact]
    public async Task Los_servicios_del_proveedor_se_declaran_con_otra_clave_que_su_mercancia()
    {
        static DesgloseGasto Fila(decimal suBase, bool servicio) => new("INTRA", 21m, 0m, OperacionCompra.Intracomunitaria, 100m, suBase, suBase * 0.21m, 0m, suBase * 0.21m) { Servicio = servicio };
        var mixta = Gasto(ProvIntra, new DateOnly(2026, 2, 1), 700m) with { Desglose = [Fila(500m, false), Fila(200m, true)] };
        var abono = Gasto(ProvIntra, new DateOnly(2026, 5, 4), -50m) with
        {
            Desglose = [Fila(-50m, true)],
            Rectificacion = new RectificacionCompra(MetodoRectificacionCompra.Diferencias, CausaRectificacionCompra.DiferenciaPrecio, ClaveRectificacionCompra.R1, null,
                [new FacturaRectificada(mixta.Id, "F-1", mixta.Fecha) { FechaRegistro = mixta.Fecha, Cambia = -50m }]),
        };
        var caso = new GenerarModelo349(new FakeFacturas([]), new FakeGastos([mixta, abono]), new FakeClientes([]), new FakeProveedores([ProveedorIntra()]), new FakeEmpresas(EmpresaDeclarante()));

        var primero = await caso.EjecutarAsync(Empresa, 2026, 1);
        primero.Operadores.Select(o => (o.Clave, o.NifIva, o.BaseImponible)).Should().BeEquivalentTo([("A", "IT99999999999", 500m), ("I", "IT99999999999", 200m)]);
        var segundo = await caso.EjecutarAsync(Empresa, 2026, 2);
        segundo.Operadores.Should().BeEmpty();
        segundo.Rectificaciones.Select(r => (r.Clave, r.Periodo, r.BaseRectificada, r.BaseAnterior)).Should().Equal([("I", "1T", 150m, 200m)], "la mercancía no cambia");
    }

    [Fact]
    public async Task Fuera_del_trimestre_no_hay_operaciones()
    {
        var m = await Caso().EjecutarAsync(Empresa, 2026, 4);
        m.Operadores.Should().BeEmpty();
    }

    private static string Campo(string registro, int desde, int hasta) => registro.Substring(desde - 1, hasta - desde + 1);

    [Fact]
    public async Task El_fichero_349_respeta_el_diseno_de_registro()
    {
        var bytes = await Caso().FicheroAsync(Empresa, 2026, 1);
        bytes.Should().NotBeNull();
        var lineas = Encoding.Latin1.GetString(bytes!).Split("\r\n");

        lineas.Should().HaveCount(3); // declarante + 2 operadores
        lineas.Should().OnlyContain(l => l.Length == 500);

        var cab = lineas[0];
        Campo(cab, 1, 17).Should().Be("13492026B12345674");
        Campo(cab, 58, 58).Should().Be("T");
        Campo(cab, 59, 67).Should().Be("000000000");             // la empresa no tiene teléfono
        Campo(cab, 68, 107).TrimEnd().Should().Be("MI EMPRESA SL");
        Campo(cab, 108, 120).Should().Be("3492026010001");       // justificante: modelo + ejercicio + trimestre
        Campo(cab, 121, 135).Should().Be("  0000000000000");
        Campo(cab, 136, 137).Should().Be("1T");
        Campo(cab, 138, 146).Should().Be("000000002");
        Campo(cab, 147, 161).Should().Be("000000000150000");     // 1.500,00 sin signo
        Campo(cab, 162, 185).Should().Be(new string('0', 24));   // rectificaciones
        Campo(cab, 186, 500).Trim().Should().BeEmpty();

        var entregas = lineas.Single(l => l.StartsWith("2349", StringComparison.Ordinal) && l[132] == 'E');
        Campo(entregas, 9, 17).Should().Be("B12345674");
        Campo(entregas, 18, 75).Trim().Should().BeEmpty();
        Campo(entregas, 76, 92).TrimEnd().Should().Be("DE123456789");
        Campo(entregas, 93, 132).TrimEnd().Should().Be("KUNDE GMBH");
        Campo(entregas, 134, 146).Should().Be("0000000100000");   // 1.000,00
        Campo(entregas, 147, 500).Trim().Should().BeEmpty();

        var adquisiciones = lineas.Single(l => l.StartsWith("2349", StringComparison.Ordinal) && l[132] == 'A');
        Campo(adquisiciones, 76, 92).TrimEnd().Should().Be("IT99999999999");
        Campo(adquisiciones, 134, 146).Should().Be("0000000050000");
    }

    private static ClienteDto Cliente(string nifFiscal, string pais, string? nifIva, string nombre = "Cliente") =>
        new(Guid.NewGuid(), nombre, null, nifFiscal, null, "", "", "", "", pais, 0m, true, false, null, null, null, nifIva, null, null, null);

    private static FacturaResumen FacturaDe(ClienteDto c, DateOnly fecha, decimal baseImp) =>
        new(Guid.NewGuid(), "FA2026/0009", fecha, fecha, c.Nombre, c.NifFiscal, baseImp, 0m, 0m, baseImp, "Emitida", "Ordinaria", c.Id);

    private static GenerarModelo349 CasoCon(IReadOnlyList<ClienteDto> clientes, IReadOnlyList<FacturaResumen> facturas) => new(
        new FakeFacturas(facturas), new FakeGastos([]), new FakeClientes(clientes), new FakeProveedores([]),
        new FakeEmpresas(EmpresaDeclarante()));

    [Fact]
    public async Task Una_entrega_va_en_el_trimestre_en_que_se_devenga_y_no_en_el_de_la_factura()
    {
        var aleman = Cliente("DE-1", "DE", "DE111111111", "Kunde GmbH");
        var caso = CasoCon([aleman], [FacturaDe(aleman, new DateOnly(2026, 7, 2), 700m) with { FechaOperacion = new DateOnly(2026, 5, 20), FechaDevengo = new DateOnly(2026, 6, 15) }]);

        (await caso.EjecutarAsync(Empresa, 2026, 2)).Operadores.Should().ContainSingle().Which.BaseImponible.Should().Be(700m);
        (await caso.EjecutarAsync(Empresa, 2026, 3)).Operadores.Should().BeEmpty();
    }

    [Fact]
    public async Task Un_NIF_IVA_espanol_no_es_operador_intracomunitario()
    {
        var nacional = Cliente("B11111111", "ES", "ESB11111111");
        var m = await CasoCon([nacional], [FacturaDe(nacional, new DateOnly(2026, 1, 10), 800m)]).EjecutarAsync(Empresa, 2026, 1);

        m.Operadores.Should().BeEmpty();
    }

    [Fact]
    public async Task El_pais_de_la_ficha_completa_el_NIF_IVA_escrito_sin_prefijo_y_Grecia_es_EL()
    {
        var frances = Cliente("FR-1", "FR", "12345678901", "Client SARL");
        var griego = Cliente("GR-1", "GR", "GR094259216", "Pelatis AE");
        var m = await CasoCon([frances, griego],
            [FacturaDe(frances, new DateOnly(2026, 1, 10), 700m), FacturaDe(griego, new DateOnly(2026, 2, 10), 300m)])
            .EjecutarAsync(Empresa, 2026, 1);

        m.Operadores.Select(o => o.NifIva).Should().BeEquivalentTo(["FR12345678901", "EL094259216"]);
    }

    [Fact]
    public async Task Un_abono_que_no_dice_que_corrige_se_avisa_y_no_va_al_fichero()
    {
        var aleman = Cliente("DE-1", "DE", "DE111111111", "Abono GmbH");
        var italiano = Cliente("IT-1", "IT", "IT22222222222", "Vendite SRL");
        var caso = CasoCon([aleman, italiano],
            [FacturaDe(aleman, new DateOnly(2026, 1, 10), -250m), FacturaDe(italiano, new DateOnly(2026, 1, 12), 900m)]);

        var m = await caso.EjecutarAsync(Empresa, 2026, 1);
        m.Operadores.Should().ContainSingle(o => o.NifIva == "IT22222222222");
        m.Negativos.Should().ContainSingle(o => o.NifIva == "DE111111111" && o.BaseImponible == -250m);
        m.Rectificaciones.Should().BeEmpty();
        m.BaseTotal.Should().Be(900m);

        var lineas = Encoding.Latin1.GetString((await caso.FicheroAsync(Empresa, 2026, 1))!).Split("\r\n");
        lineas.Should().HaveCount(2);
        Campo(lineas[0], 138, 146).Should().Be("000000001");
    }

    [Fact]
    public async Task Lo_que_corrige_otro_trimestre_dice_cuanto_era_todo_lo_del_operador_y_cuanto_es()
    {
        var aleman = Cliente("DE-1", "DE", "DE111111111", "Abono GmbH");
        var corregida = FacturaDe(aleman, new DateOnly(2025, 11, 10), 1000m) with { Estado = "Rectificada" };
        var otra = FacturaDe(aleman, new DateOnly(2025, 12, 1), 400m);
        var rectificativa = FacturaDe(aleman, new DateOnly(2026, 1, 10), 700m) with { Tipo = "Rectificativa", RectificaFacturaId = corregida.Id, SustituyeA = corregida.Id };
        var caso = CasoCon([aleman], [corregida, otra, rectificativa, FacturaDe(aleman, new DateOnly(2026, 2, 1), 50m)]);

        (await caso.EjecutarAsync(Empresa, 2025, 4)).Operadores.Should().ContainSingle(o => o.BaseImponible == 1400m, "lo que se declaró no cambia");
        var m = await caso.EjecutarAsync(Empresa, 2026, 1);
        m.Operadores.Should().ContainSingle(o => o.BaseImponible == 50m);
        m.Rectificaciones.Should().Equal(new Modelo349RectificacionDto("E", "DE111111111", "Abono GmbH", 2025, "4T", 1100m, 1400m));
        m.Negativos.Should().BeEmpty();

        var lineas = Encoding.Latin1.GetString((await caso.FicheroAsync(Empresa, 2026, 1))!).Split("\r\n");
        lineas.Should().HaveCount(3);
        Campo(lineas[0], 138, 146).Should().Be("000000001");
        Campo(lineas[0], 162, 170).Should().Be("000000001");
        Campo(lineas[0], 171, 185).Should().Be("000000000110000");
        Campo(lineas[2], 134, 146).Trim().Should().BeEmpty();
        Campo(lineas[2], 147, 152).Should().Be("20254T");
        Campo(lineas[2], 153, 165).Should().Be("0000000110000");
        Campo(lineas[2], 166, 178).Should().Be("0000000140000");
    }

    [Fact]
    public async Task Lo_que_corrige_el_mismo_trimestre_no_es_una_rectificacion()
    {
        var aleman = Cliente("DE-1", "DE", "DE111111111", "Abono GmbH");
        var corregida = FacturaDe(aleman, new DateOnly(2026, 1, 10), 1000m) with { Estado = "Rectificada" };
        var rectificativa = FacturaDe(aleman, new DateOnly(2026, 3, 10), 700m) with { Tipo = "Rectificativa", RectificaFacturaId = corregida.Id, SustituyeA = corregida.Id };

        var m = await CasoCon([aleman], [corregida, rectificativa]).EjecutarAsync(Empresa, 2026, 1);
        m.Operadores.Should().ContainSingle(o => o.BaseImponible == 700m);
        m.Rectificaciones.Should().BeEmpty();
    }

    [Fact]
    public async Task Un_descuento_de_varias_facturas_corrige_cada_trimestre_en_lo_suyo()
    {
        var aleman = Cliente("DE-1", "DE", "DE111111111", "Abono GmbH");
        var tercero = FacturaDe(aleman, new DateOnly(2025, 8, 10), 1000m);
        var cuarto = FacturaDe(aleman, new DateOnly(2025, 11, 10), 500m);
        var primero = FacturaDe(aleman, new DateOnly(2026, 1, 20), 300m);
        AlxorCore.Facturacion.Dominio.FacturaRectificada Cambia(FacturaResumen f, decimal cuanto) =>
            new(f.Id, f.NumeroCompleto, f.FechaEmision, f.FechaDevengo, f.ClienteNombre, f.ClienteNif, AlxorCore.Facturacion.Dominio.ImportesFactura.Cero) { Cambia = new(cuanto, 0m, 0m, 0m, cuanto) };
        var rappel = FacturaDe(aleman, new DateOnly(2026, 2, 1), -180m) with { Tipo = "Rectificativa", Rectificadas = [Cambia(tercero, -100m), Cambia(cuarto, -50m), Cambia(primero, -30m)] };

        var m = await CasoCon([aleman], [tercero, cuarto, primero, rappel]).EjecutarAsync(Empresa, 2026, 1);
        m.Operadores.Should().ContainSingle(o => o.BaseImponible == 270m);
        m.Rectificaciones.Should().Equal(
            new Modelo349RectificacionDto("E", "DE111111111", "Abono GmbH", 2025, "3T", 900m, 1000m), new Modelo349RectificacionDto("E", "DE111111111", "Abono GmbH", 2025, "4T", 450m, 500m));
    }
}
