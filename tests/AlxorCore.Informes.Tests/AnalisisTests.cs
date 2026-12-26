using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Informes.Aplicacion.Analisis;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>El motor del análisis: lo que admite, con qué periodo compara y cómo ordena, suma y escribe lo que devuelve la base de datos.</summary>
public sealed class AnalisisTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly DateOnly Enero = new(2026, 1, 1);
    private static readonly DateOnly Diciembre = new(2026, 12, 31);

    private sealed class Reloj : IReloj
    {
        public DateTimeOffset AhoraUtc { get; } = new(2026, 3, 20, 10, 0, 0, TimeSpan.Zero);
    }

    /// <summary>Devuelve, por orden, lo que se le ha dado; después, nada.</summary>
    private sealed class Ejecutor(params object?[][][] respuestas) : IEjecutorAnalisis
    {
        public List<SentenciaSql> Pedidas { get; } = [];

        public Task<Resultado<IReadOnlyList<object?[]>>> EjecutarAsync(SentenciaSql sentencia, CancellationToken ct = default)
        {
            Pedidas.Add(sentencia);
            return Task.FromResult(Resultado.Ok<IReadOnlyList<object?[]>>(Pedidas.Count <= respuestas.Length ? respuestas[Pedidas.Count - 1] : []));
        }
    }

    private static async Task<ResultadoAnalisis> ConsultarAsync(ConsultaAnalisis consulta, params object?[][][] respuestas) =>
        (await new MotorAnalisis(new Ejecutor(respuestas), new Reloj()).ConsultarAsync(Empresa, consulta)).Valor;

    private static async Task<string> ErrorDe(ConsultaAnalisis consulta) => (await new MotorAnalisis(new Ejecutor(), new Reloj()).ConsultarAsync(Empresa, consulta)).Error.Codigo;

    private static readonly object?[][][] PorComercialYCliente =
    [
        [
            [null, null, 1000m, 40m, 3],
            ["Ana", null, 700m, 30m, 1], ["Luis", null, 200m, 50m, 1], [null, null, 100m, null, 1],
            ["Ana", "Beta", 300m, 20m, 0], ["Ana", "Alfa", 400m, 35m, 0], ["Luis", "Gama", 200m, 50m, 0], [null, "Delta", 100m, null, 0],
        ],
    ];

    // Con estos dos la clave es el propio texto: así no hace falta un maestro.
    private static readonly ConsultaAnalisis ComercialYCliente = new("ventas", ["comercial", "cliente"], ["base", "margen_pct"], Participacion: true);

    [Fact]
    public async Task Cada_informe_predefinido_vale_para_sus_datos()
    {
        InformesPredefinidos.Todos.Select(i => i.Clave).Should().OnlyHaveUniqueItems();
        InformesPredefinidos.Todos.Select(i => i.Nombre).Should().OnlyHaveUniqueItems();
        foreach (var informe in InformesPredefinidos.Todos)
        {
            var datos = await new MotorAnalisis(new Ejecutor(), new Reloj()).ConsultarAsync(Empresa, informe.Consulta with { Desde = Enero, Hasta = Diciembre });
            datos.EsCorrecto.Should().BeTrue($"{informe.Clave}: {(datos.EsFallo ? datos.Error.Mensaje : "")}");
            informe.Periodo.Should().BeOneOf("anio", "mes", "trimestre", "doce_meses", "todo");
        }

        OrigenesAnalisis.Todos.Should().OnlyContain(o => InformesPredefinidos.Todos.Any(i => i.Consulta.Datos == o.Clave), "de cada origen hay al menos uno");
        InformesPredefinidos.De("compras").Should().OnlyContain(i => i.Consulta.Datos == "compras" || i.Consulta.Datos == "recepciones" || i.Consulta.Datos == "pedidos_compra" || i.Consulta.Datos == "devoluciones_compra");
        InformesPredefinidos.De("tesoreria").Should().BeEmpty();
    }

    [Fact]
    public void Las_claves_y_los_nombres_no_se_repiten_en_un_origen()
    {
        foreach (var datos in MotorAnalisis.Catalogo())
        {
            datos.Dimensiones.Select(d => d.Clave).Concat(datos.Medidas.Select(m => m.Clave)).Should().OnlyHaveUniqueItems("con la clave se ordena, sea dimensión o medida");
            datos.Dimensiones.Select(d => d.Nombre).Should().OnlyHaveUniqueItems();
            datos.Medidas.Select(m => m.Nombre).Should().OnlyHaveUniqueItems();
            datos.Dimensiones.Should().Contain(d => d.Clave == "mes" && d.EsFecha);
        }

        MotorAnalisis.Catalogo("otra").Should().BeEmpty();
        MotorAnalisis.Catalogo("ventas").Select(d => d.Clave).Should().Equal("ventas", "albaranes", "pedidos", "presupuestos", "devoluciones");
    }

    [Fact]
    public async Task Lo_que_escribe_quien_consulta_va_siempre_en_parametros()
    {
        var ejecutor = new Ejecutor();
        var malo = "x'); DROP TABLE facturacion.factura; --";
        await new MotorAnalisis(ejecutor, new Reloj()).ConsultarAsync(Empresa, new("ventas", ["cliente"], ["base"], Desde: Enero, Hasta: Diciembre,
            Filtros: [new("cliente", OperadorFiltro.Contiene, [malo]), new("serie", Valores: [malo]), new("provincia", OperadorFiltro.Desde, [malo])],
            Condiciones: [new("base", OperadorCondicion.Entre, 1m, 5m)]));

        var sql = ejecutor.Pedidas[0];
        sql.Texto.Should().NotContain("DROP").And.Contain("GROUPING SETS").And.Contain("HAVING");
        sql.Parametros.Should().Contain(p => p.Key == "empresa" && (Guid)p.Value == Empresa).And.Contain(p => p.Key == "hoy" && (DateOnly)p.Value == new DateOnly(2026, 3, 20));
        sql.Parametros.Select(p => p.Key).Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [InlineData("nada", "cliente", "base", null, "analisis.datos")]
    [InlineData("ventas", "color", "base", null, "analisis.dimension")]
    [InlineData("ventas", "cliente", "peso", null, "analisis.medida")]
    [InlineData("ventas", "cliente", "base", "cliente", "analisis.columna")]
    [InlineData("ventas", "cliente", "base", "color", "analisis.dimension")]
    public async Task Lo_que_no_existe_se_rechaza(string datos, string fila, string medida, string? columna, string codigo) =>
        (await ErrorDe(new(datos, [fila], [medida], columna))).Should().Be(codigo);

    [Fact]
    public async Task Los_limites_se_comprueban_antes_de_consultar()
    {
        (await ErrorDe(new("ventas", ["cliente", "articulo", "mes", "serie", "marca"]))).Should().Be("analisis.dimensiones");
        (await ErrorDe(new("ventas", ["cliente"], Fecha: "nada"))).Should().Be("analisis.fecha");
        (await ErrorDe(new("ventas", ["cliente"], Desde: Diciembre, Hasta: Enero))).Should().Be("analisis.periodo");
        (await ErrorDe(new("ventas", ["cliente"], Comparar: Comparacion.AnioAnterior))).Should().Be("analisis.comparar");
        (await ErrorDe(new("ventas", ["cliente"], Limite: 0))).Should().Be("analisis.limite");
        (await ErrorDe(new("ventas", ["cliente"], ["base"], Orden: "margen"))).Should().Be("analisis.orden");
        (await ErrorDe(new("ventas", ["cliente"], Filtros: [new("cliente", Valores: [])]))).Should().Be("analisis.filtro");
        (await ErrorDe(new("ventas", ["cliente"], Filtros: [new("pais", OperadorFiltro.Contiene, ["por"])]))).Should().Be("analisis.filtro", "se guarda «PT» y se lee «Portugal»");
        (await ErrorDe(new("ventas", ["cliente"], Condiciones: [new("base", OperadorCondicion.Entre, 1m)]))).Should().Be("analisis.condicion");
    }

    [Theory]
    [InlineData("2026-01-01", "2026-12-31", "2025-01-01", "2025-12-31", Comparacion.AnioAnterior)]
    [InlineData("2025-02-01", "2025-02-28", "2024-02-01", "2024-02-29", Comparacion.AnioAnterior)]
    [InlineData("2026-01-01", "2026-03-20", "2025-01-01", "2025-03-20", Comparacion.AnioAnterior)]
    [InlineData("2026-03-01", "2026-03-31", "2026-02-01", "2026-02-28", Comparacion.PeriodoAnterior)]
    [InlineData("2026-04-01", "2026-06-30", "2026-01-01", "2026-03-31", Comparacion.PeriodoAnterior)]
    [InlineData("2026-10-01", "2026-12-24", "2026-07-01", "2026-09-24", Comparacion.PeriodoAnterior)]
    [InlineData("2026-03-01", "2026-03-30", "2026-02-01", "2026-02-28", Comparacion.PeriodoAnterior)]
    [InlineData("2026-03-11", "2026-03-20", "2026-03-01", "2026-03-10", Comparacion.PeriodoAnterior)]
    public async Task El_periodo_de_comparacion_son_los_mismos_meses_o_los_mismos_dias(string desde, string hasta, string antes, string hastaAntes, Comparacion comparar)
    {
        var datos = await ConsultarAsync(new("ventas", ["cliente"], Desde: Fecha(desde), Hasta: Fecha(hasta), Comparar: comparar));
        (datos.DesdeAnterior, datos.HastaAnterior).Should().Be((Fecha(antes), Fecha(hastaAntes)));
    }

    [Fact]
    public async Task Cada_grupo_va_con_su_subtotal_y_lo_suyo_debajo_de_mayor_a_menor()
    {
        var datos = await ConsultarAsync(ComercialYCliente, PorComercialYCliente);

        datos.Titulo.Should().Be("Ventas por comercial y cliente");
        datos.Filas.Select(f => (f.Nivel, f.Valor.Nombre, f.Medidas[0], f.Participacion)).Should().Equal(
            (0, "Total", 1000m, 100m), (1, "Ana", 700m, 70m), (2, "Alfa", 400m, 40m), (2, "Beta", 300m, 30m), (1, "Luis", 200m, 20m), (2, "Gama", 200m, 20m), (1, "Sin comercial", 100m, 10m), (2, "Delta", 100m, 10m));
        datos.Filas[6].Valor.Clave.Should().BeNull();
        datos.Grupos.Should().Be(3);

        var alReves = await ConsultarAsync(ComercialYCliente with { Orden = "comercial" }, PorComercialYCliente);
        alReves.Filas.Where(f => f.Nivel == 1).Select(f => f.Valor.Nombre).Should().Equal(["Luis", "Ana", "Sin comercial"], "por nombre, de la Z a la A, y los que no tienen al final");
    }

    [Fact]
    public async Task Con_un_limite_los_demas_se_juntan_y_lo_que_no_se_suma_queda_sin_dato()
    {
        var datos = await ConsultarAsync(ComercialYCliente with { Limite = 1 }, PorComercialYCliente);
        datos.Filas.Where(f => f.Nivel == 1).Select(f => (f.Valor.Nombre, f.Medidas[0], f.Medidas[1], f.EsResto)).Should().Equal(("Ana", 700m, 30m, false), ("Resto (2)", 300m, null, true));
        datos.Grupos.Should().Be(3);
    }

    [Fact]
    public async Task La_clase_A_llega_hasta_el_que_cruza_el_80_por_ciento()
    {
        var datos = await ConsultarAsync(new("ventas", ["cliente"], ["base"], Abc: true),
            [[null, 1000m, 1], ["Uno", 700m, 0], ["Dos", 200m, 0], ["Tres", 60m, 0], ["Cuatro", 40m, 0]]);
        datos.Filas.Skip(1).Select(f => (f.Valor.Nombre, f.Clase, f.Acumulado)).Should().Equal(("Uno", "A", 70m), ("Dos", "A", 90m), ("Tres", "B", 96m), ("Cuatro", "C", 100m));
    }

    [Fact]
    public async Task Al_comparar_salen_tambien_los_que_solo_estan_en_el_periodo_anterior()
    {
        var consulta = new ConsultaAnalisis("ventas", ["cliente"], ["base"], Desde: Enero, Hasta: Diciembre, Comparar: Comparacion.AnioAnterior, Orden: "base", Ascendente: true, OrdenSobre: OrdenSobre.Diferencia);
        object?[][] ahora = [[null, 500m, 1], ["Sigue", 300m, 0], ["Nuevo", 200m, 0]];
        object?[][] antes = [[null, 900m, 1], ["Sigue", 250m, 0], ["Perdido", 650m, 0]];

        var datos = await ConsultarAsync(consulta, ahora, antes);
        datos.Filas.Select(f => (f.Valor.Nombre, f.Medidas[0], f.Anteriores![0])).Should().Equal(("Total", 500m, 900m), ("Perdido", 0m, 650m), ("Sigue", 300m, 250m), ("Nuevo", 200m, null));

        // En la hoja de cálculo, cada título dice de qué es, y lo que en un periodo no hubo cuenta como cero.
        var tabla = ImpresoAnalisis.Tabla(datos);
        tabla.Columnas.Select(c => c.Titulo).Should().Equal("Código cliente", "Cliente", "Base imponible", "Anterior", "Diferencia", "Variación %");
        tabla.Filas.Select(f => (f[1], f[4], f[5])).Should().Equal(("Perdido", -650m, -100m), ("Sigue", 50m, 20m), ("Nuevo", 200m, null));
        tabla.Total.Should().Equal("Total", null, 500m, 900m, -400m, -44.44m);

        // En papel, lo que sube lleva el signo, como en la pantalla.
        ImpresoAnalisis.Pdf(datos, null).Valor.Filas.Select(f => (f[3], f[4])).Should().Equal(("-650,00", "-100,00 %"), ("+50,00", "+20,00 %"), ("+200,00", ""));
    }

    [Fact]
    public async Task Una_serie_de_meses_sale_completa_hasta_hoy_y_en_orden()
    {
        object?[][] filas = [[null, 30m, 1], ["2026-03", 20m, 0], ["2026-01", 10m, 0]];
        var datos = await ConsultarAsync(new("ventas", ["mes"], ["base"], Desde: Enero, Hasta: Diciembre), filas);
        datos.Filas.Skip(1).Select(f => (f.Valor.Nombre, f.Medidas[0])).Should().Equal(("Enero 2026", 10m), ("Febrero 2026", 0m), ("Marzo 2026", 20m));

        var filtrada = await ConsultarAsync(new("ventas", ["mes"], ["base"], Desde: Enero, Hasta: Diciembre, Filtros: [new("trimestre", Valores: ["2026-1"])]), filas);
        filtrada.Filas.Should().HaveCount(3, "si se eligen las fechas, solo salen las que tienen algo");
    }

    [Fact]
    public async Task Con_una_dimension_en_columnas_cada_fila_lleva_sus_celdas_y_su_total()
    {
        // GROUPING(cliente, mes): 3 el total, 2 el total del mes, 1 el del cliente y 0 la celda.
        object?[][] filas = [[null, null, 60m, 3], [null, "2026-02", 45m, 2], [null, "2026-01", 15m, 2], ["Uno", null, 50m, 1], ["Dos", null, 10m, 1], ["Uno", "2026-02", 45m, 0], ["Uno", "2026-01", 5m, 0], ["Dos", "2026-01", 10m, 0]];
        var datos = await ConsultarAsync(new("ventas", ["cliente"], ["base"], "mes", Desde: Enero, Hasta: new(2026, 2, 28)), filas);

        datos.Columnas.Select(c => c.Nombre).Should().Equal("Enero 2026", "Febrero 2026");
        datos.Filas.Select(f => (f.Valor.Nombre, f.Celdas![0][0], f.Celdas[1][0], f.Medidas[0])).Should().Equal(("Total", 15m, 45m, 60m), ("Uno", 5m, 45m, 50m), ("Dos", 10m, null, 10m));

        var pdf = ImpresoAnalisis.Pdf(datos, " Ventas por cliente y mes ").Valor;
        pdf.Titulo.Should().Be("VENTAS POR CLIENTE Y MES");
        pdf.Columnas.Select(c => c.Titulo).Should().Equal("Cliente", "Ene.", "Feb.", "Total");
        pdf.Filas[0].Should().Equal("Uno", "5,00", "45,00", "50,00");
    }

    [Fact]
    public async Task El_impreso_lleva_los_subtotales_y_el_excel_solo_el_detalle()
    {
        var datos = await ConsultarAsync(ComercialYCliente with { Desde = Enero, Hasta = Diciembre, Filtros = [new("pais", Valores: ["PT"])] }, PorComercialYCliente);
        var pdf = ImpresoAnalisis.Pdf(datos, null).Valor;
        pdf.Subtitulo.Should().Be("Fecha de factura: del 01/01/2026 al 31/12/2026 · País: Portugal · Importes en euros");
        pdf.Filas.Should().HaveCount(7);
        pdf.Filas[0].Should().Equal("Ana", "700,00", "30,00 %", "70,00 %");
        pdf.Filas[1][0].Trim('\u00a0').Should().Be("Alfa");
        pdf.Filas[1][0].Should().StartWith("\u00a0");
        pdf.Estilos!.Take(2).Should().Equal(EstiloFilaInforme.Subtotal, "");
        pdf.Totales!.Should().Equal("Total", "1.000,00", "40,00 %", "100,00 %");

        var tabla = ImpresoAnalisis.Tabla(datos);
        tabla.Filas.Should().HaveCount(4);
        tabla.Filas[0].Should().Equal(new object?[] { null, "Ana", null, "Alfa", 400m, 35m, 40m });
        ImpresoAnalisis.Csv(tabla).Should().Contain(";Ana;;Alfa;400;35;40").And.NotContain("Total");
    }

    [Fact]
    public async Task Un_informe_que_no_cabe_en_la_hoja_lo_dice()
    {
        var datos = await ConsultarAsync(new("ventas", ["cliente"], ["base", "margen"], "mes", Desde: Enero.AddYears(-1), Hasta: Enero.AddDays(-1)), [[null, null, 0m, 0m, 3]]);
        var pdf = ImpresoAnalisis.Pdf(datos, null);
        pdf.Error.Codigo.Should().Be("analisis.impreso");
        pdf.Error.Mensaje.Should().Contain("26 columnas de cifras");
    }

    [Fact]
    public async Task Los_valores_que_se_guardan_con_una_clave_se_buscan_por_lo_que_se_lee()
    {
        var ejecutor = new Ejecutor([["Mostrador", 7L], ["Periodica", 2L], ["Albaran", 1L]]);
        var valores = await new MotorAnalisis(ejecutor, new Reloj()).ValoresAsync(Empresa, "ventas", "origen", "FACTURA perio", null, null, null);
        valores.Valor.Should().ContainSingle().Which.Valor.Nombre.Should().Be("Factura periódica");
        ejecutor.Pedidas[0].Texto.Should().NotContain("ILIKE");
    }

    private static DateOnly Fecha(string texto) => DateOnly.ParseExact(texto, "yyyy-MM-dd");
}
