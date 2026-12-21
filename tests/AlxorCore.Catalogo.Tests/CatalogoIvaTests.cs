using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>
/// El IVA de artículos y familias se comprueba contra el catálogo de la empresa: qué tipos valen para vender y para
/// comprar, cuál es el general, con cuál se compra un artículo y qué hereda uno nuevo de su familia.
/// </summary>
public sealed class CatalogoIvaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();

    private static TipoIva Tipo(string codigo, decimal porcentaje, ClaseIva clase, bool activo = true)
    {
        var tipo = TipoIva.Crear(Empresa, codigo, codigo, porcentaje, 0m, clase, clase.Repercute() ? null : "mención", Reloj).Valor;
        if (!activo)
        {
            tipo.FijarActivo(false, Reloj);
        }

        return tipo;
    }

    /// <summary>Una empresa canaria: IGIC activo y el IVA peninsular general desactivado.</summary>
    private static CatalogoIva Canaria() => CatalogoIva.De(
    [
        Tipo("IVA21", 21m, ClaseIva.Ordinario, activo: false), Tipo("IGIC3", 3m, ClaseIva.Igic), Tipo("IGIC7", 7m, ClaseIva.Igic),
        Tipo("IMPORT21", 21m, ClaseIva.Importacion), Tipo("EXPORT", 0m, ClaseIva.Exportacion),
    ]);

    [Fact]
    public void Sin_catalogo_propio_vale_el_estandar()
    {
        var iva = CatalogoIva.De([]);

        iva.Buscar(" iva10 ")!.Porcentaje.Should().Be(10m);
        iva.PorDefecto.Should().Be("IVA21");
        iva.Buscar("ISP")!.Porcentaje.Should().Be(0m);
    }

    [Fact]
    public void El_general_es_iva21_y_sin_el_el_mas_alto_ordinario_o_del_igic()
    {
        Canaria().PorDefecto.Should().Be("IGIC7");
        CatalogoIva.De([Tipo("IVA10", 10m, ClaseIva.Ordinario), Tipo("IVA4", 4m, ClaseIva.Ordinario), Tipo("IGIC20", 20m, ClaseIva.Igic)]).PorDefecto.Should().Be("IVA10");
    }

    [Theory]
    [InlineData("IGIC3", null, null)]
    [InlineData("igic7", null, null)]
    [InlineData("EXPORT", null, "impuesto.solo_venta")]
    [InlineData("IMPORT21", "impuesto.solo_compra", null)]
    [InlineData("IVA21", "impuesto.inactivo", "impuesto.inactivo")]
    [InlineData("IVA77", "impuesto.desconocido", "impuesto.desconocido")]
    public void Cada_tipo_vale_para_lo_suyo(string codigo, string? errorVenta, string? errorCompra)
    {
        var venta = Canaria().ParaVenta(codigo);
        var compra = Canaria().ParaCompra(codigo);

        (venta.EsFallo ? venta.Error.Codigo : null).Should().Be(errorVenta);
        (compra.EsFallo ? compra.Error.Codigo : null).Should().Be(errorCompra);
        if (venta.EsCorrecto)
        {
            venta.Valor.Should().Be(codigo.ToUpperInvariant());
        }
    }

    [Fact]
    public void El_que_ya_tenia_se_conserva_aunque_este_desactivado()
    {
        Canaria().ParaVenta("iva21", "IVA21").Valor.Should().Be("IVA21");
        Canaria().ParaCompra("IVA77", "IVA77").Valor.Should().Be("IVA77");
    }

    [Theory]
    [InlineData("IVA10", null, "IVA10")]
    [InlineData("IVA10", "IVA4", "IVA4")]
    [InlineData("CAJA21", null, "IVA21")]
    [InlineData("ISP", null, "ISP")]
    [InlineData("EXPORT", null, null)]
    [InlineData("REBU", null, null)]
    [InlineData("IVA77", null, null)]
    public void El_iva_de_compra_es_el_suyo_o_el_de_venta_si_tambien_se_da_en_una_compra(string venta, string? compra, string? esperado) =>
        CatalogoIva.Estandar.DeCompra(venta, compra).Should().Be(esperado);

    [Fact]
    public void Un_porcentaje_suelto_encuentra_su_tipo_ordinario_o_del_igic()
    {
        CatalogoIva.Estandar.PorPorcentaje(10m).Should().Be("IVA10");
        CatalogoIva.Estandar.PorPorcentaje(0m).Should().Be("IVA0");
        CatalogoIva.Estandar.PorPorcentaje(12m).Should().BeNull("el 12 % es la compensación del REAGP, no un tipo ordinario");
        Canaria().PorPorcentaje(3m).Should().Be("IGIC3");
        Canaria().PorPorcentaje(21m).Should().BeNull("el ordinario está desactivado y el otro es de importación");
    }

    private sealed class CatalogoFalso(CatalogoIva iva, string general) : ICatalogoIvaEmpresa
    {
        public Task<CatalogoIva> ObtenerAsync(CancellationToken ct = default) => Task.FromResult(iva);

        public Task<string> GeneralAsync(CancellationToken ct = default) => Task.FromResult(general);
    }

    private sealed class FamiliasFalsas(FamiliaDto familia) : IConsultaFamilias
    {
        public Task<FamiliaDto?> ObtenerAsync(Guid familiaId, CancellationToken ct = default) => Task.FromResult(familiaId == familia.Id ? familia : null);
    }

    private static FamiliaDto Familia(string? venta, string? compra) =>
        new(Guid.NewGuid(), "Fruta", "FRU", null, true, "Fruta", 0, CodigoIvaEfectivo: venta, CodigoIvaCompraEfectivo: compra);

    private static DatosProducto Datos(FamiliaDto familia, string? venta = null, string? compra = null) =>
        new("Pera", 1m, CodigoIva: venta, FamiliaId: familia.Id, CodigoIvaCompra: compra);

    [Fact]
    public async Task Un_articulo_nuevo_sin_iva_toma_el_de_su_familia()
    {
        var familia = Familia("IVA4", "IVA10");

        var r = await FiscalidadArticulo.ResolverAsync(new CatalogoFalso(CatalogoIva.Estandar, "IVA21"), new FamiliasFalsas(familia), Datos(familia), null, default);

        r.Valor.CodigoIva.Should().Be("IVA4");
        r.Valor.CodigoIvaCompra.Should().Be("IVA10");
    }

    [Fact]
    public async Task Lo_indicado_manda_y_no_arrastra_el_iva_de_compra_de_la_familia()
    {
        var familia = Familia("IVA4", "IVA10");

        var r = await FiscalidadArticulo.ResolverAsync(new CatalogoFalso(CatalogoIva.Estandar, "IVA21"), new FamiliasFalsas(familia), Datos(familia, venta: "iva21"), null, default);

        r.Valor.CodigoIva.Should().Be("IVA21");
        r.Valor.CodigoIvaCompra.Should().BeNull();
    }

    [Fact]
    public async Task Si_el_iva_de_la_familia_no_existe_en_la_empresa_se_toma_el_general()
    {
        // La familia es del grupo: la rellenó una empresa peninsular y el artículo lo crea la canaria.
        var familia = Familia("IVA4", null);

        var r = await FiscalidadArticulo.ResolverAsync(new CatalogoFalso(Canaria(), "IGIC7"), new FamiliasFalsas(familia), Datos(familia), null, default);

        r.Valor.CodigoIva.Should().Be("IGIC7");
    }

    [Fact]
    public async Task Al_editar_sin_indicar_iva_se_queda_el_que_tenia()
    {
        var familia = Familia("IVA4", "IVA10");
        var actual = Producto.Crear(Guid.NewGuid(), null, "Pera", TipoProducto.Bien, 1m, 0.5m, "IVA10", "kg", Reloj).Valor;

        var r = await FiscalidadArticulo.ResolverAsync(new CatalogoFalso(CatalogoIva.Estandar, "IVA21"), new FamiliasFalsas(familia), Datos(familia), actual, default);

        r.Valor.CodigoIva.Should().Be("IVA10");
        r.Valor.CodigoIvaCompra.Should().BeNull();
    }

    [Theory]
    [InlineData("IGIC7", ClaseIva.Ordinario, "tipoiva.igic_clase")]
    [InlineData("CANARIAS7", ClaseIva.Igic, "tipoiva.igic_codigo")]
    [InlineData("IGIC7", ClaseIva.Igic, null)]
    public void El_prefijo_igic_y_la_clase_van_juntos(string codigo, ClaseIva clase, string? error)
    {
        var r = TipoIva.Crear(Empresa, codigo, "Canarias", 7m, 0m, clase, null, Reloj);

        (r.EsFallo ? r.Error.Codigo : null).Should().Be(error);
    }

    [Fact]
    public void Los_tipos_canarios_son_validos_y_el_siete_es_el_primero()
    {
        TipoIva.PredeterminadosCanarias.Should().OnlyContain(p => TipoIva.Crear(Empresa, p.Codigo, p.Nombre, p.Porcentaje, p.Recargo, p.Clase, p.Mencion, Reloj).EsCorrecto);
        TipoIva.PredeterminadosCanarias[0].Codigo.Should().Be("IGIC7");
        TipoIva.Predeterminados.Should().NotContain(p => p.Clase == ClaseIva.Igic, "no se siembran solos");
    }

    [Theory]
    [InlineData(new[] { "IVA21", "EXPORT" }, "IVA")]
    [InlineData(new[] { "IGIC7", "IGIC3" }, "IGIC")]
    [InlineData(new[] { "IGIC7", "IVA21" }, "Impuestos")]
    [InlineData(new string[0], "IVA")]
    public void El_impuesto_de_un_documento_sale_de_los_codigos_de_sus_lineas(string[] codigos, string nombre) =>
        Impuesto.NombreDe(codigos).Should().Be(nombre);
}
