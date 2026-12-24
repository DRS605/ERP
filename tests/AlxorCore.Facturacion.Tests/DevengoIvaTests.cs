using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>Cuándo se devenga el IVA de una factura (art. 75 de la Ley 37/1992) y hasta cuándo se declara sin tener que rectificar.</summary>
public class DevengoIvaTests
{
    private static DateOnly F(string fecha) => DateOnly.ParseExact(fecha, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static Factura Emitir(string emision, string operacion, bool intracomunitaria = false) => Factura.Emitir(
        Guid.NewGuid(), new NumeroFactura("FA", 2026, 1), F(emision), F(operacion), new ClienteFacturado(Guid.NewGuid(), "Cliente", "B12345674", "", "", "", "", "ES"),
        [new NuevaLinea("Aceite", 1m, 100m, "IVA21", 21m)], 0m, new RelojSistema(), entregaIntracomunitaria: intracomunitaria).Valor;

    [Fact]
    public void Se_devenga_al_entregar_aunque_se_facture_despues()
    {
        var factura = Emitir("2026-04-03", "2026-03-31");

        factura.FechaDevengo.Should().Be(F("2026-03-31"));
    }

    [Theory]
    [InlineData("2026-03-20", "2026-03-31", "2026-03-31")] // Facturada antes del día 15 del mes siguiente: el día de la factura.
    [InlineData("2026-03-20", "2026-04-14", "2026-04-14")]
    [InlineData("2026-03-20", "2026-04-15", "2026-04-15")]
    [InlineData("2026-03-20", "2026-05-02", "2026-04-15")] // Después: el día 15.
    [InlineData("2026-12-31", "2027-01-31", "2027-01-15")]
    public void Una_entrega_a_otro_pais_de_la_union_se_devenga_con_la_factura_o_el_15_del_mes_siguiente(string envio, string emision, string devengo) =>
        Emitir(emision, envio, intracomunitaria: true).FechaDevengo.Should().Be(F(devengo));

    [Theory]
    [InlineData("2026-01-01", "2026-04-20")]
    [InlineData("2026-03-31", "2026-04-20")]
    [InlineData("2026-05-10", "2026-07-20")]
    [InlineData("2026-09-30", "2026-10-20")]
    [InlineData("2026-12-31", "2027-01-30")]
    public void El_plazo_acaba_el_20_del_mes_siguiente_al_trimestre_y_el_del_cuarto_el_30_de_enero(string devengo, string fin) =>
        DevengoIva.FinDePlazo(F(devengo)).Should().Be(F(fin));

    [Fact]
    public void Avisa_solo_si_el_trimestre_ya_se_ha_tenido_que_declarar_y_hay_cuota()
    {
        DevengoIva.AvisoFueraDePlazo(F("2026-03-31"), 21m, 0m, F("2026-04-20")).Should().BeNull("aún es plazo");
        DevengoIva.AvisoFueraDePlazo(F("2026-03-31"), 0m, 0m, F("2026-05-02")).Should().BeNull("no lleva cuota");

        DevengoIva.AvisoFueraDePlazo(F("2026-03-31"), 21m, 0m, F("2026-04-21")).Should()
            .Be("El IVA de esta factura corresponde al 1T de 2026, cuyo plazo de declaración ya ha terminado. Si ese 303 está presentado, se debe rectificar.");
        DevengoIva.AvisoFueraDePlazo(F("2026-12-31"), 0m, 7m, F("2027-02-01")).Should()
            .Be("El IGIC de esta factura corresponde al 4T de 2026, cuyo plazo de declaración ya ha terminado. Si ese 420 está presentado, se debe rectificar.");
    }
}
