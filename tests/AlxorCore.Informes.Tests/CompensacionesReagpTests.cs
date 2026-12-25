using System.Xml.Linq;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>
/// La compensación a tanto alzado pagada a un agricultor del REAGP es deducible, pero no es IVA soportado: va en la
/// casilla 42 del 303, en su columna del libro de recibidas y como F6 con clave 02 en el SII. Se reconoce por la clase
/// del código en el catálogo de IVA de la empresa (aunque esté desactivado) o porque el gasto tiene recibo de compensación.
/// </summary>
public class CompensacionesReagpTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly XNamespace Lr = "https://www2.agenciatributaria.gob.es/static_files/common/internet/dep/aplicaciones/es/aeat/ssii/fact/ws/SuministroLR.xsd";
    private static readonly DateOnly Febrero = new(2026, 2, 10);

    private static GastoDto Gasto(string codigo, decimal porcentaje, decimal baseImp, string? numero = "F-1", string? nif = "B98765432",
        string? documento = null, DateOnly? fecha = null, string proveedor = "Suministros Turia SL") =>
        new(Guid.NewGuid(), null, proveedor, "Compra", fecha ?? Febrero, baseImp, codigo, porcentaje, Math.Round(baseImp * porcentaje / 100m, 2),
            0m, 0m, baseImp + Math.Round(baseImp * porcentaje / 100m, 2), "Registrado", NumeroFacturaProveedor: numero, ProveedorNif: nif,
            DocumentoExpedido: documento);

    /// <summary>Recibo de compensación al 12 % expedido por la empresa al agricultor.</summary>
    private static GastoDto Recibo(decimal baseImp, string numero = "RC2026/000001", string codigo = "REAGP12", decimal porcentaje = 12m) =>
        Gasto(codigo, porcentaje, baseImp, numero, "11111111H", "ReciboCompensacion", proveedor: "Joaquín Pérez Lloret");

    private sealed class FakeFacturas(IReadOnlyList<FacturaResumen>? lista = null) : IConsultaFacturas
    {
        public Task<FacturaDto?> ObtenerAsync(Guid facturaId, CancellationToken ct = default) => Task.FromResult<FacturaDto?>(null);
        public Task<IReadOnlyList<FacturaResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default) => Task.FromResult(lista ?? []);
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

    /// <summary>Catálogo de la empresa: los códigos de compensación que tiene (activos o no).</summary>
    private sealed class FakeUsoIva(params string[] compensacion) : IConsultaUsoIva
    {
        public Task<UsoCodigoIva?> UsoAsync(Guid empresaId, string codigo, CancellationToken ct = default) =>
            Task.FromResult<UsoCodigoIva?>(compensacion.Contains(codigo, StringComparer.OrdinalIgnoreCase) ? UsoCodigoIva.CompensacionAgraria : UsoCodigoIva.Ordinario);

        public Task<IReadOnlySet<string>> CodigosAsync(Guid empresaId, UsoCodigoIva uso, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlySet<string>>(uso == UsoCodigoIva.CompensacionAgraria
                ? compensacion.ToHashSet(StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase));
    }

    private sealed class FakeEmpresas : IConsultaEmpresas
    {
        public Task<EmpresaDto?> ObtenerAsync(Guid empresaId, CancellationToken ct = default) => Task.FromResult<EmpresaDto?>(
            new(Empresa, "B12345674", "Cooperativa Hortícola SL", default(RegimenIva), "EUR", "ES", null, null, MetodoValoracion.Estandar, ControlRiesgo.Aviso,
                "", "", "", "", null, null, null, null, null, null));
    }

    // ------------------------------------------------------------------ quién es compensación

    [Fact]
    public void Es_compensacion_el_codigo_de_esa_clase_en_el_catalogo_o_el_gasto_con_recibo()
    {
        var c = CompensacionesReagp.De(["REAGP12", "comp9"]);

        c.Es(Gasto("reagp12", 12m, 100m)).Should().BeTrue("el código se compara sin distinguir mayúsculas");
        c.Es(Gasto("COMP9", 9m, 100m)).Should().BeTrue("un código propio de la empresa de esa clase");
        c.Es(Gasto("IVA21", 21m, 100m)).Should().BeFalse();
        c.Es(Gasto("REAGP105", 10.5m, 100m, documento: "ReciboCompensacion")).Should().BeTrue("el recibo de compensación manda aunque el código no esté");
        c.Es(Gasto("IVA4", 4m, 100m, documento: "Autofactura")).Should().BeFalse("la autofactura lleva IVA");
    }

    [Fact]
    public async Task Sin_catalogo_valen_los_codigos_de_compensacion_estandar()
    {
        var c = await CompensacionesReagp.CargarAsync(Empresa, null);

        c.Es(Gasto("REAGP12", 12m, 100m)).Should().BeTrue();
        c.Es(Gasto("REAGP105", 10.5m, 100m)).Should().BeTrue();
        c.Es(Gasto("IVA10", 10m, 100m)).Should().BeFalse();
    }

    // ------------------------------------------------------------------ 303

    [Fact]
    public async Task El_303_lleva_la_compensacion_en_la_casilla_42_y_no_en_el_iva_soportado()
    {
        var caso = new GenerarResumenesFiscales(new FakeFacturas(), new FakeGastos(
            [Gasto("IVA21", 21m, 400m), Recibo(1000m), Gasto("COMP9", 9m, 200m, proveedor: "Ganadero")]), new FakeUsoIva("REAGP12", "COMP9"));

        var m = (await caso.EjecutarAsync(Empresa, 2026, 1)).Modelo303;

        m.IvaDeducibleBase.Should().Be(400m);
        m.IvaDeducibleCuota.Should().Be(84m);
        m.ComprasReagpBase.Should().Be(1200m);
        m.CompensacionesReagp.Should().Be(138m, "120 del recibo + 18 del código propio de compensación");
        m.TotalADeducir.Should().Be(222m);
        m.Resultado.Should().Be(-222m);

        ExportadorModelosCsv.Modelo303(m).Should().Contain("IVA deducible en operaciones interiores — cuota (casilla 29);84,00")
            .And.Contain("Compensaciones régimen especial A.G. y P. (casilla 42);138,00")
            .And.Contain("Total a deducir;222,00");
    }

    [Fact]
    public async Task Un_codigo_de_compensacion_desactivado_sigue_contando_como_compensacion()
    {
        // El catálogo devuelve los códigos activos o no: un trimestre pasado se recalcula igual.
        var caso = new GenerarResumenesFiscales(new FakeFacturas(), new FakeGastos([Gasto("REAGPVIEJO", 12m, 500m)]), new FakeUsoIva("REAGPVIEJO"));

        var m = (await caso.EjecutarAsync(Empresa, 2026, 1)).Modelo303;

        m.CompensacionesReagp.Should().Be(60m);
        m.IvaDeducibleCuota.Should().Be(0m);
    }

    // ------------------------------------------------------------------ libro de recibidas

    [Fact]
    public async Task El_libro_de_recibidas_pone_la_compensacion_en_su_columna_con_el_tipo_de_documento()
    {
        var caso = new GenerarLibroIva(new FakeFacturas(), new FakeGastos(
            [Gasto("IVA21", 21m, 400m, "F-77"), Recibo(1000m), Gasto("IVA10", 10m, 50m, numero: null, nif: null)]), new FakeUsoIva("REAGP12"));

        var libro = await caso.EjecutarAsync(Empresa, TipoLibroIva.Soportado, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        var recibo = libro.Asientos.Single(a => a.Documento == "RC2026/000001");
        recibo.Should().Match<AsientoIva>(a => a.TipoDocumento == "Recibo REAGP" && a.Cuota == 0m && a.Compensacion == 120m && a.Porcentaje == 12m
            && a.Nif == "11111111H" && a.Base == 1000m);
        libro.Asientos.Single(a => a.Documento == "F-77").Should().Match<AsientoIva>(a => a.TipoDocumento == "Factura" && a.Cuota == 84m && a.Compensacion == 0m);
        libro.Asientos.Single(a => a.Documento == "Compra").TipoDocumento.Should().Be("Sin factura");
        libro.TotalCuota.Should().Be(89m);
        libro.TotalCompensacion.Should().Be(120m);
        libro.TotalBase.Should().Be(1450m);
    }

    [Fact]
    public void El_csv_de_recibidas_lleva_tipo_de_documento_porcentaje_y_compensacion()
    {
        var libro = new LibroIvaDto(TipoLibroIva.Soportado, new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31),
            [new AsientoIva(Febrero, "RC2026/000001", "Joaquín Pérez Lloret", "11111111H", 1000m, 0m, 10.5m, "Recibo REAGP", 105m)],
            1000m, 0m, 105m);

        var csv = ExportadorLibroIvaCsv.Generar(libro);

        csv.Should().StartWith("Registro;Fecha de registro;Fecha de expedición;Fecha de operación;Documento;Tipo de documento;Rectifica a;Tercero;NIF;Operación;Base;% IVA o compensación;Cuota IVA;Cuota deducible;Recargo de equivalencia;Compensación REAGP");
        csv.Should().Contain("10/02/2026;10/02/2026;;RC2026/000001;Recibo REAGP;;Joaquín Pérez Lloret;11111111H;;1.000,00;10,5;0,00;0,00;0,00;105,00");
        csv.Should().Contain("TOTALES;;;;;;;;;;1.000,00;;0,00;0,00;0,00;105,00");
    }

    // ------------------------------------------------------------------ SII

    private static async Task<XElement> RegistroSii(params GastoDto[] gastos)
    {
        var r = await new GenerarSii(new FakeFacturas(), new FakeGastos(gastos), new FakeEmpresas(), usoIva: new FakeUsoIva("REAGP12", "REAGP105"))
            .EjecutarAsync(Empresa, TipoLibroSii.Recibidas, 2026, 2);
        r.EsCorrecto.Should().BeTrue(r.EsFallo ? r.Error.Mensaje : null);
        return XDocument.Parse(r.Valor).Descendants(Lr + "RegistroLRFacturasRecibidas").Single();
    }

    [Fact]
    public async Task El_recibo_va_al_sii_como_F6_con_clave_02_y_los_datos_de_la_compensacion()
    {
        var registro = await RegistroSii(Recibo(1000m));

        var id = registro.Element(Lr + "IDFactura")!;
        id.Element(Lr + "IDEmisorFactura")!.Element(Lr + "NIF")!.Value.Should().Be("B12345674", "el recibo lo expide la empresa");
        id.Element(Lr + "NumSerieFacturaEmisor")!.Value.Should().Be("RC2026/000001");

        var f = registro.Element(Lr + "FacturaRecibida")!;
        f.Element(Lr + "TipoFactura")!.Value.Should().Be("F6");
        f.Element(Lr + "ClaveRegimenEspecialOTrascendencia")!.Value.Should().Be("02");
        f.Element(Lr + "ImporteTotal")!.Value.Should().Be("1120.00");
        f.Element(Lr + "CuotaDeducible")!.Value.Should().Be("120.00", "la compensación es deducible");

        var detalle = f.Descendants(Lr + "DetalleIVA").Single();
        detalle.Elements().Select(e => e.Name.LocalName).Should().Equal("BaseImponible", "PorcentCompensacionREAGYP", "ImporteCompensacionREAGYP");
        detalle.Element(Lr + "BaseImponible")!.Value.Should().Be("1000.00");
        detalle.Element(Lr + "PorcentCompensacionREAGYP")!.Value.Should().Be("12");
        detalle.Element(Lr + "ImporteCompensacionREAGYP")!.Value.Should().Be("120.00");

        var contraparte = f.Element(Lr + "Contraparte")!;
        contraparte.Element(Lr + "NombreRazon")!.Value.Should().Be("Joaquín Pérez Lloret");
        contraparte.Element(Lr + "NIF")!.Value.Should().Be("11111111H");
    }

    [Fact]
    public async Task Una_compra_reagp_sin_recibo_propio_es_F6_02_pero_la_emite_el_agricultor()
    {
        // Gasto antiguo con el código de compensación y el nº del documento del agricultor, sin recibo de la empresa.
        var registro = await RegistroSii(Gasto("REAGP105", 10.5m, 200m, "AG-15", "11111111H", proveedor: "Ganadero"));

        registro.Element(Lr + "IDFactura")!.Element(Lr + "IDEmisorFactura")!.Element(Lr + "NIF")!.Value.Should().Be("11111111H");
        var f = registro.Element(Lr + "FacturaRecibida")!;
        f.Element(Lr + "TipoFactura")!.Value.Should().Be("F6");
        f.Element(Lr + "ClaveRegimenEspecialOTrascendencia")!.Value.Should().Be("02");
        f.Descendants(Lr + "PorcentCompensacionREAGYP").Single().Value.Should().Be("10.5");
        f.Descendants(Lr + "ImporteCompensacionREAGYP").Single().Value.Should().Be("21.00");
    }

    [Fact]
    public async Task Una_factura_con_iva_sigue_siendo_F1_con_tipo_y_cuota()
    {
        var registro = await RegistroSii(Gasto("IVA21", 21m, 400m));

        var f = registro.Element(Lr + "FacturaRecibida")!;
        f.Element(Lr + "TipoFactura")!.Value.Should().Be("F1");
        f.Element(Lr + "ClaveRegimenEspecialOTrascendencia")!.Value.Should().Be("01");
        f.Descendants(Lr + "DetalleIVA").Single().Elements().Select(e => e.Name.LocalName).Should().Equal("TipoImpositivo", "BaseImponible", "CuotaSoportada");
    }
}
