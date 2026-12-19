using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Gastos.Tests;

/// <summary>
/// El gasto guarda la identificación de la factura del proveedor (su nº y el NIF del emisor) y la clave
/// de retención con la que se declara el IRPF retenido (111/190 o 115).
/// </summary>
public sealed class GastoFacturaProveedorTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly IReloj Reloj = new RelojFijo();

    private static Gasto Nuevo(decimal irpf = 0m) =>
        Gasto.Registrar(Empresa, null, "Prov SL", "Concepto", new DateOnly(2026, 6, 1), 100m, "IVA21", irpf, Reloj).Valor;

    [Fact]
    public void Guarda_el_numero_y_el_nif_normalizado()
    {
        var g = Nuevo();

        g.EstablecerFacturaProveedor("  FV-2026/0457 ", " b-98.765 432 ").EsCorrecto.Should().BeTrue();

        g.NumeroFacturaProveedor.Should().Be("FV-2026/0457");
        g.ProveedorNif.Should().Be("B98765432");
    }

    [Fact]
    public void Vacios_quedan_a_null()
    {
        var g = Nuevo();
        g.EstablecerFacturaProveedor("X", "B98765432");

        g.EstablecerFacturaProveedor("  ", " - ").EsCorrecto.Should().BeTrue();

        g.NumeroFacturaProveedor.Should().BeNull();
        g.ProveedorNif.Should().BeNull();
    }

    [Fact]
    public void Rechaza_un_numero_o_un_nif_demasiado_largos_sin_tocar_nada()
    {
        var g = Nuevo();
        g.EstablecerFacturaProveedor("A-1", "B98765432");

        var largoNumero = g.EstablecerFacturaProveedor(new string('9', Gasto.LongitudMaximaNumeroFactura + 1), "B11111111");
        var largoNif = g.EstablecerFacturaProveedor("A-2", new string('1', Gasto.LongitudMaximaNif + 1));

        largoNumero.Error.Codigo.Should().Be("gasto.numero_factura_largo");
        largoNif.Error.Codigo.Should().Be("gasto.nif_largo");
        g.NumeroFacturaProveedor.Should().Be("A-1");
        g.ProveedorNif.Should().Be("B98765432");
    }

    [Fact]
    public void Con_retencion_y_sin_clave_se_declara_como_G01()
    {
        var g = Nuevo(irpf: 15m);

        g.EstablecerClaveRetencion(null).EsCorrecto.Should().BeTrue();

        g.ClaveRetencion.Should().Be("G01");
    }

    [Fact]
    public void Con_retencion_guarda_la_clave_indicada_en_mayusculas()
    {
        var g = Nuevo(irpf: 19m);

        g.EstablecerClaveRetencion(" arr ").EsCorrecto.Should().BeTrue();

        g.ClaveRetencion.Should().Be("ARR");
    }

    [Fact]
    public void Sin_retencion_no_hay_clave()
    {
        var g = Nuevo();

        g.EstablecerClaveRetencion("H02").EsCorrecto.Should().BeTrue();

        g.ClaveRetencion.Should().BeNull();
    }

    [Fact]
    public void Una_clave_que_no_existe_se_rechaza()
    {
        var g = Nuevo(irpf: 15m);
        g.EstablecerClaveRetencion("G02");

        var r = g.EstablecerClaveRetencion("Z99");

        r.Error.Codigo.Should().Be("retencion.clave_invalida");
        g.ClaveRetencion.Should().Be("G02");
    }

    [Fact]
    public void La_referencia_contable_lleva_el_numero_de_la_factura_si_lo_hay()
    {
        GastoDto.Referencia("FV-12", "Compra a Suministros SL").Should().Be("Fra. FV-12 · Compra a Suministros SL");
        GastoDto.Referencia(null, "Compra a Suministros SL").Should().Be("Compra a Suministros SL");
        GastoDto.Referencia("  ", "Luz").Should().Be("Luz");
    }
}
