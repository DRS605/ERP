using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Gastos.Tests;

/// <summary>Las facturas rectificativas del proveedor: qué cambian, a qué cuentas va y cuándo no valen.</summary>
public sealed class RectificacionCompraTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Dia = new(2026, 6, 10);
    private static readonly DateOnly Despues = new(2026, 6, 20);
    private static readonly ImpuestoDeLinea General = new("IVA21", 21m);
    private static readonly ImpuestoDeLinea Reducido = new("IVA10", 10m);

    private static DatosLineaGasto Linea(string descripcion, decimal cantidad, decimal precio, ImpuestoDeLinea? impuesto = null) => new(descripcion, cantidad, precio, impuesto ?? General);

    private static Gasto Registrar(DatosFacturaCompra datos)
    {
        var r = Gasto.RegistrarFactura(Empresa, datos, Reloj);
        r.EsCorrecto.Should().BeTrue(r.EsFallo ? r.Error.Mensaje : null);
        return r.Valor;
    }

    private static Gasto Factura(params DatosLineaGasto[] lineas) => Registrar(new("Compra", Dia, lineas));

    private static FacturaRectificada De(Gasto g, string numero = "F-1") => new(g.Id, numero, Dia);

    private static RectificacionCompra Rectifica(MetodoRectificacionCompra metodo, CausaRectificacionCompra causa, params FacturaRectificada[] facturas) =>
        new(metodo, causa, RectificacionCompra.ClaveDe(causa), null, facturas);

    private static DatosFacturaCompra Abono(CausaRectificacionCompra causa, Gasto[] facturas, params DatosLineaGasto[] lineas) => new("Abono", Despues, lineas)
    {
        Rectificacion = Rectifica(MetodoRectificacionCompra.Diferencias, causa, [.. facturas.Select(f => De(f))]), Rectificadas = facturas,
    };

    private static DatosFacturaCompra Nueva(Gasto[] facturas, params DatosLineaGasto[] lineas) => new("Factura corregida", Despues, lineas)
    {
        Rectificacion = Rectifica(MetodoRectificacionCompra.Sustitucion, CausaRectificacionCompra.DiferenciaPrecio, [.. facturas.Select(f => De(f))]), Rectificadas = facturas,
    };

    private static LineaRectificada Linea1(Gasto g) => new(g.Id, g.Lineas[0].Id);

    private static void NoVale(DatosFacturaCompra datos, string codigo) => Gasto.RegistrarFactura(Empresa, datos, Reloj).Error.Codigo.Should().Be(codigo);

    [Fact]
    public void Por_diferencias_sus_importes_son_lo_que_abona_y_no_espera_a_ningun_plazo()
    {
        var original = Factura(Linea("Film", 100m, 1m), Linea("Caja", 10m, 5m, Reducido));

        var abono = Registrar(Abono(CausaRectificacionCompra.DevolucionMercancia, [original], Linea("Film", -10m, 1m) with { Rectifica = Linea1(original) }, Linea("Caja", 2m, -5m, Reducido)));

        (abono.BaseImponible, abono.CuotaIva, abono.Total, abono.TotalDocumento).Should().Be((-20m, -3.1m, -23.1m, -23.1m));
        abono.Vencimientos.Should().ContainSingle().Which.Should().Match<VencimientoGasto>(v => v.Importe == -23.1m && v.Fecha == Despues);
        abono.Rectificacion!.Facturas.Should().Equal([De(original) with { Cambia = -20m, CambiaTotal = -23.1m }]);
        abono.Rectificacion.CambiaElCoste.Should().BeFalse();
        abono.Lineas[0].Rectifica.Should().Be(new LineaRectificada(original.Id, original.Lineas[0].Id));
    }

    [Fact]
    public void Por_sustitucion_guarda_la_diferencia_y_ensena_lo_que_lleva_escrito()
    {
        var original = Factura(Linea("Film", 100m, 1m), Linea("Caja", 10m, 5m, Reducido));

        var nueva = Registrar(Nueva([original], Linea("Film", 100m, 0.9m), Linea("Caja", 10m, 5m, Reducido)));

        (nueva.BaseImponible, nueva.CuotaIva, nueva.Total).Should().Be((-10m, -2.1m, -12.1m));
        (nueva.TotalDocumento, nueva.TotalDocumentoDivisa).Should().Be((163.9m, 163.9m));
        nueva.Desglose.Select(d => (d.CodigoIva, d.Base, d.DeRectificada)).Should().Equal(("IVA21", 90m, false), ("IVA10", 50m, false), ("IVA21", -100m, true), ("IVA10", -50m, true));
        nueva.Rectificacion!.Sustituido!.Total.Should().Be(176m);

        // La que sustituye a esa lo hace con lo que lleva escrito, no con su diferencia.
        var otra = Registrar(Nueva([nueva], Linea("Film", 100m, 1.1m), Linea("Caja", 10m, 5m, Reducido)));
        (otra.BaseImponible, otra.Total, otra.TotalDocumento).Should().Be((20m, 24.2m, 188.1m));
        otra.Vencimientos.Should().ContainSingle().Which.Importe.Should().Be(24.2m);
    }

    [Fact]
    public void Lo_que_no_dice_de_que_factura_es_se_reparte_segun_lo_que_sumaba_cada_una()
    {
        var (una, dos) = (Factura(Linea("Film", 100m, 1m)), Factura(Linea("Film", 300m, 1m)));

        var abono = Registrar(Abono(CausaRectificacionCompra.DiferenciaPrecio, [una, dos], Linea("Film", 100m, -0.1m) with { Rectifica = Linea1(una) }, Linea("Redondeo", 1m, -0.02m)));

        abono.Rectificacion!.Facturas.Select(f => (f.Cambia, f.CambiaTotal)).Should().Equal((-10.01m, -12.11m), (-0.01m, -0.01m));
        abono.Rectificacion.Facturas.Sum(f => f.CambiaTotal).Should().Be(abono.Total);
        abono.Rectificacion.CambiaElCoste.Should().BeTrue();
    }

    [Fact]
    public void Un_descuento_que_no_es_de_ninguna_linea_va_a_rappels_si_se_compraron_articulos()
    {
        var (articulos, servicio) = (Factura(Linea("Film", 100m, 1m) with { ProductoId = Guid.NewGuid() }), Factura(Linea("Limpieza", 1m, 100m)));
        string? Cuenta(CausaRectificacionCompra causa, Gasto? de, DatosLineaGasto linea) => Registrar(Abono(causa, de is null ? [] : [de], linea) is var d && de is null
            ? d with { Rectificacion = d.Rectificacion! with { Desde = Dia, Hasta = Despues } } : d).RepartoContable.Single().Cuenta;

        var bonificacion = Linea("Bonificación", -1m, 10m);
        Cuenta(CausaRectificacionCompra.DescuentoPosterior, articulos, bonificacion).Should().Be("609");
        Cuenta(CausaRectificacionCompra.DescuentoPosterior, null, bonificacion).Should().Be("609", "el de un periodo es por las compras de todo él");
        Cuenta(CausaRectificacionCompra.DescuentoPosterior, servicio, bonificacion).Should().BeNull("rebaja el gasto que se facturó");
        Cuenta(CausaRectificacionCompra.DescuentoPosterior, articulos, bonificacion with { Cuenta = "759" }).Should().Be("759");
        Cuenta(CausaRectificacionCompra.DescuentoPosterior, articulos, bonificacion with { Rectifica = Linea1(articulos) }).Should().BeNull("es de un artículo");
        Cuenta(CausaRectificacionCompra.DiferenciaPrecio, articulos, bonificacion).Should().BeNull();
    }

    [Fact]
    public void La_que_sustituye_reparte_entre_las_cuentas_solo_lo_que_cambia()
    {
        var original = Factura(Linea("Film", 100m, 1m) with { Cuenta = "602" }, Linea("Portes", 1m, 50m) with { Cuenta = "624" });

        var nueva = Registrar(Nueva([original], Linea("Film", 100m, 1m) with { Cuenta = "602" }, Linea("Portes", 1m, 30m) with { Cuenta = "624" }));

        nueva.RepartoContable.Select(l => (l.Cuenta, l.Base)).Should().Equal(("624", -20m));

        // Con otro impuesto que no se deduce, la base no cambia pero el gasto sí.
        var otroIva = Registrar(Nueva([Factura(Linea("Seguro", 1m, 100m) with { PorcentajeDeducible = 0m })], Linea("Seguro", 1m, 100m, Reducido) with { PorcentajeDeducible = 0m }));
        otroIva.RepartoContable.Select(l => (l.Base, l.CuotaNoDeducible)).Should().Equal((0m, -11m));
    }

    [Fact]
    public void Una_factura_no_resta_pero_un_abono_y_el_que_lo_sustituye_si()
    {
        NoVale(new("Compra", Dia, [Linea("Film", -10m, 1m)]), "gasto.base_negativa");

        var original = Factura(Linea("Film", 100m, 1m));
        NoVale(Nueva([original], Linea("Film", -1m, 1m)), "gasto.base_negativa");
        var abono = Registrar(Abono(CausaRectificacionCompra.DevolucionMercancia, [original], Linea("Film", -10m, 1m)));
        Registrar(Nueva([abono], Linea("Film", -12m, 1m))).Total.Should().Be(-2.42m);
    }

    [Fact]
    public void Dice_que_rectifica_y_por_que()
    {
        var original = Factura(Linea("Film", 100m, 1m));
        DatosFacturaCompra Con(RectificacionCompra r) => new("Abono", Despues, [Linea("Film", -1m, 1m)]) { Rectificacion = r, Rectificadas = r.Facturas.Any(f => f.FacturaId is not null) ? [original] : [] };
        var sinRegistrar = new FacturaRectificada(null, "F-0", Dia);
        var diferencias = Rectifica(MetodoRectificacionCompra.Diferencias, CausaRectificacionCompra.DiferenciaCantidad, De(original));

        NoVale(Con(diferencias with { Facturas = [] }), "gasto.sin_rectificadas");
        NoVale(Con(diferencias with { Causa = CausaRectificacionCompra.DescuentoPosterior, Facturas = [], Desde = Dia }), "gasto.sin_rectificadas");
        NoVale(Con(diferencias with { Causa = CausaRectificacionCompra.DescuentoPosterior, Desde = Despues, Hasta = Dia }), "gasto.rectificacion_no_valida");
        NoVale(Con(diferencias with { Causa = CausaRectificacionCompra.Otra }), "gasto.rectificacion_sin_explicacion");
        NoVale(Con(diferencias with { Explicacion = new string('x', 301) }), "gasto.texto_largo");
        NoVale(Con(diferencias with { Causa = (CausaRectificacionCompra)99 }), "gasto.rectificacion_no_valida");
        NoVale(Con(diferencias with { Metodo = MetodoRectificacionCompra.Sustitucion, Facturas = [sinRegistrar] }), "gasto.sustitucion_sin_registrar");
        Registrar(Con(diferencias with { Facturas = [sinRegistrar] })).Rectificacion!.Facturas.Should().Equal([sinRegistrar with { Cambia = -1m, CambiaTotal = -1.21m }]);
    }

    [Fact]
    public void La_clave_sale_de_la_causa()
    {
        Enum.GetValues<CausaRectificacionCompra>().Where(c => RectificacionCompra.ClaveDe(c) == ClaveRectificacionCompra.R4)
            .Should().Equal(CausaRectificacionCompra.ErrorDatos, CausaRectificacionCompra.Otra);
        Enum.GetValues<CausaRectificacionCompra>().Select(RectificacionCompra.NombreDe).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void El_resumen_lleva_los_importes_del_documento_y_lo_que_cambia()
    {
        var original = Factura(Linea("Film", 100m, 1m));
        var dto = GastoDto.Desde(Registrar(Nueva([original], Linea("Film", 100m, 0.9m))));
        (dto.Total, dto.TotalDocumento, dto.Rectificacion!.Sustituye).Should().Be((-12.1m, 108.9m, true));
    }
}
