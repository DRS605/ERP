using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Gastos.Tests;

/// <summary>La declaración aduanera de importación: qué se paga en la aduana, qué se deduce y qué va al coste.</summary>
public sealed class DuaTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Dia = new(2026, 6, 10);
    private static readonly ImpuestoDeLinea Arancel = new(Impuesto.CodigoNoSujeto, 0m, 0m, OperacionCompra.Importacion);

    private static ImpuestoDua General(decimal importe, decimal? cuota = null, decimal deducible = 100m, decimal recargo = 0m) => new("IVA21", 21m, recargo, deducible, importe, cuota);

    private static DatosDua Datos(PagoDua pago = PagoDua.Representante, bool diferido = false, ClaseDua clase = ClaseDua.Importacion) =>
        new(clase, "Valencia", 1000m, pago, diferido, []) { Anterior = clase == ClaseDua.Importacion ? null : new DuaAnterior(null, "26ES00461110000012", null) };

    private static DatosFacturaCompra Dua(DatosDua dua, ImpuestoDua[] impuestos, params decimal[] aranceles) =>
        new("DUA", Dia, [.. aranceles.Select(a => new DatosLineaGasto("Derechos de importación", 1m, a, Arancel) { Cuenta = "600" })]) { ProveedorTexto = "Aduanas Levante", Dua = dua, ImpuestosDua = impuestos };

    private static Gasto Registrar(DatosFacturaCompra datos)
    {
        var r = Gasto.RegistrarFactura(Empresa, datos, Reloj);
        r.EsCorrecto.Should().BeTrue(r.EsFallo ? r.Error.Mensaje : null);
        return r.Valor;
    }

    private static string Codigo(DatosFacturaCompra datos) => Gasto.RegistrarFactura(Empresa, datos, Reloj).Error.Codigo;

    [Theory]
    [InlineData(PagoDua.Representante, false, 0, 270.5)]
    [InlineData(PagoDua.Aduana, false, 270.5, 270.5)]
    [InlineData(PagoDua.Aduana, true, 50, 50)]
    [InlineData(PagoDua.Representante, true, 0, 50)]
    public void Solo_se_debe_a_la_aduana_lo_que_la_empresa_le_paga(PagoDua pago, bool diferido, decimal total, decimal liquidado)
    {
        var dua = Registrar(Dua(Datos(pago, diferido), [General(1050m)], 50m));
        (dua.BaseImponible, dua.Total, dua.Dua!.Liquidado).Should().Be((50m, total, liquidado));
        (dua.CuotaIva, dua.CuotaAutoliquidada).Should().Be(diferido ? (0m, 220.5m) : (220.5m, 0m));
        dua.Desglose.Should().ContainSingle().Which.Should().Match<DesgloseGasto>(d => d.Base == 1050m && d.Cuota == 220.5m && d.Diferida == diferido && d.Operacion == OperacionCompra.Importacion);
    }

    [Fact]
    public void La_cuota_es_la_de_la_carta_de_pago_con_un_euro_de_margen()
    {
        Registrar(Dua(Datos(), [General(1050m, 220.55m)], 50m)).CuotaIva.Should().Be(220.55m);
        Codigo(Dua(Datos(), [General(1050m, 230m)], 50m)).Should().Be("gasto.cuota_no_cuadra");
    }

    [Fact]
    public void Lo_que_no_se_deduce_se_reparte_en_el_coste_de_los_aranceles()
    {
        var dua = Registrar(Dua(Datos(), [General(1000m, deducible: 50m)], 30m, 10m));
        (dua.NoDeducible, GastoDto.Desde(dua).Coste).Should().Be((105m, 145m));
        dua.Lineas.Select(l => l.NoDeducible).Should().Equal(78.75m, 26.25m);

        // En recargo de equivalencia no se deduce nada, y también se paga el recargo.
        var recargo = Registrar(Dua(Datos(PagoDua.Aduana), [General(1000m, deducible: 0m, recargo: 5.2m)], 10m));
        (recargo.Total, recargo.NoDeducible).Should().Be((272m, 262m));
    }

    [Fact]
    public void Solo_una_rectificacion_puede_restar()
    {
        Codigo(Dua(Datos(), [General(-20m)])).Should().Be("gasto.base_negativa");
        Registrar(Dua(Datos(PagoDua.Aduana, clase: ClaseDua.Rectificacion), [General(-20m)], -20m)).Total.Should().Be(-24.2m);
        Codigo(Dua(Datos(clase: ClaseDua.Rectificacion) with { Anterior = null }, [General(-20m)])).Should().Be("gasto.dua_sin_anterior");
        Codigo(Dua(Datos(), [])).Should().Be("gasto.dua_sin_impuestos");
    }

    [Theory]
    [InlineData(ClaseDua.Importacion, "26es 0046-1110000012", true)]
    [InlineData(ClaseDua.Importacion, "26ES0046111000001", false)]
    [InlineData(ClaseDua.Importacion, "LC2600123456", false)]
    [InlineData(ClaseDua.Importacion, null, false)]
    [InlineData(ClaseDua.Complementaria, "LC-26-00123456", true)]
    [InlineData(ClaseDua.Complementaria, "26ES00461110000012", false)]
    public void El_numero_es_el_de_la_declaracion(ClaseDua clase, string? numero, bool vale) =>
        (DatosDua.NumeroNoValido(clase, DatosDua.NormalizarNumero(numero)) is null).Should().Be(vale);
}
