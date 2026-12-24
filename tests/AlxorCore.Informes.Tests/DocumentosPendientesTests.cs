using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>Documentos de venta pendientes: el plazo legal para facturar, el impreso con sus grupos y la hoja de cálculo.</summary>
public class DocumentosPendientesTests
{
    private static readonly DateOnly Hoy = new(2026, 12, 24);

    [Theory]
    [InlineData("2026-11-01", false, "2026-12-15")]
    [InlineData("2026-11-30", false, "2026-12-15")]
    [InlineData("2026-12-31", false, "2027-01-15")]
    [InlineData("2026-11-30", true, "2026-11-30")]
    [InlineData("2028-02-03", true, "2028-02-29")]
    public void Se_factura_antes_del_dia_16_del_mes_siguiente_y_a_un_particular_dentro_del_mes(string entrega, bool particular, string plazo) =>
        ConsultarDocumentosPendientes.PlazoDeFactura(DateOnly.Parse(entrega, null), particular).Should().Be(DateOnly.Parse(plazo, null));

    private static PedidoPendiente Pedido(string numero, decimal pendiente, decimal? disponible, decimal importe, DateOnly? entrega = null, bool urgente = false, int retraso = 0) => new(
        new LineaPorServir(Guid.NewGuid(), numero, Hoy.AddDays(-9), entrega, urgente, "OC-7", Guid.NewGuid(), "Bar; La Plaza", Guid.NewGuid(), null, null, "Ana", null, "Central", null, Guid.NewGuid(), Guid.NewGuid(),
            "NAR", "Naranja \"extra\"", "kg", null, "Cítricos", pendiente + 2m, 2m, pendiente, disponible, importe, pendiente), "Norte", retraso, 20m);

    private static InformePendientes<T> Informe<T>(AgrupacionPendientes por, TotalesPendientes totales, params GrupoPendiente<T>[] grupos) => new(Hoy, por, new CifraPendiente("", 2, 30m), [], totales, grupos, false);

    [Fact]
    public void El_impreso_lleva_cada_grupo_con_su_subtotal_y_el_resumen_solo_los_totales()
    {
        var lineas = new[] { Pedido("PV2026/00001", 10m, 4m, 20m, Hoy.AddDays(-2), urgente: true, retraso: 2), Pedido("PV2026/00002", 5m, null, 10m) };
        var totales = new TotalesPendientes(2, 2, 30m, 15m);
        var informe = Informe(AgrupacionPendientes.Cliente, totales, new GrupoPendiente<PedidoPendiente>("c", "Bar La Plaza", Guid.NewGuid(), null, totales, lineas));

        var detalle = ImpresoDocumentosPendientes.Pedidos(informe, "Entrega hasta el 31/12/2026");
        detalle.Titulo.Should().Be("PEDIDOS PENDIENTES DE SERVIR");
        detalle.Subtitulo.Should().Contain("Entrega hasta el 31/12/2026");
        detalle.Filas.Should().HaveCount(4, "el nombre del grupo, sus dos líneas y su total");
        detalle.Estilos!.Where(e => !string.IsNullOrEmpty(e)).Should().Equal(EstiloFilaInforme.Grupo, EstiloFilaInforme.Subtotal);
        detalle.Filas.Should().OnlyContain(f => f.Count == detalle.Columnas.Count);
        detalle.Totales!.Should().HaveCount(detalle.Columnas.Count);
        string.Join('|', detalle.Filas[1]).Should().Contain("PV2026/00001").And.Contain("22/12/2026");

        var resumen = ImpresoDocumentosPendientes.Pedidos(informe, "", resumen: true);
        resumen.Columnas.Select(c => c.Titulo).Should().Equal("Cliente", "Documentos", "Kg netos", "Importe");
        resumen.Filas.Should().ContainSingle().Which.Should().Equal("Bar La Plaza", "2", "15", "30,00");
        resumen.Totales!.Should().Equal("Total", "2", "15", "30,00");

        var suyo = totales with { Cantidad = 15m, Disponible = 4m, PorRecibir = 20m };
        ImpresoDocumentosPendientes.Pedidos(Informe(AgrupacionPendientes.Articulo, totales, new GrupoPendiente<PedidoPendiente>("a", "NAR · Naranja", Guid.NewGuid(), "kg", suyo, lineas)), "", resumen: true)
            .Columnas.Select(c => c.Titulo).Should().Equal("Artículo", "Documentos", "Pendiente", "Disponible", "Por recibir", "Kg netos", "Importe");
    }

    [Fact]
    public void La_hoja_de_calculo_lleva_una_fila_por_linea_con_los_textos_entrecomillados()
    {
        var csv = ImpresoDocumentosPendientes.CsvPedidos(Informe(AgrupacionPendientes.Ninguna, new TotalesPendientes(1, 1, 20m),
            new GrupoPendiente<PedidoPendiente>("", "", null, null, new TotalesPendientes(1, 1, 20m), [Pedido("PV2026/00001", 10m, 4m, 20m, Hoy, urgente: true)]))).TrimEnd().Split("\r\n");
        csv.Should().HaveCount(2);
        csv[1].Should().Contain("\"Bar; La Plaza\"").And.Contain("\"Naranja \"\"extra\"\"\"").And.Contain(";Sí;");
        ImpresoDocumentosPendientes.NombreArchivo("pedidos", Hoy, "csv").Should().Be("pedidos-pendientes-20261224.csv");
    }

    [Fact]
    public void Todas_las_situaciones_y_agrupaciones_tienen_nombre()
    {
        var nombres = Enum.GetValues<SituacionPresupuestoPendiente>().Select(NombrePendientes.De).Concat(Enum.GetValues<SituacionPedidoPendiente>().Select(NombrePendientes.De))
            .Concat(Enum.GetValues<SituacionAlbaranPendiente>().Select(NombrePendientes.De)).ToList();
        nombres.Should().OnlyHaveUniqueItems().And.NotContain(n => string.IsNullOrWhiteSpace(n));
        Enum.GetValues<AgrupacionPendientes>().Where(a => a != AgrupacionPendientes.Ninguna).Select(NombrePendientes.De).Should().OnlyHaveUniqueItems().And.NotContain(n => string.IsNullOrWhiteSpace(n));
    }
}
