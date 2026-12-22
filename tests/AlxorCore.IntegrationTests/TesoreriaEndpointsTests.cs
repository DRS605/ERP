using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración del módulo Tesorería (cobros/pagos, saldo y sobrepago).</summary>
public sealed class TesoreriaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public TesoreriaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record ClienteResp(Guid Id);
    private sealed record FacturaResp(Guid Id, decimal Total);
    private sealed record GastoResp(Guid Id, decimal Total);
    private sealed record SaldoResp(decimal Total, decimal Liquidado, decimal Pendiente, string Estado);

    private static async Task<FacturaResp> EmitirFacturaAsync(HttpClient cliente, decimal precio)
    {
        var clienteId = (await (await cliente.PostAsJsonAsync("/clientes", new { Nombre = "Cliente SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<ClienteResp>())!.Id;
        var comando = new { ClienteId = clienteId, Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = precio, CodigoIva = "IVA0" } } };
        return (await (await cliente.PostAsJsonAsync("/facturas", comando)).Content.ReadFromJsonAsync<FacturaResp>())!;
    }

    private sealed record SugerenciaResp(string Tipo, Guid DocumentoId, string Documento, decimal Pendiente);
    private sealed record ApunteResp(DateOnly Fecha, decimal Importe, string Concepto, SugerenciaResp? Sugerencia);
    private sealed record ConciliacionResp(string Cuenta, decimal? SaldoInicial, decimal? SaldoFinal, List<ApunteResp> Apuntes);

    private static string RegistroN43(string codigo, params (int Inicio, string Valor)[] campos)
    {
        var buf = new char[80];
        Array.Fill(buf, ' ');
        for (var i = 0; i < codigo.Length; i++) buf[i] = codigo[i];
        foreach (var (inicio, valor) in campos)
            for (var i = 0; i < valor.Length && inicio + i < 80; i++) buf[inicio + i] = valor[i];
        return new string(buf);
    }

    private static string ImporteN43(decimal valor) => ((long)(valor * 100)).ToString("D14", System.Globalization.CultureInfo.InvariantCulture);

    private sealed record PrevisionResp(Guid Id, string Sentido, string Concepto, decimal Importe, DateOnly Fecha);

    [Fact]
    public async Task Previsiones_crear_listar_y_eliminar()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var crear = await cliente.PostAsJsonAsync("/tesoreria/previsiones", new { Sentido = "Ingreso", Concepto = "Subvención prevista", Importe = 1500m, Fecha = "2026-06-15" });
        crear.StatusCode.Should().Be(HttpStatusCode.Created);
        var creada = (await crear.Content.ReadFromJsonAsync<PrevisionResp>())!;
        creada.Sentido.Should().Be("Ingreso");
        creada.Importe.Should().Be(1500m);

        await cliente.PostAsJsonAsync("/tesoreria/previsiones", new { Sentido = "Gasto", Concepto = "Alquiler previsto", Importe = 800m, Fecha = "2026-06-01" });

        var lista = await cliente.GetFromJsonAsync<List<PrevisionResp>>("/tesoreria/previsiones");
        lista.Should().HaveCount(2);
        lista![0].Fecha.Should().Be(new DateOnly(2026, 6, 1)); // ordenadas por fecha

        var borrar = await cliente.DeleteAsync($"/tesoreria/previsiones/{creada.Id}");
        borrar.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await cliente.GetFromJsonAsync<List<PrevisionResp>>("/tesoreria/previsiones")).Should().HaveCount(1);

        // Importe inválido → 400.
        (await cliente.PostAsJsonAsync("/tesoreria/previsiones", new { Sentido = "Gasto", Concepto = "X", Importe = 0m, Fecha = "2026-06-01" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Conciliar_extracto_n43_sugiere_cobro_de_la_factura_pendiente()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var factura = await EmitirFacturaAsync(cliente, 242m); // total 242, pendiente 242

        var cabecera = RegistroN43("11", (10, "1234567890"), (20, "260101"), (26, "260131"), (32, "2"), (33, ImporteN43(0m)));
        var abono = RegistroN43("22", (10, "260115"), (16, "260115"), (27, "2"), (28, ImporteN43(242m)));
        var concepto = RegistroN43("23", (2, "01"), (4, "PAGO FACTURA CLIENTE"));
        var fin = RegistroN43("88");
        var contenido = string.Join("\r\n", cabecera, abono, concepto, fin);

        var resp = await cliente.PostAsJsonAsync("/tesoreria/conciliacion", new { Contenido = contenido });
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var conc = await resp.Content.ReadFromJsonAsync<ConciliacionResp>();

        conc!.Apuntes.Should().ContainSingle();
        var apunte = conc.Apuntes[0];
        apunte.Importe.Should().Be(242m);
        apunte.Sugerencia.Should().NotBeNull();
        apunte.Sugerencia!.Tipo.Should().Be("Cobro");
        apunte.Sugerencia.DocumentoId.Should().Be(factura.Id);
        apunte.Sugerencia.Pendiente.Should().Be(242m);

        // Confirmar la casación registrando el cobro sugerido deja la factura pagada.
        await cliente.PostAsJsonAsync("/cobros", new { FacturaId = apunte.Sugerencia.DocumentoId, Importe = apunte.Importe, Metodo = "Transferencia" });
        var saldo = await cliente.GetFromJsonAsync<SaldoResp>($"/facturas/{factura.Id}/saldo");
        saldo!.Pendiente.Should().Be(0m);
    }

    [Fact]
    public async Task Conciliar_extracto_invalido_devuelve_400()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var resp = await cliente.PostAsJsonAsync("/tesoreria/conciliacion", new { Contenido = "esto no es un fichero norma 43" });
        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Cobro_parcial_y_total_actualizan_el_saldo()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var factura = await EmitirFacturaAsync(cliente, 100m); // total 100 (IVA 0)

        var parcial = await cliente.PostAsJsonAsync("/cobros", new { FacturaId = factura.Id, Importe = 40m });
        parcial.StatusCode.Should().Be(HttpStatusCode.OK);
        var saldo1 = await parcial.Content.ReadFromJsonAsync<SaldoResp>();
        saldo1!.Liquidado.Should().Be(40m);
        saldo1.Pendiente.Should().Be(60m);
        saldo1.Estado.Should().Be("Parcial");

        var resto = await cliente.PostAsJsonAsync("/cobros", new { FacturaId = factura.Id, Importe = 60m });
        var saldo2 = await resto.Content.ReadFromJsonAsync<SaldoResp>();
        saldo2!.Pendiente.Should().Be(0m);
        saldo2.Estado.Should().Be("Liquidado");
    }

    [Fact]
    public async Task No_se_permite_sobrepago()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var factura = await EmitirFacturaAsync(cliente, 100m);

        var sobrepago = await cliente.PostAsJsonAsync("/cobros", new { FacturaId = factura.Id, Importe = 150m });
        sobrepago.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Consultar_saldo_de_factura()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var factura = await EmitirFacturaAsync(cliente, 200m);
        await cliente.PostAsJsonAsync("/cobros", new { FacturaId = factura.Id, Importe = 50m });

        var saldo = await cliente.GetFromJsonAsync<SaldoResp>($"/facturas/{factura.Id}/saldo");
        saldo!.Total.Should().Be(200m);
        saldo.Liquidado.Should().Be(50m);
        saldo.Pendiente.Should().Be(150m);
    }

    [Fact]
    public async Task Pago_de_un_gasto()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var gasto = (await (await cliente.PostAsJsonAsync("/gastos", new { Concepto = "Servicio", BaseImponible = 100m, CodigoIva = "IVA0" })).Content.ReadFromJsonAsync<GastoResp>())!;

        var pago = await cliente.PostAsJsonAsync("/pagos", new { GastoId = gasto.Id, Importe = 100m });
        pago.StatusCode.Should().Be(HttpStatusCode.OK);
        var saldo = await pago.Content.ReadFromJsonAsync<SaldoResp>();
        saldo!.Estado.Should().Be("Liquidado");
    }

    private sealed record ProyTramoResp(string Etiqueta, bool Vencido, decimal Entradas, decimal Salidas, decimal Neto, decimal SaldoProyectado);
    private sealed record ProyResp(decimal SaldoInicial, decimal SaldoFinal, decimal SaldoMinimo, DateOnly? FechaSaldoMinimo, List<ProyTramoResp> Tramos, int RetrasoCobrosDias, decimal TasaImpagoPct);

    [Fact]
    public async Task La_proyeccion_acumula_el_saldo_y_detecta_el_descubierto()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var hoy = Ayudas.Hoy.ToDateTime(TimeOnly.MinValue);
        // Un pago previsto de 200 dentro de 3 días y un cobro previsto de 500 dentro de 20 días.
        await cliente.PostAsJsonAsync("/tesoreria/previsiones", new { Sentido = "Gasto", Concepto = "Pago previsto", Importe = 200m, Fecha = hoy.AddDays(3).ToString("yyyy-MM-dd") });
        await cliente.PostAsJsonAsync("/tesoreria/previsiones", new { Sentido = "Ingreso", Concepto = "Cobro previsto", Importe = 500m, Fecha = hoy.AddDays(20).ToString("yyyy-MM-dd") });

        // Con un saldo de partida de 100: el pago de 200 lo deja en −100 (descubierto) antes de recuperarse a 400.
        var proy = await cliente.GetFromJsonAsync<ProyResp>("/tesoreria/proyeccion?saldoInicial=100&semanas=12");

        proy!.SaldoInicial.Should().Be(100m);
        proy.SaldoFinal.Should().Be(400m);       // 100 − 200 + 500
        proy.SaldoMinimo.Should().Be(-100m);      // tras el pago, antes del cobro
        proy.Tramos.Should().Contain(t => t.Salidas == 200m);
        proy.Tramos.Should().Contain(t => t.Entradas == 500m);
    }

    private sealed record CuentaBancoResp(Guid Id, string Alias, string? Banco, decimal SaldoActual);
    private sealed record PorBancoResp(string Banco, decimal Saldo, int Cuentas);
    private sealed record PosicionResp(decimal Total, List<PorBancoResp> PorBanco, List<CuentaBancoResp> Cuentas);

    [Fact]
    public async Task La_posicion_consolida_el_saldo_por_banco_y_alimenta_la_proyeccion()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var c1 = (await (await cliente.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new { Alias = "BBVA principal", Iban = "ES9121000418450200051332", Banco = "BBVA" })).Content.ReadFromJsonAsync<CuentaBancoResp>())!;
        var c2 = (await (await cliente.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new { Alias = "Santander", Iban = "ES7000491500010512345678", Banco = "Santander" })).Content.ReadFromJsonAsync<CuentaBancoResp>())!;

        (await cliente.PutAsJsonAsync($"/tesoreria/cuentas-bancarias/{c1.Id}/saldo", new { Saldo = 10000m })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await cliente.PutAsJsonAsync($"/tesoreria/cuentas-bancarias/{c2.Id}/saldo", new { Saldo = 5000m })).StatusCode.Should().Be(HttpStatusCode.OK);

        var pos = await cliente.GetFromJsonAsync<PosicionResp>("/tesoreria/posicion");
        pos!.Total.Should().Be(15000m);
        pos.PorBanco.Should().Contain(b => b.Banco == "BBVA" && b.Saldo == 10000m);
        pos.PorBanco.Should().Contain(b => b.Banco == "Santander" && b.Saldo == 5000m);

        // La proyección, sin saldo indicado, parte de la posición bancaria consolidada.
        var proy = await cliente.GetFromJsonAsync<ProyResp>("/tesoreria/proyeccion?semanas=4");
        proy!.SaldoInicial.Should().Be(15000m);
    }

    [Fact]
    public async Task El_escenario_retrasa_y_reduce_los_cobros()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var hoy = Ayudas.Hoy.ToDateTime(TimeOnly.MinValue);
        await cliente.PostAsJsonAsync("/tesoreria/previsiones", new { Sentido = "Gasto", Concepto = "Pago", Importe = 200m, Fecha = hoy.AddDays(3).ToString("yyyy-MM-dd") });
        await cliente.PostAsJsonAsync("/tesoreria/previsiones", new { Sentido = "Ingreso", Concepto = "Cobro", Importe = 500m, Fecha = hoy.AddDays(20).ToString("yyyy-MM-dd") });

        // Escenario pesimista: cobros +30 días y 10% de impago → el cobro de 500 pasa a 450 y más tarde.
        var proy = await cliente.GetFromJsonAsync<ProyResp>("/tesoreria/proyeccion?saldoInicial=100&semanas=12&retrasoCobros=30&tasaImpago=10");

        proy!.RetrasoCobrosDias.Should().Be(30);
        proy.TasaImpagoPct.Should().Be(10m);
        proy.Tramos.Should().Contain(t => t.Entradas == 450m);   // 500 − 10%
        proy.SaldoFinal.Should().Be(350m);                        // 100 − 200 + 450
        proy.SaldoMinimo.Should().Be(-100m);                      // el cobro llega más tarde
    }

    [Fact]
    public async Task La_proyeccion_mensual_agrupa_por_mes_natural()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var hoy = Ayudas.Hoy.ToDateTime(TimeOnly.MinValue);
        // Un cobro este mes y otro dentro de ~2 meses.
        await cliente.PostAsJsonAsync("/tesoreria/previsiones", new { Sentido = "Ingreso", Concepto = "Cobro mes 0", Importe = 300m, Fecha = hoy.ToString("yyyy-MM-dd") });
        await cliente.PostAsJsonAsync("/tesoreria/previsiones", new { Sentido = "Ingreso", Concepto = "Cobro mes 2", Importe = 500m, Fecha = hoy.AddMonths(2).ToString("yyyy-MM-dd") });

        var proy = await cliente.GetFromJsonAsync<ProyResp>("/tesoreria/proyeccion?saldoInicial=0&granularidad=Mensual&periodos=12");

        proy!.Tramos.Should().HaveCount(12);                 // horizonte de 12 meses
        proy.Tramos[0].Entradas.Should().Be(300m);           // mes en curso
        proy.Tramos[2].Entradas.Should().Be(500m);           // dos meses después
        proy.SaldoFinal.Should().Be(800m);                   // 0 + 300 + 500
    }
}
