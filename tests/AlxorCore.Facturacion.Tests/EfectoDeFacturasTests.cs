using AlxorCore.Facturacion.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>Lo que pone cada factura en las ventas y en los impuestos cuando hay rectificativas de por medio.</summary>
public class EfectoDeFacturasTests
{
    private static readonly Guid Cliente = Guid.NewGuid();
    private static readonly DateOnly Marzo = new(2026, 3, 10);
    private static readonly DateOnly Mayo = new(2026, 5, 4);

    private static FacturaResumen Factura(DateOnly fecha, decimal baseImp, string estado = "Emitida") =>
        new(Guid.NewGuid(), "FA2026/0001", fecha, fecha, "Bar La Plaza", "B12345674", baseImp, baseImp * 0.21m, 0m, baseImp * 1.21m, estado, "Ordinaria", Cliente) { ImporteComision = baseImp * 0.05m };

    private static FacturaResumen Sustituye(FacturaResumen original, DateOnly fecha, decimal baseImp) =>
        Factura(fecha, baseImp) with { Tipo = "Rectificativa", RectificaFacturaId = original.Id, SustituyeA = original.Id };

    [Fact]
    public void Una_venta_corregida_se_queda_en_su_mes_y_la_diferencia_va_en_el_de_la_correccion()
    {
        var original = Factura(Marzo, 1000m, "Rectificada");
        var efecto = EfectoDeFacturas.Calcular([original, Sustituye(original, Mayo, 700m)]);

        efecto.Select(f => (f.FechaEmision, f.BaseImponible, f.CuotaIva, f.Total, f.ImporteComision)).Should().Equal((Marzo, 1000m, 210m, 1210m, 50m), (Mayo, -300m, -63m, -363m, -15m));
    }

    [Fact]
    public void Si_se_corrige_otra_vez_solo_cuenta_lo_que_cambia_respecto_a_la_ultima()
    {
        var original = Factura(Marzo, 1000m, "Rectificada");
        var primera = Sustituye(original, Mayo, 700m) with { Estado = "Rectificada" };
        var segunda = Sustituye(primera, Mayo.AddMonths(1), 750m);

        EfectoDeFacturas.Calcular([segunda, original, primera]).Select(f => f.BaseImponible).Should().Equal(50m, 1000m, -300m);
    }

    [Fact]
    public void Si_era_de_otro_cliente_se_le_quita_a_uno_y_se_le_pone_al_otro()
    {
        var original = Factura(Marzo, 1000m, "Rectificada");
        var efecto = EfectoDeFacturas.Calcular([original, Sustituye(original, Mayo, 1000m) with { ClienteNif = "B87654321", ClienteNombre = "Bar La Fuente" }]);

        efecto.Select(f => (f.ClienteNombre, f.ClienteNif, f.BaseImponible)).Should().Equal(
            ("Bar La Plaza", "B12345674", 1000m), ("Bar La Plaza", "B12345674", -1000m), ("Bar La Fuente", "B87654321", 1000m));
    }

    [Fact]
    public void Las_anuladas_no_cuentan_y_una_por_diferencias_cuenta_entera()
    {
        var original = Factura(Marzo, 1000m);
        var porDiferencias = Factura(Mayo, -100m) with { Tipo = "Rectificativa", RectificaFacturaId = original.Id };

        EfectoDeFacturas.Calcular([original, Factura(Marzo, 50m, "Anulada"), porDiferencias]).Select(f => f.BaseImponible).Should().Equal(1000m, -100m);
    }
}
