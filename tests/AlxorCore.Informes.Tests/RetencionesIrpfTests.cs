using System.Text;
using AlxorCore.Gastos.Aplicacion;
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

public class RetencionesIrpfTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid ProvA = Guid.NewGuid();
    private static readonly Guid ProvB = Guid.NewGuid();

    private static GastoDto Gasto(Guid? proveedorId, DateOnly fecha, decimal baseImp, decimal retencion, string estado = "Registrado", string? texto = null) =>
        new(Guid.NewGuid(), proveedorId, texto, "Servicios profesionales", fecha, baseImp, "IVA21", 21m, baseImp * 0.21m, 15m, retencion, baseImp, estado);

    private static ProveedorDto Prov(Guid id, string nombre, string? nif, string provincia = "Madrid") =>
        new(id, nombre, null, nif, null, "C/ Mayor 1", "28001", "Madrid", provincia, "ES", 15m, true, default, null, null, null, null, null);

    private sealed class FakeGastos(IReadOnlyList<GastoDto> lista) : IConsultaGastos
    {
        public Task<GastoDto?> ObtenerAsync(Guid gastoId, CancellationToken ct = default) => Task.FromResult<GastoDto?>(null);
        public Task<IReadOnlyList<GastoDto>> ListarAsync(Guid empresaId, CancellationToken ct = default) => Task.FromResult(lista);
        public Task<PaginaResultado<GastoDto>> BuscarAsync(Guid e, FiltroGastos f, Paginacion p, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<TotalCentroGasto>> TotalesPorCentroAsync(Guid e, DateOnly? d, DateOnly? h, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TotalCentroGasto>>([]);
    }

    private sealed class FakeProveedores(IReadOnlyList<ProveedorDto> lista) : IConsultaProveedores
    {
        public Task<ProveedorDto?> ObtenerAsync(Guid proveedorId, CancellationToken ct = default) => Task.FromResult<ProveedorDto?>(null);
        public Task<IReadOnlyList<ProveedorDto>> ListarAsync(Guid empresaId, bool incluirInactivos = false, IReadOnlyCollection<Guid>? act = null, CancellationToken ct = default) => Task.FromResult(lista);
        public Task<PaginaResultado<ProveedorDto>> BuscarAsync(Guid e, FiltroTerceros f, Paginacion p, CancellationToken ct = default) => throw new NotImplementedException();
    }

    private sealed class FakeEmpresas(EmpresaDto? empresa) : IConsultaEmpresas
    {
        public Task<EmpresaDto?> ObtenerAsync(Guid empresaId, CancellationToken ct = default) => Task.FromResult(empresa);
    }

    private static GenerarRetencionesIrpf Caso(IReadOnlyList<GastoDto> gastos, IReadOnlyList<ProveedorDto> proveedores, EmpresaDto? empresa = null) =>
        new(new FakeGastos(gastos), new FakeProveedores(proveedores), new FakeEmpresas(empresa));

    private static EmpresaDto EmpresaDeclarante() =>
        new(Empresa, "B12345674", "Mi Empresa SL", default(RegimenIva), "EUR", "ES", null, null, MetodoValoracion.Estandar, ControlRiesgo.Aviso, "", "", "", "", null, null, null, null, null, null);

    [Fact]
    public async Task El_111_suma_las_retenciones_del_trimestre_y_cuenta_perceptores()
    {
        var caso = Caso(
            [
                Gasto(ProvA, new DateOnly(2026, 2, 10), 1000m, 150m),
                Gasto(ProvB, new DateOnly(2026, 3, 5), 500m, 75m),
                Gasto(ProvA, new DateOnly(2026, 5, 1), 800m, 120m),   // T2, no cuenta en T1
                Gasto(ProvA, new DateOnly(2026, 2, 20), 200m, 0m),    // sin retención, no cuenta
            ],
            [Prov(ProvA, "Ana Profesional", "11111111H"), Prov(ProvB, "Bea Consultora", "22222222J")]);

        var m = await caso.Modelo111Async(Empresa, 2026, 1);

        m.NumeroPerceptores.Should().Be(2);
        m.BasePercepciones.Should().Be(1500m);
        m.Retenciones.Should().Be(225m);
        m.TotalAIngresar.Should().Be(225m);
    }

    [Fact]
    public async Task El_190_agrupa_por_perceptor_y_separa_los_que_no_tienen_nif()
    {
        var caso = Caso(
            [
                Gasto(ProvA, new DateOnly(2026, 2, 10), 1000m, 150m),
                Gasto(ProvA, new DateOnly(2026, 9, 1), 1000m, 150m),   // mismo perceptor, se agrega
                Gasto(null, new DateOnly(2026, 4, 4), 300m, 45m, texto: "Fontanero suelto"), // sin ficha → sin NIF
            ],
            [Prov(ProvA, "Ana Profesional", "11111111H")]);

        var m = await caso.Modelo190Async(Empresa, 2026);

        m.Perceptores.Should().ContainSingle();
        var ana = m.Perceptores[0];
        ana.Nif.Should().Be("11111111H");
        ana.BasePercepciones.Should().Be(2000m);
        ana.Retenciones.Should().Be(300m);
        ana.Clave.Should().Be("G");

        m.PerceptoresSinNif.Should().ContainSingle();
        m.PerceptoresSinNif[0].Nombre.Should().Be("Fontanero suelto");

        m.TotalRetenciones.Should().Be(345m); // incluye el que no tiene NIF en el total informativo
    }

    [Fact]
    public async Task El_fichero_190_respeta_el_diseno_de_registro_de_la_aeat()
    {
        var caso = Caso(
            [Gasto(ProvA, new DateOnly(2026, 2, 10), 1000m, 150m)],
            [Prov(ProvA, "Ánibal Núñez", "11111111H")],
            EmpresaDeclarante());

        var bytes = await caso.FicheroModelo190Async(Empresa, 2026);
        bytes.Should().NotBeNull();

        var texto = Encoding.Latin1.GetString(bytes!);
        var lineas = texto.Split("\r\n");
        lineas.Should().HaveCount(2); // 1 declarante + 1 perceptor
        lineas[0].Length.Should().Be(500);
        lineas[1].Length.Should().Be(500);

        // Cabecera (tipo 1).
        lineas[0][..8].Should().Be("11902026"); // tipo 1 + modelo 190 + ejercicio
        lineas[0].Substring(8, 9).Should().Be("B12345674"); // NIF declarante 9-17
        lineas[0][57].Should().Be('T'); // tipo de soporte (pos 58)
        lineas[0].Substring(107, 13).Should().Be("1902026000001"); // nº de justificante 108-120
        lineas[0].Substring(122, 13).Should().Be("0000000000000"); // sin declaración sustituida 123-135
        lineas[0].Substring(135, 9).Should().Be("000000001");      // nº de percepciones 136-144
        lineas[0].Substring(144, 16).Should().Be(" 000000000100000"); // percepciones con signo 145-160
        lineas[0].Substring(160, 15).Should().Be("000000000015000");  // retenciones sin signo 161-175
        lineas[0].Substring(175).Trim().Should().BeEmpty();

        // Perceptor (tipo 2).
        var p = lineas[1];
        p[..8].Should().Be("21902026");
        p.Substring(17, 9).Should().Be("11111111H");   // NIF perceptor 18-26
        p.Substring(35, 40).Trim().Should().Be("ANIBAL NUÑEZ"); // nombre 36-75, mayúsculas sin acentos (la Ñ se conserva)
        p.Substring(75, 2).Should().Be("28");          // provincia Madrid → 28
        p[77].Should().Be('G');                         // clave (pos 78)
        p.Substring(78, 2).Should().Be("01");          // subclave 79-80
        p.Substring(81, 13).Should().Be("0000000100000"); // percepción íntegra 82-94: 1000,00 → 100000
        p.Substring(94, 13).Should().Be("0000000015000"); // retenciones 95-107: 150,00 → 15000
        p.Substring(107, 14).Should().Be(" 0000000000000"); // especie con signo 108-121
        p.Substring(121, 26).Should().Be(new string('0', 26)); // ingresos a cuenta 122-147
        p.Substring(147, 5).Should().Be("00000");          // ejercicio de devengo 148-151 y Ceuta/Melilla 152
    }

    private static GastoDto GastoClave(Guid? proveedorId, DateOnly fecha, decimal baseImp, decimal porcentaje, string? clave,
        string? texto = null, string? nif = null) =>
        new(Guid.NewGuid(), proveedorId, texto, "Servicio", fecha, baseImp, "IVA21", 21m, baseImp * 0.21m, porcentaje,
            Math.Round(baseImp * porcentaje / 100m, 2), baseImp, "Registrado", ProveedorNif: nif, ClaveRetencion: clave);

    [Fact]
    public async Task El_alquiler_va_al_115_y_no_al_111_ni_al_190()
    {
        var caso = Caso(
            [
                GastoClave(ProvA, new DateOnly(2026, 2, 1), 1000m, 19m, "ARR"),   // alquiler del local
                GastoClave(ProvB, new DateOnly(2026, 2, 10), 500m, 15m, "G01"),   // abogado
            ],
            [Prov(ProvA, "Inmuebles Centro SL", "B11111111"), Prov(ProvB, "Bea Abogada", "22222222J")]);

        var m115 = await caso.Modelo115Async(Empresa, 2026, 1);
        var m111 = await caso.Modelo111Async(Empresa, 2026, 1);
        var m190 = await caso.Modelo190Async(Empresa, 2026);

        m115.NumeroPerceptores.Should().Be(1);
        m115.BaseRetenciones.Should().Be(1000m);
        m115.Retenciones.Should().Be(190m);
        m115.TotalAIngresar.Should().Be(190m);
        m115.Perceptores.Should().ContainSingle(p => p.Nombre == "Inmuebles Centro SL" && p.Clave == "ARR");

        m111.NumeroPerceptores.Should().Be(1);
        m111.Retenciones.Should().Be(75m);
        m190.Perceptores.Should().ContainSingle(p => p.Nombre == "Bea Abogada");
        m190.TotalRetenciones.Should().Be(75m);
    }

    [Fact]
    public async Task Sin_clave_en_el_gasto_se_toma_la_de_la_ficha_del_proveedor()
    {
        var fichaArrendador = Prov(ProvA, "Inmuebles Centro SL", "B11111111") with { ClaveRetencion = "ARR" };
        var caso = Caso([GastoClave(ProvA, new DateOnly(2026, 2, 1), 1000m, 19m, null)], [fichaArrendador]);

        (await caso.Modelo115Async(Empresa, 2026, 1)).Retenciones.Should().Be(190m);
        (await caso.Modelo111Async(Empresa, 2026, 1)).Retenciones.Should().Be(0m);
    }

    [Fact]
    public async Task El_190_separa_las_claves_de_un_mismo_perceptor_y_cuenta_una_vez_en_el_111()
    {
        var caso = Caso(
            [
                GastoClave(ProvA, new DateOnly(2026, 2, 1), 1000m, 15m, "G01"),
                GastoClave(ProvA, new DateOnly(2026, 3, 1), 2000m, 2m, "H01"),
            ],
            [Prov(ProvA, "Agrícola Pérez", "11111111H")]);

        var m190 = await caso.Modelo190Async(Empresa, 2026);
        var m111 = await caso.Modelo111Async(Empresa, 2026, 1);

        m190.Perceptores.Should().HaveCount(2);
        m190.Perceptores.Should().Contain(p => p.Clave == "G" && p.Subclave == "01" && p.Retenciones == 150m);
        m190.Perceptores.Should().Contain(p => p.Clave == "H" && p.Subclave == "01" && p.Retenciones == 40m);
        m111.NumeroPerceptores.Should().Be(1);
        m111.Retenciones.Should().Be(190m);
    }

    [Fact]
    public async Task El_fichero_190_escribe_la_clave_y_subclave_de_cada_gasto()
    {
        var caso = Caso(
            [GastoClave(ProvA, new DateOnly(2026, 2, 1), 2000m, 2m, "H01")],
            [Prov(ProvA, "Agrícola Pérez", "11111111H")],
            EmpresaDeclarante());

        var texto = Encoding.Latin1.GetString((await caso.FicheroModelo190Async(Empresa, 2026))!);
        var p = texto.Split("\r\n")[1];

        p[77].Should().Be('H');
        p.Substring(78, 2).Should().Be("01", "H01: actividad agrícola o ganadera");
    }

    [Fact]
    public async Task Un_perceptor_de_texto_libre_usa_el_nif_guardado_en_el_gasto()
    {
        var caso = Caso(
            [
                GastoClave(null, new DateOnly(2026, 2, 1), 300m, 15m, null, texto: "Fontanero López", nif: "33333333P"),
                GastoClave(null, new DateOnly(2026, 5, 1), 200m, 15m, null, texto: "Fontanero López", nif: "33333333P"),
            ],
            []);

        var m190 = await caso.Modelo190Async(Empresa, 2026);

        m190.PerceptoresSinNif.Should().BeEmpty();
        m190.Perceptores.Should().ContainSingle(p => p.Nif == "33333333P" && p.Retenciones == 75m && p.Clave == "G" && p.Subclave == "01");
    }

    [Fact]
    public void El_importe_negativo_lleva_el_signo_en_su_campo()
    {
        var r = new RegistroAeat(20).Importe(1, 2, 14, -1234.56m);
        var s = r.ToString();
        s[0].Should().Be('N');                       // signo
        s.Substring(1, 13).Should().Be("0000000123456"); // 1234,56 → 123456
    }

    [Fact]
    public void Provincia_desconocida_devuelve_99()
    {
        ProvinciasAeat.Codigo("Madrid").Should().Be("28");
        ProvinciasAeat.Codigo("Bizkaia").Should().Be("48");
        ProvinciasAeat.Codigo(null).Should().Be("99");
        ProvinciasAeat.Codigo("Ruritania").Should().Be("99");
    }
}
