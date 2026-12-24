using AlxorCore.Facturacion.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>
/// Contenido legal de la factura impresa (RD 1619/2012): domicilio del destinatario, fecha de la
/// operación, cuadro por tipo impositivo, descuentos y datos de la rectificativa.
/// </summary>
public class ContenidoLegalFacturaTests
{
    private static readonly DateOnly Fecha = new(2026, 3, 10);

    private static LineaFacturaDto Linea(decimal baseImponible, decimal porcentajeIva, decimal descuento = 0m, decimal porcentajeRe = 0m) =>
        new("Artículo", 1m, baseImponible, descuento, $"IVA{porcentajeIva}", porcentajeIva, baseImponible,
            Math.Round(baseImponible * porcentajeIva / 100m, 2), 0m, 0m, porcentajeRe, Math.Round(baseImponible * porcentajeRe / 100m, 2));

    private static FacturaDto Factura(
        string tipo = "Ordinaria", string estado = "Emitida", DateOnly? operacion = null,
        string calle = "Calle Mayor 1", string cp = "04001", string poblacion = "Almería", string provincia = "Almería", string pais = "ES",
        IReadOnlyList<LineaFacturaDto>? lineas = null, string? rectificaNumero = null, DateOnly? rectificaFecha = null, string? motivo = null) =>
        new(Guid.NewGuid(), "A-2026-1", Fecha, operacion ?? Fecha, Fecha.AddDays(30), Guid.NewGuid(), "Cliente SL", "B12345678",
            calle, cp, poblacion, provincia, pais, 100m, 21m, 0m, 0m, false, 0m, 121m, estado, tipo,
            null, null, null, tipo == "Rectificativa" ? Guid.NewGuid() : null, motivo, null,
            lineas ?? new[] { Linea(100m, 21m) },
            RectificaNumero: rectificaNumero, RectificaFecha: rectificaFecha);

    [Theory]
    [InlineData("Ordinaria", "Factura")]
    [InlineData("Rectificativa", "Factura rectificativa")]
    [InlineData("Simplificada", "Factura simplificada")]
    public void El_titulo_depende_del_tipo_de_factura(string tipo, string esperado) =>
        ContenidoLegalFactura.Titulo(Factura(tipo)).Should().Be(esperado);

    [Fact]
    public void El_domicilio_del_destinatario_sale_en_calle_y_localidad_con_provincia()
    {
        var f = Factura(calle: "Avda. del Mediterráneo 12", cp: "04700", poblacion: "El Ejido", provincia: "Almería");

        ContenidoLegalFactura.DomicilioDestinatario(f).Should().Equal("Avda. del Mediterráneo 12", "04700 El Ejido (Almería)");
    }

    [Fact]
    public void La_provincia_igual_a_la_poblacion_no_se_repite()
    {
        var f = Factura(cp: "04001", poblacion: "Almería", provincia: "almería");

        ContenidoLegalFactura.DomicilioDestinatario(f).Should().Equal("Calle Mayor 1", "04001 Almería");
    }

    [Fact]
    public void Un_destinatario_extranjero_lleva_el_pais()
    {
        var f = Factura(calle: "12 Rue de Rivoli", cp: "75001", poblacion: "Paris", provincia: "", pais: "fr");

        ContenidoLegalFactura.DomicilioDestinatario(f).Should().Equal("12 Rue de Rivoli", "75001 Paris", "Francia");
    }

    [Fact]
    public void Sin_domicilio_no_inventa_lineas()
    {
        var f = Factura(calle: "", cp: "", poblacion: "", provincia: "", pais: "ES");

        ContenidoLegalFactura.DomicilioDestinatario(f).Should().BeEmpty();
    }

    [Fact]
    public void La_fecha_de_operacion_solo_consta_si_difiere_de_la_de_expedicion()
    {
        ContenidoLegalFactura.FechaOperacionDistinta(Factura()).Should().BeFalse();
        ContenidoLegalFactura.FechaOperacionDistinta(Factura(operacion: Fecha.AddDays(-5))).Should().BeTrue();
    }

    [Fact]
    public void El_cuadro_desglosa_base_y_cuota_por_tipo_de_mayor_a_menor()
    {
        var f = Factura(lineas: new[] { Linea(100m, 10m), Linea(200m, 21m), Linea(50m, 10m), Linea(30m, 0m) });

        var cuadro = ContenidoLegalFactura.CuadroImpuestos(f);

        cuadro.Should().HaveCount(3);
        cuadro[0].Should().Be(new LineaCuadroImpuestos(21m, 200m, 42m, 0m, 0m));
        cuadro[1].Should().Be(new LineaCuadroImpuestos(10m, 150m, 15m, 0m, 0m));
        cuadro[2].Should().Be(new LineaCuadroImpuestos(0m, 30m, 0m, 0m, 0m));
    }

    [Fact]
    public void El_cuadro_separa_el_recargo_de_equivalencia_de_cada_tipo()
    {
        var f = Factura(lineas: new[] { Linea(100m, 21m, porcentajeRe: 5.2m), Linea(100m, 10m, porcentajeRe: 1.4m), Linea(100m, 21m, porcentajeRe: 5.2m) });

        var cuadro = ContenidoLegalFactura.CuadroImpuestos(f);

        cuadro.Should().Equal(
            new LineaCuadroImpuestos(21m, 200m, 42m, 5.2m, 10.4m),
            new LineaCuadroImpuestos(10m, 100m, 10m, 1.4m, 1.4m));
    }

    [Fact]
    public void Hay_descuentos_si_alguna_linea_los_lleva()
    {
        ContenidoLegalFactura.HayDescuentos(Factura()).Should().BeFalse();
        ContenidoLegalFactura.HayDescuentos(Factura(lineas: new[] { Linea(100m, 21m), Linea(90m, 21m, descuento: 10m) })).Should().BeTrue();
    }

    [Fact]
    public void La_rectificativa_identifica_la_factura_rectificada_con_numero_y_fecha()
    {
        var f = Factura("Rectificativa", rectificaNumero: "A-2026-7", rectificaFecha: new DateOnly(2026, 2, 3), motivo: "Precio mal aplicado");

        ContenidoLegalFactura.EsRectificativa(f).Should().BeTrue();
        ContenidoLegalFactura.FacturaRectificada(f).Should().Be("Rectifica a la factura A-2026-7 de 03/02/2026");
        ContenidoLegalFactura.ModalidadRectificacion(f).Should().Contain("sustitución");
    }

    [Fact]
    public void Una_factura_ordinaria_no_lleva_datos_de_rectificacion()
    {
        var f = Factura();

        ContenidoLegalFactura.FacturaRectificada(f).Should().BeNull();
        ContenidoLegalFactura.ModalidadRectificacion(f).Should().BeNull();
    }

    [Fact]
    public void La_anulada_se_reconoce_por_su_estado()
    {
        ContenidoLegalFactura.EsAnulada(Factura(estado: "Anulada")).Should().BeTrue();
        ContenidoLegalFactura.EsAnulada(Factura()).Should().BeFalse();
    }

    [Theory]
    [InlineData(21, "21%")]
    [InlineData(5.2, "5,2%")]
    [InlineData(1.75, "1,75%")]
    [InlineData(0, "0%")]
    public void El_porcentaje_usa_coma_decimal_y_sin_ceros_de_mas(decimal valor, string esperado) =>
        ContenidoLegalFactura.Porcentaje(valor).Should().Be(esperado);

    [Fact]
    public void El_cuadro_separa_el_igic_del_iva_y_la_factura_lo_llama_por_su_nombre()
    {
        static LineaFacturaDto Igic(decimal baseImponible, decimal porcentaje) =>
            Linea(baseImponible, porcentaje) with { CodigoIva = $"IGIC{porcentaje}" };

        var canaria = Factura(lineas: [Igic(100m, 7m), Igic(50m, 7m), Igic(10m, 3m)]);
        ContenidoLegalFactura.NombreImpuesto(canaria).Should().Be("IGIC");
        ContenidoLegalFactura.CuadroImpuestos(canaria).Select(c => (c.EsIgic, c.PorcentajeIva, c.Base, c.CuotaIva))
            .Should().Equal((true, 7m, 150m, 10.5m), (true, 3m, 10m, 0.3m));

        // Con los dos impuestos al mismo porcentaje no se mezclan sus bases.
        var mixta = Factura(lineas: [Linea(100m, 7m), Igic(100m, 7m)]);
        ContenidoLegalFactura.NombreImpuesto(mixta).Should().Be("Impuestos");
        ContenidoLegalFactura.CuadroImpuestos(mixta).Select(c => c.EsIgic).Should().Equal(false, true);
    }
}
