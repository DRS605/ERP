using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>Lo que se puede cambiar de una factura ya emitida: cuándo y cómo se cobra, en qué cuenta, la referencia del cliente y las notas internas.</summary>
public class GestionFacturaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Fecha = new(2026, 1, 15);
    private static readonly ClienteFacturado Cliente = new(Guid.NewGuid(), "Cliente SL", "B12345674", "Calle 1", "28001", "Madrid", "Madrid", "ES");
    private static readonly CuentaDeCobro Caixa = new(Guid.NewGuid(), "ES9121000418450200051332", "CaixaBank");

    /// <summary>363 € a 30, 60 y 90 días: 121 cada uno.</summary>
    private static Factura ATresPlazos()
    {
        var f = Factura.Emitir(Guid.NewGuid(), new NumeroFactura("FA", 2026, 1), Fecha, Fecha, Cliente, [new NuevaLinea("Servicio", 1m, 300m, "IVA21", 21m)], 0m, Reloj).Valor;
        f.GenerarVencimientos(true, 30, 3, 30, null);
        return f;
    }

    private static NuevoVencimiento El(int mes, int dia, decimal importe) => new(new DateOnly(2026, mes, dia), importe);

    private static IEnumerable<(int, DateOnly, decimal)> Plazos(Factura f) => f.Vencimientos.Select(v => (v.Numero, v.Fecha, v.Importe));

    [Fact]
    public void Los_vencimientos_se_cambian_por_otros_que_sumen_lo_mismo_y_se_numeran_por_fecha()
    {
        var f = ATresPlazos();

        f.CambiarVencimientos([El(5, 20, 163m), El(2, 1, 200m)], []).EsCorrecto.Should().BeTrue();

        Plazos(f).Should().BeEquivalentTo([(1, new DateOnly(2026, 2, 1), 200m), (2, new DateOnly(2026, 5, 20), 163m)]);
        f.FechaVencimiento.Should().Be(new DateOnly(2026, 5, 20), "es la del último");
        f.Total.Should().Be(363m);
    }

    [Fact]
    public void Lo_que_no_cuadra_no_se_guarda_y_dice_por_que()
    {
        var f = ATresPlazos();
        var antes = Plazos(f).ToList();

        f.CambiarVencimientos([], []).Error.Codigo.Should().Be("factura.sin_vencimientos");
        f.CambiarVencimientos([El(2, 1, 200m), El(3, 1, 100m)], []).Error.Should().Match<AlxorCore.Nucleo.Resultados.Error>(e =>
            e.Codigo == "factura.vencimientos_no_suman" && e.Mensaje.Contains("300,00") && e.Mensaje.Contains("363,00"));
        f.CambiarVencimientos([El(1, 14, 363m)], []).Error.Codigo.Should().Be("factura.vencimiento", "no vence antes de emitirse");
        f.CambiarVencimientos([El(2, 1, 400m), El(3, 1, -37m)], []).Error.Codigo.Should().Be("factura.vencimiento_sin_importe");
        f.CambiarVencimientos([El(2, 1, 363m), El(3, 1, 0m)], []).Error.Codigo.Should().Be("factura.vencimiento_sin_importe");
        f.CambiarVencimientos(Enumerable.Range(0, 61).Select(_ => El(2, 1, 5m)).ToList(), []).Error.Codigo.Should().Be("factura.demasiados_vencimientos");

        Plazos(f).Should().Equal(antes);
    }

    [Fact]
    public void Lo_que_va_en_una_remesa_se_queda_como_esta_y_con_su_numero()
    {
        var f = ATresPlazos();
        var segundo = f.Vencimientos[1];

        f.CambiarVencimientos([El(2, 1, 121m), El(3, 1, 242m)], [2]).Error.Should().Match<AlxorCore.Nucleo.Resultados.Error>(e =>
            e.Codigo == "factura.vencimiento_en_remesa" && e.Mensaje.Contains($"{segundo.Fecha:dd/MM/yyyy}"));

        f.CambiarVencimientos([El(2, 1, 100m), new(segundo.Fecha, 121m), El(6, 1, 100m), El(7, 1, 42m)], [2]).EsCorrecto.Should().BeTrue();
        Plazos(f).Should().BeEquivalentTo([(1, new DateOnly(2026, 2, 1), 100m), (2, segundo.Fecha, 121m), (3, new DateOnly(2026, 6, 1), 100m), (4, new DateOnly(2026, 7, 1), 42m)]);
        f.Vencimientos.Single(v => v.Numero == 2).Id.Should().Be(segundo.Id);
    }

    [Fact]
    public void Dos_vencimientos_iguales_con_uno_en_remesa_no_se_confunden()
    {
        var f = ATresPlazos();
        f.CambiarVencimientos([El(2, 1, 121m), El(2, 1, 121m), El(3, 1, 121m)], []).EsCorrecto.Should().BeTrue();

        f.CambiarVencimientos([El(2, 1, 121m), El(3, 1, 242m)], [1]).EsCorrecto.Should().BeTrue("el que está en la remesa sigue");
        f.CambiarVencimientos([El(3, 1, 363m)], [1]).Error.Codigo.Should().Be("factura.vencimiento_en_remesa");
    }

    [Fact]
    public void De_una_factura_que_ya_no_vale_solo_cambian_las_notas_internas()
    {
        var f = ATresPlazos();
        f.CambiarReferencia("PO-7").EsCorrecto.Should().BeTrue();
        f.MarcarRectificada();

        // Mandar lo que ya tenía no es cambiarlo.
        f.CambiarReferencia(" PO-7 ").EsCorrecto.Should().BeTrue();
        f.CambiarFormaDeCobro(null, null, null).EsCorrecto.Should().BeTrue();
        f.CambiarVencimientos(f.Vencimientos.Select(v => new NuevoVencimiento(v.Fecha, v.Importe)).Reverse().ToList(), []).EsCorrecto.Should().BeTrue();

        f.CambiarReferencia("PO-8").Error.Should().Match<AlxorCore.Nucleo.Resultados.Error>(e => e.Codigo == "factura.no_cambia" && e.Mensaje.Contains("rectificada"));
        f.CambiarFormaDeCobro(Guid.NewGuid(), "Giro", null).Error.Codigo.Should().Be("factura.no_cambia");
        f.CambiarVencimientos([El(2, 1, 363m)], []).Error.Codigo.Should().Be("factura.no_cambia");
        f.EstablecerNotasInternas("  Reclamada por teléfono ");
        (f.NotasInternas, f.Referencia).Should().Be(("Reclamada por teléfono", "PO-7"));
    }

    [Fact]
    public void La_forma_de_pago_y_la_cuenta_se_cambian_a_la_vez()
    {
        var f = ATresPlazos();
        f.EstablecerCuentaCobro(Caixa);
        var giro = Guid.NewGuid();

        f.CambiarFormaDeCobro(giro, "Giro 30 días", null).EsCorrecto.Should().BeTrue();
        (f.FormaPagoId, f.FormaPagoNombre, f.CuentaCobro).Should().Be((giro, "Giro 30 días", null));

        f.CambiarFormaDeCobro(null, null, Caixa).EsCorrecto.Should().BeTrue();
        (f.FormaPagoId, f.FormaPagoNombre, f.CuentaCobro).Should().Be((null, null, Caixa));
    }

    [Fact]
    public void Al_mandarla_queda_a_quien_y_cuando_la_ultima_vez()
    {
        var f = ATresPlazos();
        f.EnviadaEn.Should().BeNull();

        f.AnotarEnvio("a@ejemplo.es", new DateTimeOffset(2026, 1, 16, 9, 0, 0, TimeSpan.FromHours(1)));
        f.AnotarEnvio("a@ejemplo.es, b@ejemplo.es", new DateTimeOffset(2026, 1, 17, 9, 0, 0, TimeSpan.FromHours(1)));

        (f.EnviadaEn, f.EnviadaA).Should().Be((new DateTimeOffset(2026, 1, 17, 8, 0, 0, TimeSpan.Zero), "a@ejemplo.es, b@ejemplo.es"));
    }

    [Theory]
    [InlineData("Emitida", 10, false, SituacionFactura.PorCobrar)]
    [InlineData("Emitida", 10, true, SituacionFactura.Vencida)]
    [InlineData("Emitida", 0, false, SituacionFactura.Cobrada)]
    [InlineData("Rectificada", 10, true, SituacionFactura.Rectificada)]
    [InlineData("Anulada", 10, true, SituacionFactura.Anulada)]
    public void Su_situacion_sale_de_si_vale_y_de_lo_que_falta_por_cobrar(string estado, int pendiente, bool vencida, SituacionFactura situacion) =>
        CobroDeFactura.Situacion(estado, pendiente, vencida).Should().Be(situacion);

    [Theory]
    [InlineData(MedioPago.Transferencia, true)]
    [InlineData(MedioPago.Confirming, true)]
    [InlineData(MedioPago.NoIndicado, true)]
    [InlineData(MedioPago.Domiciliacion, false)]
    [InlineData(MedioPago.Efectivo, false)]
    [InlineData(MedioPago.Pagare, false)]
    public void Solo_se_le_dice_una_cuenta_a_quien_tiene_que_ingresar(MedioPago medio, bool ingresa) => MediosPago.SeIngresaEnCuenta(medio).Should().Be(ingresa);
}
