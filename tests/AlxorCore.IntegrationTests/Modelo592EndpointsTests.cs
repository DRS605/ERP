using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// La declaración del impuesto sobre los envases de plástico durante un año: quien compra en otro país de la UE, quien fabrica y quien pide la
/// devolución de lo que pagó aquí. El reloj se adelanta de un trimestre a otro.
/// </summary>
public sealed class Modelo592EndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private const string CipFabricante = "ES00044FP001A";
    private const string CipAdquirente = "ES00044AP001B";

    private readonly FabricaApiPruebas _fabrica;

    public Modelo592EndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed class Calendario
    {
        public DateTimeOffset Ahora { get; private set; }

        /// <summary>Pone el reloj a las doce de ese día de 2030, o del año que se diga.</summary>
        public void Es(int dia, int mes, int anio = 2030) => Ahora = new DateTimeOffset(anio, mes, dia, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class RelojDeCalendario(Calendario calendario, IContextoEmpresa contexto) : IReloj
    {
        public DateTimeOffset AhoraUtc => calendario.Ahora;

        public ZonaHoraria Zona => contexto.Zona;
    }

    /// <summary>Una empresa con la contabilidad completa y automática, y el reloj en nuestras manos. La sesión se abre con el de verdad.</summary>
    private async Task<(HttpClient Cliente, Calendario Hoy)> EmpresaAsync(bool completa = true) => await EmpresaAsync((await Ayudas.ConEmpresaAsync(_fabrica)).Item1, completa);

    private async Task<(HttpClient Cliente, Calendario Hoy)> EmpresaAsync(HttpClient sesion, bool completa)
    {
        var calendario = new Calendario();
        calendario.Es(10, 1);
        var c = _fabrica.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IReloj>(sp => new RelojDeCalendario(calendario, sp.GetRequiredService<IContextoEmpresa>())))).CreateClient();
        c.DefaultRequestHeaders.Authorization = sesion.DefaultRequestHeaders.Authorization;
        if (completa)
        {
            await JsonAsync(c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" }));
            await JsonAsync(c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true }));
        }

        return (c, calendario);
    }

    private static async Task<JsonElement> JsonAsync(Task<HttpResponseMessage> peticion, HttpStatusCode? esperado = null)
    {
        var r = await peticion;
        var texto = await r.Content.ReadAsStringAsync();
        (esperado is { } e ? r.StatusCode == e : r.IsSuccessStatusCode).Should().BeTrue($"{(int)r.StatusCode} {texto}");
        using var json = JsonDocument.Parse(texto.Length == 0 ? "null" : texto);
        return json.RootElement.Clone();
    }

    private static Task<JsonElement> CrearAsync(HttpClient c, string ruta, object? cuerpo = null) => JsonAsync(c.PostAsJsonAsync(ruta, cuerpo ?? new { }));

    private static Task<JsonElement> LeerAsync(HttpClient c, string ruta) => JsonAsync(c.GetAsync(new Uri(ruta, UriKind.Relative)));

    private static async Task<string?> ErrorAsync(Task<HttpResponseMessage> peticion, HttpStatusCode esperado = HttpStatusCode.Conflict) => Texto(await JsonAsync(peticion, esperado), "codigo");

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string? Texto(JsonElement e, string campo) => e.GetProperty(campo).GetString();

    private static decimal Numero(JsonElement e, string campo) => e.GetProperty(campo).GetDecimal();

    private static List<JsonElement> Lista(JsonElement e, string campo) => e.GetProperty(campo).EnumerateArray().ToList();

    private static (decimal Kg, decimal Base, decimal Cuota, decimal Deduccion, decimal Compensacion, decimal Resultado) Casillas(JsonElement periodo)
    {
        var c = periodo.GetProperty("casillas");
        return (Numero(c, "kg"), Numero(c, "kgNoReciclado"), Numero(c, "cuota"), Numero(c, "deduccion"), Numero(c, "compensacion"), Numero(c, "resultado"));
    }

    private static List<(string?, decimal, decimal)> Asiento(JsonElement periodo) =>
        Lista(periodo.GetProperty("asiento"), "lineas").Select(l => (Texto(l, "cuenta"), Numero(l, "debe"), Numero(l, "haber"))).ToList();

    private static Task<JsonElement> PeriodoAsync(HttpClient c, string actividad, string? periodo = null, int ejercicio = 2030, string? destino = null) =>
        LeerAsync(c, $"/impuesto-plastico?actividad={actividad}" + (periodo is null ? "" : $"&ejercicio={ejercicio}&periodo={periodo}") + (destino is null ? "" : $"&destino={destino}"));

    private static object Presentacion(string actividad, string periodo, string fecha, string destino, bool contabilizar = true, int ejercicio = 2030) =>
        new { Actividad = actividad, Ejercicio = ejercicio, Periodo = periodo, Fecha = fecha, Destino = destino, Justificante = "5921234567890", Contabilizar = contabilizar };

    private static Task DatosAsync(HttpClient c, bool mensual = false) => JsonAsync(c.PutAsJsonAsync("/impuesto-plastico/datos",
        new { CipFabricante, CipAdquirente, Mensual = mensual, ContactoNombre = "Ana Gil", ContactoTelefono = "978 60 00 00", ContactoEmail = "ana@example.com" }));

    private static async Task<Guid> ArticuloAsync(HttpClient c, string nombre, decimal kg, bool fabricado = false, decimal reciclado = 0m) => Id(await CrearAsync(c, "/productos", new
    {
        Nombre = nombre, PrecioUnitario = 2m, PrecioCompra = 1m, Tipo = "Bien", Unidad = "ud", CodigoIva = "IVA21", ControlarStock = true,
        Plastico = new { Clave = "Envase", Kg = kg, KgReciclado = reciclado, Regimen = "Sujeto", Certificado = reciclado > 0m ? "ER-0001/2030" : null, Fabricado = fabricado },
    }));

    private static async Task<Guid> ClienteAsync(HttpClient c, string? nifIva = null) => Id(await CrearAsync(c, "/clientes", new
    {
        Nombre = nifIva is null ? "Hortalizas del Sur SL" : "Conservas do Porto Lda", NifFiscal = nifIva is null ? "B12345674" : null, NifIva = nifIva, Calle = "C/ Mayor 1",
        CodigoPostal = "44001", Poblacion = "Teruel", Pais = nifIva is null ? "ES" : nifIva[..2],
    }));

    private static Task<JsonElement> VenderAsync(HttpClient c, Guid cliente, Guid articulo, decimal cantidad) =>
        CrearAsync(c, "/facturas", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = articulo, Cantidad = cantidad } } });

    /// <summary>Pide, recibe y devuelve el pedido. La salida del transporte es la que manda en el impuesto.</summary>
    private static async Task<Guid> RecibirAsync(HttpClient c, Guid articulo, decimal cantidad, string salida, string pais = "FR", string nifIva = "FR12345678901")
    {
        var proveedor = Id(await CrearAsync(c, "/proveedores", new { Nombre = "Plastiques du Rhône SARL", Pais = pais, NifIva = pais == "ES" ? null : nifIva, NifFiscal = pais == "ES" ? "B44123453" : null }));
        var pedido = await CrearAsync(c, "/compras/pedidos", new { ProveedorId = proveedor, Lineas = new[] { new { ProductoId = articulo, Descripcion = "Film", Cantidad = cantidad, PrecioUnitario = 1m } } });
        await CrearAsync(c, $"/compras/pedidos/{Id(pedido)}/confirmar");
        await CrearAsync(c, $"/compras/pedidos/{Id(pedido)}/recibir",
            new { Referencia = "BL-77", FechaSalida = salida, Lineas = new[] { new { LineaPedidoId = Id(Lista(pedido, "lineas")[0]), Cantidad = cantidad } } });
        return Id(pedido);
    }

    private static Task<JsonElement> FacturaProveedorAsync(HttpClient c, Guid pedido, string fecha) =>
        CrearAsync(c, $"/compras/pedidos/{pedido}/facturar", new { NumeroFacturaProveedor = $"FA-{fecha}", FechaFactura = fecha, CodigoIva = "IVA21" });

    /// <summary>Haber menos debe de la 4755 en el año.</summary>
    private static async Task<decimal> PorIngresarAsync(HttpClient c) =>
        (await LeerAsync(c, "/contabilidad/diario?ejercicio=2030")).EnumerateArray().SelectMany(a => Lista(a, "apuntes")).Where(a => Texto(a, "cuentaCodigo") == "4755")
            .Sum(a => Numero(a, "haber") - Numero(a, "debe"));

    [Fact]
    public async Task Quien_compra_en_la_UE_declara_deduce_lo_que_reenvia_y_compensa()
    {
        var (c, hoy) = await EmpresaAsync();
        var film = await ArticuloAsync(c, "Film alimentario 500 m", 0.5m);
        var portugues = await ClienteAsync(c, "PT501964843");

        // 200 rollos que salieron de Francia el 8 de enero, facturados el 18: tributan ese día. Lo mismo, a un proveedor español, no cuenta.
        var pedido = await RecibirAsync(c, film, 200m, "2030-01-08");
        await RecibirAsync(c, film, 50m, "2030-01-08", "ES");
        (await PeriodoAsync(c, "Adquirente", "1T")).GetProperty("libro")[0].GetProperty("fecha").GetString().Should().Be("2030-02-15", "sin factura, el 15 del mes siguiente");
        await FacturaProveedorAsync(c, pedido, "2030-01-18");
        hoy.Es(5, 3);
        var reenvio = await VenderAsync(c, portugues, film, 40m);

        // En abril toca declarar el primer trimestre: 100 kg, 20 de ellos reenviados en plazo.
        hoy.Es(10, 4);
        var primero = await PeriodoAsync(c, "Adquirente");
        (Texto(primero, "periodo"), Texto(primero, "finPlazo"), Texto(primero, "impedimento")).Should().Be(("1T", "2030-04-22", "Falta el CIP de la empresa: indícalo en Datos del impuesto."));
        Casillas(primero).Should().Be((80m, 80m, 36m, 0m, 0m, 36m));
        Lista(primero, "libro").Select(a => (Numero(a, "numero"), Texto(a, "regimen"), Numero(a, "kg"), Texto(a, "justificante"), Texto(a, "fecha"), Texto(a, "nif"))).Should().Equal(
            (1m, "Sujeto", 80m, "BL-77 (albarán AC2030/00001)", "2030-01-18", "FR12345678901"), (2m, "ReenviadoFuera", 20m, "BL-77 (albarán AC2030/00001)", "2030-01-18", "FR12345678901"));
        Asiento(primero).Should().Equal(("602", 36m, 0m), ("4755", 0m, 36m));
        (await ErrorAsync(c.PostAsJsonAsync("/impuesto-plastico/presentadas", Presentacion("Adquirente", "1T", "2030-04-10", "Ingresar")))).Should().Be("plastico.no_se_puede");

        await DatosAsync(c);
        var presentada = await CrearAsync(c, "/impuesto-plastico/presentadas", Presentacion("Adquirente", "1T", "2030-04-10", "Ingresar"));
        (Texto(presentada, "cip"), Numero(presentada, "resultado"), Texto(presentada, "estado")).Should().Be((CipAdquirente, 36m, "Presentada"));
        (await ErrorAsync(c.PostAsJsonAsync("/impuesto-plastico/presentadas", Presentacion("Adquirente", "1T", "2030-04-10", "Ingresar")))).Should().Be("plastico.ya_presentada");
        (await PorIngresarAsync(c)).Should().Be(36m);
        hoy.Es(20, 4);
        Numero(await CrearAsync(c, $"/impuesto-plastico/presentadas/{Id(presentada)}/pago", new { Fecha = "2030-04-20" }), "pagoNumero").Should().BePositive();
        (await ErrorAsync(c.PostAsJsonAsync($"/impuesto-plastico/presentadas/{Id(presentada)}/pago", new { Fecha = "2030-04-20" }))).Should().Be("plastico.ya_pagada");
        (await PorIngresarAsync(c)).Should().Be(0m);

        // Lo que se reenvía en mayo, ya declarado, deduce; como no hay más compras, queda a favor.
        hoy.Es(5, 5);
        await VenderAsync(c, portugues, film, 20m);
        hoy.Es(8, 7);
        var segundo = await PeriodoAsync(c, "Adquirente", "2T");
        Casillas(segundo).Should().Be((0m, 0m, 0m, 4.5m, 0m, -4.5m));
        Lista(segundo, "destinos").Select(d => d.GetString()).Should().Equal("Compensar");
        Asiento(segundo).Should().Equal(("602", 0m, 4.5m), ("4755", 4.5m, 0m));
        (await ErrorAsync(c.PostAsJsonAsync("/impuesto-plastico/presentadas", Presentacion("Adquirente", "2T", "2030-07-08", "Devolver")), HttpStatusCode.BadRequest)).Should().Be("plastico.destino");
        var aFavor = await CrearAsync(c, "/impuesto-plastico/presentadas", Presentacion("Adquirente", "2T", "2030-07-08", "Compensar"));
        (Numero(aFavor, "aFavor"), Texto(aFavor, "caduca")).Should().Be((4.5m, "2034-06-30"));

        // En el tercero se compensa.
        await FacturaProveedorAsync(c, await RecibirAsync(c, film, 100m, "2030-07-05"), "2030-07-07");
        hoy.Es(3, 10);
        var tercero = await PeriodoAsync(c, "Adquirente", "3T");
        Casillas(tercero).Should().Be((50m, 50m, 22.5m, 0m, 4.5m, 18m));
        var tercera = await CrearAsync(c, "/impuesto-plastico/presentadas", Presentacion("Adquirente", "3T", "2030-10-03", "Ingresar"));
        (await PorIngresarAsync(c)).Should().Be(18m, "la 4755 queda con lo que hay que ingresar, ya descontado lo de antes");
        (await LeerAsync(c, "/impuesto-plastico/presentadas?actividad=Adquirente")).EnumerateArray().Select(l => Numero(l, "aFavor")).Should().Equal(0m, 0m, 0m);

        // Se anula de la última a la primera: la segunda dejó un saldo que usó la tercera. Y sus asientos se deshacen.
        (await ErrorAsync(c.PostAsJsonAsync($"/impuesto-plastico/presentadas/{Id(aFavor)}/anular", new { }))).Should().Be("plastico.saldo_usado");
        await CrearAsync(c, $"/impuesto-plastico/presentadas/{Id(tercera)}/anular");
        await CrearAsync(c, $"/impuesto-plastico/presentadas/{Id(aFavor)}/anular");
        (await PorIngresarAsync(c)).Should().Be(0m);
        (await ErrorAsync(c.PostAsJsonAsync($"/impuesto-plastico/presentadas/{Id(aFavor)}/anular", new { }))).Should().Be("plastico.anulada");
        Casillas(await PeriodoAsync(c, "Adquirente", "3T")).Compensacion.Should().Be(0m);

        // Si se anula la factura del reenvío, el primer trimestre ya no dice lo que se declaró.
        (await PeriodoAsync(c, "Adquirente", "1T")).GetProperty("cambios").ValueKind.Should().Be(JsonValueKind.Null);
        await CrearAsync(c, $"/facturas/{Id(reenvio)}/anular", new { Motivo = "No salió" });
        var cambiado = await PeriodoAsync(c, "Adquirente", "1T");
        Casillas(cambiado).Kg.Should().Be(80m, "lo presentado no cambia");
        Texto(cambiado, "cambios").Should().Be("Desde que se presentó ha cambiado la base: se declaró 80,000 kg y hoy saldría 100,000 kg y los kilos de plástico: se declaró 80,000 kg y hoy saldría 100,000 kg.");
    }

    [Fact]
    public async Task Lo_devuelto_a_un_proveedor_de_la_UE_cuenta_como_enviado_fuera()
    {
        var (c, hoy) = await EmpresaAsync();
        var film = await ArticuloAsync(c, "Film alimentario 500 m", 0.5m);
        var frances = await RecibirAsync(c, film, 200m, "2030-01-08");
        var espanol = await RecibirAsync(c, film, 50m, "2030-01-08", "ES");
        await FacturaProveedorAsync(c, frances, "2030-01-18");
        await FacturaProveedorAsync(c, espanol, "2030-01-18");
        hoy.Es(5, 3);
        var devuelta = await DevolverAsync(c, frances, 40m);
        await DevolverAsync(c, espanol, 10m);

        // 100 kg, 20 de ellos devueltos en plazo: exentos.
        hoy.Es(10, 4);
        var primero = await PeriodoAsync(c, "Adquirente", "1T");
        Casillas(primero).Should().Be((80m, 80m, 36m, 0m, 0m, 36m));
        Lista(primero, "libro").Select(a => (Texto(a, "regimen"), Numero(a, "kg"))).Should().Equal(("Sujeto", 80m), ("ReenviadoFuera", 20m));

        // Si se anula la devolución, tributa todo.
        await CrearAsync(c, $"/compras/devoluciones/{devuelta}/anular", new { Motivo = "No salió" });
        Casillas(await PeriodoAsync(c, "Adquirente", "1T")).Kg.Should().Be(100m);
    }

    /// <summary>Devuelve al proveedor una parte de lo recibido con ese pedido.</summary>
    private static async Task<Guid> DevolverAsync(HttpClient c, Guid pedido, decimal cantidad)
    {
        var albaran = await LeerAsync(c, $"/compras/albaranes/{Id((await LeerAsync(c, $"/compras/pedidos/{pedido}/albaranes"))[0])}");
        return Id(await CrearAsync(c, "/compras/devoluciones", new { Enviar = true, Lineas = new[] { new { LineaAlbaranId = Id(Lista(albaran, "lineas")[0]), Cantidad = cantidad } } }));
    }

    [Fact]
    public async Task Quien_fabrica_lleva_su_contabilidad_y_declara_lo_que_entrega()
    {
        var (c, hoy) = await EmpresaAsync();
        await DatosAsync(c);
        var tarrina = await ArticuloAsync(c, "Tarrina 500 g", 0.02m, fabricado: true, reciclado: 0.005m);
        var almacen = Id(await CrearAsync(c, "/inventario/almacenes", new { Codigo = "PLA", Nombre = "Planta" }));
        await CrearAsync(c, "/inventario/entrada", new { ProductoId = tarrina, AlmacenId = almacen, Cantidad = 10000m, Motivo = "Producción", Referencia = "OF-1" });
        var cliente = await ClienteAsync(c);

        // 4.000 con albarán, facturadas después: cuentan una vez, el día del albarán. 1.000 a Portugal. 500 en un ticket.
        hoy.Es(20, 1);
        var pedido = await CrearAsync(c, "/pedidos-venta", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = tarrina, Cantidad = 4000m, PrecioUnitario = 0.2m, CodigoIva = "IVA21" } } });
        await CrearAsync(c, $"/pedidos-venta/{Id(pedido)}/confirmar");
        await CrearAsync(c, $"/pedidos-venta/{Id(pedido)}/entregar", new { Lineas = new[] { new { LineaPedidoId = Id(Lista(pedido, "lineas")[0]), Cantidad = 4000m } } });
        hoy.Es(31, 1);
        var factura = await CrearAsync(c, $"/pedidos-venta/{Id(pedido)}/facturar", new { });
        await VenderAsync(c, await ClienteAsync(c, "PT501964843"), tarrina, 1000m);
        await CrearAsync(c, "/tickets", new { Lineas = new[] { new { ProductoId = tarrina, Cantidad = 500m, PrecioUnitario = 0.3m, CodigoIva = "IVA21" } } });

        var abierto = await PeriodoAsync(c, "Fabricante", "1T");
        Lista(abierto, "libro").Select(a => (Texto(a, "concepto"), Texto(a, "origen"), Numero(a, "kg"), Numero(a, "kgNoReciclado"), Texto(a, "regimen"))).Should().BeEquivalentTo([
            ("Fabricacion", "Almacen", 200m, 150m, "Sujeto"), ("Entrega", "AlbaranVenta", 80m, 60m, "Sujeto"), ("Entrega", "Factura", 20m, 15m, "EnviadoFuera"), ("Entrega", "Factura", 10m, 7.5m, "Sujeto")]);
        Casillas(abierto).Should().Be((90m, 67.5m, 30.38m, 0m, 0m, 30.38m));
        Numero(Lista(abierto, "cuadre").Single(), "diferencia").Should().Be(0m);
        Texto(abierto, "impedimento").Should().Contain("acaba el 31/03/2030");

        // El cliente devuelve 1.000: la rectificativa no dice qué pasó con ellas, y hasta decirlo no cuentan.
        hoy.Es(10, 2);
        var rectificativa = await CrearAsync(c, $"/facturas/{Id(factura)}/rectificar",
            new { Motivo = "Devolución", Lineas = new[] { new { ProductoId = tarrina, Cantidad = 3000m, PrecioUnitario = 0.2m, CodigoIva = "IVA21" } } });
        var revisar = Lista(await PeriodoAsync(c, "Fabricante", "1T"), "porRevisar").Single();
        (Numero(revisar, "kg"), Numero(revisar, "kgNoReciclado"), revisar.GetProperty("documentoId").GetGuid(), Texto(revisar, "corrige")).Should().Be((20m, 15m, Id(rectificativa), Texto(factura, "numeroCompleto")));
        object Decision(string concepto) => new
        {
            Actividad = "Fabricante", Concepto = concepto, Fecha = "2030-02-10", Clave = "Envase", ProductoId = tarrina, Articulo = "Tarrina 500 g", Kg = 20m, KgNoReciclado = 15m, Regimen = "Sujeto",
            Justificante = Texto(rectificativa, "numeroCompleto"), DocumentoId = Id(rectificativa),
        };
        var vuelta = await CrearAsync(c, "/impuesto-plastico/apuntes", Decision("VueltaAlAlmacen"));
        (await ErrorAsync(c.PostAsJsonAsync("/impuesto-plastico/apuntes", Decision("Devolucion")))).Should().Be("plastico.ya_apuntado");
        var decidido = await PeriodoAsync(c, "Fabricante", "1T");
        (Casillas(decidido).Resultado, Lista(decidido, "porRevisar").Count, Lista(decidido, "sinEfecto").Count, Numero(Lista(decidido, "cuadre").Single(), "diferencia")).Should().Be((30.38m, 0, 1, 0m));
        await JsonAsync(c.DeleteAsync(new Uri($"/impuesto-plastico/apuntes/{Id(vuelta)}", UriKind.Relative)));
        await CrearAsync(c, "/impuesto-plastico/apuntes", Decision("Devolucion"));

        // Se pierden 50 en el almacén: el libro y el almacén no cuadran hasta que se apunta la baja, y esa no tributa.
        await CrearAsync(c, "/inventario/salida", new { ProductoId = tarrina, AlmacenId = almacen, Cantidad = 50m, Motivo = "Rotura" });
        Numero(Lista(await PeriodoAsync(c, "Fabricante", "1T"), "cuadre").Single(), "diferencia").Should().Be(19m, "sobran las 1.000 devueltas, que ya no deberían estar, y faltan 50");
        var baja = new { Actividad = "Fabricante", Concepto = "Baja", Fecha = "2030-02-10", Clave = "Envase", ProductoId = tarrina, Articulo = "Tarrina 500 g", Kg = 1m, KgNoReciclado = 0.75m, Regimen = "PerdidoAntesDeEntregar", Justificante = "Parte 7" };
        var apuntada = await CrearAsync(c, "/impuesto-plastico/apuntes", baja);
        await JsonAsync(c.PutAsJsonAsync($"/impuesto-plastico/apuntes/{Id(apuntada)}", baja with { Justificante = "Parte 8" }));
        Texto(await LeerAsync(c, $"/impuesto-plastico/apuntes/{Id(apuntada)}"), "justificante").Should().Be("Parte 8");

        // Lo repercutido ya está en la 4755 por las facturas: la devolución la rebajó, y lo que se deduce es lo mismo.
        hoy.Es(5, 4);
        var primero = await PeriodoAsync(c, "Fabricante");
        Casillas(primero).Should().Be((90m, 67.5m, 30.38m, 6.75m, 0m, 23.63m));
        Numero(primero.GetProperty("asiento"), "enFacturas").Should().Be(23.63m);
        Asiento(primero).Should().BeEmpty();
        var presentada = await CrearAsync(c, "/impuesto-plastico/presentadas", Presentacion("Fabricante", "1T", "2030-04-05", "Ingresar"));
        presentada.GetProperty("asientoNumero").ValueKind.Should().Be(JsonValueKind.Null, "no hay nada que apuntar");
        (await ErrorAsync(c.DeleteAsync(new Uri($"/impuesto-plastico/apuntes/{Id(apuntada)}", UriKind.Relative)))).Should().Be("plastico.periodo_presentado");
        (await ErrorAsync(c.PostAsJsonAsync("/impuesto-plastico/apuntes", baja))).Should().Be("plastico.periodo_presentado");
        await JsonAsync(c.PutAsJsonAsync($"/impuesto-plastico/presentadas/{Id(presentada)}", new { Justificante = "5929999999999", Nrc = "0123456789ABCDEF" }));

        var csv = await (await c.GetAsync(new Uri("/impuesto-plastico/libro?actividad=Fabricante&ejercicio=2030&periodo=1T", UriKind.Relative))).Content.ReadAsStringAsync();
        var filas = csv.TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        filas.Should().HaveCount(7);
        filas[1].Should().Be("1;2;a;Tarrina 500 g;10/01/2030;OF-1;200,000;150,000;a;;");
        filas.Should().Contain(f => f.Contains(";4;a;Tarrina 500 g;31/01/2030;") && f.EndsWith(";20,000;15,000;c;Conservas do Porto Lda;PT501964843"));

        // El segundo trimestre empieza con lo que quedó.
        var inicial = Lista(await PeriodoAsync(c, "Fabricante", "2T"), "libro").Single();
        (Texto(inicial, "concepto"), Numero(inicial, "kg"), Texto(inicial, "justificante")).Should().Be(("ExistenciaInicial", 109m, "Existencias a 31/03/2030"));
    }

    [Fact]
    public async Task Una_compra_apuntada_tarde_tributa_cuando_salio_o_se_facturo()
    {
        var (c, hoy) = await EmpresaAsync(completa: false);
        await DatosAsync(c);
        var film = await ArticuloAsync(c, "Film alimentario 500 m", 0.5m);
        hoy.Es(4, 10);
        await RecibirAsync(c, film, 100m, "2030-02-20");
        var anticipada = await RecibirAsync(c, film, 40m, "2030-04-02");
        await FacturaProveedorAsync(c, anticipada, "2030-03-28");
        Casillas(await PeriodoAsync(c, "Adquirente", "1T")).Should().Be((70m, 70m, 31.5m, 0m, 0m, 31.5m), "la primera, el 15 de marzo; la segunda, el día de su factura, aunque saliera después");
        Casillas(await PeriodoAsync(c, "Adquirente", "2T")).Kg.Should().Be(0m);
    }

    [Fact]
    public async Task La_salida_del_almacen_lleva_la_fecha_del_documento()
    {
        // Una factura de marzo, un albarán y un ticket hechos en abril, y una rectificativa: el almacén a 31 de marzo ya no cuenta lo vendido.
        var (c, hoy) = await EmpresaAsync(completa: false);
        await DatosAsync(c);
        var tarrina = await ArticuloAsync(c, "Tarrina 500 g", 0.02m, fabricado: true);
        var almacen = Id(await CrearAsync(c, "/inventario/almacenes", new { Codigo = "PLA", Nombre = "Planta" }));
        await CrearAsync(c, "/inventario/entrada", new { ProductoId = tarrina, AlmacenId = almacen, Cantidad = 1000m, Motivo = "Producción" });
        var cliente = await ClienteAsync(c);
        hoy.Es(3, 4);
        var lineas = new[] { new { ProductoId = tarrina, Cantidad = 100m, PrecioUnitario = 1m, CodigoIva = "IVA21" } };
        var factura = await CrearAsync(c, "/facturas", new { ClienteId = cliente, FechaEmision = "2030-03-31", FechaOperacion = "2030-03-29", Lineas = lineas });
        await CrearAsync(c, "/tickets", new { FechaEmision = "2030-03-30", Lineas = lineas });
        var pedido = await CrearAsync(c, "/pedidos-venta", new { ClienteId = cliente, Lineas = lineas });
        await CrearAsync(c, $"/pedidos-venta/{Id(pedido)}/confirmar");
        await CrearAsync(c, $"/pedidos-venta/{Id(pedido)}/entregar", new { Fecha = "2030-03-28", Lineas = new[] { new { LineaPedidoId = Id(Lista(pedido, "lineas")[0]), Cantidad = 100m } } });
        await CrearAsync(c, $"/facturas/{Id(factura)}/rectificar", new { Motivo = "Devolución", Lineas = new[] { new { ProductoId = tarrina, Cantidad = 60m, PrecioUnitario = 1m, CodigoIva = "IVA21" } } });

        (await LeerAsync(c, $"/inventario/movimientos/producto/{tarrina}")).EnumerateArray().Select(m => (Texto(m, "fecha"), Numero(m, "cantidad"))).Should().BeEquivalentTo(
            [("2030-01-10", 1000m), ("2030-03-29", -100m), ("2030-03-30", -100m), ("2030-03-28", -100m), ("2030-04-03", 40m)]);
        var cuadre = Lista(await PeriodoAsync(c, "Fabricante", "1T"), "cuadre").Single();
        (Numero(cuadre, "entregado"), Numero(cuadre, "almacen"), Numero(cuadre, "diferencia")).Should().Be((6m, 14m, 0m));
    }

    [Fact]
    public async Task Lo_comprado_en_Espana_y_enviado_fuera_se_pide_en_el_A22()
    {
        var (c, hoy) = await EmpresaAsync();
        await DatosAsync(c, mensual: true);
        var film = await ArticuloAsync(c, "Film alimentario 500 m", 0.5m);
        await RecibirAsync(c, film, 100m, "2030-01-08", "ES");
        hoy.Es(12, 2);
        await VenderAsync(c, await ClienteAsync(c, "PT501964843"), film, 30m);

        var propuesta = Lista(await PeriodoAsync(c, "Devolucion", "1T"), "propuestas").Single();
        (Numero(propuesta, "kg"), Texto(propuesta, "nif")).Should().Be((15m, "PT501964843"));
        await CrearAsync(c, "/impuesto-plastico/apuntes", new
        {
            Actividad = "Devolucion", Concepto = "Solicitud", Fecha = Texto(propuesta, "fecha"), Clave = "Envase", ProductoId = film, Articulo = Texto(propuesta, "articulo"), Kg = 15m, KgNoReciclado = 15m,
            Regimen = "Sujeto", Justificante = "Factura B-300 del proveedor", Tercero = Texto(propuesta, "tercero"), Nif = Texto(propuesta, "nif"), DocumentoId = propuesta.GetProperty("documentoId").GetGuid(), Motivo = "d",
        });

        // El A22 es siempre por trimestres, aunque la empresa declare cada mes; el 592, no.
        hoy.Es(9, 4);
        var periodo = await PeriodoAsync(c, "Devolucion");
        (Texto(periodo, "periodo"), Lista(periodo, "propuestas").Count, Casillas(periodo).Resultado).Should().Be(("1T", 0, -6.75m));
        Asiento(periodo).Should().Equal(("602", 0m, 6.75m), ("4709", 6.75m, 0m));
        Texto(await PeriodoAsync(c, "Adquirente"), "periodo").Should().Be("3");
        Texto(await PeriodoAsync(c, "Adquirente", "1T"), "impedimento").Should().StartWith("La empresa presenta este impuesto cada mes");
        (await ErrorAsync(c.GetAsync(new Uri("/impuesto-plastico?actividad=Devolucion&ejercicio=2030&periodo=3", UriKind.Relative)), HttpStatusCode.BadRequest)).Should().Be("plastico.periodo");

        var pedida = await CrearAsync(c, "/impuesto-plastico/presentadas", Presentacion("Devolucion", "1T", "2030-04-09", "Devolver"));
        hoy.Es(2, 9);
        (await ErrorAsync(c.PostAsJsonAsync($"/impuesto-plastico/presentadas/{Id(pedida)}/pago", new { Fecha = "2030-09-02", CuentaBanco = "430" }), HttpStatusCode.BadRequest)).Should().Be("plastico.cuenta_banco");
        await CrearAsync(c, $"/impuesto-plastico/presentadas/{Id(pedida)}/pago", new { Fecha = "2030-09-02" });
        var saldos = (await LeerAsync(c, "/contabilidad/diario?ejercicio=2030")).EnumerateArray().Where(a => Texto(a, "origen") == "Plastico").SelectMany(a => Lista(a, "apuntes"))
            .GroupBy(a => Texto(a, "cuentaCodigo")!).ToDictionary(g => g.Key, g => g.Sum(a => Numero(a, "debe") - Numero(a, "haber")));
        saldos.Should().BeEquivalentTo(new Dictionary<string, decimal> { ["602"] = -6.75m, ["4709"] = 0m, ["572"] = 6.75m });
        (await LeerAsync(c, "/contabilidad/cuentas")).EnumerateArray().Where(x => Texto(x, "codigo")!.StartsWith("470", StringComparison.Ordinal)).Select(x => Texto(x, "nombre"))
            .Should().BeEquivalentTo("H.P. deudora por diversos conceptos", "H.P. deudora por devolución de impuestos");
    }

    [Fact]
    public async Task En_la_ultima_del_anio_se_puede_pedir_todo_lo_que_haya_a_favor()
    {
        var (c, hoy) = await EmpresaAsync(completa: false);
        await DatosAsync(c);
        var film = await ArticuloAsync(c, "Film alimentario 500 m", 0.5m);
        await FacturaProveedorAsync(c, await RecibirAsync(c, film, 200m, "2030-01-08"), "2030-01-10");
        hoy.Es(25, 4);
        (await JsonAsync(c.PostAsJsonAsync("/impuesto-plastico/presentadas", Presentacion("Adquirente", "1T", "2030-04-25", "Ingresar")), HttpStatusCode.Conflict)).GetProperty("title").GetString()
            .Should().Contain("modo Simple");
        await CrearAsync(c, "/impuesto-plastico/presentadas", Presentacion("Adquirente", "1T", "2030-04-25", "Ingresar", contabilizar: false));
        await VenderAsync(c, await ClienteAsync(c, "PT501964843"), film, 40m);
        hoy.Es(2, 7);
        await CrearAsync(c, "/impuesto-plastico/presentadas", Presentacion("Adquirente", "2T", "2030-07-02", "Compensar", contabilizar: false));

        hoy.Es(8, 1, 2031);
        var cuarto = await PeriodoAsync(c, "Adquirente", "4T");
        (Numero(cuarto, "aFavor"), Casillas(cuarto).Resultado).Should().Be((9m, 0m));
        Lista(cuarto, "destinos").Select(d => d.GetString()).Should().Equal("SinCuota", "Devolver");
        Casillas(await PeriodoAsync(c, "Adquirente", "4T", destino: "Devolver")).Should().Be((0m, 0m, 0m, 0m, 9m, -9m));
        var pedida = await JsonAsync(c.PostAsJsonAsync("/impuesto-plastico/presentadas", new
        {
            Actividad = "Adquirente", Ejercicio = 2030, Periodo = "4T", Fecha = "2031-01-08", Destino = "Devolver", Iban = "ES91 2100 0418 4502 0005 1332",
        }));
        (Numero(pedida, "resultado"), Texto(pedida, "iban")).Should().Be((-9m, "ES9121000418450200051332"));
        await CrearAsync(c, $"/impuesto-plastico/presentadas/{Id(pedida)}/pago", new { Fecha = "2031-01-08" });
        Numero(await PeriodoAsync(c, "Adquirente", "1T", 2031), "aFavor").Should().Be(0m);
    }

    [Fact]
    public async Task Cada_empresa_ve_lo_suyo_y_quien_solo_lee_no_toca()
    {
        var (sesion, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (c, _) = await EmpresaAsync(sesion, completa: false);
        await DatosAsync(c);
        var tapas = await ArticuloAsync(c, "Tapas", 0.01m);
        var apunte = await CrearAsync(c, "/impuesto-plastico/apuntes", new
        {
            Actividad = "Adquirente", Concepto = "Adquisicion", Fecha = "2030-01-09", Clave = "Cierre", ProductoId = tapas, Articulo = "Tapas", Kg = 12m, KgNoReciclado = 12m, Regimen = "Sujeto", Justificante = "FA-1", Tercero = "Deckel GmbH", Nif = "de 123456789",
        });
        Texto(apunte, "nif").Should().Be("DE123456789");
        Casillas(await PeriodoAsync(c, "Adquirente", "1T")).Cuota.Should().Be(5.4m);
        Texto(await JsonAsync(c.DeleteAsync(new Uri($"/productos/{tapas}", UriKind.Relative)), HttpStatusCode.Conflict), "title").Should().Contain("apuntes del impuesto de los envases de plástico");
        Texto(await LeerAsync(c, "/impuesto-plastico/datos"), "oficinaAdquirente").Should().Be("Teruel");

        var (otra, _) = await EmpresaAsync(completa: false);
        Lista(await PeriodoAsync(otra, "Adquirente", "1T"), "libro").Should().BeEmpty();
        (await LeerAsync(otra, "/impuesto-plastico/datos")).GetProperty("cipAdquirente").ValueKind.Should().Be(JsonValueKind.Null);
        (await otra.GetAsync(new Uri($"/impuesto-plastico/apuntes/{Id(apunte)}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var email = Ayudas.EmailUnico();
        var invitado = await CrearAsync(sesion, "/usuarios/invitar", new { Email = email, Nombre = "Lee", Rol = "solo_lectura" });
        var lee = _fabrica.CreateClient();
        await CrearAsync(lee, "/auth/restablecer", new { Token = Texto(invitado, "enlaceContrasena"), NuevaContrasena = "contrasena123" });
        lee.DefaultRequestHeaders.Authorization = new("Bearer", Texto(await CrearAsync(lee, "/auth/login", new { Email = email, Contrasena = "contrasena123" }), "token"));
        lee.DefaultRequestHeaders.Authorization = new("Bearer", Texto(await CrearAsync(lee, $"/empresas/{empresa}/seleccionar"), "token"));
        (await lee.GetAsync(new Uri("/impuesto-plastico?actividad=Fabricante", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await lee.PutAsJsonAsync("/impuesto-plastico/datos", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await lee.PostAsJsonAsync("/impuesto-plastico/apuntes", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await lee.PostAsJsonAsync("/impuesto-plastico/presentadas", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Lo_reenviado_a_otro_pais_lo_dice_quien_lo_recibe_y_no_quien_lo_paga()
    {
        var (c, hoy) = await EmpresaAsync();
        var film = await ArticuloAsync(c, "Film alimentario 500 m", 0.5m);
        var (portugues, espanol) = (await ClienteAsync(c, "PT501964843"), await ClienteAsync(c));
        await FacturaProveedorAsync(c, await RecibirAsync(c, film, 200m, "2030-01-08"), "2030-01-18");
        hoy.Es(5, 3);

        // 40 rollos van a Portugal y los paga el español; 10 se quedan en España y los paga el portugués.
        foreach (var (recibe, paga, cantidad) in new[] { (portugues, espanol, 40m), (espanol, portugues, 10m) })
        {
            var pedido = await CrearAsync(c, "/pedidos-venta", new { ClienteId = recibe, FacturarAId = paga, Confirmar = true, Lineas = new[] { new { ProductoId = film, Cantidad = cantidad } } });
            await CrearAsync(c, "/facturas", new { ClienteId = paga, Lineas = new[] { new { PedidoId = Id(pedido), LineaPedidoId = Id(Lista(pedido, "lineas")[0]), Cantidad = cantidad } } });
        }

        // De los 100 kg solo salieron 20.
        hoy.Es(10, 4);
        var primero = await PeriodoAsync(c, "Adquirente", "1T");
        Casillas(primero).Should().Be((80m, 80m, 36m, 0m, 0m, 36m));
        Lista(primero, "libro").Select(a => (Texto(a, "regimen"), Numero(a, "kg"))).Should().Equal(("Sujeto", 80m), ("ReenviadoFuera", 20m));
    }
}
