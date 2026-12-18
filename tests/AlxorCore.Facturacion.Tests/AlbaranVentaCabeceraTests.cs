using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>
/// Cabecera de gestión y logística del albarán de venta (Inc ALB1): comercial, almacén de salida,
/// dirección de envío, expedición (incoterm/transportista/portes), transporte físico, centro de coste
/// y observaciones. Son dimensiones informativas que no alteran importes ni stock.
/// </summary>
public class AlbaranVentaCabeceraTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();

    private static AlbaranVenta Nuevo()
    {
        var lineas = new[] { (Guid.NewGuid(), (Guid?)Guid.NewGuid(), "Cajas de tomate", 10m) };
        var r = AlbaranVenta.Crear(Empresa, Guid.NewGuid(), Guid.NewGuid(), "Cliente SL", 1, new DateOnly(2026, 3, 1), null, lineas, Reloj, "A");
        r.EsCorrecto.Should().BeTrue();
        return r.Valor;
    }

    [Fact]
    public void Albaran_recien_creado_no_lleva_cabecera_de_gestion()
    {
        var a = Nuevo();
        a.ComercialId.Should().BeNull();
        a.AlmacenId.Should().BeNull();
        a.TransportistaId.Should().BeNull();
        a.Portes.Should().Be(PortesFactura.NoAplica);
        a.Matricula.Should().BeNull();
        a.CentroCosteId.Should().BeNull();
        a.Observaciones.Should().BeNull();
    }

    [Fact]
    public void Establecer_cabecera_completa_guarda_todos_los_campos()
    {
        var a = Nuevo();
        var comercial = Guid.NewGuid();
        var almacen = Guid.NewGuid();
        var transportista = Guid.NewGuid();
        var centro = Guid.NewGuid();

        a.EstablecerComercial(comercial, "  Ana Vega  ");
        a.EstablecerEnvio(almacen, "Almacén Central", "Pol. Ind. La Vega, nave 7");
        a.EstablecerExpedicion("cif", transportista, "Transportes Sur SA", PortesFactura.Debidos);
        a.EstablecerTransporte("1234 ABC", "Juan Ruiz", new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 2));
        a.EstablecerCentroCoste(centro);
        a.EstablecerObservaciones("Entregar en horario de mañana.");

        a.ComercialId.Should().Be(comercial);
        a.ComercialNombre.Should().Be("Ana Vega");
        a.AlmacenId.Should().Be(almacen);
        a.AlmacenNombre.Should().Be("Almacén Central");
        a.DireccionEnvio.Should().Be("Pol. Ind. La Vega, nave 7");
        a.Incoterm.Should().Be("CIF");
        a.TransportistaId.Should().Be(transportista);
        a.TransportistaNombre.Should().Be("Transportes Sur SA");
        a.Portes.Should().Be(PortesFactura.Debidos);
        a.Matricula.Should().Be("1234 ABC");
        a.Conductor.Should().Be("Juan Ruiz");
        a.FechaSalida.Should().Be(new DateOnly(2026, 3, 1));
        a.FechaLlegada.Should().Be(new DateOnly(2026, 3, 2));
        a.CentroCosteId.Should().Be(centro);
        a.Observaciones.Should().Be("Entregar en horario de mañana.");
    }

    [Fact]
    public void Incoterm_no_valido_se_descarta()
    {
        var a = Nuevo();
        a.EstablecerExpedicion("ZZZ", null, null, PortesFactura.NoAplica);
        a.Incoterm.Should().BeNull();
    }

    [Fact]
    public void Ids_vacios_o_nulos_dejan_la_dimension_sin_fijar()
    {
        var a = Nuevo();
        a.EstablecerComercial(Guid.Empty, "ignorado");
        a.EstablecerEnvio(null, "ignorado", "   ");
        a.EstablecerCentroCoste(Guid.Empty);

        a.ComercialId.Should().BeNull();
        a.ComercialNombre.Should().BeNull();
        a.AlmacenId.Should().BeNull();
        a.AlmacenNombre.Should().BeNull();
        a.DireccionEnvio.Should().BeNull();
        a.CentroCosteId.Should().BeNull();
    }

    [Fact]
    public void Observaciones_se_recortan_a_la_longitud_maxima()
    {
        var a = Nuevo();
        a.EstablecerObservaciones(new string('x', AlbaranVenta.LongitudMaximaObservaciones + 50));
        a.Observaciones.Should().HaveLength(AlbaranVenta.LongitudMaximaObservaciones);
    }
}
