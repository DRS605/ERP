using AlxorCore.Nucleo.Comun;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

/// <summary>Condiciones de venta, observaciones y marca de potencial de la ficha de cliente (T3a).</summary>
public class ClienteCondicionesVentaTests
{
    private static Cliente Nuevo() => Cliente.Crear(Guid.NewGuid(), "Cliente SL", null, null, Direccion.Vacia, 0m, new RelojFijo()).Valor;

    [Fact]
    public void Un_cliente_nuevo_no_tiene_condiciones_y_no_es_potencial()
    {
        var c = Nuevo();

        c.EsPotencial.Should().BeFalse();
        c.DescuentoProntoPago.Should().Be(0m);
        c.Portes.Should().Be(CondicionPortes.NoAplica);
        c.Incoterm.Should().BeNull();
        c.Observaciones.Should().BeNull();
        c.ObservacionesDocumentos.Should().BeNull();
    }

    [Fact]
    public void Guarda_las_condiciones_normalizadas()
    {
        var c = Nuevo();

        var r = c.EstablecerCondicionesVenta(2.555m, CondicionPortes.Debidos, " fob ", "  Entregar en muelle 3\r\nHorario de 8 a 14  ");

        r.EsCorrecto.Should().BeTrue();
        c.DescuentoProntoPago.Should().Be(2.56m);
        c.Portes.Should().Be(CondicionPortes.Debidos);
        c.Incoterm.Should().Be("FOB");
        c.ObservacionesDocumentos.Should().Be("Entregar en muelle 3\nHorario de 8 a 14");
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(100.01)]
    public void Rechaza_un_pronto_pago_fuera_de_rango(decimal porcentaje)
    {
        var c = Nuevo();

        var r = c.EstablecerCondicionesVenta(porcentaje, CondicionPortes.NoAplica, null, null);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("cliente.pronto_pago_invalido");
        c.DescuentoProntoPago.Should().Be(0m);
    }

    [Fact]
    public void Rechaza_un_incoterm_que_no_es_2020_y_no_cambia_nada()
    {
        var c = Nuevo();
        c.EstablecerCondicionesVenta(1m, CondicionPortes.Pagados, "EXW", "Nota").EsCorrecto.Should().BeTrue();

        var r = c.EstablecerCondicionesVenta(3m, CondicionPortes.Debidos, "DAT", "Otra");

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("cliente.incoterm_invalido");
        r.Error.Mensaje.Should().Contain("DAT");
        c.Incoterm.Should().Be("EXW");
        c.DescuentoProntoPago.Should().Be(1m);
        c.Portes.Should().Be(CondicionPortes.Pagados);
        c.ObservacionesDocumentos.Should().Be("Nota");
    }

    [Fact]
    public void Rechaza_una_condicion_de_portes_desconocida()
    {
        var r = Nuevo().EstablecerCondicionesVenta(0m, (CondicionPortes)7, null, null);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("cliente.portes_invalidos");
    }

    [Fact]
    public void Incoterm_y_observaciones_en_blanco_quedan_sin_valor()
    {
        var c = Nuevo();
        c.EstablecerCondicionesVenta(0m, CondicionPortes.NoAplica, "CIF", "Algo");

        c.EstablecerCondicionesVenta(0m, CondicionPortes.NoAplica, "  ", " ").EsCorrecto.Should().BeTrue();

        c.Incoterm.Should().BeNull();
        c.ObservacionesDocumentos.Should().BeNull();
    }

    [Fact]
    public void Limita_la_longitud_de_las_observaciones()
    {
        var c = Nuevo();

        c.EstablecerObservaciones(new string('x', Cliente.LongitudMaximaObservaciones)).EsCorrecto.Should().BeTrue();
        c.EstablecerObservaciones(new string('x', Cliente.LongitudMaximaObservaciones + 1)).Error.Codigo.Should().Be("cliente.observaciones_largas");
        c.EstablecerCondicionesVenta(0m, CondicionPortes.NoAplica, null, new string('x', Cliente.LongitudMaximaObservacionesDocumentos + 1))
            .Error.Codigo.Should().Be("cliente.observaciones_documentos_largas");
    }

    [Fact]
    public void Se_marca_y_desmarca_como_potencial()
    {
        var c = Nuevo();

        c.MarcarPotencial(true);
        c.EsPotencial.Should().BeTrue();
        c.MarcarPotencial(false);
        c.EsPotencial.Should().BeFalse();
    }

    [Theory]
    [InlineData("exw", true)]
    [InlineData("DDP", true)]
    [InlineData("DAT", false)]
    [InlineData("", false)]
    public void El_catalogo_de_incoterms_es_el_de_2020(string codigo, bool valido) =>
        Incoterms.Codigos.Contains(codigo).Should().Be(valido);

    [Fact]
    public void Dice_si_quiere_un_albaran_por_pedido_y_al_principio_le_da_igual()
    {
        var c = Nuevo();
        c.AgrupacionAlbaran.Should().Be(AgrupacionAlbaran.Indiferente);
        c.EstablecerAgrupacionAlbaran(AgrupacionAlbaran.UnoPorPedido).EsCorrecto.Should().BeTrue();
        c.EstablecerAgrupacionAlbaran((AgrupacionAlbaran)9).Error.Codigo.Should().Be("cliente.agrupacion_albaran");
        c.AgrupacionAlbaran.Should().Be(AgrupacionAlbaran.UnoPorPedido);
    }
}
