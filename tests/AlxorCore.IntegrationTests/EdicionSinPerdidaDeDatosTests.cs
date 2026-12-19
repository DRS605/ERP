using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Regresión del Bloque 0 · «editar no borra datos». Las fichas maestras se actualizan solo con los
/// campos que trae el <c>PUT</c>: lo que la pantalla no envía conserva su valor y para vaciar un campo
/// hay que mandarlo a <c>null</c>. Cada prueba reproduce el cuerpo exacto que envían hoy la UI React o la
/// clásica y comprueba que no se pierde nada de lo que esas pantallas no muestran.
/// </summary>
public sealed class EdicionSinPerdidaDeDatosTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public EdicionSinPerdidaDeDatosTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static async Task<JsonElement> LeerAsync(HttpResponseMessage respuesta)
    {
        respuesta.IsSuccessStatusCode.Should().BeTrue(await respuesta.Content.ReadAsStringAsync());
        return await respuesta.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static async Task<Guid> ActividadAsync(HttpClient cli, string nombre) =>
        Id(await LeerAsync(await cli.PostAsJsonAsync("/actividades", new { Nombre = nombre })));

    private static async Task<Guid> ProveedorAsync(HttpClient cli, string nombre) =>
        Id(await LeerAsync(await cli.PostAsJsonAsync("/proveedores", new { Nombre = nombre })));

    [Fact]
    public async Task Cliente_editado_desde_React_conserva_domicilio_banco_fiscal_y_condiciones()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var actividad = await ActividadAsync(cli, "Mayorista");
        var id = Id(await LeerAsync(await cli.PostAsJsonAsync("/clientes", new
        {
            Nombre = "Frutas del Sur SL",
            Calle = "Calle Mayor 12",
            CodigoPostal = "04001",
            Poblacion = "Almería",
            Provincia = "Almería",
            Pais = "PT",
            RecargoEquivalencia = true,
            Iban = "ES7620770024003102575766",
            MandatoReferencia = "MND-001",
            MandatoFecha = "2025-01-10",
            NifIva = "PT501964843",
            LimiteRiesgo = 5000m,
            EsAdministracionPublica = true,
            Dir3OficinaContable = "L01280796",
            Dir3OrganoGestor = "L01280797",
            Dir3UnidadTramitadora = "L01280798",
            ActividadNegocioId = actividad,
        })));

        // Cuerpo exacto de frontend/src/pages/Clientes.tsx (solo 7 campos).
        var editar = await cli.PutAsJsonAsync($"/clientes/{id}", new
        {
            nombre = "Frutas del Sur, S.L.",
            nifFiscal = (string?)null,
            email = "pedidos@frutasdelsur.example",
            poblacion = "Roquetas de Mar",
            provincia = "Almería",
            porcentajeIrpfDefecto = 0m,
            actividadNegocioId = actividad,
        });
        await LeerAsync(editar);

        var c = await LeerAsync(await cli.GetAsync(new Uri($"/clientes/{id}", UriKind.Relative)));
        c.GetProperty("nombre").GetString().Should().Be("Frutas del Sur, S.L.");
        c.GetProperty("poblacion").GetString().Should().Be("Roquetas de Mar");
        c.GetProperty("email").GetString().Should().Be("pedidos@frutasdelsur.example");
        c.GetProperty("calle").GetString().Should().Be("Calle Mayor 12");
        c.GetProperty("codigoPostal").GetString().Should().Be("04001");
        c.GetProperty("pais").GetString().Should().Be("PT");
        c.GetProperty("recargoEquivalencia").GetBoolean().Should().BeTrue();
        c.GetProperty("iban").GetString().Should().Be("ES7620770024003102575766");
        c.GetProperty("mandatoReferencia").GetString().Should().Be("MND-001");
        c.GetProperty("mandatoFecha").GetString().Should().Be("2025-01-10");
        c.GetProperty("nifIva").GetString().Should().Be("PT501964843");
        c.GetProperty("limiteRiesgo").GetDecimal().Should().Be(5000m);
        c.GetProperty("esAdministracionPublica").GetBoolean().Should().BeTrue();
        c.GetProperty("dir3UnidadTramitadora").GetString().Should().Be("L01280798");
    }

    [Fact]
    public async Task Cliente_editado_desde_la_UI_clasica_conserva_domicilio_y_actividad()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var actividad = await ActividadAsync(cli, "Exportación");
        var id = Id(await LeerAsync(await cli.PostAsJsonAsync("/clientes", new
        {
            Nombre = "Cliente Clásico",
            Calle = "Avenida del Mar 3",
            CodigoPostal = "04700",
            Poblacion = "El Ejido",
            Provincia = "Almería",
            ActividadNegocioId = actividad,
        })));

        // La ficha clásica (index.html) no envía domicilio ni actividad.
        await LeerAsync(await cli.PutAsJsonAsync($"/clientes/{id}", new
        {
            codigo = (string?)null,
            nombre = "Cliente Clásico Renombrado",
            nifFiscal = (string?)null,
            email = (string?)null,
            porcentajeIrpfDefecto = 0m,
            recargoEquivalencia = false,
            iban = (string?)null,
            esAdministracionPublica = false,
        }));

        var c = await LeerAsync(await cli.GetAsync(new Uri($"/clientes/{id}", UriKind.Relative)));
        c.GetProperty("nombre").GetString().Should().Be("Cliente Clásico Renombrado");
        c.GetProperty("calle").GetString().Should().Be("Avenida del Mar 3");
        c.GetProperty("codigoPostal").GetString().Should().Be("04700");
        c.GetProperty("poblacion").GetString().Should().Be("El Ejido");
        c.GetProperty("actividadNegocioId").GetGuid().Should().Be(actividad);
    }

    [Fact]
    public async Task Enviar_un_campo_a_null_lo_vacia_y_el_resto_se_conserva()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = Id(await LeerAsync(await cli.PostAsJsonAsync("/clientes", new
        {
            Nombre = "Con límite",
            Calle = "Calle Sol 1",
            LimiteRiesgo = 1200m,
        })));

        await LeerAsync(await cli.PutAsJsonAsync($"/clientes/{id}", new { limiteRiesgo = (decimal?)null }));

        var c = await LeerAsync(await cli.GetAsync(new Uri($"/clientes/{id}", UriKind.Relative)));
        c.GetProperty("limiteRiesgo").ValueKind.Should().Be(JsonValueKind.Null);
        c.GetProperty("nombre").GetString().Should().Be("Con límite");
        c.GetProperty("calle").GetString().Should().Be("Calle Sol 1");
    }

    [Fact]
    public async Task Proveedor_acreedor_editado_desde_React_sigue_siendo_acreedor_y_conserva_sus_datos()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = Id(await LeerAsync(await cli.PostAsJsonAsync("/proveedores", new
        {
            Nombre = "Gestoría Martínez",
            Calle = "Paseo de Almería 40",
            CodigoPostal = "04001",
            Iban = "ES7620770024003102575766",
            NifIva = "ESB12345674",
            LimiteRiesgo = 3000m,
            EsAcreedor = true,
        })));

        // Cuerpo exacto de frontend/src/pages/Proveedores.tsx.
        await LeerAsync(await cli.PutAsJsonAsync($"/proveedores/{id}", new
        {
            nombre = "Gestoría Martínez SL",
            nifFiscal = (string?)null,
            email = (string?)null,
            poblacion = "Almería",
            provincia = "Almería",
            porcentajeIrpfDefecto = 15m,
        }));

        var p = await LeerAsync(await cli.GetAsync(new Uri($"/proveedores/{id}", UriKind.Relative)));
        p.GetProperty("nombre").GetString().Should().Be("Gestoría Martínez SL");
        p.GetProperty("porcentajeIrpfDefecto").GetDecimal().Should().Be(15m);
        p.GetProperty("esAcreedor").GetBoolean().Should().BeTrue();
        p.GetProperty("calle").GetString().Should().Be("Paseo de Almería 40");
        p.GetProperty("iban").GetString().Should().Be("ES7620770024003102575766");
        p.GetProperty("nifIva").GetString().Should().Be("ESB12345674");
        p.GetProperty("limiteRiesgo").GetDecimal().Should().Be(3000m);
    }

    [Fact]
    public async Task Agricultor_editado_desde_React_conserva_domicilio_iban_fecha_de_alta_y_actividad()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var actividad = await ActividadAsync(cli, "Hortícola");
        var id = Id(await LeerAsync(await cli.PostAsJsonAsync("/agricultores", new
        {
            Nombre = "Finca Los Llanos",
            Calle = "Camino Viejo s/n",
            CodigoPostal = "04720",
            Iban = "ES7620770024003102575766",
            FechaAlta = "2020-03-01",
            ActividadNegocioId = actividad,
            PorcentajeIrpfDefecto = 2m,
        })));

        // Cuerpo exacto de frontend/src/pages/Agricultores.tsx.
        await LeerAsync(await cli.PutAsJsonAsync($"/agricultores/{id}", new
        {
            nombre = "Finca Los Llanos CB",
            nifFiscal = (string?)null,
            email = (string?)null,
            poblacion = "Vícar",
            provincia = "Almería",
            porcentajeIrpfDefecto = 2m,
            esSocio = true,
            numeroSocio = "S-12",
        }));

        var a = await LeerAsync(await cli.GetAsync(new Uri($"/agricultores/{id}", UriKind.Relative)));
        a.GetProperty("nombre").GetString().Should().Be("Finca Los Llanos CB");
        a.GetProperty("numeroSocio").GetString().Should().Be("S-12");
        a.GetProperty("calle").GetString().Should().Be("Camino Viejo s/n");
        a.GetProperty("codigoPostal").GetString().Should().Be("04720");
        a.GetProperty("iban").GetString().Should().Be("ES7620770024003102575766");
        a.GetProperty("fechaAlta").GetString().Should().Be("2020-03-01");
        a.GetProperty("actividadNegocioId").GetGuid().Should().Be(actividad);
        a.GetProperty("activo").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Articulo_editado_desde_React_conserva_unidades_seguimiento_y_ficha_logistica()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var actividad = await ActividadAsync(cli, "Distribución");
        var proveedor = await ProveedorAsync(cli, "Envases Levante");
        var id = Id(await LeerAsync(await cli.PostAsJsonAsync("/productos", new
        {
            Nombre = "Tomate pera",
            Referencia = "TOM-1",
            PrecioUnitario = 1.2345m,
            PrecioCompra = 0.8m,
            CodigoIva = "IVA4",
            Tipo = "Bien",
            Unidad = "kg",
            UnidadCompra = "caja",
            FactorCompra = 12m,
            UnidadVenta = "kg",
            FactorVenta = 1m,
            Seguimiento = "Lote",
            ControlarStock = true,
            ProveedorHabitualId = proveedor,
            ActividadNegocioId = actividad,
            PesoNeto = 4.8m,
            PesoBruto = 5.1m,
            PaisOrigen = "ES",
            CodigoIntrastat = "07020000",
            CodigoBarras = "8412345678905",
            Marca = "Sol de Almería",
            Fabricante = "Cooperativa del Poniente",
        })));

        // Cuerpo exacto de frontend/src/pages/Productos.tsx (9 campos).
        await LeerAsync(await cli.PutAsJsonAsync($"/productos/{id}", new
        {
            nombre = "Tomate pera extra",
            referencia = "TOM-1",
            tipo = "Bien",
            familiaId = (Guid?)null,
            codigoIva = "IVA4",
            unidad = "kg",
            precioUnitario = 1.5m,
            precioCompra = 0.8m,
            controlarStock = true,
        }));

        var p = await LeerAsync(await cli.GetAsync(new Uri($"/productos/{id}", UriKind.Relative)));
        p.GetProperty("nombre").GetString().Should().Be("Tomate pera extra");
        p.GetProperty("precioUnitario").GetDecimal().Should().Be(1.5m);
        p.GetProperty("unidadCompra").GetString().Should().Be("caja");
        p.GetProperty("factorCompra").GetDecimal().Should().Be(12m);
        p.GetProperty("seguimiento").GetString().Should().Be("Lote");
        p.GetProperty("proveedorHabitualId").GetGuid().Should().Be(proveedor);
        p.GetProperty("actividadNegocioId").GetGuid().Should().Be(actividad);
        p.GetProperty("pesoNeto").GetDecimal().Should().Be(4.8m);
        p.GetProperty("paisOrigen").GetString().Should().Be("ES");
        p.GetProperty("codigoIntrastat").GetString().Should().Be("07020000");
        p.GetProperty("codigoBarras").GetString().Should().Be("8412345678905");
        p.GetProperty("marca").GetString().Should().Be("Sol de Almería");
        p.GetProperty("fabricante").GetString().Should().Be("Cooperativa del Poniente");
    }

    [Fact]
    public async Task Familia_editada_desde_React_conserva_el_proveedor_habitual()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(cli, "Semillas Norte");
        var id = Id(await LeerAsync(await cli.PostAsJsonAsync("/familias", new
        {
            Nombre = "Semillas",
            Codigo = "SEM",
            ProveedorHabitualId = proveedor,
            MargenObjetivo = 25m,
        })));

        // Cuerpo exacto de frontend/src/pages/Familias.tsx.
        await LeerAsync(await cli.PutAsJsonAsync($"/familias/{id}", new
        {
            nombre = "Semillas certificadas",
            codigo = "SEM",
            padreId = (Guid?)null,
            cuentaVentas = (string?)null,
            cuentaCompras = (string?)null,
            codigoIvaDefecto = (string?)null,
            margenObjetivo = 25m,
            activo = true,
        }));

        var familias = await LeerAsync(await cli.GetAsync(new Uri("/familias", UriKind.Relative)));
        var f = familias.EnumerateArray().Single(x => Id(x) == id);
        f.GetProperty("nombre").GetString().Should().Be("Semillas certificadas");
        f.GetProperty("proveedorHabitualId").GetGuid().Should().Be(proveedor);
    }

    [Fact]
    public async Task Forma_de_pago_editada_desde_React_conserva_el_dia_de_pago_fijo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = Id(await LeerAsync(await cli.PostAsJsonAsync("/formas-pago", new
        {
            Nombre = "Recibo 30 días, día 5",
            GeneraVencimiento = true,
            DiasVencimiento = 30,
            RegistrarPagoAutomatico = false,
            NumeroPlazos = 1,
            DiaPagoFijo = 5,
        })));

        // Cuerpo exacto de frontend/src/pages/FormasPago.tsx (no envía DiaPagoFijo).
        await LeerAsync(await cli.PutAsJsonAsync($"/formas-pago/{id}", new
        {
            nombre = "Recibo 60 días, día 5",
            generaVencimiento = true,
            diasVencimiento = 60,
            registrarPagoAutomatico = false,
            numeroPlazos = 1,
            diasEntrePlazos = 0,
        }));

        var lista = await LeerAsync(await cli.GetAsync(new Uri("/formas-pago", UriKind.Relative)));
        var f = lista.EnumerateArray().Single(x => Id(x) == id);
        f.GetProperty("diasVencimiento").GetInt32().Should().Be(60);
        f.GetProperty("diaPagoFijo").GetInt32().Should().Be(5);
    }

    [Fact]
    public async Task Tipo_impositivo_editado_desde_la_UI_clasica_conserva_el_centro()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tipos = await LeerAsync(await cli.GetAsync(new Uri("/tipos-iva", UriKind.Relative)));
        var ivaId = Id(tipos.EnumerateArray().Single(t => t.GetProperty("codigo").GetString() == "IVA21"));
        var centro = Guid.NewGuid();
        var impId = Id(await LeerAsync(await cli.PostAsJsonAsync($"/tipos-iva/{ivaId}/impositivos", new
        {
            CentroId = centro,
            FechaAplicacion = "2012-09-01",
            Orden = 1,
            PorcentajeIva = 21m,
            PorcentajeRecargo = 5.2m,
            Territorio = "Peninsular",
            Regimen = "General",
            Libro = "Repercutido",
            EsDeducible = true,
        })));

        // Cuerpo de la UI clásica tras la corrección: ya no envía centroId.
        await LeerAsync(await cli.PutAsJsonAsync($"/tipos-iva/impositivos/{impId}", new
        {
            fechaAplicacion = "2012-09-01",
            orden = 1,
            porcentajeIva = 21m,
            porcentajeRecargo = 5.2m,
            territorio = "Peninsular",
            regimen = "General",
            libro = "Repercutido",
            esDeducible = true,
            esOperacionAsimilada = false,
            cuentaIva = "477000000",
        }));

        var lista = await LeerAsync(await cli.GetAsync(new Uri($"/tipos-iva/{ivaId}/impositivos", UriKind.Relative)));
        var imp = lista.EnumerateArray().Single(x => Id(x) == impId);
        imp.GetProperty("centroId").GetGuid().Should().Be(centro);
        imp.GetProperty("cuentaIva").GetString().Should().Be("477000000");
    }

    [Fact]
    public async Task Un_cuerpo_que_no_es_un_objeto_se_rechaza_con_400()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = Id(await LeerAsync(await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cualquiera" })));

        var r = await cli.PutAsJsonAsync($"/clientes/{id}", new[] { 1, 2, 3 });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Un_campo_con_formato_incorrecto_se_rechaza_con_400()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = Id(await LeerAsync(await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cualquiera" })));

        var r = await cli.PutAsJsonAsync($"/clientes/{id}", new { limiteRiesgo = "mucho" });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("/clientes")]
    [InlineData("/proveedores")]
    [InlineData("/agricultores")]
    [InlineData("/productos")]
    [InlineData("/familias")]
    [InlineData("/formas-pago")]
    [InlineData("/tipos-iva")]
    [InlineData("/tipos-iva/impositivos")]
    public async Task Editar_una_ficha_inexistente_devuelve_404(string ruta)
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await cli.PutAsJsonAsync($"{ruta}/{Guid.NewGuid()}", new { nombre = "X" });

        r.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
