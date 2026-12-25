using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Gastos.Tests;

/// <summary>La factura de compra con líneas: varios impuestos, recargo, autoliquidación, parte no deducible, suplidos, divisa, vencimientos y corrección.</summary>
public sealed class FacturaCompraLineasTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Dia = new(2026, 6, 10);
    private static readonly ImpuestoDeLinea General = new("IVA21", 21m);
    private static readonly ImpuestoDeLinea Reducido = new("IVA10", 10m);

    private static DatosLineaGasto Linea(string descripcion, decimal cantidad, decimal precio, ImpuestoDeLinea? impuesto = null) => new(descripcion, cantidad, precio, impuesto ?? General);

    private static DatosFacturaCompra Datos(params DatosLineaGasto[] lineas) => new("Factura de prueba", Dia, lineas) { ProveedorTexto = "Prov SL" };

    private static Gasto Factura(params DatosLineaGasto[] lineas) => Factura(Datos(lineas));

    private static Gasto Factura(DatosFacturaCompra datos)
    {
        var r = Gasto.RegistrarFactura(Empresa, datos, Reloj);
        r.EsCorrecto.Should().BeTrue(r.EsFallo ? r.Error.Mensaje : null);
        return r.Valor;
    }

    private static void NoVale(DatosFacturaCompra datos, string codigo) => Gasto.RegistrarFactura(Empresa, datos, Reloj).Error.Codigo.Should().Be(codigo);

    [Fact]
    public void Cada_impuesto_suma_su_base_y_su_cuota()
    {
        var g = Factura(Linea("Tomate", 100m, 0.333m, Reducido), Linea("Pepino", 50m, 1m, Reducido) with { Descuento = 10m, Descuento2 = 5m }, Linea("Portes", 1m, 40m));

        g.Lineas.Select(l => l.Base).Should().Equal(33.30m, 42.75m, 40m);
        g.Desglose.Select(d => (d.CodigoIva, d.Base, d.Cuota, d.CuotaDeducible)).Should().Equal(("IVA21", 40m, 8.40m, 8.40m), ("IVA10", 76.05m, 7.61m, 7.61m));
        (g.BaseImponible, g.CuotaIva, g.NoDeducible, g.Total).Should().Be((116.05m, 16.01m, 0m, 132.06m));
        (g.CodigoIva, g.PorcentajeIva).Should().Be(("IVA10", 10m), "la cabecera lleva el de mayor base");
        g.Vencimientos.Should().ContainSingle().Which.Importe.Should().Be(132.06m);
    }

    [Fact]
    public void La_retencion_se_calcula_sobre_toda_la_base()
    {
        var g = Factura(Datos(Linea("Asesoría", 1m, 100m), Linea("Libros", 1m, 50m, new("IVA4", 4m))) with { PorcentajeIrpf = 15m });

        (g.RetencionIrpf, g.Total).Should().Be((22.5m, 150m + 23m - 22.5m));
    }

    [Fact]
    public void El_recargo_de_equivalencia_y_la_cuota_que_no_se_deduce_son_mas_gasto()
    {
        var recargo = Factura(Linea("Pan", 100m, 1m, new("IVA4", 4m, 0.5m)) with { PorcentajeDeducible = 0m });
        (recargo.CuotaIva, recargo.CuotaRecargo, recargo.NoDeducible, recargo.Total).Should().Be((4m, 0.5m, 4.5m, 104.5m));
        recargo.Lineas.Single().NoDeducible.Should().Be(4.5m);

        var coche = Factura(Linea("Gasoil", 1m, 100m) with { PorcentajeDeducible = 50m }, Linea("Papel", 1m, 100m));
        coche.Desglose.Select(d => (d.PorcentajeDeducible, d.Cuota, d.CuotaDeducible)).Should().Equal((100m, 21m, 21m), (50m, 21m, 10.5m));
        (coche.NoDeducible, coche.Total).Should().Be((10.5m, 242m));
    }

    [Fact]
    public void Lo_que_autoliquida_la_empresa_no_lo_cobra_el_proveedor()
    {
        var g = Factura(Linea("Embalaje de Francia", 1m, 1000m, new("INTRA", 21m, Operacion: OperacionCompra.Intracomunitaria)), Linea("Obra", 1m, 200m, new("ISP", 21m, Operacion: OperacionCompra.InversionSujetoPasivo)));

        (g.BaseImponible, g.CuotaIva, g.CuotaAutoliquidada, g.Total).Should().Be((1200m, 0m, 252m, 1200m));
        g.PorcentajeIva.Should().Be(0m, "en la factura del proveedor no hay IVA");
        g.NoDeducible.Should().Be(0m);
        g.Igic.Should().BeFalse();
        Factura(Datos(Linea("Obra", 1m, 200m, new("ISP", 7m, Operacion: OperacionCompra.InversionSujetoPasivo))) with { Igic = true }).Igic.Should().BeTrue("en Canarias se autoliquida IGIC");
    }

    [Fact]
    public void Un_suplido_suma_al_total_y_no_a_la_base()
    {
        var g = Factura(Datos(Linea("Gestión del despacho", 1m, 100m), Linea("Tasas", 1m, 35.5m, new("NOSUJETO", 0m)) with { Suplido = true, Cuenta = "555" }) with { PorcentajeIrpf = 10m });

        (g.BaseImponible, g.Suplidos, g.RetencionIrpf, g.Total).Should().Be((100m, 35.5m, 10m, 146.5m));
        g.Desglose.Should().ContainSingle();
        NoVale(Datos(Linea("Tornillo", 1m, 1m) with { Suplido = true, ProductoId = Guid.NewGuid() }), "gasto.suplido_con_articulo");
    }

    [Fact]
    public void La_cuota_escrita_en_la_factura_manda_si_difiere_en_centimos()
    {
        var datos = Datos(Linea("A", 3m, 3.33m), Linea("B", 1m, 10m, Reducido));

        var g = Factura(datos with { Cuotas = [new("IVA21", 2.12m)] });
        g.Desglose.Single(d => d.CodigoIva == "IVA21").Cuota.Should().Be(2.12m, "la calculada es 2,10");
        g.Total.Should().Be(9.99m + 2.12m + 11m);

        NoVale(datos with { Cuotas = [new("IVA21", 5m)] }, "gasto.cuota_no_cuadra");
        NoVale(datos with { Cuotas = [new("IVA4", 1m)] }, "gasto.cuota_sin_base");
    }

    [Fact]
    public void En_otra_moneda_los_importes_se_llevan_a_euros_y_los_plazos_estan_en_la_suya()
    {
        var g = Factura(Datos(Linea("Bombas", 2m, 150m, new("INTRA", 21m, Operacion: OperacionCompra.Intracomunitaria)), Linea("Juntas", 3m, 33.33m, new("INTRA", 21m, Operacion: OperacionCompra.Intracomunitaria)))
            with { Moneda = new MonedaDocumento("USD", 0.9m, false) });

        (g.TotalDivisa, g.BaseImponible, g.Total, g.CuotaAutoliquidada).Should().Be((399.99m, 359.99m, 359.99m, 75.60m));
        g.Lineas.Sum(l => l.Base).Should().Be(359.99m, "el céntimo lo lleva la línea mayor");

        g.EstablecerVencimientos(null, [new(Dia.AddDays(60), 200m), new(Dia.AddDays(30), 199.99m)]).EsCorrecto.Should().BeTrue();
        g.Vencimientos.Select(v => (v.Numero, v.Fecha, v.Importe, v.ImporteDivisa)).Should().Equal((1, Dia.AddDays(30), 179.99m, 199.99m), (2, Dia.AddDays(60), 180m, 200m));
    }

    [Fact]
    public void Los_vencimientos_suman_el_total_y_no_son_anteriores_a_la_factura()
    {
        var g = Factura(Datos(Linea("A", 1m, 100m)) with { FechaFactura = Dia.AddDays(-5) });

        g.EstablecerVencimientos(null, [new(Dia, 100m)]).Error.Codigo.Should().Be("gasto.vencimientos");
        g.EstablecerVencimientos(null, [new(Dia.AddDays(-6), 121m)]).Error.Codigo.Should().Be("gasto.vencimiento_anterior");
        g.EstablecerVencimientos(null, [new(Dia, 131m), new(Dia, -10m)]).Error.Codigo.Should().Be("gasto.vencimientos");
        g.EstablecerVencimientos(null, [new(Dia.AddDays(-5), 21m), new(Dia, 100m)]).EsCorrecto.Should().BeTrue();
        g.FechaVencimiento.Should().Be(Dia);
    }

    [Fact]
    public void Se_corrige_sin_perder_las_lineas_que_siguen()
    {
        var g = Factura(Linea("A", 1m, 100m), Linea("B", 1m, 50m));
        g.Numerar("FC", 7);
        var primera = g.Lineas[0].Id;

        g.Corregir(Datos(Linea("Nueva", 2m, 5m, Reducido), Linea("A bis", 1m, 90m) with { Id = primera }), Reloj).EsCorrecto.Should().BeTrue();
        g.Lineas.OrderBy(l => l.Orden).Select(l => (l.Descripcion, l.Base, l.Id == primera)).Should().Equal(("Nueva", 10m, false), ("A bis", 90m, true));
        g.Total.Should().Be(11m + 108.9m);

        // Si algo no vale, se queda como estaba.
        g.Corregir(Datos(Linea("A", 1m, -90m) with { Id = primera }), Reloj).Error.Codigo.Should().Be("gasto.base_negativa");
        g.Corregir(Datos(Linea("A", 1m, 90m) with { Id = Guid.NewGuid() }), Reloj).Error.Codigo.Should().Be("gasto.linea_desconocida");
        g.Corregir(Datos(Linea("A", 1m, 90m)) with { Fecha = new DateOnly(2027, 1, 2) }, Reloj).Error.Codigo.Should().Be("gasto.otro_anio");
        (g.Lineas.Count, g.Total, g.NumeroCompleto).Should().Be((2, 119.9m, "FC2026/00007"));
    }

    [Fact]
    public void No_admite_lineas_que_no_valen()
    {
        NoVale(Datos(), "gasto.sin_lineas");
        NoVale(Datos(Linea(" ", 1m, 1m)), "gasto.linea_sin_descripcion");
        NoVale(Datos(Linea("A", 1m, 1m) with { Descuento = 101m }), "gasto.descuento_invalido");
        NoVale(Datos(Linea("A", 1m, 1m) with { PorcentajeDeducible = 101m }), "gasto.deducible_invalido");
        NoVale(Datos(Linea("A", 1m, 1m), Linea("B", 1m, 1m, new("IGIC7", 7m))), "gasto.impuestos_mezclados");
        NoVale(Datos(Linea("A", 1m, 10m), Linea("Descuento", 1m, -5m, Reducido)), "gasto.base_negativa");
        NoVale(Datos(Linea("A", 1m, 10m)) with { FechaFactura = Dia.AddDays(1) }, "gasto.fecha_factura");
    }

    [Fact]
    public void Un_descuento_de_toda_la_factura_baja_las_cuentas_de_las_demas_lineas()
    {
        var g = Factura(Linea("A", 1m, 100m) with { Cuenta = "629" }, Linea("Pronto pago", 1m, -5m));

        g.RepartoContable.Select(l => (l.Cuenta, l.Base, l.Descuento)).Should().BeEquivalentTo(new[] { ((string?)"629", 100m, false), (null, -5m, true) });
    }

    private sealed class RelojFijo : IReloj
    {
        public DateTimeOffset AhoraUtc => new(2026, 6, 10, 9, 0, 0, TimeSpan.Zero);
    }
}
