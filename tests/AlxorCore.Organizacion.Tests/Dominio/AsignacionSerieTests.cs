using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests.Dominio;

public class AsignacionSerieTests
{
    private static readonly IReloj Reloj = new RelojFijo();

    private static SerieNumeracion De(TipoDocumento tipo, string prefijo = "XX") => SerieNumeracion.Crear(Guid.NewGuid(), tipo, prefijo, null, Reloj).Valor;

    [Fact]
    public void La_general_de_la_empresa_no_es_de_nadie()
    {
        var serie = De(TipoDocumento.Factura, "TI");

        var r = AsignacionSerie.Crear(serie, AmbitoSerie.Empresa, Guid.NewGuid(), Reloj).Valor;

        (r.EmpresaId, r.TipoDocumento, r.Ambito, r.TerceroId, r.Prefijo).Should().Be((serie.EmpresaId, TipoDocumento.Factura, AmbitoSerie.Empresa, Guid.Empty, "TI"));
    }

    [Theory]
    [InlineData(AmbitoSerie.Cliente, TipoDocumento.Factura, "cliente")]
    [InlineData(AmbitoSerie.Proveedor, TipoDocumento.PedidoCompra, "proveedor")]
    [InlineData(AmbitoSerie.Centro, TipoDocumento.Factura, "centro")]
    public void Las_demas_dicen_de_quien_son(AmbitoSerie ambito, TipoDocumento tipo, string quien)
    {
        foreach (var nadie in new Guid?[] { null, Guid.Empty })
        {
            var r = AsignacionSerie.Crear(De(tipo), ambito, nadie, Reloj);

            r.Error.Codigo.Should().Be("serie.tercero_obligatorio");
            r.Error.Mensaje.Should().Contain(quien);
        }

        AsignacionSerie.Crear(De(tipo), ambito, Guid.NewGuid(), Reloj).EsCorrecto.Should().BeTrue();
    }

    [Theory]
    [InlineData(AmbitoSerie.Proveedor, TipoDocumento.Factura)]
    [InlineData(AmbitoSerie.Cliente, TipoDocumento.PedidoCompra)]
    [InlineData(AmbitoSerie.Cliente, TipoDocumento.CartaPorte)]
    public void Lo_que_se_vende_es_de_clientes_y_lo_que_se_compra_de_proveedores(AmbitoSerie ambito, TipoDocumento tipo) =>
        AsignacionSerie.Crear(De(tipo), ambito, Guid.NewGuid(), Reloj).Error.Codigo.Should().Be("serie.ambito_no_valido");

    [Fact]
    public void Puede_pasar_a_otra_serie()
    {
        var asignada = AsignacionSerie.Crear(De(TipoDocumento.Factura, "A"), AmbitoSerie.Cliente, Guid.NewGuid(), Reloj).Valor;

        asignada.PasarA(De(TipoDocumento.Factura, "B"));

        asignada.Prefijo.Should().Be("B");
    }
}
