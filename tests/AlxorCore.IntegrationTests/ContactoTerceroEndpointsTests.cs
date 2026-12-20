using System.Net;
using System.Net.Http.Json;
using AlxorCore.Documentos.Aplicacion;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// T2: contacto del tercero en su sujeto (común a todas las fichas del NIF): teléfonos y web, emails
/// por uso, personas de contacto y direcciones, guardados de una vez; validación del email y del código
/// postal de la ficha; y a qué emails se envían los documentos.
/// </summary>
public sealed class ContactoTerceroEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ContactoTerceroEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record FichaResp(Guid Id, Guid? SujetoId, string? Email, string? CodigoPostal, string? Provincia);
    private sealed record EmailResp(Guid Id, string Email, string Uso, string? Descripcion);
    private sealed record PersonaResp(Guid Id, string Nombre, string? Cargo, string? Departamento, string? Telefono, string? Movil, string? Email, bool Principal, string? Notas);
    private sealed record DireccionResp(Guid Id, string Uso, string? Nombre, string Calle, string CodigoPostal, string Poblacion, string Provincia, string Pais,
        bool Predeterminada, string? Contacto, string? Telefono, string? Observaciones, string Resumen);
    private sealed record RolResp(string Rol, Guid Id, string Nombre);
    private sealed record ContactabilidadResp(Guid SujetoId, string? Telefono, string? Movil, string? Fax, string? Web,
        List<EmailResp> Emails, List<PersonaResp> Contactos, List<DireccionResp> Direcciones, List<RolResp> Fichas);
    private sealed record SujetoResp(Guid Id, string? Telefono, string? Web);
    private sealed record DestinatarioResp(string Email, string? Nombre, string Origen, bool Recomendado);
    private sealed record ProblemaResp(string? Title, string? Detail, string? Codigo);
    private sealed record PedidoResp(Guid Id);

    private static async Task<FichaResp> ClienteAsync(HttpClient cli, object datos)
    {
        var r = await cli.PostAsJsonAsync("/clientes", datos);
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<FichaResp>())!;
    }

    private static object Bloque(object[]? emails = null, object[]? contactos = null, object[]? direcciones = null, string? telefono = "950 11 22 33") => new
    {
        Telefono = telefono,
        Movil = "+34 600 11 22 33",
        Fax = (string?)null,
        Web = "www.cliente-t2.es",
        Emails = emails,
        Contactos = contactos,
        Direcciones = direcciones,
    };

    [Fact]
    public async Task El_bloque_de_contacto_se_guarda_entero_y_lo_comparten_las_fichas_del_mismo_nif()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var nif = Ayudas.GenerarNif();
        var cliente = await ClienteAsync(cli, new { Nombre = "Hortalizas T2 SL", NifFiscal = nif, Email = "plataforma@cliente-t2.es" });
        var sid = cliente.SujetoId!.Value;

        var vacio = await cli.GetFromJsonAsync<ContactabilidadResp>($"/sujetos/{sid}/contactabilidad");
        vacio!.Emails.Should().BeEmpty();
        vacio.Fichas.Should().ContainSingle(f => f.Rol == "cliente" && f.Id == cliente.Id);

        var guardar = await cli.PutAsJsonAsync($"/sujetos/{sid}/contactabilidad", Bloque(
            emails: [new { Email = "admin@cliente-t2.es", Uso = "Facturas", Descripcion = "Administración" }, new { Email = "almacen@cliente-t2.es", Uso = "Albaranes" }],
            contactos:
            [
                new { Nombre = "Ana García", Cargo = "Jefa de compras", Departamento = "Compras", Telefono = "950 22 33 44", Email = "ana@cliente-t2.es", Principal = true, Notas = "Por la mañana" },
                new { Nombre = "Luis Pérez", Cargo = "Calidad", Movil = "611 22 33 44", Principal = false },
            ],
            direcciones:
            [
                new { Uso = "Envio", Nombre = "Almacén El Ejido", Calle = "Ctra. Almerimar km 2", CodigoPostal = "04711", Poblacion = "El Ejido", Predeterminada = true, Contacto = "Muelle 3", Telefono = "950 48 12 12", Observaciones = "Descarga de 7 a 14 h" },
                new { Uso = "Envio", Nombre = "Tienda centro", Calle = "C/ Real 5", CodigoPostal = "04001", Poblacion = "Almería", Predeterminada = false },
            ]));
        guardar.StatusCode.Should().Be(HttpStatusCode.OK, await guardar.Content.ReadAsStringAsync());
        var c = (await guardar.Content.ReadFromJsonAsync<ContactabilidadResp>())!;
        c.Telefono.Should().Be("950 11 22 33");
        c.Web.Should().Be("https://www.cliente-t2.es");
        c.Emails.Select(e => (e.Email, e.Uso)).Should().BeEquivalentTo(new[] { ("admin@cliente-t2.es", "Facturas"), ("almacen@cliente-t2.es", "Albaranes") });
        c.Contactos.Should().HaveCount(2);
        c.Contactos[0].Should().Match<PersonaResp>(p => p.Nombre == "Ana García" && p.Principal && p.Departamento == "Compras" && p.Notas == "Por la mañana");
        var almacen = c.Direcciones.Single(d => d.Nombre == "Almacén El Ejido");
        almacen.Provincia.Should().Be("Almería", "la provincia sale del código postal");
        almacen.Observaciones.Should().Be("Descarga de 7 a 14 h");
        almacen.Resumen.Should().Be("Almacén El Ejido — Ctra. Almerimar km 2, 04711 El Ejido (Almería)");

        // El sujeto muestra sus teléfonos y web.
        var sujeto = await cli.GetFromJsonAsync<SujetoResp>($"/sujetos/{sid}");
        sujeto!.Telefono.Should().Be("950 11 22 33");

        // Un proveedor con el mismo NIF comparte el mismo contacto.
        var proveedor = await (await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Hortalizas T2 SL", NifFiscal = nif })).Content.ReadFromJsonAsync<FichaResp>();
        proveedor!.SujetoId.Should().Be(sid);
        var compartido = await cli.GetFromJsonAsync<ContactabilidadResp>($"/sujetos/{sid}/contactabilidad");
        compartido!.Fichas.Select(f => f.Rol).Should().BeEquivalentTo(new[] { "cliente", "proveedor" });
        compartido.Contactos.Should().HaveCount(2);
    }

    [Fact]
    public async Task Cada_lista_es_el_estado_final_y_una_lista_nula_no_se_toca()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var sid = (await ClienteAsync(cli, new { Nombre = "Reemplazo SL", NifFiscal = Ayudas.GenerarNif() })).SujetoId!.Value;
        var inicial = (await (await cli.PutAsJsonAsync($"/sujetos/{sid}/contactabilidad", Bloque(
            emails: [new { Email = "uno@r.es", Uso = "General" }, new { Email = "dos@r.es", Uso = "Pedidos" }],
            contactos: [new { Nombre = "Ana", Principal = true }]))).Content.ReadFromJsonAsync<ContactabilidadResp>())!;
        var uno = inicial.Emails.Single(e => e.Email == "uno@r.es");

        // Se modifica «uno» (con su id), desaparece «dos» y se crea «tres»; los contactos (null) no cambian.
        var segundo = (await (await cli.PutAsJsonAsync($"/sujetos/{sid}/contactabilidad", Bloque(
            emails: [new { uno.Id, Email = "uno@r.es", Uso = "Facturas", Descripcion = "Ahora para facturas" }, new { Email = "tres@r.es", Uso = "Pagos" }],
            telefono: null))).Content.ReadFromJsonAsync<ContactabilidadResp>())!;
        segundo.Emails.Should().HaveCount(2);
        segundo.Emails.Single(e => e.Id == uno.Id).Uso.Should().Be("Facturas");
        segundo.Emails.Should().Contain(e => e.Email == "tres@r.es" && e.Uso == "Pagos");
        segundo.Emails.Should().NotContain(e => e.Email == "dos@r.es");
        segundo.Contactos.Should().ContainSingle(p => p.Nombre == "Ana");
        segundo.Telefono.Should().BeNull("el teléfono se sustituye siempre");

        // Una lista vacía borra todo.
        var tercero = (await (await cli.PutAsJsonAsync($"/sujetos/{sid}/contactabilidad", Bloque(contactos: []))).Content.ReadFromJsonAsync<ContactabilidadResp>())!;
        tercero.Contactos.Should().BeEmpty();
        tercero.Emails.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("email", "contacto.email_invalido")]
    [InlineData("dos-principales", "contacto.principal_repetido")]
    [InlineData("dos-predeterminadas", "direccion.predeterminada_repetida")]
    [InlineData("email-repetido", "contacto.email_repetido")]
    [InlineData("cp", "direccion.cp_invalido")]
    [InlineData("telefono", "contacto.telefono_invalido")]
    [InlineData("web", "contacto.web_invalida")]
    public async Task Si_algo_esta_mal_no_se_guarda_nada(string caso, string codigo)
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var sid = (await ClienteAsync(cli, new { Nombre = "Validaciones SL", NifFiscal = Ayudas.GenerarNif() })).SujetoId!.Value;
        (await cli.PutAsJsonAsync($"/sujetos/{sid}/contactabilidad", Bloque(emails: [new { Email = "bueno@v.es", Uso = "General" }]))).EnsureSuccessStatusCode();

        object bloque = caso switch
        {
            "email" => Bloque(emails: [new { Email = "otro@v.es", Uso = "General" }, new { Email = "malo@v", Uso = "Facturas" }], telefono: "950 99 99 99"),
            "dos-principales" => Bloque(contactos: [new { Nombre = "A", Principal = true }, new { Nombre = "B", Principal = true }]),
            "dos-predeterminadas" => Bloque(direcciones: [new { Uso = "Envio", Poblacion = "Almería", Predeterminada = true }, new { Uso = "Envio", Poblacion = "Níjar", Predeterminada = true }]),
            "email-repetido" => Bloque(emails: [new { Email = "x@v.es", Uso = "Pedidos" }, new { Email = "X@V.ES", Uso = "Pedidos" }]),
            "cp" => Bloque(direcciones: [new { Uso = "Envio", Calle = "C/ Mayor 1", CodigoPostal = "99001", Poblacion = "X" }]),
            "telefono" => Bloque(telefono: "pregunta por Ana"),
            _ => new { Telefono = (string?)null, Web = "no es una web" },
        };
        var r = await cli.PutAsJsonAsync($"/sujetos/{sid}/contactabilidad", bloque);
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await r.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be(codigo);

        var despues = await cli.GetFromJsonAsync<ContactabilidadResp>($"/sujetos/{sid}/contactabilidad");
        despues!.Emails.Should().ContainSingle(e => e.Email == "bueno@v.es");
        despues.Telefono.Should().Be("950 11 22 33");
    }

    [Fact]
    public async Task Emails_por_uso_uno_a_uno_sin_repetir()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var sid = (await ClienteAsync(cli, new { Nombre = "Emails SL", NifFiscal = Ayudas.GenerarNif() })).SujetoId!.Value;

        var crear = await cli.PostAsJsonAsync($"/sujetos/{sid}/emails", new { Email = "Pedidos@Emails.es", Uso = "Pedidos", Descripcion = "Compras" });
        crear.StatusCode.Should().Be(HttpStatusCode.OK);
        var e = (await crear.Content.ReadFromJsonAsync<EmailResp>())!;
        e.Email.Should().Be("Pedidos@emails.es");

        (await cli.PostAsJsonAsync($"/sujetos/{sid}/emails", new { Email = "pedidos@emails.es", Uso = "Pedidos" })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await cli.PostAsJsonAsync($"/sujetos/{sid}/emails", new { Email = "pedidos@emails.es", Uso = "Albaranes" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await cli.PostAsJsonAsync($"/sujetos/{sid}/emails", new { Email = "pedidos", Uso = "General" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await cli.PutAsJsonAsync($"/sujetos/emails/{e.Id}", new { Email = "pedidos@emails.es", Uso = "Albaranes" })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await cli.PutAsJsonAsync($"/sujetos/emails/{e.Id}", new { Email = "compras@emails.es", Uso = "Pedidos" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await cli.DeleteAsync(new Uri($"/sujetos/emails/{e.Id}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await cli.GetFromJsonAsync<List<EmailResp>>($"/sujetos/{sid}/emails"))!.Should().ContainSingle(x => x.Uso == "Albaranes");
    }

    [Fact]
    public async Task Al_marcar_otro_principal_o_predeterminada_el_anterior_deja_de_serlo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var sid = (await ClienteAsync(cli, new { Nombre = "Principal SL", NifFiscal = Ayudas.GenerarNif() })).SujetoId!.Value;

        await cli.PostAsJsonAsync($"/sujetos/{sid}/contactos", new { Nombre = "Ana", Principal = true });
        await cli.PostAsJsonAsync($"/sujetos/{sid}/contactos", new { Nombre = "Luis", Principal = true });
        (await cli.GetFromJsonAsync<List<PersonaResp>>($"/sujetos/{sid}/contactos"))!.Should().ContainSingle(p => p.Principal).Which.Nombre.Should().Be("Luis");

        await cli.PostAsJsonAsync($"/sujetos/{sid}/direcciones", new { Uso = "Envio", Poblacion = "Almería", Predeterminada = true });
        await cli.PostAsJsonAsync($"/sujetos/{sid}/direcciones", new { Uso = "Facturacion", Poblacion = "Níjar", Predeterminada = true });
        await cli.PostAsJsonAsync($"/sujetos/{sid}/direcciones", new { Uso = "Envio", Poblacion = "El Ejido", Predeterminada = true });
        var dirs = (await cli.GetFromJsonAsync<List<DireccionResp>>($"/sujetos/{sid}/direcciones"))!;
        dirs.Where(d => d.Predeterminada).Select(d => d.Poblacion).Should().BeEquivalentTo(new[] { "Níjar", "El Ejido" });
    }

    [Fact]
    public async Task La_ficha_valida_email_y_codigo_postal_y_completa_la_provincia()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var malEmail = await cli.PostAsJsonAsync("/clientes", new { Nombre = "Email Malo SL", Email = "facturas@cliente" });
        malEmail.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await malEmail.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be("contacto.email_invalido");

        var malCp = await cli.PostAsJsonAsync("/proveedores", new { Nombre = "CP Malo SL", CodigoPostal = "60001", Poblacion = "X" });
        malCp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await malCp.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be("direccion.cp_invalido");

        var ok = await ClienteAsync(cli, new { Nombre = "CP Bueno SL", Calle = "C/ Real 1", CodigoPostal = "18 001", Poblacion = "Granada" });
        ok.CodigoPostal.Should().Be("18001");
        ok.Provincia.Should().Be("Granada");

        // Un CP extranjero no se valida con las reglas españolas.
        (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Client FR", CodigoPostal = "75001", Poblacion = "Paris", Pais = "FR" })).IsSuccessStatusCode.Should().BeTrue();
    }

    [Fact]
    public async Task Destinatarios_del_cliente_y_del_proveedor_por_uso()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var nif = Ayudas.GenerarNif();
        var cliente = await ClienteAsync(cli, new { Nombre = "Destinos SL", NifFiscal = nif, Email = "plataforma@destinos.es" });
        await cli.PutAsJsonAsync($"/sujetos/{cliente.SujetoId}/contactabilidad", Bloque(
            emails: [new { Email = "admin@destinos.es", Uso = "Facturas" }, new { Email = "compras@destinos.es", Uso = "Pedidos" }],
            contactos: [new { Nombre = "Ana", Email = "ana@destinos.es", Principal = true }]));

        var facturas = (await cli.GetFromJsonAsync<List<DestinatarioResp>>($"/clientes/{cliente.Id}/destinatarios?uso=Facturas"))!;
        facturas.Where(d => d.Recomendado).Select(d => d.Email).Should().Equal("plataforma@destinos.es", "admin@destinos.es");
        facturas.Should().Contain(d => d.Email == "ana@destinos.es" && !d.Recomendado);

        var proveedor = await (await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Destinos SL", NifFiscal = nif })).Content.ReadFromJsonAsync<FichaResp>();
        var pedidos = (await cli.GetFromJsonAsync<List<DestinatarioResp>>($"/proveedores/{proveedor!.Id}/destinatarios?uso=Pedidos"))!;
        pedidos.Where(d => d.Recomendado).Select(d => d.Email).Should().Equal("compras@destinos.es");
    }

    [Fact]
    public async Task Un_documento_enviado_sin_email_va_a_los_emails_del_cliente_para_ese_documento()
    {
        var capturado = new CorreoCapturado();
        using var fabrica = _fabrica.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IServicioCorreo>(_ => capturado)));
        var (cli, _) = await Ayudas.ConEmpresaAsync(fabrica);

        var cliente = await ClienteAsync(cli, new { Nombre = "Envios SL", NifFiscal = Ayudas.GenerarNif() });
        var pedido = (await (await cli.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = cliente.Id,
            Lineas = new[] { new { Descripcion = "Tomate", Cantidad = 10m, PrecioUnitario = 1.5m, CodigoIva = "IVA4", PorcentajeDescuento = 0m } },
        })).Content.ReadFromJsonAsync<PedidoResp>())!;

        // Sin ningún email del cliente: se pide que se añada.
        var sinEmail = await cli.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/enviar", new { Email = "" });
        sinEmail.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await sinEmail.Content.ReadFromJsonAsync<ProblemaResp>())!.Title.Should().Contain("pestaña Contacto");

        await cli.PutAsJsonAsync($"/sujetos/{cliente.SujetoId}/contactabilidad", Bloque(
            emails: [new { Email = "pedidos@envios.es", Uso = "Pedidos" }, new { Email = "jefe@envios.es", Uso = "Pedidos" }, new { Email = "info@envios.es", Uso = "General" }]));

        var sugeridos = (await cli.GetFromJsonAsync<List<DestinatarioResp>>($"/pedidos-venta/{pedido.Id}/destinatarios"))!;
        sugeridos.Where(d => d.Recomendado).Select(d => d.Email).Should().Equal("pedidos@envios.es", "jefe@envios.es");

        (await cli.PostAsync(new Uri($"/pedidos-venta/{pedido.Id}/enviar", UriKind.Relative), JsonContent.Create(new { }))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        capturado.Ultimo!.Para.Should().Be("pedidos@envios.es, jefe@envios.es");

        // Escritos a mano: se validan todos y se usan esos.
        (await cli.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/enviar", new { Email = "a@envios.es; b@envios" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await cli.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/enviar", new { Email = "a@envios.es; B@Envios.es" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        capturado.Ultimo!.Para.Should().Be("a@envios.es, B@envios.es");
    }

    private sealed class CorreoCapturado : IServicioCorreo
    {
        public MensajeCorreo? Ultimo { get; private set; }

        public Task EnviarAsync(MensajeCorreo mensaje, CancellationToken ct = default)
        {
            Ultimo = mensaje;
            return Task.CompletedTask;
        }
    }
}
