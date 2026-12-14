using AlxorCore.Facturacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

public sealed class SolicitudFacturaPendienteTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);

    private static SolicitudFacturaPendiente Nueva() =>
        SolicitudFacturaPendiente.Crear(Empresa, "{\"clienteId\":\"x\"}", "Cliente ACME", 5000m, Guid.NewGuid(), Ahora);

    [Fact]
    public void Crear_queda_pendiente()
    {
        var s = Nueva();
        s.Estado.Should().Be(EstadoSolicitudFactura.Pendiente);
        s.FacturaId.Should().BeNull();
        s.Importe.Should().Be(5000m);
        s.ClienteNombre.Should().Be("Cliente ACME");
    }

    [Fact]
    public void Aprobar_marca_emitida_con_la_factura()
    {
        var s = Nueva();
        var facturaId = Guid.NewGuid();
        s.MarcarEmitida(facturaId);
        s.Estado.Should().Be(EstadoSolicitudFactura.Emitida);
        s.FacturaId.Should().Be(facturaId);

        // Idempotente: no se vuelve a emitir ni se descarta una ya resuelta.
        s.MarcarEmitida(Guid.NewGuid());
        s.FacturaId.Should().Be(facturaId);
        s.Descartar();
        s.Estado.Should().Be(EstadoSolicitudFactura.Emitida);
    }

    [Fact]
    public void Rechazar_descarta()
    {
        var s = Nueva();
        s.Descartar();
        s.Estado.Should().Be(EstadoSolicitudFactura.Descartada);
        s.FacturaId.Should().BeNull();
    }
}
