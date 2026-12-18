using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Compras.Tests;

/// <summary>
/// Cabecera de gestión del pedido de compra (Inc ALB2b): almacén previsto de entrada, expedición
/// (incoterm/transportista/portes), centro de coste y observaciones. El pedido es el origen del ciclo de
/// aprovisionamiento; el albarán de recepción hereda estas dimensiones si no se indica otra cosa.
/// </summary>
public class PedidoCompraCabeceraTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();

    private static PedidoCompra Nuevo()
    {
        var lineas = new[] { ((Guid?)Guid.NewGuid(), "Material", 10m, 100m) };
        var r = PedidoCompra.Crear(Empresa, Guid.NewGuid(), "Proveedor SL", new DateOnly(2026, 3, 1), 1, null, lineas, Reloj, "A");
        r.EsCorrecto.Should().BeTrue();
        return r.Valor;
    }

    [Fact]
    public void Pedido_recien_creado_no_lleva_cabecera_de_gestion()
    {
        var p = Nuevo();
        p.AlmacenId.Should().BeNull();
        p.TransportistaId.Should().BeNull();
        p.Portes.Should().Be(PortesCompra.NoAplica);
        p.CentroCosteId.Should().BeNull();
        p.Observaciones.Should().BeNull();
    }

    [Fact]
    public void Establecer_cabecera_completa_guarda_todos_los_campos()
    {
        var p = Nuevo();
        var almacen = Guid.NewGuid();
        var transportista = Guid.NewGuid();
        var centro = Guid.NewGuid();

        p.EstablecerAlmacen(almacen, "  Almacén Central  ");
        p.EstablecerExpedicion("fob", transportista, "Transportes Sur SA", PortesCompra.Pagados);
        p.EstablecerCentroCoste(centro);
        p.EstablecerObservaciones("Avisar antes de la entrega.");

        p.AlmacenId.Should().Be(almacen);
        p.AlmacenNombre.Should().Be("Almacén Central");
        p.Incoterm.Should().Be("FOB");
        p.TransportistaId.Should().Be(transportista);
        p.TransportistaNombre.Should().Be("Transportes Sur SA");
        p.Portes.Should().Be(PortesCompra.Pagados);
        p.CentroCosteId.Should().Be(centro);
        p.Observaciones.Should().Be("Avisar antes de la entrega.");
    }

    [Fact]
    public void Incoterm_no_valido_se_descarta()
    {
        var p = Nuevo();
        p.EstablecerExpedicion("ZZZ", null, null, PortesCompra.NoAplica);
        p.Incoterm.Should().BeNull();
    }

    [Fact]
    public void Ids_vacios_dejan_la_dimension_sin_fijar()
    {
        var p = Nuevo();
        p.EstablecerAlmacen(Guid.Empty, "ignorado");
        p.EstablecerCentroCoste(Guid.Empty);

        p.AlmacenId.Should().BeNull();
        p.AlmacenNombre.Should().BeNull();
        p.CentroCosteId.Should().BeNull();
    }
}
