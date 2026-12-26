using AlxorCore.Compras.Aplicacion;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>Lo que se debe a cada acreedor por los conceptos adicionales de las ventas y las compras, en pantalla, en papel y en CSV.</summary>
public class ImpresoCargosAcreedorTests
{
    private static readonly DateOnly Desde = new(2026, 12, 1), Hasta = new(2026, 12, 24);
    private static readonly Guid Vega = Guid.NewGuid(), Mar = Guid.NewGuid();

    private static CargoDeAcreedor Cargo(Guid acreedor, string nombre, string concepto, DestinoCargo destino, string documento, int dia, decimal importe, bool esAlbaran = false) =>
        new(acreedor, nombre, concepto, destino, Guid.NewGuid(), esAlbaran, documento, new DateOnly(2026, 12, dia), Guid.NewGuid(), "Frutas Pérez", importe);

    private sealed class Consulta(params CargoDeAcreedor[] cargos) : IConsultaCargosAcreedor
    {
        public (Guid? Acreedor, bool Facturados, bool SinFacturar)? Pedido { get; private set; }

        public Task<IReadOnlyList<CargoDeAcreedor>> ListarAsync(Guid empresaId, DateOnly desde, DateOnly hasta, Guid? acreedorId, bool facturados, bool sinFacturar, CancellationToken ct = default)
        {
            Pedido = (acreedorId, facturados, sinFacturar);
            return Task.FromResult<IReadOnlyList<CargoDeAcreedor>>(cargos);
        }
    }

    private sealed class Compras(params ConceptoDeTercero[] conceptos) : IConsultaConceptosDeTerceros
    {
        public bool Preguntado { get; private set; }

        public Task<IReadOnlyList<ConceptoDeTercero>> ListarAsync(Guid empresaId, DateOnly desde, DateOnly hasta, Guid? acreedorId, CancellationToken ct = default)
        {
            Preguntado = true;
            return Task.FromResult<IReadOnlyList<ConceptoDeTercero>>(conceptos);
        }
    }

    private sealed class Liquidados(params LiquidacionDeConcepto[] suyas) : IConsultaConceptosLiquidados
    {
        public Task<IReadOnlyList<LiquidacionDeConcepto>> ListarAsync(Guid empresaId, Guid? acreedorId, IReadOnlyCollection<Guid> documentos, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LiquidacionDeConcepto>>(suyas);
    }

    private static readonly ConceptoDeTercero Flete = new(new AcreedorCargo(Mar, "Álamo Seguros"), "Flete", Guid.NewGuid(), Guid.NewGuid(), "AC2026/00004", new DateOnly(2026, 12, 2), Guid.NewGuid(), "Semillas del Sur", 80m);

    /// <summary>Los DUA que ha pagado un representante aduanero.</summary>
    private sealed class Duas(params DuaAnticipado[] duas) : IConsultaDuas
    {
        public Task<ListaDuasDto> ListarAsync(Guid empresaId, FiltroDuas filtro, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<DuaDeFactura>> DeFacturasAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<DuaDeFactura>> PosterioresAsync(Guid empresaId, Guid duaId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<DuaAnticipado>> AnticipadosAsync(Guid empresaId, DateOnly desde, DateOnly hasta, Guid? representanteId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<DuaAnticipado>>(duas);
    }

    private static readonly CargoDeAcreedor[] Tres =
    [
        Cargo(Vega, "Transportes Vega", "Portes", DestinoCargo.Aparte, "FA2026/000002", 9, 30m),
        Cargo(Mar, "Álamo Seguros", "Seguro", DestinoCargo.EnElPrecio, "FA2026/000001", 3, 12.50m),
        Cargo(Vega, "Vega Transportes", "Montaje", DestinoCargo.SoloCoste, "ALB2026/000004", 12, -5m, esAlbaran: true),
    ];

    private static async Task<CargosAcreedorDto> InformeAsync(params CargoDeAcreedor[] cargos) =>
        (await new ConsultarCargosAcreedor(new Consulta(cargos), new Compras(), new Liquidados(), new Duas()).EjecutarAsync(Guid.NewGuid(), Desde, Hasta, null, SituacionCargoAcreedor.Todo)).Valor;

    [Fact]
    public async Task Junta_lo_de_cada_acreedor_por_nombre_y_por_fecha()
    {
        var informe = await InformeAsync(Tres);

        informe.Total.Should().Be(37.5m);
        informe.Acreedores.Select(a => (a.Acreedor, a.Total)).Should().Equal(("Álamo Seguros", 12.5m), ("Vega Transportes", 25m));
        informe.Acreedores[1].Cargos.Select(c => c.Documento).Should().Equal("FA2026/000002", "ALB2026/000004");
    }

    [Theory]
    [InlineData(SituacionCargoAcreedor.Todo, true, true, true)]
    [InlineData(SituacionCargoAcreedor.Facturado, true, false, false)]
    [InlineData(SituacionCargoAcreedor.SinFacturar, false, true, false)]
    public async Task Pide_solo_lo_que_se_quiere_ver(SituacionCargoAcreedor situacion, bool facturados, bool sinFacturar, bool compras)
    {
        var (consulta, deCompras) = (new Consulta(), new Compras());
        await new ConsultarCargosAcreedor(consulta, deCompras, new Liquidados(), new Duas()).EjecutarAsync(Guid.NewGuid(), Desde, Hasta, Vega, situacion);
        consulta.Pedido.Should().Be(((Guid?)Vega, facturados, sinFacturar));
        deCompras.Preguntado.Should().Be(compras);
    }

    [Fact]
    public async Task Las_compras_recibidas_se_juntan_con_las_ventas_o_salen_solas()
    {
        var ventas = new Consulta(Tres);
        var caso = new ConsultarCargosAcreedor(ventas, new Compras(Flete), new Liquidados(), new Duas());
        var todo = (await caso.EjecutarAsync(Guid.NewGuid(), Desde, Hasta, null, SituacionCargoAcreedor.Todo)).Valor;
        todo.Acreedores[0].Cargos.Select(c => (c.Origen, c.Importe)).Should().Equal((OrigenConceptoAcreedor.Recepcion, 80m), (OrigenConceptoAcreedor.Factura, 12.5m));
        todo.Total.Should().Be(117.5m);

        var solas = await new ConsultarCargosAcreedor(new Consulta(Tres), new Compras(Flete), new Liquidados(), new Duas()).EjecutarAsync(Guid.NewGuid(), Desde, Hasta, null, SituacionCargoAcreedor.Compras);
        var pdf = ImpresoCargosAcreedor.Pdf(solas.Valor);
        pdf.Subtitulo.Should().Contain(" · Compras recibidas · ");
        pdf.Filas[1].Should().Equal("02/12/2026", "Recepción AC2026/00004", "Semillas del Sur", "Flete", "Coste de la compra", "", "80,00", "80,00");
        ImpresoCargosAcreedor.Csv(solas.Valor).Should().Contain(";Recepción;AC2026/00004;Semillas del Sur;Flete;Coste de la compra;80;;80").And.NotContain("Portes");
    }

    [Fact]
    public async Task El_dia_final_no_puede_ser_anterior() =>
        (await new ConsultarCargosAcreedor(new Consulta(), new Compras(), new Liquidados(), new Duas()).EjecutarAsync(Guid.NewGuid(), Hasta, Desde, null, SituacionCargoAcreedor.Todo)).Error.Codigo.Should().Be("informe.fechas");

    [Fact]
    public async Task En_papel_cada_acreedor_lleva_su_total()
    {
        var pdf = ImpresoCargosAcreedor.Pdf(await InformeAsync(Tres));

        pdf.Subtitulo.Should().Be("Del 01/12/2026 al 24/12/2026 · Ventas y compras · Importes sin IVA");
        pdf.Filas.Select(f => f[0]).Should().Equal("Álamo Seguros", "03/12/2026", "", "Vega Transportes", "09/12/2026", "12/12/2026", "");
        pdf.Filas[1].Should().Equal("03/12/2026", "FA2026/000001", "Frutas Pérez", "Seguro", "Incluido en el precio", "", "12,50", "12,50");
        pdf.Filas[5].Should().Equal("12/12/2026", "Albarán ALB2026/000004", "Frutas Pérez", "Montaje", "Solo coste interno", "", "-5,00", "-5,00");
        pdf.Filas[6].Should().Equal("", "", "Total de Vega Transportes", "", "", "", "25,00", "25,00");
        pdf.Estilos!.Where(e => e.Length > 0).Should().Equal(EstiloFilaInforme.Grupo, EstiloFilaInforme.Subtotal, EstiloFilaInforme.Grupo, EstiloFilaInforme.Subtotal);
        pdf.Totales!.Last().Should().Be("37,50");
        ImpresoCargosAcreedor.Pdf(await InformeAsync()).Totales.Should().BeNull();
    }

    [Fact]
    public async Task El_csv_lleva_un_cargo_por_fila()
    {
        var datos = await InformeAsync(Tres);
        var lineas = ImpresoCargosAcreedor.Csv(datos).TrimEnd('\n').Split('\n');

        lineas.Should().HaveCount(4);
        lineas[1].Trim().Should().Be("Álamo Seguros;03/12/2026;Factura;FA2026/000001;Frutas Pérez;Seguro;Incluido en el precio;12,5;;12,5");
        lineas[3].Should().Contain(";Albarán;ALB2026/000004;").And.Contain(";Solo coste interno;");
        ImpresoCargosAcreedor.NombreArchivo(datos, "csv").Should().Be("conceptos-acreedor-20261201-20261224.csv");
    }

    private static LiquidacionDeConcepto Liquida(OrigenConceptoAcreedor origen, Guid documento, decimal previsto, int dia, string numero, params Guid[] albaranes) =>
        new(Vega, new ConceptoLiquidado(origen, documento, "Portes", new DateOnly(2026, 12, 1), "Portes", DestinoCargo.Aparte, previsto, new DateTimeOffset(2026, 12, dia, 10, 0, 0, TimeSpan.Zero))
        {
            Albaranes = albaranes,
        }, new FacturaQueLiquida(Guid.NewGuid(), numero));

    private static CargoDeAcreedor Portes(Guid documento, bool esAlbaran, int dia, decimal importe) =>
        new(Vega, "Transportes Vega", "Portes", DestinoCargo.Aparte, documento, esAlbaran, "D", new DateOnly(2026, 12, dia), null, "Frutas Pérez", importe) { CreadoEn = new DateTimeOffset(2026, 12, dia, 9, 0, 0, TimeSpan.Zero) };

    private static async Task<IReadOnlyList<ConceptoDeAcreedor>> ConLiquidadosAsync(CargoDeAcreedor[] cargos, params LiquidacionDeConcepto[] liquidados) =>
        await new ConsultarCargosAcreedor(new Consulta(cargos), new Compras(), new Liquidados(liquidados), new Duas()).ListarAsync(Guid.NewGuid(), Vega, Desde, Hasta);

    [Fact]
    public async Task Lo_que_ya_esta_en_una_factura_del_acreedor_no_queda_pendiente()
    {
        var (uno, otro) = (Guid.NewGuid(), Guid.NewGuid());
        var suyos = await ConLiquidadosAsync([Portes(uno, false, 3, 130m), Portes(otro, false, 4, 50m)], Liquida(OrigenConceptoAcreedor.Factura, uno, 100m, 10, "FC1"));

        // El concepto subió después de liquidarlo: queda la diferencia.
        suyos.Select(c => (c.Importe, c.Pendiente)).Should().Equal((130m, 30m), (50m, 50m));
        suyos[0].Facturas.Select(f => f.Numero).Should().Equal("FC1");
        suyos[1].Facturas.Should().BeEmpty();
    }

    [Fact]
    public async Task Lo_liquidado_con_un_albaran_vale_para_la_factura_que_se_hace_despues()
    {
        var (albaran, antes, despues) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var facturas = new[] { antes, despues };
        CargoDeAcreedor[] cargos =
        [
            Portes(antes, false, 5, 40m) with { Albaranes = [albaran], Facturas = facturas }, Portes(despues, false, 15, 60m) with { Albaranes = [albaran], Facturas = facturas },
        ];
        (await ConLiquidadosAsync(cargos, Liquida(OrigenConceptoAcreedor.Albaran, albaran, 60m, 10, "FC1"))).Select(c => c.Pendiente).Should().Equal([40m, 0m], "la primera ya tenía su porte cuando se liquidó el resto");
    }

    [Fact]
    public async Task Si_la_factura_se_anula_lo_liquidado_vale_para_su_albaran_y_para_la_que_la_reemplaza()
    {
        var (albaran, anulada, nueva) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var liquidado = Liquida(OrigenConceptoAcreedor.Factura, anulada, 60m, 10, "FC1", albaran);
        (await ConLiquidadosAsync([Portes(albaran, true, 1, 60m)], liquidado)).Single().Pendiente.Should().Be(0m);
        (await ConLiquidadosAsync([Portes(nueva, false, 15, 60m) with { Albaranes = [albaran], Facturas = [nueva] }], liquidado)).Single().Pendiente.Should().Be(0m);
        (await ConLiquidadosAsync([Portes(nueva, false, 15, 60m) with { SustituyeA = anulada }], liquidado)).Single().Pendiente.Should().Be(0m);
        (await ConLiquidadosAsync([Portes(albaran, true, 1, 60m) with { Facturas = [anulada] }], liquidado)).Single().Pendiente.Should().Be(60m, "la factura sigue en vigor: es lo que falta por facturar del albarán");
    }

    [Theory]
    [InlineData(LiquidacionConceptos.Todos, 100, 60)]
    [InlineData(LiquidacionConceptos.Pendientes, 60, 60)]
    [InlineData(LiquidacionConceptos.Liquidados, 40, 0)]
    public async Task El_informe_se_puede_limitar_a_lo_pendiente_o_a_lo_liquidado(LiquidacionConceptos cuales, decimal total, decimal pendiente)
    {
        var (uno, otro) = (Guid.NewGuid(), Guid.NewGuid());
        var caso = new ConsultarCargosAcreedor(new Consulta(Portes(uno, false, 3, 40m), Portes(otro, false, 4, 60m)), new Compras(), new Liquidados(Liquida(OrigenConceptoAcreedor.Factura, uno, 40m, 10, "FC1")), new Duas());
        var informe = (await caso.EjecutarAsync(Guid.NewGuid(), Desde, Hasta, null, SituacionCargoAcreedor.Todo, cuales)).Valor;
        (informe.Total, informe.Pendiente).Should().Be((total, pendiente));
        ImpresoCargosAcreedor.Pdf(informe).Totales.Should().Equal("Total", "", "", "", "", "", Redondeo.Formatear(total), Redondeo.Formatear(pendiente));
    }
}
