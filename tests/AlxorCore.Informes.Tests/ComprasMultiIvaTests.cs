using System.Xml.Linq;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Informes.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>Una factura de compra con varios impuestos en las declaraciones: autoliquidación, parte no deducible, exenta, recargo e IGIC.</summary>
public sealed class ComprasMultiIvaTests
{
    private static readonly CompensacionesReagp Reagp = CompensacionesReagp.Estandar;

    private static DesgloseGasto Fila(string codigo, decimal porcentaje, decimal suma, OperacionCompra operacion = OperacionCompra.Interior, decimal deducible = 100m, decimal recargo = 0m)
    {
        var cuota = Math.Round(suma * porcentaje / 100m, 2);
        return new DesgloseGasto(codigo, porcentaje, recargo, operacion, deducible, suma, cuota, Math.Round(suma * recargo / 100m, 2), Math.Round(cuota * deducible / 100m, 2));
    }

    private static GastoDto Factura(params DesgloseGasto[] filas)
    {
        var (suma, cobrada) = (filas.Sum(f => f.Base), filas.Sum(f => f.Cobrada));
        return new GastoDto(Guid.NewGuid(), null, "Proveedor SL", "Compra", new DateOnly(2026, 2, 10), suma, filas[0].CodigoIva, filas[0].PorcentajeIva, cobrada, 0m, 0m, suma + cobrada, "Registrado",
            NumeroFacturaProveedor: "F-1", ProveedorNif: "B98765432")
        {
            Desglose = filas, FechaFactura = new DateOnly(2026, 2, 3), NumeroCompleto = "FC2026/00001", NoDeducible = filas.Sum(f => f.NoDeducible),
        };
    }

    [Fact]
    public void Cada_operacion_va_a_sus_casillas()
    {
        var iva = IvaDeCompras.Sumar(
        [
            Factura(Fila("IVA21", 21m, 100m), Fila("IVA21", 21m, 200m, deducible: 50m), Fila("IVA0", 0m, 40m, OperacionCompra.Exenta), Fila("NOSUJETO", 0m, 30m, OperacionCompra.NoSujeta)),
            Factura(Fila("INTRA", 21m, 1000m, OperacionCompra.Intracomunitaria), Fila("INTRA", 21m, 100m, OperacionCompra.Intracomunitaria, 0m)),
            Factura(Fila("ISP", 10m, 500m, OperacionCompra.InversionSujetoPasivo)),
            Factura(Fila("REAGP12", 12m, 100m, OperacionCompra.Agricultura)),
            Factura(Fila("IGIC7", 7m, 100m)),
        ], Reagp);

        iva.Should().Be(new IvaDeCompras(700m, 92m, 1100m, 231m, 500m, 50m, 1000m, 210m, 100m, 12m));
        (iva.Devengado, iva.Deducible).Should().Be((281m, 314m));
    }

    private static GastoDto Rectifica(GastoDto f, MetodoRectificacionCompra metodo) => f with
    {
        Rectificacion = new RectificacionCompra(metodo, CausaRectificacionCompra.DiferenciaPrecio, ClaveRectificacionCompra.R1, null, [new FacturaRectificada(Guid.NewGuid(), "F-0", new DateOnly(2026, 1, 9)) { Cambia = f.BaseImponible }]),
    };

    [Fact]
    public void Las_rectificativas_del_proveedor_van_a_la_rectificacion_de_deducciones()
    {
        var iva = IvaDeCompras.Sumar(
        [
            Factura(Fila("IVA21", 21m, 1000m)),
            Rectifica(Factura(Fila("IVA21", 21m, -100m)), MetodoRectificacionCompra.Diferencias),
            // La que sustituye a otra trae lo suyo y, en negativo, lo de la otra: cuenta la diferencia.
            Rectifica(Factura(Fila("INTRA", 21m, 300m, OperacionCompra.Intracomunitaria), Fila("INTRA", 21m, -500m, OperacionCompra.Intracomunitaria) with { DeRectificada = true }), MetodoRectificacionCompra.Sustitucion),
        ], Reagp);

        (iva.InteriorBase, iva.InteriorCuota, iva.IntracomunitariaBase).Should().Be((1000m, 210m, 0m));
        (iva.RectificadoBase, iva.RectificadoCuota).Should().Be((-300m, -63m));
        (iva.AutoliquidadoRectificadoBase, iva.AutoliquidadoRectificadoCuota).Should().Be((-200m, -42m));
        (iva.Devengado, iva.Deducible).Should().Be((-42m, 147m));
    }

    [Fact]
    public void El_igic_que_autoliquida_la_empresa_se_devenga_y_se_deduce()
    {
        var factura = Factura(Fila("ISP", 7m, 100m, OperacionCompra.InversionSujetoPasivo), Fila("NOSUJETO", 0m, 9m, OperacionCompra.NoSujeta)) with { Igic = true };

        var r = ImpuestoIndirecto.Resumir(new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31), [], [factura])!;

        (r.DevengadoBase, r.DevengadoCuota, r.DeducibleBase, r.DeducibleCuota, r.Resultado).Should().Be((100m, 7m, 100m, 7m, 0m));
        IvaDeCompras.Sumar([factura], Reagp).Deducible.Should().Be(0m);
    }

    [Fact]
    public void En_el_sii_van_la_inversion_en_su_bloque_y_lo_intracomunitario_con_la_clave_09()
    {
        var isp = FacturasRecibidas.Agrupar([Factura(Fila("ISP", 21m, 500m, OperacionCompra.InversionSujetoPasivo), Fila("IVA21", 21m, 100m, deducible: 50m, recargo: 5.2m))]).Single();
        (isp.ImporteTotal, isp.CuotaDeducible, isp.ClaveRegimen, isp.Fecha, isp.FechaRegistro).Should().Be((626.2m, 115.5m, "01", new DateOnly(2026, 2, 3), new DateOnly(2026, 2, 10)));
        isp.Tipos.Should().BeEquivalentTo(new[]
        {
            new TipoIvaRecibida(21m, 500m, 105m, Inversion: true), new TipoIvaRecibida(21m, 100m, 21m) { PorcentajeRecargo = 5.2m, Recargo = 5.2m },
        });

        FacturasRecibidas.Agrupar([Factura(Fila("INTRA", 21m, 1000m, OperacionCompra.Intracomunitaria))]).Single()
            .Should().Match<FacturaRecibidaSii>(f => f.ClaveRegimen == "09" && f.ImporteTotal == 1000m && f.CuotaDeducible == 210m && !f.Tipos[0].Inversion);
        FacturasRecibidas.Agrupar([Factura(Fila("IVA21", 21m, 100m))], _ => "09").Single().ClaveRegimen.Should().Be("01", "si cobra IVA español, la operación es interior");
    }
}
