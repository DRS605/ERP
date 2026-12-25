using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Xml.Linq;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// T7d3b. Efectos fiscales de una compra a un agricultor del REAGP: la compensación pagada va aparte del IVA soportado
/// (casilla 42 del 303, casillas 60 y 61 del 390, columna propia del libro de recibidas, F6 con clave 02 en el SII) y su
/// retención de IRPF va al 111 y al 190 con la clave H y la subclave del diseño de registro de la AEAT (H01 agrícola).
/// </summary>
public sealed class ReagpFiscalEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private static readonly XNamespace Lr = "https://www2.agenciatributaria.gob.es/static_files/common/internet/dep/aplicaciones/es/aeat/ssii/fact/ws/SuministroLR.xsd";
    private static readonly XNamespace Si = "https://www2.agenciatributaria.gob.es/static_files/common/internet/dep/aplicaciones/es/aeat/ssii/fact/ws/SuministroInformacion.xsd";

    private readonly FabricaApiPruebas _fabrica;

    public ReagpFiscalEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record FiscalResp(Guid Id, Guid? ProveedorId);
    private sealed record ProveedorResp(Guid Id, string? ClaveRetencion, decimal PorcentajeIrpfDefecto);
    private sealed record GastoResp(Guid Id, string? NumeroFacturaProveedor, string? DocumentoExpedido, decimal CuotaIva, decimal RetencionIrpf, string? ClaveRetencion);
    private sealed record Modelo303Resp(decimal IvaDeducibleBase, decimal IvaDeducibleCuota, decimal ComprasReagpBase, decimal CompensacionesReagp,
        decimal TotalADeducir, decimal Resultado);
    private sealed record ResumenResp(Modelo303Resp Modelo303);
    private sealed record Modelo390Resp(decimal IvaDeducibleCuota, decimal ComprasReagpBase, decimal CompensacionesReagp, decimal TotalADeducir, decimal Resultado);
    private sealed record DeclaracionResp(Modelo390Resp Modelo390);
    private sealed record AsientoResp(string Documento, string? TipoDocumento, string? Nif, decimal Base, decimal Cuota, decimal? Porcentaje, decimal Compensacion);
    private sealed record LibroResp(List<AsientoResp> Asientos, decimal TotalCuota, decimal TotalCompensacion);
    private sealed record PerceptorResp(string Clave, string Subclave, string? Nif, decimal BasePercepciones, decimal Retenciones);
    private sealed record Modelo111Resp(int NumeroPerceptores, decimal BasePercepciones, decimal Retenciones);
    private sealed record Modelo190Resp(List<PerceptorResp> Perceptores);
    private sealed record ClaveResp(string Codigo, string Clave, string Subclave, int Modelo, string Nombre);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        r.StatusCode.Should().Be(esperado, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    /// <summary>
    /// Empresa con una compra de 1.000 € a un agricultor del REAGP al 12 % con retención del 2 % (recibo RC) y una factura
    /// de 400 € + IVA 21 % de un proveedor corriente, las dos en febrero de 2026.
    /// </summary>
    private async Task<(HttpClient Cliente, string NifAgricultor, GastoResp Recibo)> EscenarioAsync()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var nifAgricultor = Ayudas.GenerarNif();
        var agricultor = await LeerAsync<IdResp>(await c.PostAsJsonAsync("/agricultores", new
        {
            Nombre = "Joaquín Pérez Lloret", NifFiscal = nifAgricultor, PorcentajeIrpfDefecto = 2m,
            Calle = "Camí de la Mar, 4", CodigoPostal = "46470", Poblacion = "Catarroja", Provincia = "Valencia",
        }), HttpStatusCode.Created);
        var vinculado = await LeerAsync<FiscalResp>(await c.PostAsync(new Uri($"/agricultores/{agricultor.Id}/proveedor", UriKind.Relative), content: null));

        var ficha = (await c.GetFromJsonAsync<ProveedorResp>($"/proveedores/{vinculado.ProveedorId}"))!;
        ficha.ClaveRetencion.Should().Be("H01", "con retención y sin clave, el agricultor se declara como actividad agrícola o ganadera");

        var recibo = await LeerAsync<GastoResp>(await c.PostAsJsonAsync("/gastos", new
        {
            Concepto = "Naranja navelina", BaseImponible = 1000m, ProveedorId = vinculado.ProveedorId, Fecha = "2026-02-10",
        }), HttpStatusCode.Created);
        recibo.DocumentoExpedido.Should().Be("ReciboCompensacion");
        recibo.CuotaIva.Should().Be(120m);
        recibo.RetencionIrpf.Should().Be(20m);
        recibo.ClaveRetencion.Should().Be("H01");

        var proveedor = await LeerAsync<IdResp>(await c.PostAsJsonAsync("/proveedores", new { Nombre = "Envases del Turia SL", NifFiscal = Ayudas.GenerarNif() }),
            HttpStatusCode.Created);
        await LeerAsync<GastoResp>(await c.PostAsJsonAsync("/gastos", new
        {
            Concepto = "Cajas de cartón", BaseImponible = 400m, CodigoIva = "IVA21", ProveedorId = proveedor.Id, Fecha = "2026-02-12",
            NumeroFacturaProveedor = "F-77",
        }), HttpStatusCode.Created);
        return (c, nifAgricultor, recibo);
    }

    [Fact]
    public async Task La_compensacion_va_a_la_casilla_42_del_303_y_a_las_60_y_61_del_390()
    {
        var (c, _, _) = await EscenarioAsync();

        var m303 = (await c.GetFromJsonAsync<ResumenResp>("/informes/resumen-trimestral?anio=2026&trimestre=1"))!.Modelo303;
        m303.IvaDeducibleBase.Should().Be(400m);
        m303.IvaDeducibleCuota.Should().Be(84m);
        m303.ComprasReagpBase.Should().Be(1000m);
        m303.CompensacionesReagp.Should().Be(120m);
        m303.TotalADeducir.Should().Be(204m);
        m303.Resultado.Should().Be(-204m);

        var m390 = (await c.GetFromJsonAsync<DeclaracionResp>("/informes/declaracion-anual?anio=2026"))!.Modelo390;
        m390.IvaDeducibleCuota.Should().Be(84m);
        m390.ComprasReagpBase.Should().Be(1000m);
        m390.CompensacionesReagp.Should().Be(120m);
        m390.TotalADeducir.Should().Be(204m);

        var csv303 = await (await c.GetAsync("/informes/modelo-303/csv?anio=2026&trimestre=1")).Content.ReadAsStringAsync();
        csv303.Should().Contain("Compensaciones régimen especial A.G. y P. (casilla 42);120,00");
        var csv390 = await (await c.GetAsync("/informes/modelo-390/csv?anio=2026")).Content.ReadAsStringAsync();
        csv390.Should().Contain("Compras que originan compensaciones REAGP (casilla 60);1.000,00").And.Contain("Compensaciones REAGP (casilla 61);120,00");
    }

    [Fact]
    public async Task El_libro_de_recibidas_lleva_el_recibo_con_su_compensacion_aparte_del_iva()
    {
        var (c, nif, recibo) = await EscenarioAsync();

        var libro = (await c.GetFromJsonAsync<LibroResp>("/informes/libro-iva?tipo=Soportado&desde=2026-01-01&hasta=2026-12-31"))!;

        libro.Asientos.Single(a => a.Documento == recibo.NumeroFacturaProveedor).Should().Match<AsientoResp>(a =>
            a.TipoDocumento == "Recibo REAGP" && a.Nif == nif && a.Base == 1000m && a.Cuota == 0m && a.Porcentaje == 12m && a.Compensacion == 120m);
        libro.Asientos.Single(a => a.Documento == "F-77").Should().Match<AsientoResp>(a => a.TipoDocumento == "Factura" && a.Cuota == 84m && a.Compensacion == 0m);
        libro.TotalCuota.Should().Be(84m);
        libro.TotalCompensacion.Should().Be(120m);

        var csv = await (await c.GetAsync("/informes/libro-iva/csv?tipo=Soportado&desde=2026-01-01&hasta=2026-12-31")).Content.ReadAsStringAsync();
        csv.Should().Contain($"{recibo.NumeroFacturaProveedor};Recibo REAGP;;Joaquín Pérez Lloret;{nif};;1.000,00;12;0,00;0,00;0,00;120,00");
    }

    [Fact]
    public async Task El_sii_de_recibidas_declara_el_recibo_como_F6_con_clave_02_expedido_por_la_empresa()
    {
        var (c, nif, recibo) = await EscenarioAsync();

        var r = await c.GetAsync("/informes/sii?tipo=Recibidas&ejercicio=2026&periodo=2");
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var xml = XDocument.Parse(await r.Content.ReadAsStringAsync());
        var titular = xml.Descendants(Si + "Titular").Single().Element(Si + "NIF")!.Value;

        var registro = xml.Descendants(Lr + "RegistroLRFacturasRecibidas")
            .Single(x => x.Descendants(Lr + "NumSerieFacturaEmisor").Single().Value == recibo.NumeroFacturaProveedor);
        registro.Descendants(Lr + "IDEmisorFactura").Single().Element(Lr + "NIF")!.Value.Should().Be(titular);
        var f = registro.Element(Lr + "FacturaRecibida")!;
        f.Element(Lr + "TipoFactura")!.Value.Should().Be("F6");
        f.Element(Lr + "ClaveRegimenEspecialOTrascendencia")!.Value.Should().Be("02");
        f.Element(Lr + "ImporteTotal")!.Value.Should().Be("1120.00");
        f.Element(Lr + "CuotaDeducible")!.Value.Should().Be("120.00");
        f.Descendants(Lr + "PorcentCompensacionREAGYP").Single().Value.Should().Be("12");
        f.Descendants(Lr + "ImporteCompensacionREAGYP").Single().Value.Should().Be("120.00");
        f.Descendants(Lr + "TipoImpositivo").Should().BeEmpty();
        f.Element(Lr + "Contraparte")!.Element(Lr + "NIF")!.Value.Should().Be(nif);

        var factura = xml.Descendants(Lr + "RegistroLRFacturasRecibidas")
            .Single(x => x.Descendants(Lr + "NumSerieFacturaEmisor").Single().Value == "F-77");
        factura.Descendants(Lr + "TipoFactura").Single().Value.Should().Be("F1");
    }

    [Fact]
    public async Task La_retencion_del_agricultor_va_al_111_y_al_190_con_la_clave_H01()
    {
        var (c, nif, _) = await EscenarioAsync();

        var m111 = (await c.GetFromJsonAsync<Modelo111Resp>("/informes/modelo-111?anio=2026&trimestre=1"))!;
        m111.NumeroPerceptores.Should().Be(1);
        m111.BasePercepciones.Should().Be(1000m, "la retención se calcula sobre el precio, sin la compensación");
        m111.Retenciones.Should().Be(20m);

        var m190 = (await c.GetFromJsonAsync<Modelo190Resp>("/informes/modelo-190?anio=2026"))!;
        m190.Perceptores.Should().ContainSingle().Which.Should().Match<PerceptorResp>(p =>
            p.Clave == "H" && p.Subclave == "01" && p.Nif == nif && p.BasePercepciones == 1000m && p.Retenciones == 20m);

        var fichero = await c.GetAsync("/informes/modelo-190/fichero?anio=2026");
        fichero.StatusCode.Should().Be(HttpStatusCode.OK);
        var registro = Encoding.Latin1.GetString(await fichero.Content.ReadAsByteArrayAsync()).Split("\r\n")[1];
        registro.Substring(77, 3).Should().Be("H01");
    }

    [Fact]
    public async Task El_catalogo_de_claves_usa_las_subclaves_H_de_la_AEAT()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var claves = (await c.GetFromJsonAsync<List<ClaveResp>>("/impuestos/claves-retencion"))!;

        claves.Where(k => k.Clave == "H").Select(k => (k.Codigo, k.Subclave)).Should().Equal(("H01", "01"), ("H02", "02"), ("H03", "03"), ("H04", "04"));
        claves.Single(k => k.Codigo == "H01").Nombre.Should().Contain("agrícola o ganadera");
        claves.Single(k => k.Codigo == "H02").Nombre.Should().Contain("porcino");
        claves.Single(k => k.Codigo == "H03").Nombre.Should().Contain("forestal");
        claves.Single(k => k.Codigo == "H04").Nombre.Should().Contain("estimación objetiva");
    }
}
