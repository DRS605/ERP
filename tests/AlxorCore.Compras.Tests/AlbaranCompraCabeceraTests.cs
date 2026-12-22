using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Compras.Tests;

/// <summary>
/// Cabecera de gestión y logística del albarán de compra (Inc ALB1b): almacén de entrada, expedición
/// (incoterm/transportista/portes), transporte físico, centro de coste y observaciones. Son dimensiones
/// informativas que no alteran importes ni stock.
/// </summary>
public class AlbaranCompraCabeceraTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();

    private static AlbaranCompra Nuevo()
    {
        var lineas = new[] { new LineaRecibida(Guid.NewGuid(), Guid.NewGuid(), "Material", 10m) };
        var r = AlbaranCompra.Crear(Empresa, Guid.NewGuid(), 1, new DateOnly(2026, 3, 1), null, lineas, Reloj, "A");
        r.EsCorrecto.Should().BeTrue();
        return r.Valor;
    }

    [Fact]
    public void Albaran_recien_creado_no_lleva_cabecera_de_gestion()
    {
        var a = Nuevo();
        a.AlmacenId.Should().BeNull();
        a.TransportistaId.Should().BeNull();
        a.Portes.Should().Be(PortesCompra.NoAplica);
        a.Matricula.Should().BeNull();
        a.CentroCosteId.Should().BeNull();
        a.Observaciones.Should().BeNull();
    }

    [Fact]
    public void Establecer_cabecera_completa_guarda_todos_los_campos()
    {
        var a = Nuevo();
        var almacen = Guid.NewGuid();
        var transportista = Guid.NewGuid();
        var centro = Guid.NewGuid();

        a.EstablecerAlmacen(almacen, "  Almacén Central  ");
        a.EstablecerExpedicion("fob", transportista, "Transportes Sur SA", PortesCompra.Pagados);
        a.EstablecerTransporte("1234 ABC", "Juan Ruiz", new DateOnly(2026, 2, 28), new DateOnly(2026, 3, 1));
        a.EstablecerCentroCoste(centro);
        a.EstablecerObservaciones("Mercancía paletizada.");

        a.AlmacenId.Should().Be(almacen);
        a.AlmacenNombre.Should().Be("Almacén Central");
        a.Incoterm.Should().Be("FOB");
        a.TransportistaId.Should().Be(transportista);
        a.TransportistaNombre.Should().Be("Transportes Sur SA");
        a.Portes.Should().Be(PortesCompra.Pagados);
        a.Matricula.Should().Be("1234 ABC");
        a.Conductor.Should().Be("Juan Ruiz");
        a.FechaSalida.Should().Be(new DateOnly(2026, 2, 28));
        a.FechaLlegada.Should().Be(new DateOnly(2026, 3, 1));
        a.CentroCosteId.Should().Be(centro);
        a.Observaciones.Should().Be("Mercancía paletizada.");
    }

    [Fact]
    public void Incoterm_no_valido_se_descarta()
    {
        var a = Nuevo();
        a.EstablecerExpedicion("ZZZ", null, null, PortesCompra.NoAplica);
        a.Incoterm.Should().BeNull();
    }

    [Fact]
    public void Ids_vacios_o_nulos_dejan_la_dimension_sin_fijar()
    {
        var a = Nuevo();
        a.EstablecerAlmacen(Guid.Empty, "ignorado");
        a.EstablecerCentroCoste(Guid.Empty);

        a.AlmacenId.Should().BeNull();
        a.AlmacenNombre.Should().BeNull();
        a.CentroCosteId.Should().BeNull();
    }

    [Fact]
    public void Observaciones_se_recortan_a_la_longitud_maxima()
    {
        var a = Nuevo();
        a.EstablecerObservaciones(new string('x', AlbaranCompra.LongitudMaximaObservaciones + 50));
        a.Observaciones.Should().HaveLength(AlbaranCompra.LongitudMaximaObservaciones);
    }
}
