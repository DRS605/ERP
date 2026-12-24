using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Tesoreria.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Tesoreria.Tests;

public class CajasTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Autor Ana = new(Guid.NewGuid(), "Ana");
    private static readonly Autor Luis = new(Guid.NewGuid(), "Luis");
    private static readonly DateOnly Dia = new(2026, 3, 2);
    private static readonly DateTimeOffset Ahora = new(2026, 3, 2, 8, 0, 0, TimeSpan.Zero);

    private static Caja Nueva(Func<DatosCaja, DatosCaja>? con = null) => Caja.Crear(Empresa, (con ?? (d => d))(new DatosCaja("01", "Tienda")), Ahora).Valor;

    private static TurnoCaja Abierto(decimal fondo = 100m, decimal? anterior = null, Caja? caja = null) => TurnoCaja.Abrir(caja ?? Nueva(), 1, fondo, anterior, null, Ana, Dia, Ahora).Valor;

    private static Dictionary<string, decimal> Con(params (string Metodo, decimal Importe)[] importes) => importes.ToDictionary(i => i.Metodo, i => i.Importe);

    [Fact]
    public void Una_caja_guarda_los_datos_de_su_ficha()
    {
        var almacen = Guid.NewGuid();
        var caja = Nueva(d => d with
        {
            Codigo = " 01 ", AlmacenId = almacen, CentroCosteId = Guid.Empty, SerieTickets = "tn", SerieFacturas = " fn ", FondoHabitual = 100.004m, EfectivoMaximo = 600m,
            Metodos = ["Efectivo", " Tarjeta ", "tarjeta", ""], ArqueoCiego = true, Observaciones = " ",
        });

        caja.Codigo.Should().Be("01");
        caja.AlmacenId.Should().Be(almacen);
        caja.CentroCosteId.Should().BeNull();
        (caja.SerieTickets, caja.SerieFacturas).Should().Be(("TN", "FN"));
        (caja.FondoHabitual, caja.EfectivoMaximo).Should().Be((100m, 600m));
        caja.Metodos.Should().Equal("Efectivo", "Tarjeta");
        caja.Observaciones.Should().BeNull();
        (caja.Activa, caja.ArqueoCiego).Should().Be((true, true));
        caja.Admite("TARJETA").Should().BeTrue();
        caja.Admite("Bizum").Should().BeFalse();
        Nueva().Admite("Bizum").Should().BeTrue("sin decir con qué, se cobra con todo");
    }

    [Theory]
    [InlineData(null, "FA-1", null)]
    [InlineData("T 1", null, null)]
    [InlineData("T/1", null, "caja.serie_no_valida")]
    [InlineData("TICKETSNORTE", null, "caja.serie_no_valida")]
    [InlineData("FA", null, "caja.serie_mezclada")]
    [InlineData("R", null, "caja.serie_mezclada")]
    [InlineData(null, "R", "caja.serie_mezclada")]
    [InlineData(null, "T", "caja.serie_mezclada")]
    [InlineData("N", "n", "caja.serie_mezclada")]
    public void Los_tickets_las_facturas_y_las_rectificativas_no_comparten_serie(string? tickets, string? facturas, string? codigo)
    {
        var caja = Caja.Crear(Empresa, new DatosCaja("01", "Tienda") { SerieTickets = tickets, SerieFacturas = facturas }, Ahora);

        if (tickets == "T 1")
        {
            caja.Error.Codigo.Should().Be("caja.serie_no_valida");
            return;
        }

        (caja.EsFallo ? caja.Error.Codigo : null).Should().Be(codigo);
    }

    [Fact]
    public void Lo_que_no_vale_no_cambia_nada_de_la_ficha()
    {
        var caja = Nueva();

        caja.Actualizar(new DatosCaja("", "Otra")).Error.Codigo.Should().Be("caja.sin_nombre");
        caja.Actualizar(new DatosCaja("02", new string('x', 81))).Error.Codigo.Should().Be("caja.texto_largo");
        caja.Actualizar(new DatosCaja("02", "Otra") { FondoHabitual = -1m }).Error.Codigo.Should().Be("caja.importe_no_valido");
        caja.Actualizar(new DatosCaja("02", "Otra") { FondoHabitual = 100m, EfectivoMaximo = 50m }).Error.Codigo.Should().Be("caja.maximo_menor");
        caja.Actualizar(new DatosCaja("02", "Otra") { Metodos = Enumerable.Range(1, 11).Select(n => $"M{n}").ToList() }).Error.Codigo.Should().Be("caja.metodos_no_validos");
        (caja.Codigo, caja.Nombre).Should().Be(("01", "Tienda"));
    }

    [Fact]
    public void Se_abre_con_lo_que_hay_y_dice_lo_que_falta_de_la_ultima_vez()
    {
        var turno = Abierto(fondo: 95m, anterior: 100m);

        (turno.Abierto, turno.Fondo, turno.DiferenciaAlAbrir, turno.AbiertoPor, turno.CajaNombre).Should().Be((true, 95m, -5m, "Ana", "Tienda"));
        Abierto().DiferenciaAlAbrir.Should().Be(0m, "la primera vez no hay con qué comparar");
        TurnoCaja.Abrir(Nueva(), 1, -1m, null, null, Ana, Dia, Ahora).Error.Codigo.Should().Be("caja.importe_no_valido");
        var deBaja = Nueva();
        deBaja.Activar(false);
        TurnoCaja.Abrir(deBaja, 1, 0m, null, null, Ana, Dia, Ahora).Error.Codigo.Should().Be("caja.de_baja");
    }

    [Fact]
    public void Corregir_el_fondo_queda_anotado()
    {
        var turno = Abierto(100m);

        turno.CambiarFondo(110m, Luis, Ahora.AddMinutes(5)).EsCorrecto.Should().BeTrue();
        turno.CambiarFondo(110m, Luis, Ahora.AddMinutes(6)).EsCorrecto.Should().BeTrue();

        turno.Fondo.Should().Be(110m);
        turno.Anotaciones.Should().ContainSingle().Which.Should().Match<AnotacionCaja>(a => a.Quien == "Luis" && a.Texto.Contains("100,00") && a.Texto.Contains("110,00"));
    }

    [Fact]
    public void Lo_que_entra_y_sale_del_cajon_dice_para_que()
    {
        var turno = Abierto(100m);

        turno.Apuntar(TipoApunteCaja.Entrada, MotivoApunteCaja.Cambio, 50m, null, 100m, false, Ana, Ahora).EsCorrecto.Should().BeTrue();
        turno.Apuntar(TipoApunteCaja.Salida, MotivoApunteCaja.Compra, 12.5m, " Bolsas ", 150m, false, Ana, Ahora).Valor.Concepto.Should().Be("Bolsas");
        turno.EfectivoSinVentas.Should().Be(137.5m);

        turno.Apuntar(TipoApunteCaja.Salida, MotivoApunteCaja.Compra, 1m, " ", 100m, false, Ana, Ahora).Error.Codigo.Should().Be("caja.sin_concepto");
        turno.Apuntar(TipoApunteCaja.Entrada, MotivoApunteCaja.Otro, 1m, null, 100m, false, Ana, Ahora).Error.Codigo.Should().Be("caja.sin_concepto");
        turno.Apuntar(TipoApunteCaja.Salida, MotivoApunteCaja.Banco, 0m, null, 100m, false, Ana, Ahora).Error.Codigo.Should().Be("caja.importe_no_valido");
        turno.Apuntar((TipoApunteCaja)7, MotivoApunteCaja.Banco, 1m, null, 100m, false, Ana, Ahora).Error.Codigo.Should().Be("caja.apunte_no_valido");
    }

    [Fact]
    public void No_se_saca_mas_de_lo_que_hay_y_a_ciegas_no_se_dice_cuanto()
    {
        var turno = Abierto(100m);

        var aLaVista = turno.Apuntar(TipoApunteCaja.Salida, MotivoApunteCaja.Banco, 137.51m, null, 137.5m, false, Ana, Ahora).Error;
        var aCiegas = turno.Apuntar(TipoApunteCaja.Salida, MotivoApunteCaja.Banco, 137.51m, null, 137.5m, true, Ana, Ahora).Error;

        (aLaVista.Codigo, aCiegas.Codigo).Should().Be(("caja.no_hay_tanto", "caja.no_hay_tanto"));
        aLaVista.Mensaje.Should().Contain("137,50");
        aCiegas.Mensaje.Should().NotContain("137,50");
    }

    [Fact]
    public void Quitar_un_apunte_lo_recuerda()
    {
        var turno = Abierto();
        var apunte = turno.Apuntar(TipoApunteCaja.Salida, MotivoApunteCaja.Anticipo, 20m, "Marta", 100m, false, Ana, Ahora).Valor;

        turno.QuitarApunte(apunte.Id, Luis, Ahora).EsCorrecto.Should().BeTrue();

        turno.Apuntes.Should().BeEmpty();
        turno.Anotaciones.Should().ContainSingle().Which.Texto.Should().Contain("salida de 20,00 €").And.Contain("Marta").And.Contain("Ana");
        turno.QuitarApunte(apunte.Id, Luis, Ahora).Error.Codigo.Should().Be("caja.apunte_no_encontrado");
    }

    [Fact]
    public void Al_cerrar_se_compara_lo_contado_con_lo_que_deberia_haber()
    {
        var turno = Abierto(100m);
        turno.Apuntar(TipoApunteCaja.Salida, MotivoApunteCaja.Compra, 10m, "Bolsas", 100m, false, Ana, Ahora);

        var cerrado = turno.Cerrar(Con(("Efectivo", 250.4m), ("Tarjeta", 80m), ("Bizum", 0m)), Con(("efectivo", 338.4m), (" Tarjeta ", 80m)), [new PiezaContada(50m, 6), new PiezaContada(20m, 1), new PiezaContada(2m, 9), new PiezaContada(0.2m, 2)],
            100m, " Faltan dos euros ", Luis, Ahora.AddHours(8));

        cerrado.EsCorrecto.Should().BeTrue(cerrado.EsFallo ? cerrado.Error.Mensaje : "");
        turno.Recuento.Should().Equal(new RecuentoCaja("Efectivo", 340.4m, 338.4m), new RecuentoCaja("Tarjeta", 80m, 80m));
        (turno.Cobrado, turno.Diferencia, turno.FondoFinal, turno.Retirado).Should().Be((330.4m, -2m, 100m, 238.4m));
        (turno.Abierto, turno.CerradoPor, turno.Nota).Should().Be((false, "Luis", "Faltan dos euros"));
        turno.Desglose.Should().HaveCount(4);
        turno.Cerrar(Con(), Con(("Efectivo", 1m)), null, 0m, null, Luis, Ahora).Error.Codigo.Should().Be("caja.turno_cerrado");
        turno.Apuntar(TipoApunteCaja.Entrada, MotivoApunteCaja.Cambio, 1m, null, 0m, false, Ana, Ahora).Error.Codigo.Should().Be("caja.turno_cerrado");
        turno.CambiarFondo(1m, Ana, Ahora).Error.Codigo.Should().Be("caja.turno_cerrado");
        turno.QuitarApunte(turno.Apuntes.Single().Id, Ana, Ahora).Error.Codigo.Should().Be("caja.turno_cerrado");
    }

    [Fact]
    public void Hay_que_contar_todo_lo_que_se_ha_cobrado()
    {
        TurnoCaja Turno() => Abierto(100m);

        Turno().Cerrar(Con(("Tarjeta", 5m)), Con(("Tarjeta", 5m)), null, 0m, null, Ana, Ahora).Error.Should().Match<AlxorCore.Nucleo.Resultados.Error>(e => e.Codigo == "caja.falta_contar" && e.Mensaje.Contains("efectivo"));
        Turno().Cerrar(Con(("Tarjeta", 5m)), Con(("Efectivo", 100m)), null, 0m, null, Ana, Ahora).Error.Should().Match<AlxorCore.Nucleo.Resultados.Error>(e => e.Codigo == "caja.falta_contar" && e.Mensaje.Contains("tarjeta"));
        Turno().Cerrar(Con(), Con(("Efectivo", 100m)), [new PiezaContada(50m, 1)], 0m, null, Ana, Ahora).Error.Codigo.Should().Be("caja.desglose_no_cuadra");
        Turno().Cerrar(Con(), Con(("Efectivo", 100m)), [new PiezaContada(3m, 1), new PiezaContada(97m, 1)], 0m, null, Ana, Ahora).Error.Codigo.Should().Be("caja.desglose_no_cuadra");
        Turno().Cerrar(Con(), Con(("Efectivo", 100m)), null, 100.01m, null, Ana, Ahora).Error.Codigo.Should().Be("caja.fondo_no_valido");
        Turno().Cerrar(Con(), Con(("Efectivo", -1m)), null, 0m, null, Ana, Ahora).Error.Codigo.Should().Be("caja.importe_no_valido");

        // Aparece dinero de una forma de pago con la que no se ha cobrado nada: también se dice.
        var turno = Turno();
        turno.Cerrar(Con(), Con(("Efectivo", 100m), ("Bizum", 12m), ("Cheque", 0m)), null, 0m, null, Ana, Ahora).EsCorrecto.Should().BeTrue();
        turno.Recuento.Should().Equal(new RecuentoCaja("Efectivo", 100m, 100m), new RecuentoCaja("Bizum", 0m, 12m));
        turno.Diferencia.Should().Be(12m);
    }

    [Fact]
    public void Volver_a_abrir_dice_quien_y_por_que_y_se_cuenta_otra_vez()
    {
        var turno = Abierto(100m);
        turno.Reabrir("Nada", Ana, Ahora).Error.Codigo.Should().Be("caja.ya_abierta");
        turno.Cerrar(Con(), Con(("Efectivo", 90m)), null, 50m, null, Luis, Ahora);
        turno.Reabrir(" ", Ana, Ahora).Error.Codigo.Should().Be("caja.sin_motivo");

        turno.Reabrir("Había un billete debajo", Ana, Ahora).EsCorrecto.Should().BeTrue();

        (turno.Abierto, turno.Diferencia, turno.FondoFinal, turno.Retirado, turno.CerradoPor).Should().Be((true, 0m, 0m, 0m, null));
        turno.Recuento.Should().BeEmpty();
        turno.Anotaciones.Should().ContainSingle().Which.Texto.Should().Contain("Luis").And.Contain("-10,00").And.EndWith("Había un billete debajo");
    }

    [Fact]
    public void La_nota_se_cambia_y_se_quita()
    {
        var turno = Abierto();

        turno.CambiarNota("Una").EsCorrecto.Should().BeTrue();
        turno.CambiarNota(new string('x', 1001)).Error.Codigo.Should().Be("caja.texto_largo");
        turno.Nota.Should().Be("Una");
        turno.CambiarNota(null).EsCorrecto.Should().BeTrue();
        turno.Nota.Should().BeNull();
    }

    [Theory]
    [InlineData(999.99, false, false)]
    [InlineData(1000, false, true)]
    [InlineData(-1000, false, true)]
    [InlineData(1000, true, false)]
    [InlineData(10000, true, true)]
    public void Desde_mil_euros_no_se_puede_pagar_en_efectivo(double operacion, bool deFuera, bool prohibido) =>
        (LimiteEfectivo.PorQueNo((decimal)operacion, deFuera) is not null).Should().Be(prohibido);
}
