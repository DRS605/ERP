using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Terceros.Dominio;
using AlxorCore.Tesoreria.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>T7e2b: filtros, orden, grupos y totales del informe de riesgo de clientes, y su impreso y CSV.</summary>
public class InformeRiesgoClientesTests
{
    private static readonly Guid Luis = Guid.NewGuid();
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Vegas = Guid.NewGuid();

    private static LineaInformeRiesgoDto L(
        string codigo, string nombre, decimal riesgo, decimal? limite = 1000m, decimal vencido = 0m, int dias = 0,
        Guid? comercial = null, string? nombreComercial = null, Guid? zona = null, string? nombreZona = null, string? tipo = null,
        bool activo = true, NivelBloqueo? bloqueo = null, decimal servido = 0m, decimal sinServir = 0m)
    {
        var (disponible, porcentaje, estado) = CalculoRiesgoClientes.Situacion(limite, riesgo);
        return new LineaInformeRiesgoDto(Guid.NewGuid(), codigo, nombre, "Badajoz", comercial, nombreComercial, zona, nombreZona, tipo, activo,
            limite, 0m, vencido, dias, riesgo - vencido, 0m, 0m, servido, sinServir, riesgo, disponible, porcentaje, riesgo, estado,
            bloqueo, bloqueo is null ? null : "Impagos");
    }

    private static readonly LineaInformeRiesgoDto Superado = L("10", "Frutas Guadiana SL", 1500m, vencido: 600m, dias: 45, comercial: Luis, nombreComercial: "Luis Pardo",
        zona: Vegas, nombreZona: "Vegas Bajas", tipo: "Mayorista", bloqueo: NivelBloqueo.Bloqueo, servido: 100m);
    private static readonly LineaInformeRiesgoDto Cerca = L("2", "Bar La Plaza", 850m, vencido: 50m, dias: 90, comercial: Ana, nombreComercial: "Ana Vega", tipo: "Hostelería");
    private static readonly LineaInformeRiesgoDto Holgado = L("3", "Almacenes Zafra SA", 200m, comercial: Luis, nombreComercial: "Luis Pardo", zona: Vegas, nombreZona: "Vegas Bajas", tipo: "mayorista");
    private static readonly LineaInformeRiesgoDto SinLimite = L("A7", "Ayuntamiento de Mérida", 300m, limite: null, vencido: 300m, dias: 10, sinServir: 40m);
    private static readonly LineaInformeRiesgoDto Baja = L("4", "Cerrado SL", 100m, vencido: 100m, dias: 400, comercial: Ana, nombreComercial: "Ana Vega", activo: false);

    private static readonly LineaInformeRiesgoDto[] Todos = [Holgado, SinLimite, Baja, Cerca, Superado];

    private static IEnumerable<string> Nombres(ComposicionInformeRiesgo c) => c.Grupos.SelectMany(g => g.Clientes).Select(l => l.Nombre);

    [Fact]
    public void Sin_filtros_deja_fuera_las_bajas_y_ordena_del_mas_comprometido_al_menos()
    {
        var c = ConsultarInformeRiesgoClientes.Componer(Todos, new FiltroInformeRiesgo());

        c.Grupos.Should().ContainSingle().Which.Nombre.Should().Be("Todos los clientes");
        Nombres(c).Should().Equal("Frutas Guadiana SL", "Bar La Plaza", "Almacenes Zafra SA", "Ayuntamiento de Mérida");
        c.Totales.Clientes.Should().Be(4);
        c.Totales.Limite.Should().Be(3000m, "el límite solo suma el de los que lo tienen");
        c.Totales.Riesgo.Should().Be(2850m);
        c.Totales.Vencido.Should().Be(950m);
        c.Totales.ServidoSinFacturar.Should().Be(100m);
        c.Totales.PedidoSinServir.Should().Be(40m);
        c.Totales.Superados.Should().Be(1);
        c.Totales.CercaDelLimite.Should().Be(1);
        c.Totales.ConVencido.Should().Be(3);
        c.Totales.Bloqueados.Should().Be(1);
    }

    [Fact]
    public void Filtra_por_comercial_zona_y_tipo_y_por_los_que_no_tienen()
    {
        Nombres(ConsultarInformeRiesgoClientes.Componer(Todos, new FiltroInformeRiesgo(ComercialId: Luis)))
            .Should().BeEquivalentTo("Frutas Guadiana SL", "Almacenes Zafra SA");
        Nombres(ConsultarInformeRiesgoClientes.Componer(Todos, new FiltroInformeRiesgo(ComercialId: Guid.Empty)))
            .Should().Equal("Ayuntamiento de Mérida");
        Nombres(ConsultarInformeRiesgoClientes.Componer(Todos, new FiltroInformeRiesgo(ZonaId: Guid.Empty)))
            .Should().BeEquivalentTo("Bar La Plaza", "Ayuntamiento de Mérida");
        Nombres(ConsultarInformeRiesgoClientes.Componer(Todos, new FiltroInformeRiesgo(Tipo: " MAYORISTA ")))
            .Should().BeEquivalentTo("Frutas Guadiana SL", "Almacenes Zafra SA");
        Nombres(ConsultarInformeRiesgoClientes.Componer(Todos, new FiltroInformeRiesgo(Tipo: FiltroInformeRiesgo.SinAsignar)))
            .Should().Equal("Ayuntamiento de Mérida");
    }

    [Fact]
    public void Filtra_por_estado_vencido_limite_bloqueo_minimos_y_bajas()
    {
        Nombres(ConsultarInformeRiesgoClientes.Componer(Todos, new FiltroInformeRiesgo(Estados: [EstadoRiesgo.Superado, EstadoRiesgo.CercaDelLimite])))
            .Should().Equal("Frutas Guadiana SL", "Bar La Plaza");
        Nombres(ConsultarInformeRiesgoClientes.Componer(Todos, new FiltroInformeRiesgo(SoloConVencido: true)))
            .Should().BeEquivalentTo("Frutas Guadiana SL", "Bar La Plaza", "Ayuntamiento de Mérida");
        Nombres(ConsultarInformeRiesgoClientes.Componer(Todos, new FiltroInformeRiesgo(SoloConLimite: true)))
            .Should().NotContain("Ayuntamiento de Mérida");
        Nombres(ConsultarInformeRiesgoClientes.Componer(Todos, new FiltroInformeRiesgo(SoloBloqueados: true)))
            .Should().Equal("Frutas Guadiana SL");
        Nombres(ConsultarInformeRiesgoClientes.Componer(Todos, new FiltroInformeRiesgo(RiesgoMinimo: 850m)))
            .Should().Equal("Frutas Guadiana SL", "Bar La Plaza");
        Nombres(ConsultarInformeRiesgoClientes.Componer(Todos, new FiltroInformeRiesgo(DiasVencidoMinimo: 45)))
            .Should().Equal("Frutas Guadiana SL", "Bar La Plaza");
        Nombres(ConsultarInformeRiesgoClientes.Componer(Todos, new FiltroInformeRiesgo(IncluirBajas: true, DiasVencidoMinimo: 100)))
            .Should().Equal("Cerrado SL");
    }

    [Theory]
    [InlineData(OrdenRiesgo.Riesgo, new[] { "Frutas Guadiana SL", "Bar La Plaza", "Ayuntamiento de Mérida", "Almacenes Zafra SA" })]
    [InlineData(OrdenRiesgo.Vencido, new[] { "Frutas Guadiana SL", "Ayuntamiento de Mérida", "Bar La Plaza", "Almacenes Zafra SA" })]
    [InlineData(OrdenRiesgo.Antiguedad, new[] { "Bar La Plaza", "Frutas Guadiana SL", "Ayuntamiento de Mérida", "Almacenes Zafra SA" })]
    [InlineData(OrdenRiesgo.Nombre, new[] { "Almacenes Zafra SA", "Ayuntamiento de Mérida", "Bar La Plaza", "Frutas Guadiana SL" })]
    [InlineData(OrdenRiesgo.Codigo, new[] { "Bar La Plaza", "Almacenes Zafra SA", "Frutas Guadiana SL", "Ayuntamiento de Mérida" })]
    public void Ordena_como_se_pide(OrdenRiesgo orden, string[] esperado) =>
        Nombres(ConsultarInformeRiesgoClientes.Componer(Todos, new FiltroInformeRiesgo(Orden: orden))).Should().Equal(esperado);

    [Fact]
    public void Agrupa_por_comercial_con_subtotales_y_los_que_no_tienen_al_final()
    {
        var c = ConsultarInformeRiesgoClientes.Componer(Todos, new FiltroInformeRiesgo(Agrupar: AgrupacionRiesgo.Comercial));

        c.Grupos.Select(g => g.Nombre).Should().Equal("Ana Vega", "Luis Pardo", "Sin comercial");
        var luis = c.Grupos.Single(g => g.Nombre == "Luis Pardo");
        luis.Clave.Should().Be(Luis.ToString());
        luis.Clientes.Select(l => l.Nombre).Should().Equal("Frutas Guadiana SL", "Almacenes Zafra SA");
        luis.Totales.Riesgo.Should().Be(1700m);
        luis.Totales.Limite.Should().Be(2000m);
        c.Grupos.Single(g => g.Nombre == "Sin comercial").Clave.Should().Be("sin");
        c.Totales.Riesgo.Should().Be(c.Grupos.Sum(g => g.Totales.Riesgo));
    }

    [Fact]
    public void Agrupa_por_estado_de_lo_peor_a_lo_mejor_y_por_tipo_sin_distinguir_mayusculas()
    {
        ConsultarInformeRiesgoClientes.Componer(Todos, new FiltroInformeRiesgo(Agrupar: AgrupacionRiesgo.Estado))
            .Grupos.Select(g => g.Nombre).Should().Equal("Límite superado", "Cerca del límite", "Holgado", "Sin límite");

        var tipos = ConsultarInformeRiesgoClientes.Componer(Todos, new FiltroInformeRiesgo(Agrupar: AgrupacionRiesgo.Tipo)).Grupos;
        tipos.Select(g => (g.Nombre, g.Totales.Clientes)).Should().Equal(("Hostelería", 1), ("Mayorista", 2), ("Sin tipo", 1));
    }

    private static InformeRiesgoClientesDto Informe(FiltroInformeRiesgo filtro, bool servido = true, bool pedidos = false, params string[] filtros)
    {
        var c = ConsultarInformeRiesgoClientes.Componer(Todos, filtro);
        return new InformeRiesgoClientesDto(new DateOnly(2026, 12, 21), servido, pedidos, filtro.Agrupar, filtros, c.Grupos, c.Totales);
    }

    [Fact]
    public void El_impreso_lleva_cabecera_y_subtotal_por_grupo_y_quita_la_columna_del_grupo()
    {
        var pdf = ImpresoInformeRiesgo.Pdf(Informe(new FiltroInformeRiesgo(Agrupar: AgrupacionRiesgo.Comercial), filtros: "Con vencido"));

        pdf.Titulo.Should().Be("RIESGO DE CLIENTES");
        pdf.Subtitulo.Should().Be("A 21/12/2026 · Con vencido · (*) no suma al riesgo");
        pdf.Columnas.Select(c => c.Titulo).Should().Equal(
            "Código", "Cliente", "Zona", "Límite", "Vencido", "Días", "Por vencer", "Servido sin fact.", "Pedido sin servir*",
            "Riesgo", "Disponible", "% cons.", "Estado");
        pdf.Columnas.Should().OnlyContain(c => c.Peso == null || c.Peso > 0f);

        pdf.Estilos!.Count(e => e == EstiloFilaInforme.Grupo).Should().Be(3);
        pdf.Estilos!.Count(e => e == EstiloFilaInforme.Subtotal).Should().Be(3);
        pdf.Filas[0][0].Should().Be("Ana Vega · 1 cliente");
        var frutas = pdf.Filas.Single(f => f[1] == "Frutas Guadiana SL");
        frutas.Should().Equal("10", "Frutas Guadiana SL", "Vegas Bajas", "1.000,00", "600,00", "45", "900,00", "100,00", "0,00",
            "1.500,00", "-500,00", "150,0 %", "Límite superado · Bloqueado");
        pdf.Filas.Single(f => f[1] == "Ayuntamiento de Mérida")[3].Should().Be("Sin límite");
        pdf.Filas.Single(f => f[1] == "Ayuntamiento de Mérida")[12].Should().BeEmpty("«Sin límite» ya está en la columna Límite");
        pdf.Filas.Single(f => f[1] == "Total Luis Pardo · 2 clientes")[9].Should().Be("1.700,00");
        pdf.Totales.Should().HaveCount(pdf.Columnas.Count);
        pdf.Totales![1].Should().Be("Total · 4 clientes");
        pdf.Totales[12].Should().Be("1 superado");
    }

    [Fact]
    public void Sin_agrupar_no_hay_cabeceras_y_las_bajas_se_marcan()
    {
        var pdf = ImpresoInformeRiesgo.Pdf(Informe(new FiltroInformeRiesgo(IncluirBajas: true), servido: true, pedidos: true));

        pdf.Subtitulo.Should().Be("A 21/12/2026");
        pdf.Columnas.Select(c => c.Titulo).Should().Contain(["Comercial", "Zona", "Servido sin fact.", "Pedido sin servir"]);
        pdf.Estilos.Should().OnlyContain(e => e == string.Empty);
        pdf.Filas.Should().Contain(f => f[1] == "Cerrado SL (baja)");
    }

    [Fact]
    public void El_csv_lleva_una_fila_por_cliente_con_decimales_con_coma_y_textos_escapados()
    {
        var raro = L("9", "Hermanos; García \"Los Chatos\"", 10m, tipo: "Mayorista");
        var c = ConsultarInformeRiesgoClientes.Componer([raro, Superado], new FiltroInformeRiesgo(Agrupar: AgrupacionRiesgo.Tipo));
        var csv = ImpresoInformeRiesgo.Csv(new InformeRiesgoClientesDto(new DateOnly(2026, 12, 21), true, true, AgrupacionRiesgo.Tipo, [], c.Grupos, c.Totales));
        var lineas = csv.TrimEnd('\n').Split('\n');

        lineas.Should().HaveCount(3);
        lineas[0].Should().StartWith("Grupo;Código;Cliente;Población;Comercial;Zona;Tipo;Activo;Límite;");
        lineas[0].Split(';').Should().HaveCount(24);
        lineas[1].Should().Be("Mayorista;10;Frutas Guadiana SL;Badajoz;Luis Pardo;Vegas Bajas;Mayorista;Sí;1.000,00;0,00;600,00;45;900,00;0,00;0,00;100,00;0,00;1.500,00;-500,00;150,0;1.500,00;Límite superado;Bloqueo;Impagos");
        lineas[2].Should().StartWith("Mayorista;9;\"Hermanos; García \"\"Los Chatos\"\"\";");
        ImpresoInformeRiesgo.NombreArchivo(new InformeRiesgoClientesDto(new DateOnly(2026, 12, 21), true, true, AgrupacionRiesgo.Ninguna, [], [], c.Totales), "csv")
            .Should().Be("riesgo-clientes-20261221.csv");
    }
}
