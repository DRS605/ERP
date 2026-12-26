using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración del módulo Contabilidad (partida doble) y su enganche con Recepción.</summary>
public sealed class ContabilidadEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ContabilidadEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record ApunteResp(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoResp(Guid Id, int Ejercicio, int Numero, string Concepto, string Origen, decimal Total, List<ApunteResp> Apuntes);
    private sealed record ModoResp(string Modo);
    private sealed record FacturaRecibidaResp(Guid Id, string Estado, Guid? GastoId);
    private sealed record ConfigResp(string Modo, bool ContabilizacionAutomatica, int LongitudSubcuenta, bool PermitirAsientosDescuadrados);
    private sealed record PendienteResp(Guid Id, string Sentido, string OrigenTipo, string Referencia, string FechaDocumento, string FechaRegistro, decimal Total, string Estado, Guid? AsientoId);
    private sealed record FacturaResp(Guid Id, decimal Total);

    private static async Task PonerModoCompletoAsync(HttpClient cliente)
    {
        var modo = await cliente.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" });
        modo.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static async Task<PendienteResp> RecibirYValidarCompraAsync(HttpClient cliente)
    {
        var pdf = Convert.ToBase64String(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x34 });
        var recibida = (await (await cliente.PostAsJsonAsync("/recepcion/facturas", new { NombreArchivo = "f.pdf", ContenidoBase64 = pdf, TipoContenido = "application/pdf" })).Content.ReadFromJsonAsync<FacturaRecibidaResp>())!;
        await cliente.PostAsJsonAsync($"/recepcion/facturas/{recibida.Id}/validar", new { BaseImponible = 300m, FechaFactura = "2026-08-01", ProveedorTexto = "Suministros Ebro SL", NumeroFactura = "P-1", CodigoIva = "IVA21", PorcentajeIrpf = 0m });
        var contab = await cliente.PostAsync($"/recepcion/facturas/{recibida.Id}/contabilizar", null);
        contab.StatusCode.Should().Be(HttpStatusCode.OK);

        var pendientes = await cliente.GetFromJsonAsync<List<PendienteResp>>("/contabilidad/pendientes");
        return pendientes!.Single(p => p.Sentido == "Compra");
    }

    [Fact]
    public async Task Modo_por_defecto_es_simple()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var modo = await cliente.GetFromJsonAsync<ModoResp>("/contabilidad/modo");
        modo!.Modo.Should().Be("Simple");
    }

    [Fact]
    public async Task Crear_asiento_manual_cuadrado_aparece_en_el_diario()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var crear = await cliente.PostAsJsonAsync("/contabilidad/asientos", new
        {
            Fecha = "2026-03-15",
            Concepto = "Aportación de socio",
            Lineas = new[]
            {
                new { CuentaCodigo = "572", Debe = 1000m, Haber = 0m, Concepto = (string?)null },
                new { CuentaCodigo = "100", Debe = 0m, Haber = 1000m, Concepto = (string?)null },
            },
        });
        crear.StatusCode.Should().Be(HttpStatusCode.Created);

        var diario = await cliente.GetFromJsonAsync<List<AsientoResp>>("/contabilidad/diario?ejercicio=2026");
        diario!.Should().ContainSingle(a => a.Concepto == "Aportación de socio" && a.Total == 1000m);
    }

    [Fact]
    public async Task Asiento_descuadrado_devuelve_400()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var crear = await cliente.PostAsJsonAsync("/contabilidad/asientos", new
        {
            Fecha = "2026-03-15",
            Concepto = "Descuadrado",
            Lineas = new[]
            {
                new { CuentaCodigo = "572", Debe = 100m, Haber = 0m },
                new { CuentaCodigo = "700", Debe = 0m, Haber = 90m },
            },
        });
        crear.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Si_la_empresa_permite_descuadres_el_asiento_manual_se_crea()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cfg = await (await cliente.PutAsJsonAsync("/contabilidad/permitir-descuadres", new { Permitir = true })).Content.ReadFromJsonAsync<ConfigResp>();
        cfg!.PermitirAsientosDescuadrados.Should().BeTrue();

        var crear = await cliente.PostAsJsonAsync("/contabilidad/asientos", new
        {
            Fecha = "2026-03-15",
            Concepto = "Ajuste descuadrado",
            Lineas = new[]
            {
                new { CuentaCodigo = "572", Debe = 100m, Haber = 0m },
                new { CuentaCodigo = "700", Debe = 0m, Haber = 90m },
            },
        });
        crear.StatusCode.Should().Be(HttpStatusCode.Created);

        var diario = await cliente.GetFromJsonAsync<List<AsientoResp>>("/contabilidad/diario?ejercicio=2026");
        diario!.Should().Contain(a => a.Concepto == "Ajuste descuadrado");
    }

    [Fact]
    public async Task Por_defecto_una_compra_queda_pendiente_de_contabilizar_sin_generar_asiento()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await PonerModoCompletoAsync(cliente);

        var pendiente = await RecibirYValidarCompraAsync(cliente);

        // Queda pendiente: aún no hay asiento en el diario.
        pendiente.Estado.Should().Be("Pendiente");
        pendiente.AsientoId.Should().BeNull();
        var diario = await cliente.GetFromJsonAsync<List<AsientoResp>>("/contabilidad/diario?ejercicio=2026");
        diario!.Should().NotContain(a => a.Origen == "Compra");
    }

    [Fact]
    public async Task El_contable_ajusta_la_fecha_de_registro_y_contabiliza_desde_el_panel()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await PonerModoCompletoAsync(cliente);
        var pendiente = await RecibirYValidarCompraAsync(cliente);

        // La factura es del 01/08 pero el contable la registra en septiembre.
        var cambio = await cliente.PutAsJsonAsync($"/contabilidad/pendientes/{pendiente.Id}/fecha-registro", new { Fecha = "2026-09-30" });
        cambio.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var contab = await cliente.PostAsJsonAsync("/contabilidad/pendientes/contabilizar", new { Ids = new[] { pendiente.Id } });
        contab.StatusCode.Should().Be(HttpStatusCode.OK);

        // El asiento de compra (base 300, IVA 21 %) queda cuadrado y con la fecha de registro.
        var diario = await cliente.GetFromJsonAsync<List<AsientoResp>>("/contabilidad/diario?ejercicio=2026");
        var asiento = diario!.Single(a => a.Origen == "Compra");
        asiento.Total.Should().Be(363m);
        asiento.Apuntes.Sum(x => x.Debe).Should().Be(asiento.Apuntes.Sum(x => x.Haber));
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "629" && x.Debe == 300m);
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "472" && x.Debe == 63m);
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "400" && x.Haber == 363m);

        // Ya no aparece entre los pendientes.
        var pendientes = await cliente.GetFromJsonAsync<List<PendienteResp>>("/contabilidad/pendientes");
        pendientes!.Should().NotContain(p => p.Id == pendiente.Id);
    }

    [Fact]
    public async Task Con_contabilizacion_automatica_la_compra_se_asienta_al_instante()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await PonerModoCompletoAsync(cliente);

        var config = await (await cliente.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true })).Content.ReadFromJsonAsync<ConfigResp>();
        config!.ContabilizacionAutomatica.Should().BeTrue();

        var pdf = Convert.ToBase64String(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x34 });
        var recibida = (await (await cliente.PostAsJsonAsync("/recepcion/facturas", new { NombreArchivo = "f.pdf", ContenidoBase64 = pdf, TipoContenido = "application/pdf" })).Content.ReadFromJsonAsync<FacturaRecibidaResp>())!;
        await cliente.PostAsJsonAsync($"/recepcion/facturas/{recibida.Id}/validar", new { BaseImponible = 300m, FechaFactura = "2026-08-01", ProveedorTexto = "Suministros Ebro SL", NumeroFactura = "P-1", CodigoIva = "IVA21", PorcentajeIrpf = 0m });
        await cliente.PostAsync($"/recepcion/facturas/{recibida.Id}/contabilizar", null);

        // No queda nada pendiente y el asiento ya está en el diario.
        var pendientes = await cliente.GetFromJsonAsync<List<PendienteResp>>("/contabilidad/pendientes");
        pendientes!.Should().BeEmpty();
        var diario = await cliente.GetFromJsonAsync<List<AsientoResp>>("/contabilidad/diario?ejercicio=2026");
        diario!.Should().ContainSingle(a => a.Origen == "Compra" && a.Total == 363m);
    }

    [Fact]
    public async Task Una_factura_de_venta_en_modo_completo_genera_asiento_de_ingreso_al_contabilizar()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await PonerModoCompletoAsync(cliente);

        var clienteId = (await (await cliente.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Venta SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<FacturaResp>())!.Id;
        var factura = await (await cliente.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            FechaEmision = "2026-08-10",
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 1000m, CodigoIva = "IVA21" } },
        })).Content.ReadFromJsonAsync<FacturaResp>();

        var pendientes = await cliente.GetFromJsonAsync<List<PendienteResp>>("/contabilidad/pendientes");
        var venta = pendientes!.Single(p => p.Sentido == "Venta");
        venta.Total.Should().Be(1210m);

        var contab = await cliente.PostAsJsonAsync("/contabilidad/pendientes/contabilizar", new { Ids = new[] { venta.Id } });
        contab.StatusCode.Should().Be(HttpStatusCode.OK);

        var diario = await cliente.GetFromJsonAsync<List<AsientoResp>>("/contabilidad/diario?ejercicio=2026");
        var asiento = diario!.Single(a => a.Origen == "Venta");
        asiento.Apuntes.Sum(x => x.Debe).Should().Be(asiento.Apuntes.Sum(x => x.Haber));
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "430" && x.Debe == 1210m);   // cliente
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "705" && x.Haber == 1000m);  // ingreso
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "477" && x.Haber == 210m);   // IVA repercutido
    }

    [Fact]
    public async Task Una_regla_por_familia_elige_la_cuenta_de_ingreso_al_contabilizar_una_venta()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await PonerModoCompletoAsync(cliente);
        await cliente.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true });

        // Regla: las ventas de la familia «Mercaderías» van a la 700 (no a la genérica 705).
        var regla = await cliente.PostAsJsonAsync("/contabilidad/reglas", new { Sentido = "Venta", Familia = "Mercaderías", TipoTercero = (string?)null, CuentaCodigo = "700" });
        regla.StatusCode.Should().Be(HttpStatusCode.Created);

        // Artículo con esa familia + cliente + factura.
        var prod = (await (await cliente.PostAsJsonAsync("/productos", new { Nombre = "Camisa", PrecioUnitario = 100m, CodigoIva = "IVA21", Tipo = "Bien", Familia = "Mercaderías" })).Content.ReadFromJsonAsync<FacturaResp>())!;
        var clienteId = (await (await cliente.PostAsJsonAsync("/clientes", new { Nombre = "Tienda SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<FacturaResp>())!.Id;
        await cliente.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            FechaEmision = "2026-08-12",
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Camisa", PrecioUnitario = 100m, CodigoIva = "IVA21", ProductoId = prod.Id } },
        });

        var diario = await cliente.GetFromJsonAsync<List<AsientoResp>>("/contabilidad/diario?ejercicio=2026");
        var asiento = diario!.Single(a => a.Origen == "Venta");
        asiento.Apuntes.Should().Contain(x => x.CuentaCodigo == "700" && x.Haber == 100m);
        asiento.Apuntes.Should().NotContain(x => x.CuentaCodigo == "705");
    }

    [Fact]
    public async Task Un_ticket_del_TPV_en_modo_completo_queda_pendiente_de_contabilizar()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await PonerModoCompletoAsync(cliente);

        var ticket = await cliente.PostAsJsonAsync("/tickets", new
        {
            ClienteId = (Guid?)null,
            Serie = (string?)null,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Café", PrecioUnitario = 2m, CodigoIva = "IVA21" } },
        });
        ticket.StatusCode.Should().Be(HttpStatusCode.Created);

        var pendientes = await cliente.GetFromJsonAsync<List<PendienteResp>>("/contabilidad/pendientes");
        pendientes!.Should().Contain(p => p.Sentido == "Venta" && p.OrigenTipo == "Ticket");
    }

    [Fact]
    public async Task En_modo_simple_no_se_crean_documentos_pendientes()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        // Modo por defecto = Simple; recibir + validar + contabilizar una compra.
        var pdf = Convert.ToBase64String(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x34 });
        var recibida = (await (await cliente.PostAsJsonAsync("/recepcion/facturas", new { NombreArchivo = "f.pdf", ContenidoBase64 = pdf, TipoContenido = "application/pdf" })).Content.ReadFromJsonAsync<FacturaRecibidaResp>())!;
        await cliente.PostAsJsonAsync($"/recepcion/facturas/{recibida.Id}/validar", new { BaseImponible = 100m, FechaFactura = "2026-08-01", ProveedorTexto = "Prov", NumeroFactura = "P-9", CodigoIva = "IVA21", PorcentajeIrpf = 0m });
        await cliente.PostAsync($"/recepcion/facturas/{recibida.Id}/contabilizar", null);

        var pendientes = await cliente.GetFromJsonAsync<List<PendienteResp>>("/contabilidad/pendientes");
        pendientes!.Should().BeEmpty();
    }

    private sealed record BloqueoResp(DateOnly? FechaBloqueo, DateTimeOffset? ActualizadoEn);

    private static object AsientoCuadrado(string fecha, string concepto) => new
    {
        Fecha = fecha,
        Concepto = concepto,
        Lineas = new[]
        {
            new { CuentaCodigo = "572", Debe = 500m, Haber = 0m, Concepto = (string?)null },
            new { CuentaCodigo = "100", Debe = 0m, Haber = 500m, Concepto = (string?)null },
        },
    };

    [Fact]
    public async Task El_bloqueo_de_periodos_por_defecto_esta_abierto()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var bloqueo = await cliente.GetFromJsonAsync<BloqueoResp>("/contabilidad/bloqueo");
        bloqueo!.FechaBloqueo.Should().BeNull();
    }

    [Fact]
    public async Task Cerrar_un_periodo_rechaza_asientos_con_fecha_igual_o_anterior()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        // Cierra la contabilidad hasta el 30/06/2026.
        var cerrar = await cliente.PutAsJsonAsync("/contabilidad/bloqueo", new { Fecha = "2026-06-30" });
        cerrar.StatusCode.Should().Be(HttpStatusCode.OK);
        (await cliente.GetFromJsonAsync<BloqueoResp>("/contabilidad/bloqueo"))!.FechaBloqueo.Should().Be(new DateOnly(2026, 6, 30));

        // Un asiento dentro del periodo cerrado (en la fecha tope o antes) se rechaza con 409.
        var enTope = await cliente.PostAsJsonAsync("/contabilidad/asientos", AsientoCuadrado("2026-06-30", "Dentro del periodo cerrado"));
        enTope.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var antes = await cliente.PostAsJsonAsync("/contabilidad/asientos", AsientoCuadrado("2026-05-01", "Antes del periodo cerrado"));
        antes.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Un asiento posterior a la fecha de bloqueo sí se admite.
        var despues = await cliente.PostAsJsonAsync("/contabilidad/asientos", AsientoCuadrado("2026-07-01", "Periodo abierto"));
        despues.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Reabrir_los_periodos_vuelve_a_admitir_asientos_retroactivos()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        await cliente.PutAsJsonAsync("/contabilidad/bloqueo", new { Fecha = "2026-06-30" });
        (await cliente.PostAsJsonAsync("/contabilidad/asientos", AsientoCuadrado("2026-05-01", "Bloqueado"))).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Reabrir del todo (fecha = null) y reintentar el mismo asiento retroactivo.
        var reabrir = await cliente.PutAsJsonAsync("/contabilidad/bloqueo", new { Fecha = (string?)null });
        reabrir.StatusCode.Should().Be(HttpStatusCode.OK);
        (await cliente.GetFromJsonAsync<BloqueoResp>("/contabilidad/bloqueo"))!.FechaBloqueo.Should().BeNull();

        var ok = await cliente.PostAsJsonAsync("/contabilidad/asientos", AsientoCuadrado("2026-05-01", "Ya abierto"));
        ok.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task El_cierre_de_ejercicio_asienta_aunque_el_periodo_este_bloqueado()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        // Un gasto del ejercicio (grupo 6) para que el cierre tenga resultado que regularizar.
        var gasto = new
        {
            Fecha = "2026-03-10",
            Concepto = "Gasto del ejercicio",
            Lineas = new[]
            {
                new { CuentaCodigo = "629", Debe = 500m, Haber = 0m, Concepto = (string?)null },
                new { CuentaCodigo = "572", Debe = 0m, Haber = 500m, Concepto = (string?)null },
            },
        };
        (await cliente.PostAsJsonAsync("/contabilidad/asientos", gasto)).StatusCode.Should().Be(HttpStatusCode.Created);

        // Bloquear hasta 31/12/2026: el cierre debe poder asentar regularización y cierre a esa fecha igualmente.
        await cliente.PutAsJsonAsync("/contabilidad/bloqueo", new { Fecha = "2026-12-31" });

        var cierre = await cliente.PostAsync("/contabilidad/cierre?ejercicio=2026", null);
        cierre.StatusCode.Should().Be(HttpStatusCode.OK);

        var diario = await cliente.GetFromJsonAsync<List<AsientoResp>>("/contabilidad/diario?ejercicio=2026");
        diario!.Should().Contain(a => a.Origen == "Cierre");
    }

    private sealed record MayorLineaResp(Guid ApunteId, string Concepto, decimal Debe, decimal Haber, decimal SaldoAcumulado, bool Punteado, string? PunteoReferencia);

    [Fact]
    public async Task Puntear_y_despuntear_un_apunte_desde_el_mayor()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        // Un asiento con un apunte en la cuenta de bancos (572).
        var crear = await cliente.PostAsJsonAsync("/contabilidad/asientos", new
        {
            Fecha = "2026-04-10",
            Concepto = "Cobro de cliente",
            Lineas = new[]
            {
                new { CuentaCodigo = "572", Debe = 250m, Haber = 0m, Concepto = (string?)null },
                new { CuentaCodigo = "430", Debe = 0m, Haber = 250m, Concepto = (string?)null },
            },
        });
        crear.StatusCode.Should().Be(HttpStatusCode.Created);

        // Mayor de 572: un apunte, sin puntear.
        var mayor = await cliente.GetFromJsonAsync<List<MayorLineaResp>>("/contabilidad/mayor/572?ejercicio=2026");
        var apunte = mayor!.Single();
        apunte.Punteado.Should().BeFalse();

        // Puntear con referencia.
        var puntear = await cliente.PostAsJsonAsync("/contabilidad/puntear", new { ApunteIds = new[] { apunte.ApunteId }, Referencia = "EXT-ABR" });
        puntear.StatusCode.Should().Be(HttpStatusCode.OK);

        mayor = await cliente.GetFromJsonAsync<List<MayorLineaResp>>("/contabilidad/mayor/572?ejercicio=2026");
        mayor!.Single().Punteado.Should().BeTrue();
        mayor.Single().PunteoReferencia.Should().Be("EXT-ABR");

        // Despuntear.
        var despuntear = await cliente.PostAsJsonAsync("/contabilidad/despuntear", new { ApunteIds = new[] { apunte.ApunteId } });
        despuntear.StatusCode.Should().Be(HttpStatusCode.OK);

        mayor = await cliente.GetFromJsonAsync<List<MayorLineaResp>>("/contabilidad/mayor/572?ejercicio=2026");
        mayor!.Single().Punteado.Should().BeFalse();
        mayor.Single().PunteoReferencia.Should().BeNull();
    }

    private sealed record VerificacionResp(int Ejercicio, int NumeroAsientos, int? PrimerNumero, int? UltimoNumero,
        decimal TotalDebe, decimal TotalHaber, bool Cuadra, List<int> HuecosNumeracion, List<int> NumerosDuplicados);

    [Fact]
    public async Task La_verificacion_de_integridad_cuadra_y_la_numeracion_es_correlativa()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        (await cliente.PostAsJsonAsync("/contabilidad/asientos", AsientoCuadrado("2026-02-01", "Asiento 1"))).StatusCode.Should().Be(HttpStatusCode.Created);
        (await cliente.PostAsJsonAsync("/contabilidad/asientos", AsientoCuadrado("2026-02-02", "Asiento 2"))).StatusCode.Should().Be(HttpStatusCode.Created);

        var verif = await cliente.GetFromJsonAsync<VerificacionResp>("/contabilidad/verificacion?ejercicio=2026");

        verif!.Cuadra.Should().BeTrue();
        verif.TotalDebe.Should().Be(verif.TotalHaber);
        verif.NumeroAsientos.Should().Be(2);
        verif.PrimerNumero.Should().Be(1);
        verif.UltimoNumero.Should().Be(2);
        verif.HuecosNumeracion.Should().BeEmpty();
        verif.NumerosDuplicados.Should().BeEmpty();
    }

    [Fact]
    public async Task La_verificacion_de_un_ejercicio_sin_asientos_no_reporta_problemas()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var verif = await cliente.GetFromJsonAsync<VerificacionResp>("/contabilidad/verificacion?ejercicio=2099");

        verif!.NumeroAsientos.Should().Be(0);
        verif.Cuadra.Should().BeTrue(); // 0 = 0
        verif.HuecosNumeracion.Should().BeEmpty();
    }

    private sealed record PresupuestoLineaResp(string CuentaCodigo, string CuentaNombre, int Grupo, decimal Importe);
    private sealed record PvrLineaResp(string CuentaCodigo, int Grupo, decimal Presupuesto, decimal Real, decimal Desviacion, decimal? DesviacionPorcentaje);
    private sealed record PvrResp(int Ejercicio, List<PvrLineaResp> Gastos, List<PvrLineaResp> Ingresos,
        decimal PresupuestoGastos, decimal RealGastos, decimal PresupuestoIngresos, decimal RealIngresos,
        decimal ResultadoPresupuestado, decimal ResultadoReal);

    [Fact]
    public async Task Guardar_presupuesto_solo_admite_cuentas_de_gestion()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        // 572 no es de gestión → 409/400 de validación.
        var malo = await cliente.PutAsJsonAsync("/contabilidad/presupuesto", new
        {
            Ejercicio = 2026,
            Lineas = new[] { new { CuentaCodigo = "572", Importe = 1000m } },
        });
        malo.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 600 (compras) sí.
        var bueno = await cliente.PutAsJsonAsync("/contabilidad/presupuesto", new
        {
            Ejercicio = 2026,
            Lineas = new[] { new { CuentaCodigo = "600", Importe = 10000m } },
        });
        bueno.StatusCode.Should().Be(HttpStatusCode.OK);

        var lista = await cliente.GetFromJsonAsync<List<PresupuestoLineaResp>>("/contabilidad/presupuesto?ejercicio=2026");
        lista!.Should().ContainSingle(l => l.CuentaCodigo == "600" && l.Importe == 10000m);
    }

    [Fact]
    public async Task Presupuesto_vs_real_calcula_la_desviacion()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        // Presupuesto: gasto 600 = 1.000, ingreso 700 = 5.000.
        var guardar = await cliente.PutAsJsonAsync("/contabilidad/presupuesto", new
        {
            Ejercicio = 2026,
            Lineas = new[]
            {
                new { CuentaCodigo = "600", Importe = 1000m },
                new { CuentaCodigo = "700", Importe = 5000m },
            },
        });
        guardar.StatusCode.Should().Be(HttpStatusCode.OK);

        // Real: un gasto de 1.200 en 600 y un ingreso de 4.000 en 700.
        await cliente.PostAsJsonAsync("/contabilidad/asientos", new
        {
            Fecha = "2026-05-02",
            Concepto = "Compra",
            Lineas = new[]
            {
                new { CuentaCodigo = "600", Debe = 1200m, Haber = 0m, Concepto = (string?)null },
                new { CuentaCodigo = "572", Debe = 0m, Haber = 1200m, Concepto = (string?)null },
            },
        });
        await cliente.PostAsJsonAsync("/contabilidad/asientos", new
        {
            Fecha = "2026-05-03",
            Concepto = "Venta",
            Lineas = new[]
            {
                new { CuentaCodigo = "572", Debe = 4000m, Haber = 0m, Concepto = (string?)null },
                new { CuentaCodigo = "700", Debe = 0m, Haber = 4000m, Concepto = (string?)null },
            },
        });

        var pvr = await cliente.GetFromJsonAsync<PvrResp>("/contabilidad/presupuesto-vs-real?ejercicio=2026");

        var gasto = pvr!.Gastos.Single(l => l.CuentaCodigo == "600");
        gasto.Presupuesto.Should().Be(1000m);
        gasto.Real.Should().Be(1200m);
        gasto.Desviacion.Should().Be(200m);          // gastó 200 más de lo previsto (desfavorable)
        gasto.DesviacionPorcentaje.Should().Be(20m);

        var ingreso = pvr.Ingresos.Single(l => l.CuentaCodigo == "700");
        ingreso.Presupuesto.Should().Be(5000m);
        ingreso.Real.Should().Be(4000m);
        ingreso.Desviacion.Should().Be(-1000m);       // ingresó 1.000 menos (desfavorable)

        pvr.ResultadoPresupuestado.Should().Be(4000m); // 5000 - 1000
        pvr.ResultadoReal.Should().Be(2800m);          // 4000 - 1200
    }

    private static object Asiento(string fecha, string concepto, string c1, decimal d1, decimal h1, string c2, decimal d2, decimal h2) => new
    {
        Fecha = fecha,
        Concepto = concepto,
        Lineas = new[]
        {
            new { CuentaCodigo = c1, Debe = d1, Haber = h1, Concepto = (string?)null },
            new { CuentaCodigo = c2, Debe = d2, Haber = h2, Concepto = (string?)null },
        },
    };

    private sealed record RatiosResp(
        int Ejercicio, decimal ActivoTotal, decimal PatrimonioNeto, decimal FondoManiobra,
        decimal? Liquidez, decimal? Solvencia, decimal? Endeudamiento, decimal? Autonomia,
        decimal? RentabilidadFinanciera, decimal? Margen);

    [Fact]
    public async Task Los_ratios_financieros_se_calculan_desde_las_cuentas_anuales()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        // Capital 10.000 en bancos; venta 5.000 a clientes; gasto 3.000 a proveedores.
        (await cliente.PostAsJsonAsync("/contabilidad/asientos", Asiento("2026-01-02", "Capital", "572", 10000m, 0m, "100", 0m, 10000m))).StatusCode.Should().Be(HttpStatusCode.Created);
        (await cliente.PostAsJsonAsync("/contabilidad/asientos", Asiento("2026-03-01", "Venta", "430", 5000m, 0m, "700", 0m, 5000m))).StatusCode.Should().Be(HttpStatusCode.Created);
        (await cliente.PostAsJsonAsync("/contabilidad/asientos", Asiento("2026-03-05", "Compra", "600", 3000m, 0m, "400", 0m, 3000m))).StatusCode.Should().Be(HttpStatusCode.Created);

        var r = await cliente.GetFromJsonAsync<RatiosResp>("/contabilidad/ratios?ejercicio=2026");

        // Activo corriente 15.000 (bancos 10.000 + clientes 5.000); pasivo corriente 3.000; PN 12.000 (capital 10.000 + resultado 2.000).
        r!.ActivoTotal.Should().Be(15000m);
        r.PatrimonioNeto.Should().Be(12000m);
        r.FondoManiobra.Should().Be(12000m);
        r.Liquidez.Should().Be(5m);         // 15.000 / 3.000
        r.Solvencia.Should().Be(5m);        // 15.000 / 3.000
        r.Endeudamiento.Should().Be(0.25m); // 3.000 / 12.000
        r.Margen.Should().Be(40m);          // 2.000 / 5.000 * 100
        r.RentabilidadFinanciera.Should().BeApproximately(16.67m, 0.02m); // 2.000 / 12.000 * 100
    }

    private sealed record CompEjResp(int Ejercicio, decimal Ingresos, decimal Gastos, decimal Resultado, decimal TotalActivo, decimal PatrimonioNeto);
    private sealed record CompResp(List<CompEjResp> Ejercicios);

    [Fact]
    public async Task La_comparativa_multiejercicio_devuelve_las_cifras_por_anio_en_orden()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        (await cliente.PostAsJsonAsync("/contabilidad/asientos", Asiento("2025-04-01", "Venta 2025", "572", 1000m, 0m, "700", 0m, 1000m))).StatusCode.Should().Be(HttpStatusCode.Created);
        (await cliente.PostAsJsonAsync("/contabilidad/asientos", Asiento("2026-04-01", "Venta 2026", "572", 1500m, 0m, "700", 0m, 1500m))).StatusCode.Should().Be(HttpStatusCode.Created);

        var comp = await cliente.GetFromJsonAsync<CompResp>("/contabilidad/comparativa?ejercicio=2026&anios=2");

        comp!.Ejercicios.Should().HaveCount(2);
        comp.Ejercicios[0].Ejercicio.Should().Be(2025);
        comp.Ejercicios[0].Ingresos.Should().Be(1000m);
        comp.Ejercicios[1].Ejercicio.Should().Be(2026);
        comp.Ejercicios[1].Ingresos.Should().Be(1500m);
        comp.Ejercicios[1].Resultado.Should().Be(1500m);
    }

    private sealed record ExtractoResp(string CuentaCodigo, decimal SaldoAnterior, decimal SaldoFinal,
        decimal TotalDebe, decimal TotalHaber, List<MayorLineaResp> Lineas);

    [Fact]
    public async Task El_extracto_por_fechas_arrastra_el_saldo_anterior()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        // Movimientos de bancos (572) en enero, febrero y marzo.
        (await cliente.PostAsJsonAsync("/contabilidad/asientos", Asiento("2026-01-10", "Cobro enero", "572", 1000m, 0m, "700", 0m, 1000m))).StatusCode.Should().Be(HttpStatusCode.Created);
        (await cliente.PostAsJsonAsync("/contabilidad/asientos", Asiento("2026-02-10", "Cobro febrero", "572", 500m, 0m, "700", 0m, 500m))).StatusCode.Should().Be(HttpStatusCode.Created);
        (await cliente.PostAsJsonAsync("/contabilidad/asientos", Asiento("2026-03-10", "Pago marzo", "600", 300m, 0m, "572", 0m, 300m))).StatusCode.Should().Be(HttpStatusCode.Created);

        // Extracto de 572 solo en febrero: el saldo anterior recoge enero, y se ve el movimiento de febrero.
        var ext = await cliente.GetFromJsonAsync<ExtractoResp>("/contabilidad/extracto/572?ejercicio=2026&desde=2026-02-01&hasta=2026-02-28");

        ext!.SaldoAnterior.Should().Be(1000m);   // solo el cobro de enero
        ext.Lineas.Should().ContainSingle();     // solo el movimiento de febrero
        ext.Lineas[0].Debe.Should().Be(500m);
        ext.Lineas[0].SaldoAcumulado.Should().Be(1500m); // 1000 anterior + 500
        ext.SaldoFinal.Should().Be(1500m);
        ext.TotalDebe.Should().Be(500m);
        ext.TotalHaber.Should().Be(0m);
    }

    private sealed record EfeResp(int Ejercicio, decimal FlujosExplotacion, decimal FlujosInversion,
        decimal FlujosFinanciacion, decimal VariacionNeta, decimal EfectivoInicial, decimal EfectivoFinal);

    [Fact]
    public async Task El_estado_de_flujos_clasifica_explotacion_inversion_y_financiacion()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        // Cobro de venta (explotación +5.000), compra de maquinaria pagada (inversión −3.000),
        // aportación de capital en banco (financiación +10.000).
        (await cliente.PostAsJsonAsync("/contabilidad/asientos", Asiento("2026-02-01", "Cobro venta", "572", 5000m, 0m, "700", 0m, 5000m))).StatusCode.Should().Be(HttpStatusCode.Created);
        (await cliente.PostAsJsonAsync("/contabilidad/asientos", Asiento("2026-02-05", "Compra maquinaria", "213", 3000m, 0m, "572", 0m, 3000m))).StatusCode.Should().Be(HttpStatusCode.Created);
        (await cliente.PostAsJsonAsync("/contabilidad/asientos", Asiento("2026-02-10", "Aportación capital", "572", 10000m, 0m, "100", 0m, 10000m))).StatusCode.Should().Be(HttpStatusCode.Created);

        var efe = await cliente.GetFromJsonAsync<EfeResp>("/contabilidad/flujos-efectivo?ejercicio=2026");

        efe!.FlujosExplotacion.Should().Be(5000m);
        efe.FlujosInversion.Should().Be(-3000m);
        efe.FlujosFinanciacion.Should().Be(10000m);
        efe.VariacionNeta.Should().Be(12000m);
        efe.EfectivoInicial.Should().Be(0m);
        efe.EfectivoFinal.Should().Be(12000m);
    }

    private sealed record EcpnResp(int Ejercicio, decimal SaldoInicial, decimal Resultado, decimal OtrasVariaciones, decimal SaldoFinal);

    [Fact]
    public async Task El_estado_de_cambios_en_el_patrimonio_aisla_el_resultado()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        // Aportación de capital 10.000 y una venta de 5.000 (resultado del ejercicio).
        (await cliente.PostAsJsonAsync("/contabilidad/asientos", Asiento("2026-01-02", "Capital", "572", 10000m, 0m, "100", 0m, 10000m))).StatusCode.Should().Be(HttpStatusCode.Created);
        (await cliente.PostAsJsonAsync("/contabilidad/asientos", Asiento("2026-03-01", "Venta", "430", 5000m, 0m, "700", 0m, 5000m))).StatusCode.Should().Be(HttpStatusCode.Created);

        var ecpn = await cliente.GetFromJsonAsync<EcpnResp>("/contabilidad/cambios-patrimonio?ejercicio=2026");

        ecpn!.SaldoInicial.Should().Be(0m);          // sin apertura
        ecpn.Resultado.Should().Be(5000m);           // ingresos del ejercicio
        ecpn.OtrasVariaciones.Should().Be(10000m);   // la aportación de capital
        ecpn.SaldoFinal.Should().Be(15000m);         // 10.000 capital + 5.000 resultado
    }
}
