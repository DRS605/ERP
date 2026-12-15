using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests.Dominio;

/// <summary>Pruebas de dominio de los <b>avisos internos</b> (validación, referencia y leído).</summary>
public class AvisoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Beto = Guid.NewGuid();

    [Fact]
    public void Crear_valido_queda_no_leido_con_su_referencia()
    {
        var r = Aviso.Crear(Grupo, Empresa, Ana, Beto, "Asiento raro", "Mira el #123", PrioridadAviso.Alta,
            "asiento", "123", "Asiento #123 · 14/12/2026", "contabilidad", Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.DeUsuarioId.Should().Be(Ana);
        r.Valor.ParaUsuarioId.Should().Be(Beto);
        r.Valor.Prioridad.Should().Be(PrioridadAviso.Alta);
        r.Valor.RefTipo.Should().Be("asiento");
        r.Valor.RefRuta.Should().Be("contabilidad");
        r.Valor.Leido.Should().BeFalse();
    }

    [Fact]
    public void Asunto_vacio_falla()
    {
        Aviso.Crear(Grupo, Empresa, Ana, Beto, "   ", "hola", PrioridadAviso.Normal, null, null, null, null, Reloj)
            .EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Mensaje_vacio_falla()
    {
        Aviso.Crear(Grupo, Empresa, Ana, Beto, "Asunto", " ", PrioridadAviso.Normal, null, null, null, null, Reloj)
            .EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Remitente_o_destinatario_vacio_falla()
    {
        Aviso.Crear(Grupo, Empresa, Guid.Empty, Beto, "A", "B", PrioridadAviso.Normal, null, null, null, null, Reloj)
            .EsFallo.Should().BeTrue();
        Aviso.Crear(Grupo, Empresa, Ana, Guid.Empty, "A", "B", PrioridadAviso.Normal, null, null, null, null, Reloj)
            .EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Referencia_en_blanco_se_normaliza_a_nulo()
    {
        var r = Aviso.Crear(Grupo, Empresa, Ana, Beto, "Asunto", "Mensaje", PrioridadAviso.Normal, "  ", "", null, "   ", Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.RefTipo.Should().BeNull();
        r.Valor.RefId.Should().BeNull();
        r.Valor.RefRuta.Should().BeNull();
    }

    [Fact]
    public void Marcar_leido_es_idempotente()
    {
        var a = Aviso.Crear(Grupo, Empresa, Ana, Beto, "Asunto", "Mensaje", PrioridadAviso.Normal, null, null, null, null, Reloj).Valor;

        a.MarcarLeido(Reloj);
        a.MarcarLeido(Reloj);

        a.Leido.Should().BeTrue();
        a.LeidoEn.Should().NotBeNull();
    }
}
