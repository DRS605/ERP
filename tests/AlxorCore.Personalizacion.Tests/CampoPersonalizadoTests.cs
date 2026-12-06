using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Personalizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Personalizacion.Tests;

public sealed class RelojFijo : IReloj
{
    public DateTimeOffset AhoraUtc { get; init; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
}

public class CampoPersonalizadoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();

    [Theory]
    [InlineData("Nº de socio", "n_de_socio")]
    [InlineData("Variedad (uva)", "variedad_uva")]
    [InlineData("  Código  EAN  ", "codigo_ean")]
    [InlineData("Año", "ano")]
    public void Genera_una_clave_estable_desde_la_etiqueta(string etiqueta, string esperada) =>
        CampoPersonalizado.GenerarClave(etiqueta).Should().Be(esperada);

    [Fact]
    public void Crear_deriva_la_clave_cuando_no_se_da()
    {
        var r = CampoPersonalizado.Crear(Empresa, "cliente", null, "Nº de socio", TipoCampo.Texto, false, 0, null, Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Clave.Should().Be("n_de_socio");
        r.Valor.Entidad.Should().Be("cliente");
        r.Valor.Activo.Should().BeTrue();
    }

    [Fact]
    public void Crear_falla_si_la_entidad_no_admite_personalizacion()
    {
        CampoPersonalizado.Crear(Empresa, "inventada", null, "X", TipoCampo.Texto, false, 0, null, Reloj)
            .EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Crear_falla_si_la_etiqueta_esta_vacia()
    {
        CampoPersonalizado.Crear(Empresa, "cliente", null, "   ", TipoCampo.Texto, false, 0, null, Reloj)
            .EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Una_lista_necesita_al_menos_una_opcion()
    {
        CampoPersonalizado.Crear(Empresa, "articulo", null, "Calibre", TipoCampo.Lista, false, 0, "   ", Reloj)
            .EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Una_lista_con_opciones_las_separa_y_limpia()
    {
        var r = CampoPersonalizado.Crear(Empresa, "articulo", null, "Calibre", TipoCampo.Lista, false, 0, "Grande\n  Mediano  \n\nPequeño\n", Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.ListaOpciones.Should().Equal("Grande", "Mediano", "Pequeño");
    }

    [Fact]
    public void Las_opciones_se_ignoran_si_el_tipo_no_es_lista()
    {
        var r = CampoPersonalizado.Crear(Empresa, "cliente", null, "Observaciones", TipoCampo.Texto, false, 0, "A\nB", Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Opciones.Should().BeNull();
        r.Valor.ListaOpciones.Should().BeEmpty();
    }

    [Fact]
    public void Actualizar_cambia_los_datos_y_conserva_la_clave()
    {
        var r = CampoPersonalizado.Crear(Empresa, "cliente", null, "Nº de socio", TipoCampo.Texto, false, 0, null, Reloj);
        var campo = r.Valor;

        var act = campo.Actualizar("Número de socio", TipoCampo.Numero, true, 3, null, true, Reloj);

        act.EsCorrecto.Should().BeTrue();
        campo.Clave.Should().Be("n_de_socio"); // la clave no cambia
        campo.Etiqueta.Should().Be("Número de socio");
        campo.Tipo.Should().Be(TipoCampo.Numero);
        campo.Obligatorio.Should().BeTrue();
        campo.Orden.Should().Be(3);
    }

    [Fact]
    public void El_valor_limpia_espacios_y_vacios_a_null()
    {
        var v = ValorCampoPersonalizado.Crear(Empresa, Guid.NewGuid(), Guid.NewGuid(), "   ", Reloj);
        v.Valor.Should().BeNull();

        v.Establecer("  hola  ", Reloj);
        v.Valor.Should().Be("hola");
    }
}
