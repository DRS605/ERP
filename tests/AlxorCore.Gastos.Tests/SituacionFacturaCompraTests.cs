using AlxorCore.Gastos.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Gastos.Tests;

public sealed class SituacionFacturaCompraTests
{
    [Theory]
    [InlineData("Registrado", 100, false, SituacionFacturaCompra.PorPagar)]
    [InlineData("Registrado", 0.01, true, SituacionFacturaCompra.Vencida)]
    [InlineData("Registrado", 0, true, SituacionFacturaCompra.Pagada)]
    [InlineData("Registrado", -20, true, SituacionFacturaCompra.AFavor)]
    [InlineData("PendienteAprobacion", 100, true, SituacionFacturaCompra.PendienteAprobacion)]
    [InlineData("Anulado", 100, true, SituacionFacturaCompra.Anulada)]
    public void Depende_de_su_estado_de_lo_que_falta_y_de_si_ha_vencido(string estado, double pendiente, bool vencida, SituacionFacturaCompra esperada) =>
        PagoDeFactura.Situacion(estado, (decimal)pendiente, vencida).Should().Be(esperada);
}
