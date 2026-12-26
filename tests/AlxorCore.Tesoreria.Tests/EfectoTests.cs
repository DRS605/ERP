using AlxorCore.Nucleo.Comun;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Tesoreria.Tests;

/// <summary>Los pagarés, los cheques y las letras: sus datos, sus estados y cómo se reparten los vencimientos entre varios.</summary>
public sealed class EfectoTests
{
    private static readonly DateOnly Hoy = new(2026, 1, 1);
    private static readonly DateTimeOffset Ahora = new(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Factura = Guid.NewGuid();

    private static DatosPartidaEfecto Partida(decimal importe, string referencia = "FA2026/00001", int plazo = 1, int plazos = 1) => new(TipoDocumentoTesoreria.Factura, Factura, plazo, plazos, referencia, importe);

    private static DatosEfecto Datos(ClaseEfecto clase = ClaseEfecto.Pagare, string? numero = "8200123", int dias = 60, string? iban = null) =>
        new(clase, numero, Hoy, Hoy.AddDays(dias), Cruzado: true, Entidad: " Cajamar ", Iban: iban);

    private static Efecto Uno(ClaseEfecto clase = ClaseEfecto.Pagare, SentidoMovimiento sentido = SentidoMovimiento.Cobro, decimal importe = 121m) =>
        Efecto.Crear(Guid.NewGuid(), sentido, 1, Guid.NewGuid(), "Almacenes Turia SL", Datos(clase), [Partida(importe)], new Autor(null, "Ana"), Ahora).Valor;

    private static Dictionary<Guid, Guid> Movimientos(Efecto e) => e.Partidas.ToDictionary(p => p.Id, _ => Guid.NewGuid());

    [Fact]
    public void Un_pagare_nace_en_cartera_con_su_asiento_y_un_cheque_sin_el()
    {
        var pagare = Uno();
        (pagare.Nombre, pagare.ConArticulo, pagare.Estado, pagare.Importe, pagare.Entidad, pagare.Cruzado).Should().Be(("Pagaré nº 8200123", "el pagaré nº 8200123", EstadoEfecto.EnCartera, 121m, "Cajamar", false));
        (pagare.ContableId is null, pagare.FechaContable).Should().Be((false, Hoy));
        var cheque = Uno(ClaseEfecto.Cheque);
        (cheque.ContableId, cheque.Cruzado, cheque.Nombre).Should().Be(((Guid?)null, true, "Cheque nº 8200123"), "un cheque se contabiliza al ingresarlo");
        Uno(ClaseEfecto.Letra).ConArticulo.Should().Be("la letra nº 8200123");
    }

    [Theory]
    [InlineData("", 60, null, "efecto.sin_numero")]
    [InlineData("12345678901234567890123456", 60, null, "efecto.numero_largo")]
    [InlineData("1", -1, null, "efecto.vencimiento_no_valido")]
    [InlineData("1", 60, "ES0000", "efecto.iban_no_valido")]
    public void No_admite_datos_que_no_valen(string numero, int dias, string? iban, string codigo) =>
        Efecto.Crear(Guid.NewGuid(), SentidoMovimiento.Cobro, 1, null, "Turia", Datos(numero: numero, dias: dias, iban: iban), [Partida(10m)], new Autor(null, "Ana"), Ahora).Error.Codigo.Should().Be(codigo);

    [Fact]
    public void Los_abonos_que_descuenta_no_pueden_dejarlo_sin_importe()
    {
        var abono = new DatosPartidaEfecto(TipoDocumentoTesoreria.Factura, Guid.NewGuid(), 1, 1, "R2026/00001", -121m);
        Efecto.Crear(Guid.NewGuid(), SentidoMovimiento.Cobro, 1, null, "Turia", Datos(), [Partida(121m), abono], new Autor(null, "Ana"), Ahora).Error.Codigo.Should().Be("efecto.importe_no_valido");
        Efecto.Crear(Guid.NewGuid(), SentidoMovimiento.Cobro, 1, null, "Turia", Datos(), [Partida(121m), abono with { Importe = -21m }], new Autor(null, "Ana"), Ahora).Valor.Importe.Should().Be(100m);
    }

    [Fact]
    public void Cobrado_y_devuelto_conserva_su_asiento_y_se_puede_deshacer_paso_a_paso()
    {
        var e = Uno();
        var (contable, cobro, devolucion) = (e.ContableId, Guid.NewGuid(), Guid.NewGuid());
        e.Liquidar(Hoy.AddDays(60), cobro, Movimientos(e)).EsCorrecto.Should().BeTrue();
        e.Liquidar(Hoy.AddDays(60), cobro, Movimientos(e)).Error.Codigo.Should().Be("efecto.estado_no_valido");
        e.Devolver(Hoy.AddDays(65), " Falta de fondos ", 6.05m, devolucion, Movimientos(e), null).EsCorrecto.Should().BeTrue();
        (e.Estado, e.MotivoDevolucion, e.GastosDevolucion, e.ContableId).Should().Be((EstadoEfecto.Devuelto, "Falta de fondos", 6.05m, contable), "lo canceló su cobro");

        // El cobro no se anula mientras conste la devolución, y esta deja el efecto cobrado.
        e.NoSeDeshace(cobro)!.Codigo.Should().Be("efecto.estado_no_valido");
        e.Restituir(Hoy).Error.Codigo.Should().Be("efecto.con_movimiento");
        e.Deshacer(devolucion, Hoy.AddDays(70)).Valor.Should().BeTrue();
        (e.Estado, e.MotivoDevolucion, e.OperacionDevolucionId, e.ContableId).Should().Be((EstadoEfecto.Liquidado, (string?)null, (Guid?)null, contable));
        e.Deshacer(cobro, Hoy.AddDays(70)).Valor.Should().BeFalse("sus vencimientos seguían siendo suyos");
        (e.Estado, e.OperacionId, e.Partidas.All(p => p.MovimientoId is null)).Should().Be((EstadoEfecto.EnCartera, (Guid?)null, true));
    }

    [Fact]
    public void Devuelto_sin_cobrar_pierde_su_asiento_ese_dia_y_lo_recupera_si_vuelve_a_la_cartera()
    {
        var e = Uno();
        var antes = e.ContableId;
        e.Devolver(Hoy.AddDays(3), null, 0m, null, new Dictionary<Guid, Guid>(), null).EsCorrecto.Should().BeTrue();
        (e.ContableId, e.FinContable, e.Vivo).Should().Be(((Guid?)null, Hoy.AddDays(3), false));
        e.Restituir(Hoy.AddDays(4)).EsCorrecto.Should().BeTrue();
        (e.Estado, e.FechaContable, e.ContableId == antes, e.ContableId is null).Should().Be((EstadoEfecto.EnCartera, Hoy.AddDays(4), false, false), "es otro asiento, de ese día");
    }

    [Fact]
    public void Solo_se_corrigen_sus_datos_en_cartera_y_con_otra_fecha_se_rehace_su_asiento()
    {
        var e = Uno();
        var antes = e.ContableId;
        e.Modificar(Datos(dias: 90)).EsCorrecto.Should().BeTrue();
        (e.Vencimiento, e.ContableId).Should().Be((Hoy.AddDays(90), antes), "el asiento no lleva el vencimiento");
        e.Modificar(Datos(numero: "8200124")).EsCorrecto.Should().BeTrue();
        (e.Numero, e.ContableId == antes).Should().Be(("8200124", false));
        e.Liquidar(Hoy, Guid.NewGuid(), Movimientos(e));
        e.Modificar(Datos(numero: "9") with { Notas = "Ingresado en ventanilla" }).EsCorrecto.Should().BeTrue();
        (e.Numero, e.Notas).Should().Be(("8200124", "Ingresado en ventanilla"));
    }

    [Fact]
    public void Se_renueva_en_cartera_o_devuelto_y_se_anula_solo_en_cartera_con_un_motivo()
    {
        var e = Uno();
        e.Renovar(Hoy.AddDays(5), [new EfectoRelacionado(Guid.NewGuid(), "Pagaré nº 9", Hoy.AddDays(120), 121m)]).EsCorrecto.Should().BeTrue();
        (e.Estado, e.FinContable, e.ContableId, e.RenovadoPor.Count).Should().Be((EstadoEfecto.Renovado, Hoy.AddDays(5), (Guid?)null, 1));
        e.Renovar(Hoy, []).Error.Codigo.Should().Be("efecto.estado_no_valido");
        e.Anular("Error", Ahora).Error.Codigo.Should().Be("efecto.estado_no_valido");

        var otro = Uno();
        otro.Anular(" ", Ahora).Error.Codigo.Should().Be("efecto.sin_motivo");
        otro.Anular("Extraviado", Ahora).EsCorrecto.Should().BeTrue();
        (otro.Estado, otro.ContableId, otro.FinContable).Should().Be((EstadoEfecto.Anulado, (Guid?)null, (DateOnly?)null), "su asiento se corrige en su fecha");
    }

    [Fact]
    public void La_entrega_solo_es_de_los_emitidos()
    {
        Uno().Entregar(Hoy).Error.Codigo.Should().Be("efecto.recibido");
        var emitido = Uno(sentido: SentidoMovimiento.Pago);
        emitido.Entregar(Hoy).EsCorrecto.Should().BeTrue();
        emitido.FechaEntrega.Should().Be(Hoy);
        emitido.Restituir(Hoy).Error.Mensaje.Should().StartWith("Pagaré nº 8200123 está pendiente de cargo");
        emitido.Entregar(null);
        emitido.FechaEntrega.Should().BeNull();
    }

    [Fact]
    public void Cada_efecto_cubre_antes_lo_que_vence_antes_y_los_abonos_van_en_el_primero()
    {
        var abono = Partida(-20m, "R1");
        var reparto = RepartoEfectos.Repartir([(Partida(100m, "F2", 2, 2), Hoy.AddDays(60)), (Partida(100m, "F1"), Hoy.AddDays(30)), (abono, Hoy)], [90m, 90m]);
        reparto[0].Select(p => (p.Referencia, p.Importe)).Should().Equal(("R1", -20m), ("F1", 100m), ("F2", 10m));
        reparto[1].Select(p => (p.Referencia, p.Importe)).Should().Equal(("F2", 90m));
        reparto.SelectMany(r => r).Sum(p => p.Importe).Should().Be(180m);
    }
}
