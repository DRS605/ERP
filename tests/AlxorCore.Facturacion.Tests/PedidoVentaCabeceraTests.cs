using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>
/// Cabecera de gestión del pedido de venta (Inc ALB2): comercial, almacén previsto de salida, dirección
/// de envío, expedición (incoterm/transportista/portes), centro de coste y observaciones. El pedido es el
/// origen del ciclo; el albarán y la factura heredan estas dimensiones si no se indica otra cosa.
/// </summary>
public class PedidoVentaCabeceraTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();

    private static PedidoVenta Nuevo()
    {
        var lineas = new[] { ((Guid?)Guid.NewGuid(), "Cajas", 10m, 100m, 0m, "IVA21") };
        var r = PedidoVenta.Crear(Empresa, Guid.NewGuid(), "Cliente SL", new DateOnly(2026, 3, 1), 1, null, lineas, Reloj, "A");
        r.EsCorrecto.Should().BeTrue();
        return r.Valor;
    }

    [Fact]
    public void Pedido_recien_creado_no_lleva_cabecera_de_gestion()
    {
        var p = Nuevo();
        p.ComercialId.Should().BeNull();
        p.AlmacenId.Should().BeNull();
        p.TransportistaId.Should().BeNull();
        p.Portes.Should().Be(PortesFactura.NoAplica);
        p.CentroCosteId.Should().BeNull();
        p.Observaciones.Should().BeNull();
    }

    [Fact]
    public void Establecer_cabecera_completa_guarda_todos_los_campos()
    {
        var p = Nuevo();
        var comercial = Guid.NewGuid();
        var almacen = Guid.NewGuid();
        var transportista = Guid.NewGuid();
        var centro = Guid.NewGuid();

        p.EstablecerComercial(comercial, "  Ana Vega  ");
        p.EstablecerEnvio(almacen, "Almacén Central", "Pol. Ind. La Vega, nave 7");
        p.EstablecerExpedicion("cif", transportista, "Transportes Sur SA", PortesFactura.Debidos);
        p.EstablecerCentroCoste(centro);
        p.EstablecerObservaciones("Preparar para el lunes.");

        p.ComercialId.Should().Be(comercial);
        p.ComercialNombre.Should().Be("Ana Vega");
        p.AlmacenId.Should().Be(almacen);
        p.AlmacenNombre.Should().Be("Almacén Central");
        p.DireccionEnvio.Should().Be("Pol. Ind. La Vega, nave 7");
        p.Incoterm.Should().Be("CIF");
        p.TransportistaId.Should().Be(transportista);
        p.TransportistaNombre.Should().Be("Transportes Sur SA");
        p.Portes.Should().Be(PortesFactura.Debidos);
        p.CentroCosteId.Should().Be(centro);
        p.Observaciones.Should().Be("Preparar para el lunes.");
    }

    [Fact]
    public void Incoterm_no_valido_se_descarta()
    {
        var p = Nuevo();
        p.EstablecerExpedicion("ZZZ", null, null, PortesFactura.NoAplica);
        p.Incoterm.Should().BeNull();
    }

    [Fact]
    public void Ids_vacios_dejan_la_dimension_sin_fijar()
    {
        var p = Nuevo();
        p.EstablecerComercial(Guid.Empty, "ignorado");
        p.EstablecerEnvio(null, "ignorado", "   ");
        p.EstablecerCentroCoste(Guid.Empty);

        p.ComercialId.Should().BeNull();
        p.ComercialNombre.Should().BeNull();
        p.AlmacenId.Should().BeNull();
        p.DireccionEnvio.Should().BeNull();
        p.CentroCosteId.Should().BeNull();
    }
}
