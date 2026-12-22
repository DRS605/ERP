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
}
