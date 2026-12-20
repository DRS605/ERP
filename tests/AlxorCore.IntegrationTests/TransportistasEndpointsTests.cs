using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración del <b>transportista completo</b>: ficha con código, NIF (sujeto), clase, autorización,
/// domicilio y acreedor de portes; vehículos y conductores; uso (rutas y habituales), traspaso, bajas y eliminación con
/// comprobación de uso.
/// </summary>
public sealed class TransportistasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public TransportistasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record VehiculoResp(Guid Id, string Matricula, string Tipo, string? MarcaModelo, int? TaraKg, int? MmaKg, int? CargaUtilKg, bool Refrigerado, bool Activo);

    private sealed record ConductorResp(Guid Id, string Nombre, string? Documento, string? Telefono, string? Permiso, bool Activo);

    private sealed record TransportistaResp(
        Guid Id, string? Codigo, string Nombre, string? NifFiscal, Guid? SujetoId, string Tipo, string? Telefono, string? Email,
        string? Calle, string? CodigoPostal, string? Poblacion, string? Provincia, string Pais, string? Autorizacion,
        Guid? ProveedorId, string? Proveedor, string? Observaciones, bool Activo, DateTimeOffset? FechaBaja,
        List<VehiculoResp> Vehiculos, List<ConductorResp> Conductores, int Rutas, int Clientes, int Proveedores);

    private sealed record IdResp(Guid Id);

    private sealed record ClienteResp(Guid Id, string Nombre, Guid? TransportistaHabitualId);

    private sealed record ProveedorResp(Guid Id, Guid? TransportistaHabitualId);

    private sealed record ZonaResp(Guid Id, Guid? TransportistaId);

    private sealed record BajaResp(Guid Id, bool Eliminado, bool Activo);

    private sealed record RolResp(string Rol, Guid Id, string? Codigo, string Nombre, bool Activo);

    private sealed record RutaUsoResp(Guid Id, string? Codigo, string Nombre, string DiasTexto, bool Activa);

    private sealed record TerceroUsoResp(Guid Id, string? Codigo, string Nombre, string? Poblacion, bool Activo);

    private sealed record UsoResp(List<RutaUsoResp> Rutas, List<TerceroUsoResp> Clientes, List<TerceroUsoResp> Proveedores);

    private sealed record TraspasoResp(int Rutas, int Clientes, int Proveedores, Guid? DestinoId, string? Destino);

    private sealed record SiguienteResp(string Codigo);

    private sealed record Problema(string? Title, string? Codigo);

    private sealed record LineaDocResp(Guid Id);

    private sealed record DocumentoResp(Guid Id, Guid? TransportistaId, string? TransportistaNombre, List<LineaDocResp>? Lineas);

    private static async Task<TransportistaResp> CrearAsync(HttpClient c, object datos)
    {
        var r = await c.PostAsJsonAsync("/transportistas", datos);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<TransportistaResp>())!;
    }

    private static async Task<TransportistaResp> FichaAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<TransportistaResp>($"/transportistas/{id}"))!;

    private static async Task<TransportistaResp> EditarAsync(HttpClient c, Guid id, object cambios)
    {
        var r = await c.PutAsJsonAsync($"/transportistas/{id}", cambios);
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<TransportistaResp>())!;
    }

    private static async Task<string?> CodigoErrorAsync(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<Problema>())?.Codigo;

    private static async Task<Guid> IdAsync(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    [Fact]
    public async Task Alta_completa_con_clase_autorizacion_y_domicilio_y_aparece_en_la_lista()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var seur = await CrearAsync(c, new
        {
            Nombre = "SEUR", Codigo = "seur", Tipo = "Agencia", Telefono = "900100200", Email = "trafico@seur.es", Autorizacion = "mdp-123456",
            Calle = "Av. del Puerto, 12", CodigoPostal = "46023", Poblacion = "Valencia", Observaciones = "Recogida antes de las 12",
        });

        seur.Codigo.Should().Be("SEUR");
        seur.Tipo.Should().Be("Agencia");
        seur.Autorizacion.Should().Be("MDP-123456");
        seur.Provincia.Should().NotBeNullOrEmpty("la provincia sale del código postal");
        seur.SujetoId.Should().NotBeNull();
        seur.Activo.Should().BeTrue();

        var lista = await c.GetFromJsonAsync<List<TransportistaResp>>("/transportistas");
        lista!.Should().ContainSingle(t => t.Id == seur.Id && t.Telefono == "900100200" && t.Email == "trafico@seur.es");

        var mal = await c.PostAsJsonAsync("/transportistas", new { Nombre = "Mal CP", CodigoPostal = "99999" });
        mal.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Sin_codigo_toma_el_correlativo_y_no_admite_codigos_ni_nombres_repetidos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var siguiente = (await c.GetFromJsonAsync<SiguienteResp>("/transportistas/siguiente-codigo"))!.Codigo;
        var mrw = await CrearAsync(c, new { Nombre = "MRW" });
        mrw.Codigo.Should().Be(siguiente);
        (await c.GetFromJsonAsync<SiguienteResp>("/transportistas/siguiente-codigo"))!.Codigo.Should().NotBe(siguiente);

        var dupNombre = await c.PostAsJsonAsync("/transportistas", new { Nombre = "mrw" });
        dupNombre.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoErrorAsync(dupNombre)).Should().Be("transportista.duplicado");

        var dupCodigo = await c.PostAsJsonAsync("/transportistas", new { Nombre = "Otra agencia", Codigo = siguiente });
        dupCodigo.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoErrorAsync(dupCodigo)).Should().Be("transportista.codigo_repetido");
    }

    [Fact]
    public async Task Vehiculos_y_conductores_se_guardan_y_editar_sin_enviarlos_los_conserva()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var t = await CrearAsync(c, new
        {
            Nombre = "Transportes Benicarló",
            Vehiculos = new object[]
            {
                new { Matricula = "1234 bcd", Tipo = "Tractora", MarcaModelo = "Volvo FH 500" },
                new { Matricula = "r-5678-bbb", Tipo = "Semirremolque", TaraKg = 7500, MmaKg = 34000, Refrigerado = true },
            },
            Conductores = new object[] { new { Nombre = "Pepe Roca", Documento = "12345678-z", Telefono = "600111222", Permiso = "c+e, cap" } },
        });

        t.Vehiculos.Select(v => v.Matricula).Should().BeEquivalentTo("1234BCD", "R5678BBB");
        t.Vehiculos.Single(v => v.Matricula == "R5678BBB").CargaUtilKg.Should().Be(26500);
        t.Conductores.Should().ContainSingle(x => x.Documento == "12345678Z" && x.Permiso == "C+E, CAP");

        var editado = await EditarAsync(c, t.Id, new { Telefono = "964 000 000" });
        editado.Telefono.Should().Be("964 000 000");
        editado.Vehiculos.Should().HaveCount(2);
        editado.Conductores.Should().HaveCount(1);

        var tractora = t.Vehiculos.Single(v => v.Matricula == "1234BCD");
        var cambiado = await EditarAsync(c, t.Id, new
        {
            Vehiculos = new object[] { new { tractora.Id, Matricula = "1234BCD", Tipo = "Tractora", MarcaModelo = "Volvo FH 540", Activo = false } },
        });
        cambiado.Vehiculos.Should().ContainSingle();
        cambiado.Vehiculos[0].Id.Should().Be(tractora.Id);
        cambiado.Vehiculos[0].MarcaModelo.Should().Be("Volvo FH 540");
        cambiado.Vehiculos[0].Activo.Should().BeFalse();

        var repetida = await c.PutAsJsonAsync($"/transportistas/{t.Id}", new { Vehiculos = new object[] { new { Matricula = "1234BCD" }, new { Matricula = "1234-BCD" } } });
        (await CodigoErrorAsync(repetida)).Should().Be("transportista.matricula_repetida");

        var dniMalo = await c.PutAsJsonAsync($"/transportistas/{t.Id}", new { Conductores = new object[] { new { Nombre = "Juan", Documento = "12345678A" } } });
        (await CodigoErrorAsync(dniMalo)).Should().Be("transportista.conductor_documento_invalido");

        (await FichaAsync(c, t.Id)).Vehiculos.Should().ContainSingle("un error no cambia nada");
    }

    [Fact]
    public async Task El_acreedor_de_portes_ha_de_ser_acreedor_y_no_cabe_con_medios_propios()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var acreedor = await IdAsync(await c.PostAsJsonAsync("/proveedores", new { Nombre = "Portes Maestrat SL", EsAcreedor = true, TipoAcreedor = "Transportista" }));
        var proveedor = await IdAsync(await c.PostAsJsonAsync("/proveedores", new { Nombre = "Cartonajes Sur SL" }));

        var t = await CrearAsync(c, new { Nombre = "Portes Maestrat", ProveedorId = acreedor });
        t.ProveedorId.Should().Be(acreedor);
        t.Proveedor.Should().Be("Portes Maestrat SL");

        var noAcreedor = await c.PostAsJsonAsync("/transportistas", new { Nombre = "Cartonajes reparto", ProveedorId = proveedor });
        (await CodigoErrorAsync(noAcreedor)).Should().Be("transportista.no_es_acreedor");

        var propio = await c.PostAsJsonAsync("/transportistas", new { Nombre = "Flota propia", Tipo = "Propio", ProveedorId = acreedor });
        (await CodigoErrorAsync(propio)).Should().Be("transportista.acreedor_propio");

        var inexistente = await c.PostAsJsonAsync("/transportistas", new { Nombre = "Fantasma", ProveedorId = Guid.NewGuid() });
        (await CodigoErrorAsync(inexistente)).Should().Be("transportista.acreedor_no_existe");

        // El acreedor que factura los portes ya está en uso: no se puede eliminar.
        (await c.DeleteAsync(new Uri($"/proveedores/{acreedor}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Con_el_NIF_de_su_acreedor_comparte_sujeto_y_figura_entre_sus_fichas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var acreedor = await IdAsync(await c.PostAsJsonAsync("/proveedores", new { Nombre = "Transportes Maestrat SL", NifFiscal = "B87654323", EsAcreedor = true }));

        var t = await CrearAsync(c, new { Nombre = "Transportes Maestrat SL", NifFiscal = "b-87654323", ProveedorId = acreedor });

        t.NifFiscal.Should().Be("B87654323");
        var roles = await c.GetFromJsonAsync<List<RolResp>>($"/sujetos/{t.SujetoId}/roles");
        roles!.Select(r => r.Rol).Should().Contain("transportista").And.Contain(r => r == "acreedor" || r == "proveedor");
        roles.Should().Contain(r => r.Rol == "transportista" && r.Id == t.Id && r.Codigo == t.Codigo);

        var nifMalo = await c.PostAsJsonAsync("/transportistas", new { Nombre = "NIF malo", NifFiscal = "B87654320" });
        nifMalo.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task En_uso_no_se_elimina_pero_se_da_de_baja_y_se_reactiva()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var t = await CrearAsync(c, new { Nombre = "Agencia Local" });
        var cliente = await c.PostAsJsonAsync("/clientes", new { Nombre = "Con transportista", TransportistaHabitualId = t.Id });
        var clienteId = await IdAsync(cliente);
        (await c.GetFromJsonAsync<ClienteResp>($"/clientes/{clienteId}"))!.TransportistaHabitualId.Should().Be(t.Id);

        var borrar = await c.DeleteAsync(new Uri($"/transportistas/{t.Id}", UriKind.Relative));
        borrar.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoErrorAsync(borrar)).Should().Be("transportista.en_uso");
        (await FichaAsync(c, t.Id)).Clientes.Should().Be(1);

        var baja = await c.PostAsync(new Uri($"/transportistas/{t.Id}/baja", UriKind.Relative), null);
        (await baja.Content.ReadFromJsonAsync<BajaResp>())!.Activo.Should().BeFalse();
        var deBaja = await FichaAsync(c, t.Id);
        deBaja.Activo.Should().BeFalse();
        deBaja.FechaBaja.Should().NotBeNull();
        (await c.GetFromJsonAsync<List<TransportistaResp>>("/transportistas?soloActivos=true"))!.Should().NotContain(x => x.Id == t.Id);

        (await c.PostAsync(new Uri($"/transportistas/{t.Id}/reactivar", UriKind.Relative), null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await FichaAsync(c, t.Id)).FechaBaja.Should().BeNull();
    }

    [Fact]
    public async Task Traspasa_sus_rutas_y_habituales_a_otro_y_entonces_se_puede_eliminar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var viejo = await CrearAsync(c, new { Nombre = "Agencia que cierra" });
        var nuevo = await CrearAsync(c, new { Nombre = "Agencia que sigue" });
        var cerrada = await CrearAsync(c, new { Nombre = "Agencia de baja" });
        (await c.PostAsync(new Uri($"/transportistas/{cerrada.Id}/baja", UriKind.Relative), null)).EnsureSuccessStatusCode();

        var zona = await IdAsync(await c.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Ruta Plana Alta", Codigo = "R9", DiasReparto = new[] { 2, 4 }, TransportistaId = viejo.Id }));
        var cliente = await IdAsync(await c.PostAsJsonAsync("/clientes", new { Nombre = "Frutas Plana SL", TransportistaHabitualId = viejo.Id }));
        var proveedor = await IdAsync(await c.PostAsJsonAsync("/proveedores", new { Nombre = "Envases Plana SL", TransportistaHabitualId = viejo.Id }));

        var uso = (await c.GetFromJsonAsync<UsoResp>($"/transportistas/{viejo.Id}/uso"))!;
        uso.Rutas.Should().ContainSingle(r => r.Id == zona && r.DiasTexto == "martes y jueves");
        uso.Clientes.Should().ContainSingle(x => x.Id == cliente);
        uso.Proveedores.Should().ContainSingle(x => x.Id == proveedor);

        var aBaja = await c.PostAsJsonAsync($"/transportistas/{viejo.Id}/traspasar", new { DestinoId = cerrada.Id });
        (await CodigoErrorAsync(aBaja)).Should().Be("transportista.traspaso_de_baja");
        var aSiMismo = await c.PostAsJsonAsync($"/transportistas/{viejo.Id}/traspasar", new { DestinoId = viejo.Id });
        (await CodigoErrorAsync(aSiMismo)).Should().Be("transportista.traspaso_mismo");

        var traspaso = await c.PostAsJsonAsync($"/transportistas/{viejo.Id}/traspasar", new { DestinoId = nuevo.Id });
        traspaso.StatusCode.Should().Be(HttpStatusCode.OK);
        var hecho = (await traspaso.Content.ReadFromJsonAsync<TraspasoResp>())!;
        hecho.Should().Be(new TraspasoResp(1, 1, 1, nuevo.Id, "Agencia que sigue"));

        (await c.GetFromJsonAsync<ZonaResp>($"/zonas-reparto/{zona}"))!.TransportistaId.Should().Be(nuevo.Id);
        (await c.GetFromJsonAsync<ClienteResp>($"/clientes/{cliente}"))!.TransportistaHabitualId.Should().Be(nuevo.Id);
        (await c.GetFromJsonAsync<ProveedorResp>($"/proveedores/{proveedor}"))!.TransportistaHabitualId.Should().Be(nuevo.Id);
        var usoViejo = (await c.GetFromJsonAsync<UsoResp>($"/transportistas/{viejo.Id}/uso"))!;
        usoViejo.Rutas.Should().BeEmpty();
        usoViejo.Clientes.Should().BeEmpty();

        var borrar = await c.DeleteAsync(new Uri($"/transportistas/{viejo.Id}", UriKind.Relative));
        borrar.StatusCode.Should().Be(HttpStatusCode.OK);
        (await borrar.Content.ReadFromJsonAsync<BajaResp>())!.Eliminado.Should().BeTrue();
        (await c.GetAsync(new Uri($"/transportistas/{viejo.Id}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Traspasar_a_ninguno_deja_sin_transportista()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var t = await CrearAsync(c, new { Nombre = "Agencia suelta" });
        var cliente = await IdAsync(await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente suelto", TransportistaHabitualId = t.Id }));

        var r = await c.PostAsJsonAsync($"/transportistas/{t.Id}/traspasar", new { DestinoId = (Guid?)null });

        (await r.Content.ReadFromJsonAsync<TraspasoResp>())!.Clientes.Should().Be(1);
        (await c.GetFromJsonAsync<ClienteResp>($"/clientes/{cliente}"))!.TransportistaHabitualId.Should().BeNull();
    }

    [Fact]
    public async Task De_baja_no_entra_en_documentos_nuevos_pero_sigue_en_los_pedidos_hechos_con_el()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cierra = await CrearAsync(c, new { Nombre = "Agencia que cierra" });
        var tambien = await CrearAsync(c, new { Nombre = "Agencia que también cierra" });
        var cliente = await IdAsync(await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente con portes", NifFiscal = "B12345674" }));
        var proveedor = await IdAsync(await c.PostAsJsonAsync("/proveedores", new { Nombre = "Suministros con portes", TransportistaHabitualId = cierra.Id }));
        var lineasVenta = new[] { new { Descripcion = "Servicio", Cantidad = 2m, PrecioUnitario = 50m, CodigoIva = "IVA21" } };
        var lineasCompra = new[] { new { Descripcion = "Material", Cantidad = 2m, PrecioUnitario = 50m } };

        // Pedidos hechos antes de la baja: el de venta lo indica y el de compra toma el habitual del proveedor.
        var venta = (await (await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = lineasVenta, TransportistaId = cierra.Id }))
            .Content.ReadFromJsonAsync<DocumentoResp>())!;
        venta.TransportistaId.Should().Be(cierra.Id);
        var compra = (await (await c.PostAsJsonAsync("/compras/pedidos", new { ProveedorId = proveedor, Lineas = lineasCompra }))
            .Content.ReadFromJsonAsync<DocumentoResp>())!;
        compra.TransportistaId.Should().Be(cierra.Id);
        (await c.PostAsync($"/transportistas/{cierra.Id}/baja", null)).EnsureSuccessStatusCode();
        (await c.PostAsync($"/transportistas/{tambien.Id}/baja", null)).EnsureSuccessStatusCode();

        // Documentos nuevos: indicado se rechaza; el habitual del proveedor se omite.
        var pv = await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = lineasVenta, TransportistaId = cierra.Id });
        pv.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoErrorAsync(pv)).Should().Be("pedido_venta.transportista_de_baja");
        var f = await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = lineasVenta, TransportistaId = cierra.Id });
        f.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoErrorAsync(f)).Should().Be("factura.transportista_de_baja");
        var pc = await c.PostAsJsonAsync("/compras/pedidos", new { ProveedorId = proveedor, Lineas = lineasCompra, TransportistaId = cierra.Id });
        pc.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoErrorAsync(pc)).Should().Be("pedido.transportista_de_baja");
        var sinHabitual = (await (await c.PostAsJsonAsync("/compras/pedidos", new { ProveedorId = proveedor, Lineas = lineasCompra }))
            .Content.ReadFromJsonAsync<DocumentoResp>())!;
        sinHabitual.TransportistaId.Should().BeNull("el habitual está de baja");

        // El pedido de venta hecho con él se sigue sirviendo y facturando; en la entrega no cabe otro de baja.
        (await c.PostAsync($"/pedidos-venta/{venta.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var lineaVenta = venta.Lineas!.Single().Id;
        var otro = await c.PostAsJsonAsync($"/pedidos-venta/{venta.Id}/entregar", new
        {
            Lineas = new[] { new { LineaPedidoId = lineaVenta, Cantidad = 2m } },
            TransportistaId = tambien.Id,
        });
        otro.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoErrorAsync(otro)).Should().Be("albaranventa.transportista_de_baja");
        (await c.PostAsJsonAsync($"/pedidos-venta/{venta.Id}/entregar", new { Lineas = new[] { new { LineaPedidoId = lineaVenta, Cantidad = 2m } } }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var factura = await c.PostAsJsonAsync($"/pedidos-venta/{venta.Id}/facturar", new { });
        factura.IsSuccessStatusCode.Should().BeTrue(await factura.Content.ReadAsStringAsync());
        (await factura.Content.ReadFromJsonAsync<DocumentoResp>())!.TransportistaId.Should().Be(cierra.Id);

        // Lo mismo en la recepción de compra.
        (await c.PostAsync($"/compras/pedidos/{compra.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var lineaCompra = compra.Lineas!.Single().Id;
        var recepcionOtro = await c.PostAsJsonAsync($"/compras/pedidos/{compra.Id}/recibir", new
        {
            Lineas = new[] { new { LineaPedidoId = lineaCompra, Cantidad = 2m } },
            TransportistaId = tambien.Id,
        });
        recepcionOtro.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoErrorAsync(recepcionOtro)).Should().Be("albaran.transportista_de_baja");
        (await c.PostAsJsonAsync($"/compras/pedidos/{compra.Id}/recibir", new { Lineas = new[] { new { LineaPedidoId = lineaCompra, Cantidad = 2m } } }))
            .StatusCode.Should().Be(HttpStatusCode.Created);
    }
}
