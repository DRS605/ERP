using System.Text;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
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

/// <summary>
/// Cálculo del modelo 347: importe total de la factura (base, IVA y recargo), provincia de la ficha,
/// y fuera los documentos con retención (190/180) y los terceros extranjeros o intracomunitarios.
/// </summary>
public class Modelo347CalculoTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly DateOnly Enero = new(2026, 1, 15);
    private static readonly DateOnly Mayo = new(2026, 5, 15);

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

    private sealed class FakeEmpresas(EmpresaDto? e) : IConsultaEmpresas
    {
        public Task<EmpresaDto?> ObtenerAsync(Guid id, CancellationToken ct = default) => Task.FromResult<EmpresaDto?>(e);
    }

    private static ClienteDto Cliente(string nombre, string nif, string cp, string provincia, string pais = "ES", string? nifIva = null) =>
        new(Guid.NewGuid(), nombre, null, nif, null, "", cp, "", provincia, pais, 0m, true, false, null, null, null, nifIva, null, null, null);

    private static ProveedorDto Proveedor(string nombre, string nif, string cp, string provincia, string pais = "ES", string? nifIva = null) =>
        new(Guid.NewGuid(), nombre, null, nif, null, "", cp, "", provincia, pais, 0m, true, default, nifIva, null, null, null, null);

    private static FacturaResumen Factura(ClienteDto c, DateOnly fecha, decimal baseImp, decimal cuota, decimal irpf, decimal total) =>
        new(Guid.NewGuid(), "FA2026/0001", fecha, fecha, c.Nombre, c.NifFiscal, baseImp, cuota, irpf, total, "Emitida", "Ordinaria", c.Id);

    private static GastoDto Gasto(Guid? proveedorId, DateOnly fecha, decimal baseImp, decimal cuota, decimal irpf,
        string? texto = null, string? nif = null) =>
        new(Guid.NewGuid(), proveedorId, texto, "Compra", fecha, baseImp, "IVA21", 21m, cuota, irpf == 0m ? 0m : 15m, irpf,
            baseImp + cuota - irpf, "Registrado", ProveedorNif: nif);

    private static readonly ClienteDto Nacional = Cliente("Comercial Alicante SL", "B11111111", "03201", "Alicante");
    private static readonly ClienteDto Profesional = Cliente("Despacho SL", "B22222222", "", "Madrid");
    private static readonly ClienteDto Frances = Cliente("Client SARL", "FR-1", "", "", "FR", "FR12345678901");
    private static readonly ProveedorDto ProvNacional = Proveedor("Suministros Valencia SL", "B33333333", "46001", "");
    private static readonly ProveedorDto Abogado = Proveedor("Abogada Ruiz", "12345678Z", "28001", "Madrid");
    private static readonly ProveedorDto Italiano = Proveedor("Fornitore SRL", "IT-1", "", "", "IT", "IT99999999999");

    private static GenerarDeclaracionAnual Caso() => new(
        new FakeFacturas(
        [
            Factura(Nacional, Enero, 3000m, 630m, 0m, 3786m),     // con 156 € de recargo de equivalencia
            Factura(Profesional, Mayo, 4000m, 840m, 600m, 4240m), // con retención: al 190 del cliente
            Factura(Frances, Mayo, 5000m, 0m, 0m, 5000m),          // intracomunitaria: al 349
        ]),
        new FakeGastos(
        [
            Gasto(ProvNacional.Id, Mayo, 3000m, 630m, 0m),
            Gasto(Abogado.Id, Mayo, 4000m, 840m, 600m),            // con retención: a nuestro 190
            Gasto(Italiano.Id, Mayo, 5000m, 0m, 0m),               // intracomunitaria
            Gasto(null, Enero, 3500m, 735m, 0m, texto: "Taller sin ficha", nif: "es-b55555555"),
        ]),
        new FakeClientes([Nacional, Profesional, Frances]),
        new FakeProveedores([ProvNacional, Abogado, Italiano]),
        new FakeEmpresas(new EmpresaDto(Empresa, "B12345674", "Mi Empresa SL", default(RegimenIva), "EUR", "ES", null, null,
            MetodoValoracion.Estandar, ControlRiesgo.Aviso, "", "", "", "", "965 000 000", null, null, null, null, null)));

    [Fact]
    public async Task Fuera_los_documentos_con_retencion_y_los_terceros_extranjeros()
    {
        var m = (await Caso().EjecutarAsync(Empresa, 2026)).Modelo347;

        m.Clientes.Select(c => c.Nombre).Should().Equal("Comercial Alicante SL");
        m.Proveedores.Select(p => p.Nombre).Should().BeEquivalentTo(["Taller sin ficha", "Suministros Valencia SL"]);
        m.DocumentosConRetencion.Should().Be(2);
        m.DocumentosExtranjero.Should().Be(2);
    }

    [Fact]
    public async Task Cada_factura_va_en_el_trimestre_y_el_ejercicio_de_su_entrega()
    {
        FacturaResumen Entregada(DateOnly factura, DateOnly entrega, decimal total) =>
            Factura(Nacional, factura, total, 0m, 0m, total) with { FechaOperacion = entrega, FechaDevengo = entrega };
        var caso = new GenerarDeclaracionAnual(
            new FakeFacturas([Entregada(new(2026, 4, 2), new(2026, 3, 31), 4000m), Entregada(new(2027, 1, 4), new(2026, 12, 30), 5000m), Entregada(new(2026, 1, 4), new(2025, 12, 30), 7000m)]),
            new FakeGastos([]), new FakeClientes([Nacional]), new FakeProveedores([]), new FakeEmpresas(null));

        var anual = await caso.EjecutarAsync(Empresa, 2026);

        var linea = anual.Modelo347.Clientes.Should().ContainSingle().Subject;
        (linea.T1, linea.T2, linea.T3, linea.T4, linea.ImporteAnual).Should().Be((4000m, 0m, 0m, 5000m, 9000m));
        anual.Modelo390.IvaDevengadoBase.Should().Be(9000m);
    }

    [Fact]
    public async Task Fuera_las_facturas_de_clientes_marcados_en_su_ficha_y_se_cuentan()
    {
        var excluido = Cliente("Hospital Concertado SA", "A44444444", "46001", "Valencia") with { ExcluirModelo347 = true };
        var caso = new GenerarDeclaracionAnual(
            new FakeFacturas([Factura(Nacional, Enero, 3000m, 630m, 0m, 3786m), Factura(excluido, Mayo, 9000m, 0m, 0m, 9000m), Factura(excluido, Mayo, 100m, 0m, 0m, 100m)]),
            new FakeGastos([]),
            new FakeClientes([Nacional, excluido]),
            new FakeProveedores([]),
            new FakeEmpresas(null));

        var m = (await caso.EjecutarAsync(Empresa, 2026)).Modelo347;

        m.Clientes.Select(c => c.Nombre).Should().Equal("Comercial Alicante SL");
        m.DocumentosExcluidosFicha.Should().Be(2);
        m.DocumentosExtranjero.Should().Be(0);
    }

    [Fact]
    public async Task El_importe_es_el_total_de_la_factura_con_recargo_y_la_provincia_sale_de_la_ficha()
    {
        var m = (await Caso().EjecutarAsync(Empresa, 2026)).Modelo347;

        var cliente = m.Clientes.Single();
        cliente.ImporteAnual.Should().Be(3786m);
        cliente.T1.Should().Be(3786m);
        cliente.CodigoProvincia.Should().Be("03");

        var proveedor = m.Proveedores.Single(p => p.Nombre == "Suministros Valencia SL");
        proveedor.ImporteAnual.Should().Be(3630m);
        proveedor.T2.Should().Be(3630m);
        proveedor.CodigoProvincia.Should().Be("46");
    }

    [Fact]
    public async Task Un_gasto_sin_ficha_pero_con_NIF_se_declara_con_ese_NIF()
    {
        var m = (await Caso().EjecutarAsync(Empresa, 2026)).Modelo347;

        var taller = m.Proveedores.Single(p => p.Nombre == "Taller sin ficha");
        taller.Nif.Should().Be("es-b55555555");
        taller.ImporteAnual.Should().Be(4235m);
        taller.CodigoProvincia.Should().Be("99"); // sin domicilio: hay que completarlo antes de presentar
    }

    [Fact]
    public async Task El_fichero_declara_los_tres_terceros_con_el_NIF_normalizado_y_el_telefono_de_la_empresa()
    {
        var bytes = await Caso().FicheroModelo347Async(Empresa, 2026);
        var registros = Encoding.Latin1.GetString(bytes!).Split("\r\n");

        registros.Should().HaveCount(4);
        registros[0].Substring(58, 9).Should().Be("965000000");
        registros[0].Substring(135, 9).Should().Be("000000003");
        registros.Skip(1).Select(r => r.Substring(17, 9)).Should().BeEquivalentTo(["B11111111", "B33333333", "B55555555"]);
    }

    [Fact]
    public async Task El_390_separa_las_compras_al_REAGP_en_las_casillas_60_y_61()
    {
        // Sin catálogo de IVA conectado valen los códigos de compensación estándar (REAGP12, REAGP105).
        var caso = new GenerarDeclaracionAnual(
            new FakeFacturas([Factura(Nacional, Enero, 3000m, 630m, 0m, 3630m)]),
            new FakeGastos([
                Gasto(ProvNacional.Id, Mayo, 1000m, 210m, 0m),
                Gasto(null, Mayo, 2000m, 240m, 0m, "Joaquín Pérez Lloret", "11111111H") with { CodigoIva = "REAGP12", PorcentajeIva = 12m },
            ]),
            new FakeClientes([Nacional]),
            new FakeProveedores([ProvNacional]),
            new FakeEmpresas(null));

        var m = (await caso.EjecutarAsync(Empresa, 2026)).Modelo390;

        m.IvaDeducibleBase.Should().Be(1000m);
        m.IvaDeducibleCuota.Should().Be(210m);
        m.ComprasReagpBase.Should().Be(2000m, "casilla 60");
        m.CompensacionesReagp.Should().Be(240m, "casilla 61");
        m.TotalADeducir.Should().Be(450m);
        m.Resultado.Should().Be(180m);

        var csv = ExportadorModelosCsv.Modelo390(m);
        csv.Should().Contain("Compras que originan compensaciones REAGP (casilla 60);2.000,00")
            .And.Contain("Compensaciones REAGP (casilla 61);240,00")
            .And.Contain("Total a deducir;450,00");
    }
}
