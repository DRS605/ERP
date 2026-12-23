using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración de la importación CSV de clientes y productos.</summary>
public sealed class ImportacionCsvEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ImportacionCsvEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record ErrorFila(int Fila, string Mensaje);
    private sealed record ResultadoImportacion(int Total, int Correctas, int Importadas, bool Previsualizacion, IReadOnlyList<ErrorFila> Errores);
    private sealed record ClienteResp(Guid Id, string Nombre, string? CodigoPostal = null, string? Poblacion = null);
    private sealed record ProductoResp(Guid Id, string Nombre, string? Referencia);
    private sealed record ProveedorResp(Guid Id, string Nombre);

    [Fact]
    public async Task Confirmar_crea_los_proveedores_validos()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var csv = "nombre;nif;email\nSuministros Ebro SL;B12345674;ventas@ebro.es\n;sin-nombre@x.es;\nGráficas Duero;;info@duero.es";

        var r = await (await cliente.PostAsJsonAsync("/proveedores/importar", new { Contenido = csv, Previsualizar = false }))
            .Content.ReadFromJsonAsync<ResultadoImportacion>();

        r!.Total.Should().Be(3);
        r.Importadas.Should().Be(2);
        r.Errores.Should().ContainSingle(e => e.Fila == 3); // la fila sin nombre (la cabecera cuenta como línea 1)

        var lista = await cliente.GetFromJsonAsync<List<ProveedorResp>>("/proveedores");
        lista!.Should().HaveCount(2);
        lista.Should().Contain(p => p.Nombre == "Suministros Ebro SL");
    }

    [Fact]
    public async Task Previsualizar_no_crea_clientes_pero_valida()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var csv = "nombre;nif;email\nCafé Central SL;B12345674;hola@central.es\n;sin-nombre@x.es;\nLaura Giménez;;laura@x.es";

        var r = await (await cliente.PostAsJsonAsync("/clientes/importar", new { Contenido = csv, Previsualizar = true }))
            .Content.ReadFromJsonAsync<ResultadoImportacion>();

        r!.Total.Should().Be(3);
        r.Correctas.Should().Be(2);
        r.Importadas.Should().Be(0); // previsualización
        r.Errores.Should().ContainSingle(e => e.Fila == 3); // la fila sin nombre

        // No se ha creado nada.
        var lista = await cliente.GetFromJsonAsync<List<ClienteResp>>("/clientes");
        lista.Should().BeEmpty();
    }

    [Fact]
    public async Task Confirmar_crea_los_clientes_validos()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var csv = "nombre,nif,email\nCafé Central SL,B12345674,hola@central.es\nLaura Giménez,,laura@x.es";

        var r = await (await cliente.PostAsJsonAsync("/clientes/importar", new { Contenido = csv, Previsualizar = false }))
            .Content.ReadFromJsonAsync<ResultadoImportacion>();

        r!.Importadas.Should().Be(2);

        var lista = await cliente.GetFromJsonAsync<List<ClienteResp>>("/clientes");
        lista.Should().HaveCount(2);
        lista.Should().Contain(c => c.Nombre == "Café Central SL");
    }

    [Fact]
    public async Task Los_clientes_traen_a_quien_se_factura_lo_suyo_por_su_codigo_o_su_nif()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        const string Cabecera = "codigo;nombre;nif;Se factura a\n";
        async Task<ResultadoImportacion> Importar(string filas) =>
            (await (await cliente.PostAsJsonAsync("/clientes/importar", new { Contenido = Cabecera + filas, Previsualizar = false })).Content.ReadFromJsonAsync<ResultadoImportacion>())!;

        // La central va en el mismo fichero, detrás de una de sus tiendas; decirse a sí mismo es no decir nada. Los códigos se dicen con ceros delante o sin ellos.
        (await Importar("11;Tienda Uno;;0010\n10;Central SA;B12345674;C-10\n12;Tienda Dos;;b-12345674")).Should().BeEquivalentTo(new { Importadas = 3, Errores = Array.Empty<ErrorFila>() });
        // Y luego ya está de alta. Ni uno que no existe, ni uno cuyas compras paga otro.
        var r = await Importar("13;Tienda Tres;;10\n14;Tienda Cuatro;;999\n15;Tienda Cinco;;11\n16;Tienda Seis;;14\n17;Tienda Siete;;B00000010");
        r.Importadas.Should().Be(1);
        r.Errores.Select(e => e.Fila).Should().Equal(3, 4, 5, 6);
        r.Errores[0].Mensaje.Should().Contain("«999»");
        r.Errores[1].Mensaje.Should().Contain("Tienda Uno").And.Contain("a su vez a otro cliente");
        r.Errores[3].Mensaje.Should().Contain("«B00000010»", "un NIF que no se conoce no es el código 10");

        var lista = (await cliente.GetFromJsonAsync<List<ClientePagadoPorOtro>>("/clientes"))!;
        lista.OrderBy(c => c.Nombre).Select(c => (c.Nombre, c.FacturarANombre)).Should().Equal(
            ("Central SA", null), ("Tienda Dos", "Central SA"), ("Tienda Tres", "Central SA"), ("Tienda Uno", "Central SA"));
    }

    private sealed record ClientePagadoPorOtro(string Nombre, string? FacturarANombre);

    [Fact]
    public async Task Los_clientes_traen_como_se_les_factura()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var csv = "nombre;Agrupación factura;Periodicidad factura;Albaranes con precios;Albaranes por pedido\nUno SL;por dirección;Quincenal;sí;Sí\nDos SL;;;;\nTres SL;Un albarán, una factura;Cada semana;no;juntos\nCuatro SL;por colores;;;\nCinco SL;;;;a veces";

        var r = await (await cliente.PostAsJsonAsync("/clientes/importar", new { Contenido = csv, Previsualizar = false })).Content.ReadFromJsonAsync<ResultadoImportacion>();

        r!.Importadas.Should().Be(3, "las que no se entienden se rechazan");
        var lista = await cliente.GetFromJsonAsync<List<ClienteFacturacionResp>>("/clientes");
        lista!.OrderBy(c => c.Nombre, StringComparer.Ordinal).Should().Equal(
            new ClienteFacturacionResp("Dos SL", "TodoJunto", "Mensual", false, "Indiferente"), new ClienteFacturacionResp("Tres SL", "PorAlbaran", "Semanal", false, "Juntos"),
            new ClienteFacturacionResp("Uno SL", "PorDireccion", "Quincenal", true, "UnoPorPedido"));
    }

    private sealed record ClienteFacturacionResp(string Nombre, string AgrupacionFactura, string PeriodicidadFactura, bool AlbaranValorado, string AgrupacionAlbaran);

    [Fact]
    public async Task Reconoce_las_cabeceras_con_tildes_y_mayusculas()
    {
        // Antes la normalización Unicode no quitaba tildes con InvariantGlobalization y estas columnas se perdían.
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var csv = "Razón social;Código Postal;Población\nHuerta Ñoras SL;30161;Llano de Brujas";

        var r = await (await cliente.PostAsJsonAsync("/clientes/importar", new { Contenido = csv, Previsualizar = false }))
            .Content.ReadFromJsonAsync<ResultadoImportacion>();

        r!.Importadas.Should().Be(1, string.Join(" | ", r.Errores.Select(e => e.Mensaje)));
        var c = (await cliente.GetFromJsonAsync<List<ClienteResp>>("/clientes"))!.Single();
        c.Nombre.Should().Be("Huerta Ñoras SL");
        c.CodigoPostal.Should().Be("30161");
        c.Poblacion.Should().Be("Llano de Brujas");
    }

    [Fact]
    public async Task Importa_productos_con_codigo_y_precio_en_formato_espanol()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        // Precio con coma decimal y símbolo €; IVA como número; columna "codigo".
        var csv = "nombre;codigo;precio;iva\nCamiseta;8412345000019;14,90 €;21\nTaza;8412345000026;7,50;10";

        var r = await (await cliente.PostAsJsonAsync("/productos/importar", new { Contenido = csv, Previsualizar = false }))
            .Content.ReadFromJsonAsync<ResultadoImportacion>();

        r!.Importadas.Should().Be(2);

        var lista = await cliente.GetFromJsonAsync<List<ProductoResp>>("/productos");
        lista.Should().Contain(p => p.Referencia == "8412345000019");
    }

    private sealed record ProductoTipoResp(string Nombre, string Tipo);

    [Fact]
    public async Task Sin_columna_tipo_el_articulo_importado_es_un_bien_y_servicio_solo_si_se_indica()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var sinTipo = "nombre;precio\nCaja de naranjas;12";
        var conTipo = "nombre;precio;tipo\nTransporte;30;Servicio\nSaco de abono;20;bien";

        (await cliente.PostAsJsonAsync("/productos/importar", new { Contenido = sinTipo, Previsualizar = false })).EnsureSuccessStatusCode();
        (await cliente.PostAsJsonAsync("/productos/importar", new { Contenido = conTipo, Previsualizar = false })).EnsureSuccessStatusCode();

        var lista = (await cliente.GetFromJsonAsync<List<ProductoTipoResp>>("/productos"))!;
        lista.Should().Contain(p => p.Nombre == "Caja de naranjas" && p.Tipo == "Bien");
        lista.Should().Contain(p => p.Nombre == "Saco de abono" && p.Tipo == "Bien");
        lista.Should().Contain(p => p.Nombre == "Transporte" && p.Tipo == "Servicio");
    }
}
