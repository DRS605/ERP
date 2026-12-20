using AlxorCore.Nucleo.Comun;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

/// <summary>Tipos de acreedor y su propuesta fiscal (T5b).</summary>
public class TipoAcreedorTests
{
    private static Proveedor Nuevo(string? nif = "B12345674") =>
        Proveedor.Crear(Guid.NewGuid(), "Acreedor SL", nif, null, Direccion.Vacia, 0m, FormaPago.Transferencia, new RelojFijo()).Valor;

    [Fact]
    public void El_catalogo_describe_cada_tipo_una_vez_y_en_orden()
    {
        TiposAcreedor.Catalogo.Select(t => t.Tipo).Should().Equal(Enum.GetValues<TipoAcreedor>());
        TiposAcreedor.Catalogo.Should().OnlyContain(t => t.Nombre.Length > 0 && t.Descripcion.Length > 0 && t.CuentaGasto.StartsWith('6'));
    }

    [Theory]
    [InlineData(TipoAcreedor.Servicios, "629")]
    [InlineData(TipoAcreedor.Profesional, "623")]
    [InlineData(TipoAcreedor.Arrendador, "621")]
    [InlineData(TipoAcreedor.Suministros, "628")]
    [InlineData(TipoAcreedor.Transportista, "624")]
    [InlineData(TipoAcreedor.Comisionista, "623")]
    [InlineData(TipoAcreedor.Aseguradora, "625")]
    [InlineData(TipoAcreedor.Financiera, "626")]
    [InlineData(TipoAcreedor.Administracion, "631")]
    public void Cada_tipo_lleva_su_cuenta_de_gasto_del_pgc(TipoAcreedor tipo, string cuenta) =>
        TiposAcreedor.Describir(tipo).CuentaGasto.Should().Be(cuenta);

    [Theory]
    [InlineData("12345678Z", true)]   // DNI
    [InlineData("x1234567l", true)]   // NIE, en minúsculas
    [InlineData("E12345674", true)]   // comunidad de bienes: atribución de rentas
    [InlineData("J12345674", true)]   // sociedad civil: atribución de rentas
    [InlineData("B12345674", false)]  // sociedad limitada
    [InlineData("A58818501", false)]  // sociedad anónima
    [InlineData("12345678A", false)]  // DNI con la letra mal
    [InlineData("DE123456789", false)] // extranjero
    [InlineData(null, false)]
    [InlineData("", false)]
    public void Se_retiene_como_persona_fisica_con_dni_nie_o_entidad_en_atribucion_de_rentas(string? nif, bool esperado) =>
        TiposAcreedor.RetieneComoPersonaFisica(nif).Should().Be(esperado);

    [Fact]
    public void Al_profesional_persona_fisica_se_le_propone_el_15_con_clave_g01_y_a_una_sociedad_nada()
    {
        TiposAcreedor.Proponer(TipoAcreedor.Profesional, "12345678Z")
            .Should().Be(new PropuestaFiscalAcreedor(RegimenIvaProveedor.General, null, 15m, "G01"));
        TiposAcreedor.Proponer(TipoAcreedor.Profesional, "B12345674")
            .Should().Be(new PropuestaFiscalAcreedor(RegimenIvaProveedor.General, null, 0m, null));
        TiposAcreedor.Proponer(TipoAcreedor.Comisionista, "X1234567L").PorcentajeIrpf.Should().Be(15m);
        TiposAcreedor.Proponer(TipoAcreedor.Profesional, null).PorcentajeIrpf.Should().Be(0m);
    }

    [Fact]
    public void Al_arrendador_se_le_retiene_el_19_al_115_sea_persona_o_sociedad()
    {
        TiposAcreedor.Proponer(TipoAcreedor.Arrendador, "B12345674")
            .Should().Be(new PropuestaFiscalAcreedor(RegimenIvaProveedor.General, null, 19m, "ARR"));
        TiposAcreedor.Proponer(TipoAcreedor.Arrendador, "12345678Z").ClaveRetencion.Should().Be("ARR");
    }

    [Fact]
    public void Seguros_y_financieras_van_exentos_y_la_administracion_sin_iva()
    {
        TiposAcreedor.Proponer(TipoAcreedor.Aseguradora, "A58818501").RegimenIva.Should().Be(RegimenIvaProveedor.Exento);
        TiposAcreedor.Proponer(TipoAcreedor.Financiera, "A58818501").RegimenIva.Should().Be(RegimenIvaProveedor.Exento);
        TiposAcreedor.Proponer(TipoAcreedor.Administracion, "P4625200C")
            .Should().Be(new PropuestaFiscalAcreedor(RegimenIvaProveedor.General, "NOSUJETO", 0m, null));
        TiposAcreedor.Proponer(TipoAcreedor.Suministros, "12345678Z")
            .Should().Be(new PropuestaFiscalAcreedor(RegimenIvaProveedor.General, null, 0m, null));
        TiposAcreedor.Proponer(TipoAcreedor.Transportista, "12345678Z").PorcentajeIrpf.Should().Be(0m);
    }

    [Fact]
    public void Un_acreedor_guarda_su_tipo()
    {
        var p = Nuevo();

        p.EstablecerAcreedor(true, TipoAcreedor.Profesional).EsCorrecto.Should().BeTrue();

        p.EsAcreedor.Should().BeTrue();
        p.TipoAcreedor.Should().Be(TipoAcreedor.Profesional);
    }

    [Fact]
    public void Un_proveedor_de_la_actividad_no_tiene_tipo_de_acreedor()
    {
        var p = Nuevo();
        p.EstablecerAcreedor(true, TipoAcreedor.Suministros);

        p.EstablecerAcreedor(false, TipoAcreedor.Suministros).EsCorrecto.Should().BeTrue();
        p.EsAcreedor.Should().BeFalse();
        p.TipoAcreedor.Should().BeNull();

        p.EstablecerAcreedor(true, TipoAcreedor.Arrendador);
        p.EstablecerEsAcreedor(false);
        p.TipoAcreedor.Should().BeNull();
    }

    [Fact]
    public void Un_tipo_que_no_existe_se_rechaza_sin_cambiar_nada()
    {
        var p = Nuevo();
        p.EstablecerAcreedor(true, TipoAcreedor.Financiera);

        var r = p.EstablecerAcreedor(false, (TipoAcreedor)99);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("proveedor.tipo_acreedor_invalido");
        p.EsAcreedor.Should().BeTrue();
        p.TipoAcreedor.Should().Be(TipoAcreedor.Financiera);
    }

    [Fact]
    public void El_acreedor_sin_tipo_es_valido()
    {
        var p = Nuevo();

        p.EstablecerAcreedor(true, null).EsCorrecto.Should().BeTrue();

        p.EsAcreedor.Should().BeTrue();
        p.TipoAcreedor.Should().BeNull();
    }
}
