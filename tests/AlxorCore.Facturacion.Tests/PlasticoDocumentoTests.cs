using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>El impuesto sobre los envases de plástico en las líneas de una factura y lo que el documento dice de él.</summary>
public class PlasticoDocumentoTests
{
    private static readonly Guid Bandeja = Guid.NewGuid();
    private static readonly DateOnly Fecha = new(2026, 1, 15);

    private static PlasticoDeLinea Plastico(decimal kg, bool fabricado = true, RegimenPlastico regimen = RegimenPlastico.Sujeto, ClavePlastico clave = ClavePlastico.Envase) =>
        new(Bandeja, "Bandeja", clave, kg, kg, regimen, fabricado);

    private static NuevaLinea Linea(decimal cantidad, string iva = "IVA21", decimal porcentaje = 21m, decimal recargo = 0m, decimal descuento = 0m, params PlasticoDeLinea[] plastico) =>
        new("Bandeja", cantidad, 1m, iva, porcentaje, descuento, Bandeja, 0.4m, recargo, Plastico: plastico);

    private static string? Mencion(bool informar, params (decimal, IReadOnlyList<PlasticoDeLinea>?)[] lineas) =>
        PlasticoDocumento.Mencion(lineas, informar, (cuota, kilos) => $"el precio incluye {cuota} por {kilos}");

    [Fact]
    public void Una_linea_por_cada_iva_con_los_kilos_y_el_tipo()
    {
        var lineas = PlasticoDocumento.ConLineaDeImpuesto(
        [
            Linea(100m, plastico: Plastico(0.025m)), Linea(40m, descuento: 50m, plastico: Plastico(0.05m)), Linea(10m, "IVA10", 10m, 1.4m, plastico: Plastico(0.1m)),
            Linea(5m, plastico: Plastico(3m, fabricado: false)), new NuevaLinea("Portes", 1m, 10m, "IVA21", 21m),
        ]);

        lineas.Should().HaveCount(7);
        lineas.Skip(5).Should().AllSatisfy(l => l.ImpuestoPlastico.Should().BeTrue());
        lineas.Skip(5).Select(l => (l.Cantidad, l.PrecioUnitario, l.CodigoIva, l.PorcentajeRecargo, l.PorcentajeDescuento, l.ProductoId))
            .Should().Equal((4.5m, 0.45m, "IVA21", 0m, 0m, null), (1m, 0.45m, "IVA10", 1.4m, 0m, null)); // 2,5 + 2 kg: el descuento no rebaja el impuesto.
    }

    [Fact]
    public void Dentro_del_precio_es_coste_y_no_cambia_el_total()
    {
        var lineas = PlasticoDocumento.ConImpuestoIncluido([Linea(100m, plastico: Plastico(0.02m)), Linea(1m, plastico: Plastico(1m, fabricado: false))]);

        lineas.Select(l => (l.PrecioUnitario, l.CosteUnitario)).Should().Equal((1m, 0.409m), (1m, 0.4m));
    }

    [Fact]
    public void La_factura_sabe_si_el_impuesto_va_aparte_y_no_da_comision_por_el()
    {
        var cliente = new ClienteFacturado(Guid.NewGuid(), "Cliente SL", "B12345674", "Calle 1", "28001", "Madrid", "Madrid", "ES");
        var factura = Factura.Emitir(Guid.NewGuid(), new NumeroFactura("FA", 2026, 1), Fecha, Fecha, cliente,
            PlasticoDocumento.ConLineaDeImpuesto([Linea(100m, plastico: Plastico(0.1m))]), 0m, new RelojFijo()).Valor;

        (factura.ImpuestoPlasticoAparte, factura.BaseImponible, factura.CuotaIva).Should().Be((true, 104.5m, 21.95m));
        factura.EstablecerComercial(Guid.NewGuid(), "Ana");
        factura.FijarComisiones(_ => 10m);
        factura.Lineas.Select(l => l.PorcentajeComision).Should().Equal(10m, null);
        factura.Lineas[0].Plastico.Should().ContainSingle().Which.KgNoReciclado.Should().Be(0.1m);
    }

    [Fact]
    public void Dice_lo_repercutido_lo_exento_y_solo_si_lo_pide_lo_ya_pagado()
    {
        (decimal, IReadOnlyList<PlasticoDeLinea>?)[] lineas =
        [
            (1000m, [Plastico(0.02m)]), (10m, [Plastico(1.5m, regimen: RegimenPlastico.Sanitario)]), (100m, [Plastico(0.01m, fabricado: false)]),
            (3m, [Plastico(1m, regimen: RegimenPlastico.EnviadoFuera)]), (-5m, [Plastico(9m)]), (1m, null),
        ];

        Mencion(false, lineas).Should().Be("Impuesto especial sobre los envases de plástico no reutilizables (Ley 7/2022): el precio incluye 9,00 € por 20 kg; "
            + "3 kg de plástico no reciclado no sujetos (art. 73.b)); 15 kg de plástico no reciclado exentos (art. 75.a).1.º).");
        Mencion(true, lineas).Should().Contain("; 0,45 € ya satisfechos por 1 kg de plástico no reciclado; ");
        PlasticoDocumento.Mencion(lineas, false, null).Should().NotContain("20 kg", "ya va en su línea");
    }

    [Fact]
    public void Sin_nada_que_decir_no_hay_mencion()
    {
        Mencion(false, (10m, [Plastico(1m, fabricado: false)]), (1m, null)).Should().BeNull();
        PlasticoDocumento.Mencion([(10m, [Plastico(1m)])], true, null).Should().BeNull("el impuesto ya va en su línea");
    }

    [Fact]
    public void La_linea_del_impuesto_que_llega_de_una_factura_copiada_se_quita()
    {
        LineaComando mercancia = new(1m, "Bandeja", ProductoId: Bandeja), impuesto = new(4.5m, PlasticoDocumento.DescripcionLineaImpuesto, 0.45m, "IVA21");
        PlasticoEnVentas.SinImpuesto([mercancia, impuesto]).Should().Equal(mercancia);
        PlasticoEnVentas.SinImpuesto([mercancia]).Should().Equal(mercancia);
    }
}
