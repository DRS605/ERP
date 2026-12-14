using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Gastos.Tests;

public class GastoAprobacionTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly DateOnly Fecha = new(2026, 1, 20);

    private static Gasto NuevoGasto() =>
        Gasto.Registrar(Empresa, null, "Proveedor SL", "Obra grande", Fecha, 5000m, "IVA21", 0m, Reloj).Valor;

    [Fact]
    public void Marcar_pendiente_retiene_el_gasto_y_retira_el_evento()
    {
        var gasto = NuevoGasto();
        gasto.EventosDominio.Should().ContainSingle(e => e is GastoRegistrado);

        gasto.MarcarPendienteAprobacion(Reloj);

        gasto.Estado.Should().Be(EstadoGasto.PendienteAprobacion);
        gasto.EventosDominio.Should().BeEmpty(); // no se contabiliza ni dispara webhooks mientras está pendiente
    }

    [Fact]
    public void Aprobar_un_pendiente_lo_registra_y_reemite_el_evento()
    {
        var gasto = NuevoGasto();
        gasto.MarcarPendienteAprobacion(Reloj);

        var r = gasto.Aprobar(Reloj);

        r.EsCorrecto.Should().BeTrue();
        gasto.Estado.Should().Be(EstadoGasto.Registrado);
        gasto.EventosDominio.Should().ContainSingle(e => e is GastoRegistrado);
    }

    [Fact]
    public void Rechazar_un_pendiente_lo_anula()
    {
        var gasto = NuevoGasto();
        gasto.MarcarPendienteAprobacion(Reloj);

        var r = gasto.RechazarAprobacion(Reloj);

        r.EsCorrecto.Should().BeTrue();
        gasto.Estado.Should().Be(EstadoGasto.Anulado);
        gasto.EventosDominio.Should().BeEmpty();
    }

    [Fact]
    public void No_se_puede_aprobar_un_gasto_que_no_esta_pendiente()
    {
        var gasto = NuevoGasto(); // Registrado, no pendiente

        var r = gasto.Aprobar(Reloj);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("gasto.no_pendiente");
    }
}
