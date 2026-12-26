using AlxorCore.Compras.Dominio;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>Documentos de compra pendientes: el impreso con sus grupos, la hoja de cálculo y el cotejo con la cuenta.</summary>
public class ComprasPendientesTests
{
    private static readonly DateOnly Hoy = new(2026, 12, 26);

    private static LineaPorRecibir Linea(string pedido, decimal pendiente, decimal importe, int retraso = 0, bool enviado = true) => new(Guid.NewGuid(), pedido, Hoy.AddDays(-20), Hoy.AddDays(-retraso), retraso, enviado,
        Guid.NewGuid(), "Cartonajes; Júcar", "OF-9", "Marta Ruiz", "Central", Guid.NewGuid(), Guid.NewGuid(), "CAJA-40", "Caja \"reforzada\"", "CJ40", "caja", null, "Embalaje", pendiente + 6m, 6m, 0m, pendiente, pendiente * 20m, "ud", importe,
        pendiente * 10m) { Reclamado = retraso > 0 ? Hoy.AddDays(-1) : null };

    private static AlbaranPorFacturar Albaran(bool? contabilizado) => new(Guid.NewGuid(), "AC2026/00004", Hoy.AddDays(-67), 67, Guid.NewGuid(), "Cartonajes Júcar", "2214", "Central", [], "FacturadoParcial",
        SituacionAlbaranPorFacturar.FueraDePlazo, 0, new DateOnly(2026, 11, 15), contabilizado, 0m, 250m, 100m);

    private static InformePendientes<T> Informe<T>(AgrupacionPendientes por, TotalesPendientes totales, params GrupoPendiente<T>[] grupos) => new(Hoy, por, new CifraPendiente("", 1, 100m), [], totales, grupos, false);

    [Fact]
    public void Los_pedidos_se_imprimen_por_grupos_con_subtotal_y_en_resumen_solo_los_totales()
    {
        var lineas = new[] { Linea("PC2026/00007", 4m, 96m, retraso: 10), Linea("PC2026/00009", 1m, 24m) };
        var totales = new TotalesPendientes(2, 2, 120m, 50m);
        var informe = Informe(AgrupacionPendientes.Proveedor, totales, new GrupoPendiente<LineaPorRecibir>("v", "Cartonajes Júcar", Guid.NewGuid(), null, totales, lineas));

        var detalle = ImpresoComprasPendientes.Pedidos(informe, "Comprador: Marta Ruiz");
        detalle.Titulo.Should().Be("PEDIDOS DE COMPRA PENDIENTES DE RECIBIR");
        detalle.Subtitulo.Should().Contain("Comprador: Marta Ruiz");
        detalle.Filas.Should().HaveCount(4, "el nombre del grupo, sus dos líneas y su total").And.OnlyContain(f => f.Count == detalle.Columnas.Count);
        detalle.Estilos!.Where(e => !string.IsNullOrEmpty(e)).Should().Equal(EstiloFilaInforme.Grupo, EstiloFilaInforme.Subtotal);
        detalle.Totales!.Should().HaveCount(detalle.Columnas.Count);
        string.Join('|', detalle.Filas[1]).Should().Contain("PC2026/00007").And.Contain("16/12/2026").And.Contain("96,00");

        var resumen = ImpresoComprasPendientes.Pedidos(informe, "", resumen: true);
        resumen.Columnas.Select(c => c.Titulo).Should().Equal("Proveedor", "Documentos", "Kg netos", "Importe");
        resumen.Filas.Should().ContainSingle().Which.Should().Equal("Cartonajes Júcar", "2", "50", "120,00");
    }

    [Fact]
    public void La_hoja_de_calculo_entrecomilla_los_textos_y_lleva_cada_columna()
    {
        var totales = new TotalesPendientes(1, 1, 96m);
        var hoja = ImpresoComprasPendientes.CsvPedidos(Informe(AgrupacionPendientes.Ninguna, totales, new GrupoPendiente<LineaPorRecibir>("", "", null, null, totales, [Linea("PC2026/00007", 4m, 96m, 10, enviado: false)]))).TrimEnd().Split("\r\n");
        hoja.Should().HaveCount(2);
        hoja[1].Should().Contain("\"Cartonajes; Júcar\"").And.Contain("\"Caja \"\"reforzada\"\"\"").And.Contain("25/12/2026").And.EndWith(";4;80;ud;40;96");
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(false, true)]
    public void El_asiento_solo_sale_si_la_empresa_contabiliza_los_albaranes(bool? contabilizado, bool sale)
    {
        var totales = new TotalesPendientes(1, 1, 100m);
        var informe = Informe(AgrupacionPendientes.Ninguna, totales, new GrupoPendiente<AlbaranPorFacturar>("", "", null, null, totales, [Albaran(contabilizado)]));
        ImpresoComprasPendientes.CsvAlbaranes(informe).Contains("Contabilizado", StringComparison.Ordinal).Should().Be(sale);
        var impreso = ImpresoComprasPendientes.Albaranes(informe, "");
        impreso.Filas.Should().OnlyContain(f => f.Count == impreso.Columnas.Count);
        impreso.Totales!.Should().HaveCount(impreso.Columnas.Count);
    }

    [Fact]
    public void Las_devoluciones_llevan_su_causa_escrita()
    {
        var totales = new TotalesPendientes(1, 1, 24m);
        var devolucion = new DevolucionSinCompensar(Guid.NewGuid(), "DP2026/00002", Hoy.AddDays(-6), Hoy.AddDays(-5), 5, Guid.NewGuid(), "Cartonajes Júcar", SituacionDevolucionPendiente.PorAbonar, CausaDevolucionCompra.Defectuosa,
            "RMA-7", null, "Caja reforzada", [], 24m, 24m);
        var informe = Informe(AgrupacionPendientes.Causa, totales, new GrupoPendiente<DevolucionSinCompensar>("Defectuosa", "Mercancía defectuosa", null, null, totales, [devolucion]));
        var impreso = ImpresoComprasPendientes.Devoluciones(informe, "");
        impreso.Filas.Should().OnlyContain(f => f.Count == impreso.Columnas.Count);
        string.Join('|', impreso.Filas[1]).Should().Contain("Mercancía defectuosa").And.Contain("RMA-7").And.Contain("24,00");
    }

    [Fact]
    public void La_diferencia_del_cotejo_es_lo_que_no_es_de_ningun_albaran() =>
        new CotejoDeAlbaranes("4009", 150m, 100m, 30m, 0, 0m).Diferencia.Should().Be(20m);
}
