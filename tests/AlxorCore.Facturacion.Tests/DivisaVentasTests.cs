using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>V2d2: los documentos de venta en la moneda del cliente. Lo que se le cobra es lo que dice el documento; en euros, lo que eso vale al cambio.</summary>
public class DivisaVentasTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly DateOnly Dia = new(2026, 3, 10);
    private static readonly ClienteFacturado Cliente = new(Guid.NewGuid(), "Trading Inc", null, "5th Av.", "10001", "New York", null, "US");

    private static MonedaDocumento Dolar(decimal porEuro = 1.1m, bool pactado = false) => new("USD", TasaDeCambio.DePorEuro(porEuro), pactado);

    private static Factura EnDolares(params NuevaLinea[] lineas) => Emitir(0m, Dolar(), lineas);

    private static Factura Emitir(decimal irpf, MonedaDocumento moneda, params NuevaLinea[] lineas) =>
        Factura.Emitir(Empresa, new NumeroFactura("FA", 2026, 1), Dia, Dia, Cliente, lineas, irpf, Reloj, moneda: moneda).Valor;

    private static NuevaLinea Linea(decimal cantidad, decimal precio, decimal iva = 21m) => new("Bandeja", cantidad, precio, "IVA21", iva);

    [Fact]
    public void Un_importe_se_convierte_en_los_dos_sentidos_y_un_precio_guarda_mas_decimales()
    {
        var dolar = Dolar();

        dolar.PorEuro.Should().Be(1.1m);
        (dolar.AEuros(110m), dolar.DeEuros(100m)).Should().Be((100m, 110m));
        dolar.PrecioAEuros(0.12166m).Should().Be(0.1106m);
        dolar.PrecioDeEuros(0.11m).Should().Be(0.121m);
        dolar.Formatear(1234.5m).Should().Be("1.234,50 USD");
        MonedaDocumento.Euro.Formatear(1m).Should().Be("1,00 €");
        // De una moneda a otra se pasa por el euro, y en la misma no se toca nada.
        new MonedaDocumento("GBP", TasaDeCambio.DePorEuro(0.88m)).Desde(110m, dolar).Should().Be(88m);
        dolar.PrecioDesde(0.123456m, Dolar(2m)).Should().Be(0.123456m, "sigue en la misma moneda: el precio es el que se pactó");
    }

    [Fact]
    public void La_factura_lleva_sus_importes_en_su_moneda_y_en_euros_linea_a_linea()
    {
        var f = EnDolares(Linea(3m, 33.33m), Linea(1m, 10m, 0m));

        (f.BaseDivisa, f.CuotaIvaDivisa, f.TotalDivisa, f.TotalDocumento).Should().Be((109.99m, 21m, 130.99m, 130.99m));
        // 99,99 USD son 90,90 €, con 19,09 € de IVA; 10 USD, 9,09 €.
        (f.BaseImponible, f.CuotaIva, f.Total).Should().Be((99.99m, 19.09m, 119.08m));
        var l = f.Lineas[0];
        (l.PrecioDivisa, l.PrecioUnitario, l.BaseDivisa, l.Base).Should().Be((33.33m, 30.3m, 99.99m, 90.9m));
        (f.Divisa, f.Moneda.PorEuro, f.CambioPactado).Should().Be(("USD", 1.1m, false));
    }

    [Fact]
    public void En_euros_no_lleva_nada_en_otra_moneda()
    {
        var f = Emitir(0m, MonedaDocumento.Euro, Linea(3m, 33.33m));

        (f.BaseDivisa, f.TotalDivisa, f.Lineas[0].PrecioDivisa, f.TotalDocumento).Should().Be(((decimal?)null, (decimal?)null, (decimal?)null, f.Total));
        f.GenerarVencimientos(true, 30, 2, 30, null);
        f.Vencimientos.Should().OnlyContain(v => v.ImporteDivisa == null);
    }

    [Fact]
    public void La_retencion_se_calcula_en_las_dos()
    {
        var f = Emitir(15m, Dolar(), Linea(1m, 110m));

        (f.RetencionDivisa, f.TotalDivisa).Should().Be((16.5m, 116.6m));
        (f.RetencionIrpf, f.Total).Should().Be((15m, 106m));
    }

    [Fact]
    public void Lo_que_se_debe_en_euros_se_cobra_exacto_aunque_la_factura_vaya_en_otra_moneda()
    {
        // El impuesto sobre los envases de plástico: 0,45 € por kilo, no lo que salga al cambiar de moneda dos veces.
        var f = EnDolares(Linea(1m, 110m), new NuevaLinea("Impuesto sobre los envases de plástico", 3.337m, 0.45m, "IVA21", 21m, ImpuestoPlastico: true, EnEuros: true));

        var l = f.Lineas[1];
        (l.PrecioUnitario, l.Base).Should().Be((0.45m, 1.5m));
        (l.BaseDivisa, l.PrecioDivisa).Should().Be((1.65m, 0.495m));
    }

    [Fact]
    public void Los_vencimientos_van_en_su_moneda_y_suman_justo_en_las_dos()
    {
        var f = EnDolares(Linea(3m, 33.33m));
        f.GenerarVencimientos(true, 30, 3, 30, null);

        f.Vencimientos.Select(v => (v.ImporteDivisa, v.Importe)).Should().Equal((40.33m, 36.66m), (40.33m, 36.66m), (40.33m, 36.67m));
        (f.TotalDivisa, f.Total).Should().Be((120.99m, 109.99m));

        // A mano se escriben en su moneda, y lo que falta se dice en ella.
        f.CambiarVencimientos([new(Dia.AddDays(10), 100m)], []).Error.Mensaje.Should().Be("Los vencimientos suman 100,00 USD y la factura es de 120,99 USD.");
        f.CambiarVencimientos([new(Dia.AddDays(10), 100m), new(Dia.AddDays(20), 20.99m)], []).EsCorrecto.Should().BeTrue();
        f.Vencimientos.Select(v => (v.ImporteDivisa, v.Importe)).Should().Equal((100m, 90.91m), (20.99m, 19.08m));

        // Lo que va en una remesa no se mueve, y el resto se lleva justo lo que queda.
        f.CambiarVencimientos([new(Dia.AddDays(5), 10m), new(Dia.AddDays(6), 10.99m), new(Dia.AddDays(10), 100m)], [1]).EsCorrecto.Should().BeTrue();
        f.Vencimientos.Sum(v => v.Importe).Should().Be(109.99m);
        f.Vencimientos.Single(v => v.ImporteDivisa == 100m).Importe.Should().Be(90.91m);
    }

    [Fact]
    public void Un_pedido_o_un_albaran_con_algo_hecho_no_cambia_de_moneda_pero_si_de_cambio()
    {
        var p = PedidoVenta.Crear(Empresa, Guid.NewGuid(), "Trading Inc", Dia, 1, [new LineaDePedido(null, Guid.NewGuid(), "Naranja", 10m, 2m, 0m, "IVA4")], Reloj).Valor;
        p.EstablecerMoneda(Dolar()).EsCorrecto.Should().BeTrue();
        p.Confirmar();
        p.EstablecerMoneda(MonedaDocumento.Euro).EsCorrecto.Should().BeTrue("todavía no se ha entregado nada");
        p.EstablecerMoneda(Dolar());
        p.RegistrarEntrega([(p.Lineas[0].Id, 4m)]);
        p.EstablecerMoneda(MonedaDocumento.Euro).Error.Should().Match<AlxorCore.Nucleo.Resultados.Error>(e => e.Codigo == "pedidoventa.divisa_con_entregas" && e.Mensaje.Contains("en USD: no puede pasar a EUR"));
        p.EstablecerMoneda(Dolar(1.2m, true)).EsCorrecto.Should().BeTrue();
        (p.Divisa, p.Moneda.PorEuro, p.CambioPactado).Should().Be(("USD", 1.2m, true));

        var a = AlbaranVenta.Crear(Empresa, Guid.NewGuid(), "Trading Inc", 1, Dia, null, [new NuevaLineaAlbaran(null, "Naranja", 10m, 2m, 0m, "IVA4")], Reloj).Valor;
        a.EstablecerMoneda(Dolar()).EsCorrecto.Should().BeTrue();
        a.Facturar(Guid.NewGuid(), [(a.Lineas[0].Id, 4m)]).EsCorrecto.Should().BeTrue();
        a.EstablecerMoneda(MonedaDocumento.Euro).Error.Codigo.Should().Be("albaranventa.divisa_facturado");
        a.EstablecerMoneda(Dolar(1.2m)).EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void Un_cargo_pasa_a_la_otra_moneda_salvo_si_es_un_tanto_por_ciento()
    {
        DatosCargo Cargo(decimal valor, CalculoCargo calculo) => new("Portes", valor, "IVA21", calculo);

        Cargo(30m, CalculoCargo.Importe).Pasar(MonedaDocumento.Euro, Dolar()).Valor.Should().Be(33m);
        Cargo(0.0333m, CalculoCargo.PorKilo).Pasar(MonedaDocumento.Euro, Dolar()).Valor.Should().Be(0.0366m);
        Cargo(5m, CalculoCargo.Porcentaje).Pasar(MonedaDocumento.Euro, Dolar()).Valor.Should().Be(5m);
        Cargo(33m, CalculoCargo.Importe).Pasar(Dolar(), MonedaDocumento.Euro).Valor.Should().Be(30m);
    }

    // ---------------------------------------------------------------------------- En qué moneda y a qué cambio

    private sealed class Cambios : IConversorDivisa
    {
        public Dictionary<string, (decimal PorEuro, DateOnly Fecha)> Hay { get; } = new(StringComparer.Ordinal) { ["USD"] = (1.1m, Dia) };

        public Task<CambioVigente?> CambioVigenteAsync(Guid empresaId, string divisa, DateOnly fecha, CancellationToken ct = default) =>
            Task.FromResult(Hay.TryGetValue(divisa, out var c) && c.Fecha <= fecha ? new CambioVigente(TasaDeCambio.DePorEuro(c.PorEuro), c.Fecha) : null);

        public async Task<decimal?> TasaVigenteAsync(Guid empresaId, string divisa, DateOnly fecha, CancellationToken ct = default) => (await CambioVigenteAsync(empresaId, divisa, fecha, ct))?.Tasa;

        public async Task<decimal?> AEurosAsync(Guid empresaId, string divisa, decimal importe, DateOnly fecha, CancellationToken ct = default) => importe * await TasaVigenteAsync(empresaId, divisa, fecha, ct);
    }

    private sealed record Papel(string NumeroCompleto, MonedaDocumento Moneda) : IDocumentoConMoneda;

    private readonly Cambios _cambios = new();
    private readonly AvisosPeticion _avisos = new();

    private async Task<AlxorCore.Nucleo.Resultados.Resultado<MonedaDocumento>> Resolver(string? divisa = null, decimal? cambio = null, DateOnly? fecha = null, (MonedaDocumento, DateOnly)? actual = null,
        params MonedaDocumento[] vienen) =>
        await new MonedasDeVenta(_cambios, _avisos).ResolverAsync(DocumentoConCabecera.Pedido, Empresa, new MonedaPedida(divisa, cambio), null, fecha ?? Dia, actual,
            vienen.Select((m, i) => new Papel($"P-{i + 1}", m)).ToList(), default);

    [Fact]
    public async Task Sin_decir_nada_va_en_euros_o_en_la_de_lo_que_sale()
    {
        (await Resolver()).Valor.Should().Be(MonedaDocumento.Euro);
        (await Resolver(vienen: [Dolar(1.05m)])).Valor.Should().Be(Dolar(), "el cambio que no se acordó no pasa de un documento a otro: es el de su día");
        (await Resolver(vienen: [Dolar(1.05m, true), Dolar(1.05m, true)])).Valor.Should().Be(Dolar(1.05m, true));
        _avisos.Avisos.Should().BeEmpty();

        (await Resolver(vienen: [Dolar(1.05m, true), Dolar(1.06m, true)])).Valor.Should().Be(Dolar());
        _avisos.Recoger().Should().ContainSingle().Which.Should().StartWith("No todo lo que se junta tiene el mismo cambio acordado");
    }

    [Fact]
    public async Task No_se_juntan_dos_monedas_ni_se_cambia_la_de_lo_que_sale()
    {
        (await Resolver(vienen: [Dolar(), MonedaDocumento.Euro])).Error.Should().Match<AlxorCore.Nucleo.Resultados.Error>(e =>
            e.Codigo == "pedido_venta.varias_divisas" && e.Mensaje == "Lo que se junta no está en la misma moneda: P-1 va en USD y P-2, en EUR. Haz un pedido con cada una.");
        (await Resolver("EUR", vienen: [Dolar()])).Error.Codigo.Should().Be("pedido_venta.otra_divisa");
        (await Resolver("usd ", vienen: [Dolar()])).Valor.Divisa.Should().Be("USD");
    }

    [Fact]
    public async Task Al_cambiarlo_se_queda_con_el_que_tenia_si_no_se_mueve_de_dia()
    {
        (await Resolver(actual: (Dolar(1.05m), Dia))).Valor.PorEuro.Should().Be(1.05m);
        (await Resolver(actual: (Dolar(1.05m), Dia.AddDays(-1)))).Valor.PorEuro.Should().Be(1.1m, "ha pasado a otro día");
        (await Resolver(actual: (Dolar(1.05m, true), Dia.AddDays(-1)))).Valor.Should().Be(Dolar(1.05m, true), "es el que se acordó");
        (await Resolver(cambio: 0m, actual: (Dolar(1.05m, true), Dia))).Valor.Should().Be(Dolar(), "cero es el del día");
        (await Resolver("EUR", actual: (Dolar(), Dia))).Valor.Should().Be(MonedaDocumento.Euro);
        // El que ya tenía, escrito con los decimales con que se enseña, es el mismo.
        var tenia = new MonedaDocumento("USD", 0.92345678901234m);
        (await Resolver(cambio: tenia.PorEuro, actual: (tenia, Dia))).Valor.Should().Be(tenia with { Pactado = true });
    }

    [Fact]
    public async Task Hace_falta_un_cambio_y_uno_que_tenga_sentido()
    {
        (await Resolver("GBP")).Error.Should().Match<AlxorCore.Nucleo.Resultados.Error>(e =>
            e.Codigo == "divisa.sin_tasa" && e.Mensaje == "No hay ningún cambio de GBP para el 10/03/2026. Ponlo en Divisas o escribe el que hayas acordado con el cliente.");
        (await Resolver("GBP", 0.86m)).Valor.PorEuro.Should().Be(0.86m, "el acordado vale aunque no haya ninguno");
        (await Resolver("GBP", -1m)).Error.Codigo.Should().Be("divisa.cambio_invalido");
        (await Resolver("XXZ")).Error.Codigo.Should().Be("divisa.desconocida");
        (await Resolver("JPY", 160m)).Error.Codigo.Should().Be("divisa.sin_centimos");
        _avisos.Avisos.Should().BeEmpty();

        // El último es de hace más de una semana: sirve, pero se dice.
        (await Resolver("USD", fecha: Dia.AddDays(7))).EsCorrecto.Should().BeTrue();
        _avisos.Avisos.Should().BeEmpty();
        (await Resolver("USD", fecha: Dia.AddDays(8))).EsCorrecto.Should().BeTrue();
        _avisos.Recoger().Should().Equal("El último cambio de USD es del 10/03/2026: pon el del 18/03/2026 en Divisas.");

        // Puesto al revés.
        (await Resolver("USD", 0.91m)).EsCorrecto.Should().BeTrue();
        _avisos.Recoger().Should().ContainSingle().Which.Should().Contain("se aleja del que hay en Divisas (1 € = 1,10 USD)");
    }
}
