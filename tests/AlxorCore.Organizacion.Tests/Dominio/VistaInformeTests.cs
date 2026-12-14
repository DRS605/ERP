using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests.Dominio;

/// <summary>Pruebas de dominio de las <b>vistas de informe</b> guardadas (validación + privada/compartida).</summary>
public class VistaInformeTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Usuario = Guid.NewGuid();

    [Fact]
    public void Crear_privada_valida_fija_propietario_y_no_es_compartida()
    {
        var r = VistaInforme.CrearPrivada(Grupo, Empresa, Usuario, "pagos", "Mis pendientes", "{\"orden\":[]}", esPredeterminada: true, Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.UsuarioId.Should().Be(Usuario);
        r.Valor.CreadorUsuarioId.Should().Be(Usuario);
        r.Valor.EsCompartida.Should().BeFalse();
        r.Valor.EsPredeterminada.Should().BeTrue();
        r.Valor.Nombre.Should().Be("Mis pendientes");
    }

    [Fact]
    public void Crear_compartida_no_tiene_propietario_y_nunca_es_predeterminada()
    {
        var r = VistaInforme.CrearCompartida(Grupo, Empresa, Usuario, "pagos", "Plantilla empresa", "{\"orden\":[]}", Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.UsuarioId.Should().BeNull();
        r.Valor.EsCompartida.Should().BeTrue();
        r.Valor.EsPredeterminada.Should().BeFalse();
    }

    [Fact]
    public void Nombre_vacio_falla()
    {
        VistaInforme.CrearPrivada(Grupo, Empresa, Usuario, "pagos", "   ", "{}", false, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Pantalla_vacia_falla()
    {
        VistaInforme.CrearPrivada(Grupo, Empresa, Usuario, "", "Vista", "{}", false, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Configuracion_vacia_falla()
    {
        VistaInforme.CrearPrivada(Grupo, Empresa, Usuario, "pagos", "Vista", "  ", false, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Nombre_demasiado_largo_falla()
    {
        var largo = new string('x', VistaInforme.LongitudMaximaNombre + 1);
        VistaInforme.CrearPrivada(Grupo, Empresa, Usuario, "pagos", largo, "{}", false, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Actualizar_cambia_nombre_y_configuracion()
    {
        var v = VistaInforme.CrearPrivada(Grupo, Empresa, Usuario, "pagos", "Antes", "{\"a\":1}", false, Reloj).Valor;

        var r = v.Actualizar("Después", "{\"a\":2}", Reloj);

        r.EsCorrecto.Should().BeTrue();
        v.Nombre.Should().Be("Después");
        v.ConfiguracionJson.Should().Be("{\"a\":2}");
    }

    [Fact]
    public void Marcar_predeterminada_no_afecta_a_las_compartidas()
    {
        var v = VistaInforme.CrearCompartida(Grupo, Empresa, Usuario, "pagos", "Plantilla", "{}", Reloj).Valor;

        v.MarcarPredeterminada(true, Reloj);

        v.EsPredeterminada.Should().BeFalse();
    }
}
