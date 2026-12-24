using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

public class CategoriaTerceroTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    [Fact]
    public void Crear_recorta_el_nombre_y_queda_activa()
    {
        var r = CategoriaTercero.Crear(Grupo, "  Mayorista  ", AmbitoCategoria.Cliente, Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Nombre.Should().Be("Mayorista");
        r.Valor.Activo.Should().BeTrue();
        r.Valor.Ambito.Should().Be(AmbitoCategoria.Cliente);
    }

    [Fact]
    public void Crear_falla_si_el_nombre_esta_vacio()
    {
        CategoriaTercero.Crear(Grupo, "   ", AmbitoCategoria.Ambos, Reloj).EsFallo.Should().BeTrue();
    }

    [Theory]
    [InlineData(AmbitoCategoria.Cliente, true, false)]
    [InlineData(AmbitoCategoria.Proveedor, false, true)]
    [InlineData(AmbitoCategoria.Ambos, true, true)]
    public void El_ambito_determina_a_quien_aplica(AmbitoCategoria ambito, bool cliente, bool proveedor)
    {
        var c = CategoriaTercero.Crear(Grupo, "X", ambito, Reloj).Valor;

        c.AplicaACliente.Should().Be(cliente);
        c.AplicaAProveedor.Should().Be(proveedor);
    }

    [Fact]
    public void Actualizar_cambia_nombre_ambito_y_estado()
    {
        var c = CategoriaTercero.Crear(Grupo, "Mayorista", AmbitoCategoria.Cliente, Reloj).Valor;

        var r = c.Actualizar("Gran cuenta", AmbitoCategoria.Ambos, false, Reloj);

        r.EsCorrecto.Should().BeTrue();
        c.Nombre.Should().Be("Gran cuenta");
        c.Ambito.Should().Be(AmbitoCategoria.Ambos);
        c.Activo.Should().BeFalse();
    }

    [Fact]
    public void Crear_guarda_codigo_y_observaciones_limpios()
    {
        var c = CategoriaTercero.Crear(Grupo, "Mayorista", AmbitoCategoria.Cliente, Reloj, " MAY ", "  Compran por palés  ").Valor;

        c.Codigo.Should().Be("MAY");
        c.Observaciones.Should().Be("Compran por palés");
    }

    [Theory]
    [InlineData("MAYORISTA-1", "categoria_tercero.codigo_largo")]
    [InlineData("MA Y", "categoria_tercero.codigo_espacios")]
    public void El_codigo_es_corto_y_sin_espacios(string codigo, string error)
    {
        var r = CategoriaTercero.Crear(Grupo, "Mayorista", AmbitoCategoria.Cliente, Reloj, codigo);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be(error);
    }

    [Fact]
    public void Un_nombre_demasiado_largo_no_se_corta_sin_avisar()
    {
        var r = CategoriaTercero.Crear(Grupo, new string('x', CategoriaTercero.LongitudMaximaNombre + 1), AmbitoCategoria.Cliente, Reloj);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("categoria_tercero.nombre_largo");
    }

    [Fact]
    public void Las_observaciones_tienen_un_limite()
    {
        var r = CategoriaTercero.Crear(Grupo, "X", AmbitoCategoria.Cliente, Reloj, null, new string('x', CategoriaTercero.LongitudMaximaObservaciones + 1));

        r.Error.Codigo.Should().Be("categoria_tercero.observaciones_largas");
    }

    [Fact]
    public void Un_ambito_desconocido_se_rechaza()
    {
        CategoriaTercero.Crear(Grupo, "X", (AmbitoCategoria)9, Reloj).Error.Codigo.Should().Be("categoria_tercero.ambito");
    }

    [Fact]
    public void Actualizar_un_dato_erroneo_no_cambia_nada()
    {
        var c = CategoriaTercero.Crear(Grupo, "Mayorista", AmbitoCategoria.Cliente, Reloj, "MAY").Valor;

        c.Actualizar("Gran cuenta", AmbitoCategoria.Ambos, false, Reloj, "CODIGO LARGO").EsFallo.Should().BeTrue();

        c.Nombre.Should().Be("Mayorista");
        c.Codigo.Should().Be("MAY");
        c.Activo.Should().BeTrue();
    }

    [Theory]
    [InlineData("mayorista", true)]
    [InlineData(" MAYORISTA ", true)]
    [InlineData("Mayorista 2", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void SeLlama_compara_sin_mayusculas_ni_espacios(string? nombre, bool esperado)
    {
        CategoriaTercero.Crear(Grupo, "Mayorista", AmbitoCategoria.Cliente, Reloj).Valor.SeLlama(nombre).Should().Be(esperado);
    }

    private static TerceroDeTipoDto Tercero(string nombre) => new(Guid.NewGuid(), null, nombre, null, true, false);

    private static UsoTipoTerceroDto Uso(int clientes = 0, int proveedores = 0, params (string Origen, int Cantidad)[] otros) => new(
        Enumerable.Range(1, clientes).Select(i => Tercero($"Cliente {i}")).ToList(),
        Enumerable.Range(1, proveedores).Select(i => Tercero($"Proveedor {i}")).ToList(),
        otros.Select(o => new UsoTipoFueraDto(o.Origen, UsoTiposTercero.Describir(o.Origen, o.Cantidad), "Empresa Demo SL", o.Cantidad)).ToList());

    [Fact]
    public void Un_tipo_sin_uso_se_puede_eliminar()
    {
        var c = CategoriaTercero.Crear(Grupo, "Temporal", AmbitoCategoria.Ambos, Reloj).Valor;

        UsoTiposTercero.ComprobarEliminacion(c, Uso()).EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void Un_tipo_en_uso_no_se_elimina_y_dice_donde_esta()
    {
        var c = CategoriaTercero.Crear(Grupo, "Mayorista", AmbitoCategoria.Ambos, Reloj).Valor;

        var r = UsoTiposTercero.ComprobarEliminacion(c, Uso(2, 1, ("regla_venta", 1)));

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("tipo_tercero.en_uso");
        r.Error.Mensaje.Should().Contain("2 clientes, 1 proveedor y 1 regla de contabilización de ventas (Empresa Demo SL)")
            .And.Contain("Desactívalo");
    }

    [Fact]
    public void El_mensaje_de_uso_concuerda_con_un_solo_tercero()
    {
        var c = CategoriaTercero.Crear(Grupo, "Suministros", AmbitoCategoria.Proveedor, Reloj).Valor;

        UsoTiposTercero.ComprobarEliminacion(c, Uso(0, 1, ("regla_compra", 1))).Error.Mensaje
            .Should().Contain("está en uso por 1 proveedor y 1 regla de contabilización de compras (Empresa Demo SL)");
    }

    [Fact]
    public void Una_regla_o_un_cargo_por_defecto_tambien_cuentan_como_uso()
    {
        var c = CategoriaTercero.Crear(Grupo, "Hostelería", AmbitoCategoria.Cliente, Reloj).Valor;

        UsoTiposTercero.ComprobarEliminacion(c, Uso(0, 0, ("cargo_defecto", 2))).Error.Mensaje
            .Should().Contain("2 conceptos adicionales por defecto de ese tipo de cliente");
    }

    [Fact]
    public void El_ambito_no_puede_dejar_fuera_a_los_clientes_que_ya_lo_llevan()
    {
        var c = CategoriaTercero.Crear(Grupo, "Transporte", AmbitoCategoria.Ambos, Reloj).Valor;

        var r = UsoTiposTercero.ComprobarAmbito(c, AmbitoCategoria.Proveedor, Uso(3, 1));

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("tipo_tercero.ambito_en_uso");
        r.Error.Mensaje.Should().Contain("dejar de ser de clientes").And.Contain("3 clientes").And.NotContain("proveedor ");
    }

    [Fact]
    public void El_ambito_no_puede_dejar_fuera_las_reglas_de_compras()
    {
        var c = CategoriaTercero.Crear(Grupo, "Suministros", AmbitoCategoria.Ambos, Reloj).Valor;

        var r = UsoTiposTercero.ComprobarAmbito(c, AmbitoCategoria.Cliente, Uso(0, 0, ("regla_compra", 1)));

        r.Error.Mensaje.Should().Contain("dejar de ser de proveedores").And.Contain("1 regla de contabilización de compras");
    }

    [Theory]
    [InlineData(AmbitoCategoria.Cliente, AmbitoCategoria.Ambos)]
    [InlineData(AmbitoCategoria.Ambos, AmbitoCategoria.Cliente)]
    public void Ampliar_el_ambito_o_quitar_un_lado_sin_uso_se_permite(AmbitoCategoria actual, AmbitoCategoria nuevo)
    {
        var c = CategoriaTercero.Crear(Grupo, "Mayorista", actual, Reloj).Valor;

        UsoTiposTercero.ComprobarAmbito(c, nuevo, Uso(4, 0, ("regla_venta", 1))).EsCorrecto.Should().BeTrue();
    }
}
