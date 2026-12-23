using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>Los datos de la ficha que se importan, se exportan y se cambian en bloque.</summary>
public sealed class CamposArticuloTests
{
    private static MaestrosDeFicha Maestros(params MaestroEscrito[] proveedores) =>
        new(CatalogoIva.Estandar, new IndiceDeFamilias([]), new IndiceDeMaestro(proveedores), new IndiceDeMaestro([]), [], new Dictionary<Guid, MercanciaPeligrosa>());

    private static CampoArticulo Campo(string clave) => CamposArticulo.Todos.Single(c => c.Clave == clave);

    private static EdicionArticulo Editar(params (string Clave, string? Valor)[] valores)
    {
        var e = new EdicionArticulo(null, Maestros());
        foreach (var campo in CamposArticulo.Todos)
        {
            foreach (var (_, valor) in valores.Where(v => v.Clave == campo.Clave))
            {
                campo.Poner(e, valor).Should().BeNull();
            }
        }

        e.Cerrar();
        return e;
    }

    [Fact]
    public void Cada_dato_tiene_su_clave_y_ningun_titulo_vale_para_dos()
    {
        CamposArticulo.Todos.Select(c => c.Clave).Should().OnlyHaveUniqueItems();
        CamposArticulo.Todos.Select(c => CamposArticulo.Titulo(c.Nombre)).Should().OnlyHaveUniqueItems();
        // «Descripción» es el nombre o, si ya hay columna de nombre, la descripción comercial.
        CamposArticulo.Todos.SelectMany(c => c.Titulos).GroupBy(t => t).Where(g => g.Count() > 1).Select(g => g.Key).Should().Equal("descripcion");
        CamposArticulo.Todos.SelectMany(c => c.Titulos).Should().OnlyContain(t => t == CamposArticulo.Titulo(t), "se comparan sin tildes, signos ni mayúsculas");
    }

    [Fact]
    public void Lo_que_se_puede_exportar_se_reconoce_por_su_nombre()
    {
        foreach (var campo in CamposArticulo.Todos)
        {
            CamposArticulo.Todos.Where(c => c != campo).Should().NotContain(c => c.Titulos.Contains(CamposArticulo.Titulo(campo.Nombre)), campo.Nombre);
        }
    }

    [Theory]
    [InlineData("12,10", "21", 10)]
    [InlineData("11", "10", 10)]
    [InlineData("5", "0", 5)]
    public void El_precio_con_iva_se_queda_sin_el(string conIva, string iva, decimal esperado) =>
        Editar(("iva", iva), (CamposArticulo.PrecioConIva, conIva)).Datos.PrecioUnitario.Should().Be(esperado);

    [Fact]
    public void Si_vienen_los_dos_precios_manda_el_que_no_lleva_iva() =>
        Editar(("iva", "21"), (CamposArticulo.PrecioConIva, "12,10"), (CamposArticulo.PrecioVenta, "9")).Datos.PrecioUnitario.Should().Be(9m);

    [Fact]
    public void Lo_que_no_se_entiende_se_dice_con_lo_escrito()
    {
        var e = new EdicionArticulo(null, Maestros());
        Campo("pesoNeto").Poner(e, "mucho").Should().Be("«mucho» no es un número.");
        Campo("pesoNeto").Poner(e, "-1").Should().Be("No puede ser negativo.");
        Campo("vidaUtil").Poner(e, "2,5").Should().Be("«2,5» no es un número de días.");
        Campo("controlarStock").Poner(e, "quizá").Should().Be("«quizá» no es sí ni no.");
        Campo("trazabilidad").Poner(e, "a ratos").Should().Contain("a ratos");
        Campo("proveedor").Poner(e, "Nadie").Should().Contain("Nadie");
    }

    [Fact]
    public void Las_otras_actividades_se_escriben_separadas_por_punto_y_coma()
    {
        var (tienda, obra) = (Guid.NewGuid(), Guid.NewGuid());
        var maestros = new MaestrosDeFicha(CatalogoIva.Estandar, new IndiceDeFamilias([]), new IndiceDeMaestro([]),
            new IndiceDeMaestro([new MaestroEscrito(tienda, null, "Tienda"), new MaestroEscrito(obra, null, "Obra y jardín")]), [], new Dictionary<Guid, MercanciaPeligrosa>());
        var e = new EdicionArticulo(null, maestros);

        Campo("otrasActividades").Poner(e, "obra y jardin; Tienda;").Should().BeNull();
        e.Datos.OtrasActividades.Should().Equal(obra, tienda);
        Campo("otrasActividades").Poner(e, "Tienda; Fábrica").Should().Be("No existe la actividad «Fábrica».");
        Campo("otrasActividades").Poner(e, null).Should().BeNull();
        e.Datos.OtrasActividades.Should().BeEmpty();
    }

    [Fact]
    public void Un_proveedor_se_escribe_por_su_codigo_su_nif_o_su_nombre()
    {
        var sur = new MaestroEscrito(Guid.NewGuid(), "P01", "Huertos del Sur SL", Nif: "B44123453", OtroNombre: "La Huerta");
        var viejo = new MaestroEscrito(Guid.NewGuid(), "P02", "Frutas Pérez", Activo: false);
        var nuevo = new MaestroEscrito(Guid.NewGuid(), "P03", "FRUTAS PEREZ");
        var indice = new IndiceDeMaestro([sur, viejo, nuevo]);
        foreach (var texto in new[] { "p01", "B-44123453", "huertos del sur sl", "LA HUERTA" })
        {
            indice.Con(texto).Should().Equal([sur], texto);
        }

        indice.Con("frutas pérez").Should().Equal([nuevo], "entre dos que se llaman igual, el que está de alta");
        indice.Con("otro").Should().BeEmpty();
    }

    [Theory]
    [InlineData("Agenda 2026 azul", "2026", "2027", "Agenda 2027 azul")]
    [InlineData("AGENDA 2026", "agenda", "Dietario", "Dietario 2026")]
    [InlineData("Agenda 2026 azul", "2026", null, "Agenda azul")]
    [InlineData("Calendario", "2026", "2027", "Calendario (copia)")]
    [InlineData("Calendario", null, null, "Calendario (copia)")]
    public void Una_copia_se_llama_como_el_original_con_el_cambio(string nombre, string? buscar, string? por, string esperado) => new NombreDeCopia(buscar, por).De(nombre).Should().Be(esperado);

    [Fact]
    public void El_nombre_de_una_copia_cabe_siempre() => new NombreDeCopia().De(new string('a', Producto.LongitudMaximaNombre)).Should().HaveLength(Producto.LongitudMaximaNombre).And.EndWith(" (copia)");

    [Theory]
    [InlineData("21", "IVA21")]
    [InlineData("21 %", "IVA21")]
    [InlineData("iva10", "IVA10")]
    [InlineData("0,21", "IVA21")]
    [InlineData("4.00", "IVA4")]
    [InlineData("Exento", "IVA0")]
    [InlineData("REAGP12", "REAGP12")]
    [InlineData("77", "IVA77")]
    public void El_iva_se_escribe_como_porcentaje_o_como_codigo(string escrito, string codigo) => CatalogoIva.Estandar.Leer(escrito).Should().Be(codigo);

    [Theory]
    [InlineData("1234,5", false, 1234.5)]
    [InlineData("1.234,56", false, 1234.56)]
    [InlineData("1.234", false, 1.234)]
    [InlineData("1.234", true, 1234)]
    [InlineData("12,50 €", false, 12.5)]
    public void Un_numero_se_lee_como_se_escribe(string texto, bool puntoDeMillares, decimal esperado)
    {
        NumeroEscrito.TryLeer(texto, out var n, puntoDeMillares).Should().BeTrue();
        n.Should().Be(esperado);
    }
}
