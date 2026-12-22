using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

public class TarifaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    private static Tarifa Nueva(FichaTarifa ficha) => Tarifa.Crear(Grupo, ficha, Reloj).Valor;

    private static string Fallo(FichaTarifa ficha) => Tarifa.Crear(Grupo, ficha, Reloj).Error.Codigo;

    [Fact]
    public void Crear_recorta_nombre_normaliza_codigo_y_queda_activa()
    {
        var t = Nueva(new FichaTarifa("  Mayorista  ", " may ", EsDefecto: true));

        (t.Nombre, t.Codigo, t.EsDefecto, t.Activa).Should().Be(("Mayorista", "MAY", true, true));
        (t.Divisa, t.PreciosConIva, t.PermiteCambiarPrecio, t.EmpresaId).Should().Be(("EUR", false, true, (Guid?)null));
    }

    [Fact]
    public void Rechaza_datos_que_no_valen()
    {
        Fallo(new FichaTarifa("  ")).Should().Be("tarifa.nombre_vacio");
        Fallo(new FichaTarifa(new string('x', 101))).Should().Be("tarifa.nombre_largo");
        Fallo(new FichaTarifa("T", new string('x', 21))).Should().Be("tarifa.codigo_largo");
        Fallo(new FichaTarifa("T", Descripcion: new string('x', 1001))).Should().Be("tarifa.descripcion_larga");
        Fallo(new FichaTarifa("T", Divisa: "euros")).Should().Be("tarifa.divisa_no_valida");
        Fallo(new FichaTarifa("T", FechaInicio: new DateOnly(2025, 6, 1), FechaFin: new DateOnly(2025, 5, 1))).Should().Be("tarifa.vigencia_invalida");
    }

    [Theory]
    [InlineData(2025, 3, 15, true)]
    [InlineData(2025, 2, 1, true)]
    [InlineData(2025, 11, 30, true)]
    [InlineData(2025, 1, 1, false)]
    [InlineData(2025, 12, 31, false)]
    public void EstaVigente_respeta_el_periodo(int anio, int mes, int dia, bool esperado)
    {
        var t = Nueva(new FichaTarifa("Temporada", FechaInicio: new DateOnly(2025, 2, 1), FechaFin: new DateOnly(2025, 11, 30)));

        t.EstaVigente(new DateOnly(anio, mes, dia)).Should().Be(esperado);
    }

    [Fact]
    public void De_baja_no_esta_vigente()
    {
        var t = Nueva(new FichaTarifa("T"));
        t.Actualizar(new FichaTarifa("T"), activa: false, Reloj).EsCorrecto.Should().BeTrue();

        t.EstaVigente(new DateOnly(2025, 6, 1)).Should().BeFalse();
    }

    [Fact]
    public void La_de_una_empresa_solo_la_usa_ella()
    {
        var empresa = Guid.NewGuid();
        var suya = Nueva(new FichaTarifa("T", EmpresaId: empresa));

        suya.LaUsa(empresa).Should().BeTrue();
        suya.LaUsa(Guid.NewGuid()).Should().BeFalse();
        Nueva(new FichaTarifa("G")).LaUsa(empresa).Should().BeTrue();
        Nueva(new FichaTarifa("V", EmpresaId: Guid.Empty)).EmpresaId.Should().BeNull();
    }

    [Fact]
    public void Si_un_dato_no_vale_no_cambia_nada()
    {
        var t = Nueva(new FichaTarifa("T", "T1"));

        t.Actualizar(new FichaTarifa("Otra", Divisa: "?"), activa: false, Reloj).EsFallo.Should().BeTrue();
        (t.Nombre, t.Codigo, t.Activa).Should().Be(("T", "T1", true));
    }

    [Fact]
    public void Los_precios_especiales_son_de_un_cliente_o_de_un_tipo()
    {
        var cliente = Guid.NewGuid();
        var empresa = Guid.NewGuid();
        var t = Tarifa.Especial(Grupo, DuenoPrecios.Cliente(cliente), empresa, new FichaPreciosEspeciales(Notas: " Acuerdo anual ", Divisa: "usd", SumaDescuentos: false), Reloj).Valor;
        (t.ClienteId, t.TipoClienteId, t.EmpresaId, t.EsEspecial, t.EsDefecto, t.Descripcion, t.Divisa, t.SumaDescuentos).Should().Be(((Guid?)cliente, (Guid?)null, (Guid?)empresa, true, false, "Acuerdo anual", "USD", false));
        t.LaUsa(Guid.NewGuid()).Should().BeFalse();

        foreach (var malo in new[] { default(DuenoPrecios), DuenoPrecios.Cliente(Guid.Empty), new DuenoPrecios(cliente, Guid.NewGuid()) })
        {
            Tarifa.Especial(Grupo, malo, null, new FichaPreciosEspeciales(), Reloj).Error.Codigo.Should().Be("precios_especiales.sin_dueno");
        }
    }

    [Fact]
    public void Las_fechas_de_los_precios_especiales_se_comprueban_y_una_tarifa_no_se_cambia_como_si_lo_fuera()
    {
        var t = Tarifa.Especial(Grupo, DuenoPrecios.Tipo(Guid.NewGuid()), null, new FichaPreciosEspeciales(), Reloj).Valor;
        t.ActualizarEspecial(new FichaPreciosEspeciales(new DateOnly(2026, 6, 1), new DateOnly(2026, 5, 1), SumaDescuentos: false), Reloj).Error.Codigo.Should().Be("tarifa.vigencia_invalida");
        t.SumaDescuentos.Should().BeTrue("si un dato no vale no cambia nada");

        Nueva(new FichaTarifa("PVP")).ActualizarEspecial(new FichaPreciosEspeciales(), Reloj).Error.Codigo.Should().Be("precios_especiales.es_tarifa");
    }
}
