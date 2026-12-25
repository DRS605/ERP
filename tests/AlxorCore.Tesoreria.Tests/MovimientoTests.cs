using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Tesoreria.Tests;

public sealed class RelojFijo : IReloj
{
    public DateTimeOffset AhoraUtc { get; init; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
}

public class MovimientoTests
{
    private static readonly IReloj Reloj = new RelojFijo();

    [Fact]
    public void Crear_movimiento_valido()
    {
        var mov = Movimiento.Crear(Guid.NewGuid(), TipoDocumentoTesoreria.Factura, Guid.NewGuid(), SentidoMovimiento.Cobro, 100m, new DateOnly(2026, 1, 5), "transferencia", Reloj);
        mov.EsCorrecto.Should().BeTrue();
        mov.Valor.Importe.Should().Be(100m);
        mov.Valor.EventosDominio.Should().ContainSingle(e => e is MovimientoRegistrado);
    }

    [Theory]
    [InlineData(SentidoMovimiento.Cobro, 0.75, 0.75)]
    [InlineData(SentidoMovimiento.Pago, 0.75, -0.75)]
    [InlineData(SentidoMovimiento.Pago, -3.12, 3.12)]
    public void Al_pagar_se_gana_cuando_sale_de_menos_y_al_cobrar_cuando_entra_de_mas(SentidoMovimiento sentido, decimal diferencia, decimal resultado)
    {
        var mov = Movimiento.Crear(Guid.NewGuid(), TipoDocumentoTesoreria.Gasto, Guid.NewGuid(), sentido, 30.25m, new DateOnly(2026, 1, 5), null, Reloj, new CobroEnDivisa("USD", 36.3m, diferencia)).Valor;

        (mov.ResultadoCambio, mov.ImporteBanco).Should().Be((resultado, 30.25m + diferencia));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Crear_rechaza_importe_no_positivo(decimal importe)
    {
        Movimiento.Crear(Guid.NewGuid(), TipoDocumentoTesoreria.Gasto, Guid.NewGuid(), SentidoMovimiento.Pago, importe, new DateOnly(2026, 1, 5), null, Reloj)
            .EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Reasignar_lleva_el_cobro_a_otro_documento_sin_cambiar_importe_ni_fecha()
    {
        var destino = Guid.NewGuid();
        var mov = Movimiento.Crear(Guid.NewGuid(), TipoDocumentoTesoreria.Factura, Guid.NewGuid(), SentidoMovimiento.Cobro, 50m, new DateOnly(2026, 1, 5), "Efectivo", Reloj).Valor;

        mov.ReasignarDocumento(destino);

        mov.DocumentoId.Should().Be(destino);
        mov.Importe.Should().Be(50m);
        mov.Fecha.Should().Be(new DateOnly(2026, 1, 5));
        mov.TipoDocumento.Should().Be(TipoDocumentoTesoreria.Factura);
    }

    [Fact]
    public void Lo_que_se_devuelve_al_cliente_es_un_cobro_en_negativo()
    {
        var hoy = new DateOnly(2026, 1, 5);
        var enEuros = Movimiento.Devolver(Guid.NewGuid(), Guid.NewGuid(), 20m, hoy, "Efectivo", Reloj).Valor;
        (enEuros.Importe, enEuros.ImporteBanco, enEuros.Sentido, enEuros.CompensacionId).Should().Be((-20m, -20m, SentidoMovimiento.Cobro, null));

        // Se devuelven 10,50 dólares que valían 8,40 € y le han costado 9 al banco: se pierden 0,60.
        var enDolares = Movimiento.Devolver(Guid.NewGuid(), Guid.NewGuid(), 8.4m, hoy, null, Reloj, new CobroEnDivisa("USD", 10.5m, 0.6m)).Valor;
        (enDolares.Importe, enDolares.ImporteDivisa, enDolares.DiferenciaCambio, enDolares.ImporteBanco).Should().Be((-8.4m, -10.5m, -0.6m, -9m));

        Movimiento.Devolver(Guid.NewGuid(), Guid.NewGuid(), 0m, hoy, null, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Compensar_son_dos_movimientos_unidos_que_no_mueven_dinero()
    {
        var (empresa, aFavor, pendiente, hoy) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 1, 5));

        var enEuros = Movimiento.Compensar(empresa, aFavor, new ImporteCompensado(30m), pendiente, new ImporteCompensado(30m), null, hoy, Reloj).Valor;
        (enEuros.AFavor.DocumentoId, enEuros.AFavor.Importe, enEuros.Pendiente.DocumentoId, enEuros.Pendiente.Importe).Should().Be((aFavor, -30m, pendiente, 30m));
        enEuros.AFavor.CompensacionId.Should().NotBeNull().And.Be(enEuros.Pendiente.CompensacionId);
        enEuros.AFavor.Metodo.Should().Be(Movimiento.MetodoCompensacion);

        // 50 dólares que valían 40 € en la que está a favor y 45,45 € en la otra.
        var enDolares = Movimiento.Compensar(empresa, aFavor, new ImporteCompensado(40m, 50m), pendiente, new ImporteCompensado(45.45m, 50m), "USD", hoy, Reloj).Valor;
        (enDolares.AFavor.ImporteDivisa, enDolares.AFavor.DiferenciaCambio, enDolares.Pendiente.ImporteDivisa, enDolares.Pendiente.DiferenciaCambio).Should().Be((-50m, -5.45m, 50m, 0m));
        (enDolares.AFavor.ImporteBanco + enDolares.Pendiente.ImporteBanco).Should().Be(0m);

        Movimiento.Compensar(empresa, aFavor, new ImporteCompensado(0m), pendiente, new ImporteCompensado(0m), null, hoy, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Reasignar_exige_documento_de_destino()
    {
        var mov = Movimiento.Crear(Guid.NewGuid(), TipoDocumentoTesoreria.Factura, Guid.NewGuid(), SentidoMovimiento.Cobro, 50m, new DateOnly(2026, 1, 5), null, Reloj).Valor;
        var accion = () => mov.ReasignarDocumento(Guid.Empty);
        accion.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(100, 0, EstadoSaldo.Pendiente)]
    [InlineData(100, 40, EstadoSaldo.Parcial)]
    [InlineData(100, 100, EstadoSaldo.Liquidado)]
    [InlineData(100, 120, EstadoSaldo.Liquidado)]
    [InlineData(-100, 0, EstadoSaldo.Pendiente)]
    [InlineData(-100, -40, EstadoSaldo.Parcial)]
    [InlineData(-100, -100, EstadoSaldo.Liquidado)]
    public void DerivarEstado_del_saldo(decimal total, decimal liquidado, EstadoSaldo esperado)
    {
        Movimiento.DerivarEstado(total, liquidado).Should().Be(esperado);
    }
}
