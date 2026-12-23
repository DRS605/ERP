using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>Lo que fija una familia, lo que hereda y lo que reciben de ella sus artículos.</summary>
public class FamiliaValoresDefectoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    private static Familia Nueva(ValoresFamilia? valores = null, Guid? padre = null)
    {
        var f = Familia.Crear(Grupo, "Bebidas", padre, "BEB", Reloj).Valor;
        f.EstablecerValores(valores ?? new ValoresFamilia(), Reloj).EsCorrecto.Should().BeTrue();
        return f;
    }

    [Fact]
    public void Establece_los_valores_y_normaliza_los_textos()
    {
        var prov = Guid.NewGuid();
        var f = Nueva(new ValoresFamilia("iva21", " iva10 ", prov, 35.456m, " BEB- ", ClaseArticulo.MateriaPrima, " kg ", true, SeguimientoArticulo.Lote, true, false, "2009.11.99", "es"));

        f.Valores.Should().Be(new ValoresFamilia("IVA21", "IVA10", prov, 35.46m, "BEB-", ClaseArticulo.MateriaPrima, "kg", true, SeguimientoArticulo.Lote, true, false, "20091199", "ES"));
    }

    [Fact]
    public void Lo_vacio_es_heredar()
    {
        var f = Nueva(new ValoresFamilia("IVA10", ProveedorHabitualId: Guid.NewGuid(), MargenObjetivo: 50m));
        f.EstablecerValores(new ValoresFamilia("  ", "", Guid.Empty, null, " ", null, "", null, null, null, null, " ", ""), Reloj).EsCorrecto.Should().BeTrue();

        f.Valores.Should().Be(new ValoresFamilia());
    }

    public static TheoryData<ValoresFamilia, string> NoValidos() => new()
    {
        { new ValoresFamilia(MargenObjetivo: 100m), "familia.margen_no_valido" },
        { new ValoresFamilia(MargenObjetivo: -1m), "familia.margen_no_valido" },
        { new ValoresFamilia(ComisionVenta: 100.5m), "familia.comision_no_valida" },
        { new ValoresFamilia(ComisionVenta: -1m), "familia.comision_no_valida" },
        { new ValoresFamilia(PrefijoArticulos: "CIT1"), "familia.prefijo_no_valido" },
        { new ValoresFamilia(PrefijoArticulos: new string('A', 21)), "familia.prefijo_no_valido" },
        { new ValoresFamilia(CodigoIntrastat: "123"), "familia.intrastat_no_valido" },
        { new ValoresFamilia(CodigoIntrastat: "2009119A"), "familia.intrastat_no_valido" },
        { new ValoresFamilia(PaisOrigen: "ESP"), "familia.pais_no_valido" },
        { new ValoresFamilia(Clase: ClaseArticulo.Servicio, ControlarStock: true), "familia.servicio_con_stock" },
        { new ValoresFamilia(Clase: ClaseArticulo.Servicio, Seguimiento: SeguimientoArticulo.Lote), "familia.servicio_con_stock" },
        { new ValoresFamilia(ControlarStock: false, Seguimiento: SeguimientoArticulo.Serie), "familia.seguimiento_sin_stock" },
        { new ValoresFamilia(Clase: (ClaseArticulo)99), "familia.clase_no_valida" },
        { new ValoresFamilia(Seguimiento: SeguimientoArticulo.Lote, VidaUtilDias: 0), "lote.vida_util_no_valida" },
        { new ValoresFamilia(Seguimiento: SeguimientoArticulo.Lote, VidaUtilDias: 30, DiasMinimosVida: 30), "lote.dias_minimos_no_validos" },
        { new ValoresFamilia(Seguimiento: SeguimientoArticulo.Ninguno, VidaUtilDias: 30), "familia.reglas_sin_lote" },
        { new ValoresFamilia(ControlarStock: false, SalidaLotes: OrdenSalidaLote.Antiguedad), "familia.reglas_sin_lote" },
    };

    [Theory]
    [MemberData(nameof(NoValidos))]
    public void Un_valor_que_no_vale_se_rechaza_y_no_cambia_nada(ValoresFamilia valores, string codigo)
    {
        var f = Nueva(new ValoresFamilia("IVA4"));

        f.EstablecerValores(valores, Reloj).Error.Codigo.Should().Be(codigo);
        f.Valores.Should().Be(new ValoresFamilia("IVA4"));
    }

    [Fact]
    public void Cada_valor_sale_de_la_familia_mas_cercana_que_lo_fija()
    {
        var proveedor = Guid.NewGuid();
        var efectivos = ValoresFamilia.Heredar([
            new ValoresFamilia(MargenObjetivo: 20m),
            new ValoresFamilia("IVA10", MargenObjetivo: 30m, Seguimiento: SeguimientoArticulo.Lote, ComisionVenta: 0m),
            new ValoresFamilia("IVA21", "IVA4", proveedor, ControlarStock: true, PrefijoArticulos: "ALI", ComisionVenta: 4m),
        ]);

        // Una comisión de cero también se fija: la de arriba ya no vale.
        efectivos.Should().Be(new ValoresFamilia("IVA10", "IVA4", proveedor, 20m, "ALI", null, null, true, SeguimientoArticulo.Lote, ComisionVenta: 0m));
    }

    [Fact]
    public void Una_subfamilia_de_servicios_no_hereda_las_existencias_ni_el_lote()
    {
        var efectivos = ValoresFamilia.Heredar([new ValoresFamilia(Clase: ClaseArticulo.Servicio), new ValoresFamilia(ControlarStock: true, Seguimiento: SeguimientoArticulo.Lote)]);

        (efectivos.ControlarStock, efectivos.Seguimiento).Should().Be((false, null));
    }

    [Fact]
    public void Sin_control_de_stock_no_se_hereda_el_lote() =>
        ValoresFamilia.Heredar([new ValoresFamilia(ControlarStock: false), new ValoresFamilia(ControlarStock: true, Seguimiento: SeguimientoArticulo.Lote)])
            .Seguimiento.Should().BeNull();

    [Fact]
    public void Actualizar_sin_codigo_conserva_el_que_tiene()
    {
        var f = Nueva();
        f.Actualizar("Refrescos", null, " De verano ", Reloj).EsCorrecto.Should().BeTrue();

        (f.Nombre, f.Codigo, f.Observaciones).Should().Be(("Refrescos", "BEB", "De verano"));
        f.Actualizar("Refrescos", "A\tB", null, Reloj).Error.Codigo.Should().Be("familia.codigo_no_valido");
    }

    private static Producto Articulo(TipoProducto tipo = TipoProducto.Bien, bool stock = false, string? intrastat = null, Guid? proveedor = null)
    {
        var p = Producto.Crear(Grupo, "A1", "Naranja", tipo, 1m, 0.5m, "IVA21", "kg", Reloj, proveedor, stock).Valor;
        p.EstablecerFichaLogistica(null, null, null, null, null, null, intrastat);
        return p;
    }

    private static readonly ValorDeFamilia[] Todos = Enum.GetValues<ValorDeFamilia>();

    [Fact]
    public void Aplicar_pone_lo_que_fija_la_familia_y_respeta_lo_que_el_articulo_ya_tiene()
    {
        var suyo = Guid.NewGuid();
        var articulo = Articulo(intrastat: "08051022", proveedor: suyo);
        var valores = new ValoresFamilia("IVA4", null, Guid.NewGuid(), Clase: ClaseArticulo.MateriaPrima, ControlarStock: true, Seguimiento: SeguimientoArticulo.Lote,
            CodigoIntrastat: "08055010", PaisOrigen: "ES");

        var cambios = articulo.CambiosDeFamilia(valores, Todos, sobrescribir: false);
        cambios.Select(c => c.Valor).Should().BeEquivalentTo(
            [ValorDeFamilia.IvaVenta, ValorDeFamilia.Clase, ValorDeFamilia.ControlStock, ValorDeFamilia.Trazabilidad, ValorDeFamilia.PaisOrigen],
            "el proveedor y el código Intrastat ya los tenía puestos");

        articulo.PonerDeFamilia(cambios, Reloj);
        (articulo.CodigoIva, articulo.Clase, articulo.Tipo, articulo.ControlarStock, articulo.Seguimiento, articulo.PaisOrigen, articulo.CodigoIntrastat, articulo.ProveedorHabitualId)
            .Should().Be(("IVA4", ClaseArticulo.MateriaPrima, TipoProducto.Bien, true, SeguimientoArticulo.Lote, "ES", "08051022", suyo));
        articulo.CambiosDeFamilia(valores, Todos, sobrescribir: false).Should().BeEmpty("ya está todo puesto");
        articulo.CambiosDeFamilia(valores, Todos, sobrescribir: true).Select(c => c.Valor).Should().BeEquivalentTo([ValorDeFamilia.Proveedor, ValorDeFamilia.Intrastat]);
    }

    [Fact]
    public void Un_servicio_no_recibe_existencias_ni_datos_de_genero()
    {
        var cambios = Articulo(TipoProducto.Servicio).CambiosDeFamilia(
            new ValoresFamilia(ControlarStock: true, Seguimiento: SeguimientoArticulo.Lote, CodigoIntrastat: "08055010", PaisOrigen: "ES"), Todos, true);

        cambios.Should().BeEmpty();
    }

    [Fact]
    public void Dejar_de_llevar_stock_quita_el_lote()
    {
        var articulo = Producto.Crear(Grupo, "A1", "Naranja", TipoProducto.Bien, 1m, 0m, "IVA4", "kg", Reloj, controlarStock: true, seguimiento: SeguimientoArticulo.Lote).Valor;
        articulo.PonerDeFamilia(articulo.CambiosDeFamilia(new ValoresFamilia(ControlarStock: false), Todos, false), Reloj);

        (articulo.ControlarStock, articulo.Seguimiento).Should().Be((false, SeguimientoArticulo.Ninguno));
    }

    [Fact]
    public void Completar_un_alta_toma_de_la_familia_lo_que_no_trae()
    {
        var familia = new ValoresFamilia(Clase: ClaseArticulo.Envase, Unidad: "ud", ControlarStock: true, Seguimiento: SeguimientoArticulo.Lote, SeVende: false, PaisOrigen: "PT");

        var d = ResolverFamilia.Completar(new DatosProducto("Caja", 1m, SeCompra: true), familia);
        (d.Clase, d.Tipo, d.Unidad, d.ControlarStock, d.Seguimiento, d.SeVende, d.SeCompra, d.PaisOrigen)
            .Should().Be((ClaseArticulo.Envase, TipoProducto.Bien, "ud", true, SeguimientoArticulo.Lote, false, true, "PT"));

        // Lo que trae manda, y un servicio en una familia de género no lleva existencias.
        var servicio = ResolverFamilia.Completar(new DatosProducto("Montaje", 1m, Tipo: TipoProducto.Servicio), familia);
        (servicio.Clase, servicio.Tipo, servicio.ControlarStock, servicio.Seguimiento, servicio.PaisOrigen)
            .Should().Be((null, TipoProducto.Servicio, false, SeguimientoArticulo.Ninguno, null));

        // La ficha ya trae resuelto lo de la familia: lo que falta es que se ha quitado.
        var ficha = ResolverFamilia.Completar(new DatosProducto("Caja", 1m, Clase: ClaseArticulo.Envase, HeredarDeFamilia: false), familia);
        (ficha.ControlarStock, ficha.PaisOrigen, ficha.SeVende).Should().Be((false, null, true));
    }

    [Fact]
    public void La_vida_util_y_el_orden_de_salida_tambien_salen_de_la_familia()
    {
        var efectivos = ValoresFamilia.Heredar([
            new ValoresFamilia(DiasMinimosVida: 20),
            new ValoresFamilia(ControlarStock: true, Seguimiento: SeguimientoArticulo.Lote, VidaUtilDias: 90, DiasMinimosVida: 45, SalidaLotes: OrdenSalidaLote.Antiguedad),
        ]);
        (efectivos.VidaUtilDias, efectivos.DiasMinimosVida, efectivos.SalidaLotes).Should().Be((90, 20, OrdenSalidaLote.Antiguedad));

        var alta = ResolverFamilia.Completar(new DatosProducto("Zumo", 1m, Tipo: TipoProducto.Bien), efectivos);
        (alta.VidaUtilDias, alta.DiasMinimosVida, alta.SalidaLotes).Should().Be((90, 20, OrdenSalidaLote.Antiguedad));

        var articulo = Articulo(stock: true);
        articulo.PonerDeFamilia(articulo.CambiosDeFamilia(efectivos, Todos, sobrescribir: false), Reloj);
        (articulo.Seguimiento, articulo.VidaUtilDias, articulo.DiasMinimosVida, articulo.SalidaLotes).Should().Be((SeguimientoArticulo.Lote, 90, 20, OrdenSalidaLote.Antiguedad));
        articulo.CambiosDeFamilia(efectivos, Todos, sobrescribir: true).Should().BeEmpty();

        // Si deja de ir por lote, no queda nada de sus reglas.
        ValoresFamilia.Heredar([new ValoresFamilia(Seguimiento: SeguimientoArticulo.Ninguno), efectivos]).VidaUtilDias.Should().BeNull();
    }

    [Fact]
    public void Las_reglas_de_lote_del_articulo_se_validan_y_se_quitan_sin_lote()
    {
        var articulo = Producto.Crear(Grupo, "A1", "Naranja", TipoProducto.Bien, 1m, 0m, "IVA4", "kg", Reloj, controlarStock: true, seguimiento: SeguimientoArticulo.Lote).Valor;
        articulo.EstablecerReglasLote(new ReglasLote(30, 40), Reloj).Error.Codigo.Should().Be("lote.dias_minimos_no_validos");
        articulo.EstablecerReglasLote(new ReglasLote(0), Reloj).Error.Codigo.Should().Be("lote.vida_util_no_valida");
        articulo.EstablecerReglasLote(new ReglasLote(null, 0), Reloj).EsCorrecto.Should().BeTrue();
        articulo.DiasMinimosVida.Should().BeNull("cero días es no pedir ninguno");
        articulo.EstablecerReglasLote(new ReglasLote(30, 10, OrdenSalidaLote.Antiguedad), Reloj).EsCorrecto.Should().BeTrue();

        articulo.PonerDeFamilia(articulo.CambiosDeFamilia(new ValoresFamilia(Seguimiento: SeguimientoArticulo.Ninguno), Todos, true), Reloj);
        (articulo.VidaUtilDias, articulo.DiasMinimosVida, articulo.SalidaLotes).Should().Be((null, null, OrdenSalidaLote.Caducidad));
    }

    [Fact]
    public void Sin_familia_el_alta_toma_los_valores_de_siempre()
    {
        var d = ResolverFamilia.Completar(new DatosProducto("Consultoría", 1m), (ValoresFamilia?)null);

        (d.Tipo, d.ControlarStock, d.Seguimiento, d.SeVende, d.SeCompra).Should().Be((TipoProducto.Servicio, false, SeguimientoArticulo.Ninguno, true, true));
    }
}
