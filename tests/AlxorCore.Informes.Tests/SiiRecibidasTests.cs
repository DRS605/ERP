using System.Xml.Linq;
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
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>
/// El libro de facturas recibidas del SII identifica cada factura por el NIF del proveedor, su nº y su
/// fecha: nada de números inventados ni NIF vacíos. Una factura con varios tipos de IVA (varios gastos)
/// es un único registro con un DetalleIVA por tipo.
/// </summary>
public class SiiRecibidasTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly XNamespace Lr = "https://www2.agenciatributaria.gob.es/static_files/common/internet/dep/aplicaciones/es/aeat/ssii/fact/ws/SuministroLR.xsd";

    private static GastoDto Gasto(string? numero, string? nif, decimal baseImp, decimal porcentajeIva, DateOnly? fecha = null,
        string proveedor = "Suministros Turia SL", string concepto = "Material", string estado = "Registrado") =>
        new(Guid.NewGuid(), null, proveedor, concepto, fecha ?? new DateOnly(2026, 3, 10), baseImp, $"IVA{porcentajeIva:0}", porcentajeIva,
            Math.Round(baseImp * porcentajeIva / 100m, 2), 0m, 0m, baseImp * (1 + (porcentajeIva / 100m)), estado,
            NumeroFacturaProveedor: numero, ProveedorNif: nif);

    private sealed class FakeFacturas : IConsultaFacturas
    {
        public Task<FacturaDto?> ObtenerAsync(Guid facturaId, CancellationToken ct = default) => Task.FromResult<FacturaDto?>(null);
        public Task<IReadOnlyList<FacturaResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<FacturaResumen>>([]);
        public Task<PaginaResultado<FacturaResumen>> BuscarAsync(Guid e, FiltroFacturas f, Paginacion p, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<LineaMargenDto>> ListarLineasMargenAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LineaMargenDto>>([]);
        public Task<IReadOnlyList<TotalCentroFactura>> TotalesPorCentroAsync(Guid empresaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TotalCentroFactura>>([]);
        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<VencimientoFacturaDto>>> VencimientosPorFacturaAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyList<VencimientoFacturaDto>>>(new Dictionary<Guid, IReadOnlyList<VencimientoFacturaDto>>());
    }

    private sealed class FakeGastos(IReadOnlyList<GastoDto> lista) : IConsultaGastos
    {
        public Task<GastoDto?> ObtenerAsync(Guid gastoId, CancellationToken ct = default) => Task.FromResult<GastoDto?>(null);
        public Task<IReadOnlyList<GastoDto>> ListarAsync(Guid empresaId, CancellationToken ct = default) => Task.FromResult(lista);
        public Task<PaginaResultado<GastoDto>> BuscarAsync(Guid e, FiltroGastos f, Paginacion p, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<TotalCentroGasto>> TotalesPorCentroAsync(Guid e, DateOnly? d, DateOnly? h, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TotalCentroGasto>>([]);
    }

    private sealed class FakeEmpresas : IConsultaEmpresas
    {
        public Task<EmpresaDto?> ObtenerAsync(Guid empresaId, CancellationToken ct = default) => Task.FromResult<EmpresaDto?>(
            new(Empresa, "B12345674", "Mi Empresa SL", default(RegimenIva), "EUR", "ES", null, null, MetodoValoracion.Estandar, ControlRiesgo.Aviso, "", "", "", "", null, null, null, null, null, null));
    }

    private static Task<Nucleo.Resultados.Resultado<string>> Generar(params GastoDto[] gastos) =>
        new GenerarSii(new FakeFacturas(), new FakeGastos(gastos), new FakeEmpresas()).EjecutarAsync(Empresa, TipoLibroSii.Recibidas, 2026, 3);

    [Fact]
    public async Task Cada_registro_lleva_el_nif_y_el_numero_reales_de_la_factura_del_proveedor()
    {
        var r = await Generar(Gasto("FV-2026/0457", "B98765432", 200m, 21m));

        r.EsCorrecto.Should().BeTrue(r.EsFallo ? r.Error.Mensaje : null);
        var registro = XDocument.Parse(r.Valor).Descendants(Lr + "RegistroLRFacturasRecibidas").Single();
        var id = registro.Element(Lr + "IDFactura")!;
        id.Element(Lr + "IDEmisorFactura")!.Element(Lr + "NIF")!.Value.Should().Be("B98765432");
        id.Element(Lr + "NumSerieFacturaEmisor")!.Value.Should().Be("FV-2026/0457");
        id.Element(Lr + "FechaExpedicionFacturaEmisor")!.Value.Should().Be("10-03-2026");

        var factura = registro.Element(Lr + "FacturaRecibida")!;
        var contraparte = factura.Element(Lr + "Contraparte")!;
        contraparte.Element(Lr + "NombreRazon")!.Value.Should().Be("Suministros Turia SL");
        contraparte.Element(Lr + "NIF")!.Value.Should().Be("B98765432");
        factura.Element(Lr + "ImporteTotal")!.Value.Should().Be("242.00");
        factura.Element(Lr + "CuotaDeducible")!.Value.Should().Be("42.00");
        r.Valor.Should().NotContain("G2026-");
    }

    [Fact]
    public async Task Una_factura_con_dos_tipos_de_iva_es_un_solo_registro_con_dos_detalles()
    {
        var r = await Generar(
            Gasto("A-15", "B98765432", 100m, 21m, concepto: "Herramienta"),
            Gasto("A-15", "B98765432", 50m, 10m, concepto: "Alimentos"),
            Gasto("A-16", "B98765432", 10m, 21m));

        r.EsCorrecto.Should().BeTrue();
        var registros = XDocument.Parse(r.Valor).Descendants(Lr + "RegistroLRFacturasRecibidas").ToList();
        registros.Should().HaveCount(2);

        var a15 = registros.Single(x => x.Descendants(Lr + "NumSerieFacturaEmisor").Single().Value == "A-15");
        var detalles = a15.Descendants(Lr + "DetalleIVA").ToList();
        detalles.Should().HaveCount(2);
        detalles.Select(d => d.Element(Lr + "TipoImpositivo")!.Value).Should().Equal("21", "10");
        detalles.Select(d => d.Element(Lr + "CuotaSoportada")!.Value).Should().Equal("21.00", "5.00");
        a15.Descendants(Lr + "ImporteTotal").Single().Value.Should().Be("176.00"); // 100+21 + 50+5
        a15.Descendants(Lr + "CuotaDeducible").Single().Value.Should().Be("26.00");
        a15.Descendants(Lr + "DescripcionOperacion").Single().Value.Should().Be("Herramienta · Alimentos");
    }

    [Fact]
    public async Task Un_proveedor_extranjero_se_identifica_con_IDOtro()
    {
        var r = await Generar(Gasto("INV-88", "FR12345678901", 100m, 21m, proveedor: "Fournisseur SARL"));

        r.EsCorrecto.Should().BeTrue();
        var emisor = XDocument.Parse(r.Valor).Descendants(Lr + "IDEmisorFactura").Single();
        emisor.Element(Lr + "NIF").Should().BeNull();
        var otro = emisor.Element(Lr + "IDOtro")!;
        otro.Element(Lr + "CodigoPais")!.Value.Should().Be("FR");
        otro.Element(Lr + "IDType")!.Value.Should().Be("02");
        otro.Element(Lr + "ID")!.Value.Should().Be("FR12345678901");
    }

    [Fact]
    public async Task Sin_numero_o_sin_nif_no_se_genera_y_se_dice_que_gastos_completar()
    {
        var r = await Generar(
            Gasto(null, "B98765432", 100m, 21m, proveedor: "Luz SA", concepto: "Factura luz"),
            Gasto("X-1", null, 100m, 21m, proveedor: "Agua SA", concepto: "Factura agua"),
            Gasto(null, null, 100m, 21m, proveedor: "Gas SA", concepto: "Factura gas"),
            Gasto("OK-1", "B98765432", 100m, 21m));

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("sii.recibidas_incompletas");
        r.Error.Mensaje.Should().Contain("3 facturas de compra")
            .And.Contain("10/03/2026 Luz SA · Factura luz (sin nº)")
            .And.Contain("Agua SA · Factura agua (sin NIF)")
            .And.Contain("Gas SA · Factura gas (sin nº ni NIF)")
            .And.NotContain("OK-1");
    }

    [Fact]
    public async Task Un_gasto_anulado_incompleto_no_bloquea_el_libro()
    {
        var r = await Generar(
            Gasto(null, null, 100m, 21m, estado: "Anulado"),
            Gasto("OK-1", "B98765432", 100m, 21m));

        r.EsCorrecto.Should().BeTrue();
        XDocument.Parse(r.Valor).Descendants(Lr + "RegistroLRFacturasRecibidas").Should().ContainSingle();
    }

    [Fact]
    public async Task El_error_nombra_diez_gastos_y_cuenta_el_resto()
    {
        var gastos = Enumerable.Range(1, 13).Select(i => Gasto(null, "B98765432", 10m, 21m, concepto: $"Gasto {i:00}")).ToArray();

        var r = await Generar(gastos);

        r.Error.Mensaje.Should().Contain("13 facturas de compra").And.Contain("Gasto 10").And.NotContain("Gasto 11").And.Contain("y 3 más");
    }

    [Theory]
    [InlineData("B98765432", null, "B98765432")]
    [InlineData("es b98765432", null, "B98765432")]
    [InlineData("ESB98765432", null, "B98765432")]
    [InlineData("X1234567L", null, "X1234567L")]
    [InlineData("FR12345678901", "FR", "FR12345678901")]
    [InlineData("pt123456789", "PT", "PT123456789")]
    public void La_identificacion_distingue_nif_espanol_y_nif_iva_extranjero(string nif, string? pais, string numero)
    {
        var id = IdentificacionDocumento.De(nif)!;

        id.Pais.Should().Be(pais);
        id.Numero.Should().Be(numero);
    }

    [Fact]
    public void Agrupar_distingue_la_misma_numeracion_de_dos_proveedores()
    {
        var facturas = FacturasRecibidas.Agrupar(
        [
            Gasto("1", "B11111111", 100m, 21m),
            Gasto("1", "b11111111", 100m, 21m),
            Gasto("1", "B22222222", 100m, 21m),
        ]);

        facturas.Should().HaveCount(2);
        facturas.Single(f => f.Nif == "B11111111").Tipos.Single().Base.Should().Be(200m);
    }
    private static ProveedorDto Ficha(Guid id, RegimenIvaProveedor regimen, bool criterioCaja = false) =>
        new(id, "Proveedor", "1", "B11111111", null, "", "", "", "", "ES", 0m, true, Terceros.Dominio.FormaPago.Transferencia, null, null, null, null, null,
            RegimenIva: regimen, CriterioCaja: criterioCaja);

    private sealed class FakeProveedores(params ProveedorDto[] fichas) : IConsultaProveedores
    {
        public Task<ProveedorDto?> ObtenerAsync(Guid proveedorId, CancellationToken ct = default) => Task.FromResult(fichas.FirstOrDefault(f => f.Id == proveedorId));
        public Task<IReadOnlyList<ProveedorDto>> ListarAsync(Guid grupoId, bool incluirInactivos = false, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ProveedorDto>>(fichas);
        public Task<PaginaResultado<ProveedorDto>> BuscarAsync(Guid grupoId, FiltroTerceros filtro, Paginacion paginacion, CancellationToken ct = default) => throw new NotImplementedException();
    }

    [Theory]
    [InlineData(RegimenIvaProveedor.General, false, "01")]
    [InlineData(RegimenIvaProveedor.General, true, "07")]
    [InlineData(RegimenIvaProveedor.Intracomunitario, false, "09")]
    [InlineData(RegimenIvaProveedor.Agricultura, false, "02")]
    [InlineData(RegimenIvaProveedor.Exento, false, "01")]
    [InlineData(RegimenIvaProveedor.InversionSujetoPasivo, false, "01")]
    public void La_clave_de_regimen_sale_de_la_ficha_del_proveedor(RegimenIvaProveedor regimen, bool criterioCaja, string clave) =>
        FacturasRecibidas.ClaveRegimen(Ficha(Guid.NewGuid(), regimen, criterioCaja)).Should().Be(clave);

    [Fact]
    public async Task Cada_factura_recibida_lleva_la_clave_de_regimen_de_su_proveedor()
    {
        var intra = Ficha(Guid.NewGuid(), RegimenIvaProveedor.Intracomunitario);
        var caja = Ficha(Guid.NewGuid(), RegimenIvaProveedor.General, criterioCaja: true);
        var gastos = new[]
        {
            Gasto("F-1", "DE123456789", 100m, 0m) with { ProveedorId = intra.Id },
            Gasto("F-2", "B22222222", 100m, 21m) with { ProveedorId = caja.Id },
            Gasto("F-3", "B33333333", 100m, 21m),
        };

        var r = await new GenerarSii(new FakeFacturas(), new FakeGastos(gastos), new FakeEmpresas(), new FakeProveedores(intra, caja))
            .EjecutarAsync(Empresa, TipoLibroSii.Recibidas, 2026, 3);

        r.EsCorrecto.Should().BeTrue();
        var claves = XDocument.Parse(r.Valor).Descendants(Lr + "RegistroLRFacturasRecibidas")
            .ToDictionary(x => x.Descendants(Lr + "NumSerieFacturaEmisor").Single().Value, x => x.Descendants(Lr + "ClaveRegimenEspecialOTrascendencia").Single().Value);
        claves.Should().Equal(new Dictionary<string, string> { ["F-1"] = "09", ["F-2"] = "07", ["F-3"] = "01" });
    }

    /// <summary>La declaración aduanera de una factura extranjera: 1.050 € de base con el IVA general.</summary>
    private static GastoDto Dua(GastoDto factura, DateOnly fecha, ClaseDua clase = ClaseDua.Importacion, string numero = "26ES00461110000012") => new(Guid.NewGuid(), null, "Aduanas Levante", "DUA", fecha, 50m, "IVA21", 21m,
        220.5m, 0m, 0m, 0m, "Registrado", NumeroFacturaProveedor: numero, ProveedorNif: "B98765432")
    {
        FechaFactura = fecha,
        Dua = new DatosDua(clase, null, 1000m, PagoDua.Representante, false, [new FacturaImportada(factura.Id, "FC2026/00001", factura.NumeroFacturaProveedor, "Pumps Inc", factura.Fecha, 1000m)]),
        Desglose = [new DesgloseGasto("IVA21", 21m, 0m, OperacionCompra.Importacion, 100m, 1050m, 220.5m, 0m, 220.5m)],
    };

    private static List<(string Tipo, string Numero, string Clave)> Registros(string xml) =>
        XDocument.Parse(xml).Descendants(Lr + "RegistroLRFacturasRecibidas").Select(r => (r.Descendants(Lr + "TipoFactura").Single().Value, r.Descendants(Lr + "NumSerieFacturaEmisor").Single().Value,
            r.Descendants(Lr + "ClaveRegimenEspecialOTrascendencia").Single().Value)).ToList();

    [Theory]
    [InlineData(2)]          // Se anotó en febrero, antes de que se despachara: ya está declarada como justificante.
    [InlineData(3)]          // Del mismo mes que la declaración: no hace falta.
    [InlineData(4)]          // Llegó después de la declaración.
    public async Task La_declaracion_aduanera_ocupa_el_lugar_de_la_factura_extranjera(int mes)
    {
        var factura = Gasto("INV-1", "364218899", 1000m, 0m, new DateOnly(2026, mes, 5), "Pumps Inc") with { Importacion = true };
        var marzo = (await Generar(factura, Dua(factura, new DateOnly(2026, 3, 20)))).Valor;
        Registros(marzo).Should().Equal(("F5", "26ES00461110000012", "01"));
        XDocument.Parse(marzo).Descendants(Lr + "IDEmisorFactura").Single().Value.Should().Contain("B12345674").And.NotContain("364218899");
        var suMes = await new GenerarSii(new FakeFacturas(), new FakeGastos([factura, Dua(factura, new DateOnly(2026, 3, 20))]), new FakeEmpresas()).EjecutarAsync(Empresa, TipoLibroSii.Recibidas, 2026, mes);
        Registros(suMes.Valor).Exists(r => r.Tipo == "F6").Should().Be(mes == 2);
    }

    [Fact]
    public async Task Una_liquidacion_complementaria_lleva_su_propia_clave()
    {
        var factura = Gasto("INV-1", "364218899", 1000m, 0m) with { Importacion = true };
        Registros((await Generar(factura, Dua(factura, new DateOnly(2026, 3, 20)), Dua(factura, new DateOnly(2026, 3, 25), ClaseDua.Complementaria, "LC2600123456"))).Valor).Select(r => r.Tipo).Should().BeEquivalentTo("F5", "LC");
    }
}
