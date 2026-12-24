using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AlxorCore.Api.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración de muchas fichas de artículos a la vez: importar, exportar, cambiar datos, copiar y eliminar.</summary>
public sealed class FichasMasivasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FichasMasivasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record CambioResp(string Campo, string? Antes, string? Despues);

    private sealed record FichaResp(int Fila, string Estado, Guid? ProductoId, string? Codigo, string Nombre, List<CambioResp> Cambios, List<string> Avisos, string? Error);

    private sealed record ResultadoResp(int Total, int Correctas, int Importadas, bool Previsualizacion, int Nuevos, int Cambian, int Iguales, int Omitidos, List<FichaResp> Filas, string? Falta,
        Dictionary<string, int>? Mapa)
    {
        public FichaResp De(string codigo) => Filas.Single(f => f.Codigo == codigo);
    }

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdResp>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static async Task ErrorAsync(HttpResponseMessage r, string codigo) => (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString().Should().Be(codigo);

    private static async Task<ResultadoResp> ImportarAsync(HttpClient c, string contenido, bool previsualizar = false, string siYaExiste = "Actualizar", bool soloExistentes = false, bool vaciosBorran = false) =>
        await LeerAsync<ResultadoResp>(await c.PostAsJsonAsync("/productos/importar",
            new { Contenido = contenido, Previsualizar = previsualizar, SiYaExiste = siYaExiste, SoloExistentes = soloExistentes, VaciosBorran = vaciosBorran, Nombre = "tarifa.csv" }));

    private static async Task<List<JsonElement>> ArticulosAsync(HttpClient c, bool deBaja = false) =>
        (await c.GetFromJsonAsync<JsonElement>($"/productos/buscar?tamanoPagina=200&incluirInactivos={deBaja}")).GetProperty("elementos").EnumerateArray().ToList();

    private static async Task<JsonElement> ArticuloAsync(HttpClient c, string codigo) => (await ArticulosAsync(c, deBaja: true)).Single(a => a.GetProperty("referencia").GetString() == codigo);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    [Fact]
    public async Task Un_fichero_da_de_alta_los_nuevos_y_cambia_solo_lo_que_trae_de_los_que_ya_estan()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync(c, "/familias", new { Nombre = "Fruta", Codigo = "FRU" });
        await CrearAsync(c, "/proveedores", new { Nombre = "Huertos del Sur", NifFiscal = "B44123453" });
        await ImportarAsync(c, "codigo;nombre;precio de venta;precio de compra;alias\nNAR;Naranja;1,20;0,80;Navel\n");

        const string Fichero = "Código;Nombre;Precio de venta;Familia;Proveedor;Peso neto (kg);País de origen;Alias;Columna rara\n"
            + "NAR;Naranja;1,35;FRU;B44123453;1;ES;;x\n"
            + "LIM;Limón;2;Fruta;Huertos del Sur;;ES;;x\n";
        var previo = await ImportarAsync(c, Fichero, previsualizar: true);
        previo.Should().Match<ResultadoResp>(r => r.Nuevos == 1 && r.Cambian == 1 && r.Importadas == 0 && r.Previsualizacion);
        previo.De("NAR").Cambios.Should().BeEquivalentTo(new[]
        {
            new CambioResp("Precio de venta", "1,2", "1,35"), new CambioResp("Familia", null, "Fruta"), new CambioResp("Proveedor habitual", null, "Huertos del Sur"),
            new CambioResp("Peso neto (kg)", null, "1"), new CambioResp("País de origen", null, "ES"),
        });
        (await ArticuloAsync(c, "NAR")).GetProperty("precioUnitario").GetDecimal().Should().Be(1.2m, "previsualizar no cambia nada");

        (await ImportarAsync(c, Fichero)).Should().Match<ResultadoResp>(r => r.Nuevos == 1 && r.Cambian == 1 && r.Importadas == 2 && !r.Previsualizacion);
        var naranja = await ArticuloAsync(c, "NAR");
        naranja.GetProperty("precioUnitario").GetDecimal().Should().Be(1.35m);
        naranja.GetProperty("precioCompra").GetDecimal().Should().Be(0.8m, "el fichero no trae esa columna");
        naranja.GetProperty("alias").GetString().Should().Be("Navel", "una celda vacía no quita el dato");
        naranja.GetProperty("familia").GetString().Should().Be("Fruta");
        (await ArticuloAsync(c, "LIM")).GetProperty("paisOrigen").GetString().Should().Be("ES");

        var historico = await c.GetFromJsonAsync<JsonElement>($"/productos/{Id(naranja)}/precios");
        historico[0].GetProperty("proceso").GetString().Should().Be("Importacion");
        historico[0].GetProperty("detalle").GetString().Should().Be("tarifa.csv");

        (await ImportarAsync(c, Fichero)).Should().Match<ResultadoResp>(r => r.Iguales == 2 && r.Cambian == 0 && r.Importadas == 0, "volver a subirlo no cambia nada");
        (await ImportarAsync(c, "codigo;alias\nNAR;\n", vaciosBorran: true)).De("NAR").Cambios.Should().Equal(new CambioResp("Alias", "Navel", null));
    }

    [Fact]
    public async Task Una_fila_con_error_se_queda_entera_como_estaba_y_las_demas_se_importan()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ImportarAsync(c, "codigo;nombre;precio\nA1;Uno;1\nA2;Dos;2\nA3;Tres;3\n");

        // El error de la cuenta se ve después de haber puesto ya el precio.
        var r = await ImportarAsync(c, "codigo;nombre;precio;cuenta de ventas;iva\nA1;Uno;10;99999999;21\nA2;Dos;20;;21\nA3;Tres;treinta;;21\nA4;Cuatro;4;;77\nA2;Otra vez;5;;21\nA5;Cinco;5;;10\n");
        r.Should().Match<ResultadoResp>(x => x.Total == 6 && x.Nuevos == 1 && x.Cambian == 1 && x.Importadas == 2);
        r.Filas.Where(f => f.Error is not null).Select(f => (f.Codigo, f.Error)).Should().BeEquivalentTo(new[]
        {
            ("A1", "La cuenta «99999999» no existe en el plan contable ni cuelga de ninguna de sus cuentas."),
            ("A3", "Precio de venta: «treinta» no es un número."),
            ("A4", "El tipo de IVA «IVA77» no existe en la empresa: créalo en Tipos de IVA o selecciona otro."),
            ("A2", "El código «A2» está repetido: ya viene en la fila 3."),
        });
        var quedan = (await ArticulosAsync(c)).ToDictionary(a => a.GetProperty("referencia").GetString()!, a => a.GetProperty("precioUnitario").GetDecimal());
        quedan.Should().Equal(new Dictionary<string, decimal> { ["A1"] = 1m, ["A2"] = 20m, ["A3"] = 3m, ["A5"] = 5m });
    }

    [Fact]
    public async Task Se_elige_si_los_que_ya_existen_se_rechazan_se_omiten_o_son_los_unicos_que_cambian()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ImportarAsync(c, "codigo;nombre;precio\nA1;Uno;1\n");
        const string Fichero = "codigo;nombre;precio\nA1;Uno;9\nB1;Otro;2\n";

        (await ImportarAsync(c, Fichero, previsualizar: true, siYaExiste: "Rechazar")).De("A1").Should().Match<FichaResp>(f => f.Estado == "Error" && f.Error!.Contains("A1"));
        var omite = await ImportarAsync(c, Fichero, previsualizar: true, siYaExiste: "Omitir");
        (omite.Nuevos, omite.Omitidos, omite.De("A1").Estado).Should().Be((1, 1, "Omitida"));
        var solo = await ImportarAsync(c, Fichero, soloExistentes: true);
        (solo.Cambian, solo.Omitidos, solo.De("B1").Estado).Should().Be((1, 1, "Omitida"));
        (await ArticulosAsync(c)).Should().ContainSingle();

        // Sin columna de código manda el de barras.
        await ImportarAsync(c, "codigo;ean;nombre;precio\nA1;8410000000016;Uno;9\n");
        (await ImportarAsync(c, "ean;precio\n8410000000016;7\n")).Importadas.Should().Be(1);
        (await ArticuloAsync(c, "A1")).GetProperty("precioUnitario").GetDecimal().Should().Be(7m);
        (await ImportarAsync(c, "precio\n7\n")).Falta.Should().NotBeNull();
    }

    [Fact]
    public async Task Lo_exportado_vuelve_a_entrar_sin_cambiar_nada_y_se_puede_cambiar_en_el_excel()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var idCentro = await Ayudas.CrearCentroAsync(c);
        var centro = (await c.GetFromJsonAsync<JsonElement>("/centros-coste")).EnumerateArray().Single(x => Id(x) == idCentro).GetProperty("codigo").GetString();
        await CrearAsync(c, "/caracteristicas", new { Nombre = "Calibre", Tipo = "Numero", Unidad = "mm", Decimales = 1 });
        await CrearAsync(c, "/caracteristicas", new { Nombre = "Color", Tipo = "Lista", Valores = new[] { "Rojo", "Verde" } });
        await CrearAsync(c, "/caracteristicas", new { Nombre = "Ecológico", Tipo = "SiNo" });
        await ImportarAsync(c, "codigo;nombre;precio de venta;precio de compra;iva;iva compra;unidad;unidad de compra;unidades por unidad de compra;todas sus unidades;ean;otros codigos de barras;clase;trazabilidad;vida util;stock minimo;"
            + "stock maximo;plazo de entrega;peso neto;codigo intrastat;plastico kg;plastico reciclado;certificado plastico;cuenta de ventas;calibre;color;ecologico;observaciones;activo;marca;sin recargo;centro de coste\n"
            + "TOM;Tomate «rama»;1,2345;0,7;4;10;kg;caja;6;palé = 60 caja;8410000000016;18410000000013 caja;Mercadería;Por lote;12;10,5;200;3;1;07020000;0,012;0,002;ES-1;700;47,5;Rojo;Sí;\"Con \"\"comillas\"\"; y punto y coma\";Sí;La Huerta;Sí;" + centro + "\n"
            + "SRV;Portes;15;;21;;ud;;;;;;Servicio;;;;;;;;;;;;;;;;No;;;\n", siYaExiste: "Rechazar");
        (await ArticulosAsync(c, deBaja: true)).Should().HaveCount(2);

        var excel = await (await c.PostAsJsonAsync("/productos/exportar", new { Seleccion = new { IncluirInactivos = true } })).Content.ReadAsByteArrayAsync();
        async Task<ResultadoResp> SubirAsync(byte[] libro, bool previsualizar) => await LeerAsync<ResultadoResp>(await c.PostAsJsonAsync("/productos/importar",
            new { ContenidoBase64 = Convert.ToBase64String(libro), SiYaExiste = "Actualizar", VaciosBorran = true, Previsualizar = previsualizar }));
        var igual = await SubirAsync(excel, previsualizar: true);
        igual.Filas.Where(f => f.Estado != "Igual").Should().BeEmpty();
        igual.Iguales.Should().Be(2);

        var filas = LectorExcel.Filas(excel).Select(f => f.Celdas.ToList()).ToList();
        var tomate = filas.Single(f => f[0] == "TOM");
        string De(string titulo) => tomate.ElementAtOrDefault(filas[0].IndexOf(titulo)) ?? "";
        (De("Precio de venta"), De("Unidades por unidad de compra"), De("Todas sus unidades"), De("Otros códigos de barras")).Should().Be(("1.2345", "6", "caja = 6; palé = 60 caja", "18410000000013 caja"));
        (De("Calibre"), De("Color"), De("Ecológico"), De("Marca"), De("Trazabilidad"), De("Cuenta de ventas"), De("Centro de coste")).Should().Match<(string, string, string, string, string, string, string)>(
            x => x.Item1 == "47.5" && x.Item2 == "Rojo" && x.Item3 == "Sí" && x.Item4 == "La Huerta" && x.Item5 == "Por lote" && x.Item6 == "700" && x.Item7 == centro);

        // Se cambian dos celdas y se vuelve a subir.
        while (tomate.Count < filas[0].Count)
        {
            tomate.Add("");
        }

        tomate[filas[0].IndexOf("Calibre")] = "50";
        tomate[filas[0].IndexOf("Color")] = "Azul";
        byte[] Libro() => EscritorExcel.Crear(new HojaExcel("Artículos", filas[0].Select(t => new ColumnaExcel(t)).ToList(), filas.Skip(1).Select(f => (IReadOnlyList<object?>)f.Cast<object?>().ToList()).ToList()));
        (await SubirAsync(Libro(), previsualizar: true)).De("TOM").Error.Should().Contain("Azul");
        tomate[filas[0].IndexOf("Color")] = "Verde";
        (await SubirAsync(Libro(), previsualizar: false)).De("TOM").Cambios.Should().BeEquivalentTo(new[] { new CambioResp("Calibre", "47,5 mm", "50 mm"), new CambioResp("Color", "Rojo", "Verde") });

        // Solo unos grupos: siempre con el código y el nombre.
        var corto = await (await c.PostAsJsonAsync("/productos/exportar", new { Grupos = new[] { "Características" } })).Content.ReadAsByteArrayAsync();
        LectorExcel.Filas(corto).First().Celdas.Should().Equal("Código", "Nombre", "Calibre", "Color", "Ecológico");
    }

    [Fact]
    public async Task La_plantilla_trae_todas_las_columnas_y_todas_se_reconocen()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync(c, "/caracteristicas", new { Nombre = "Peso neto", Tipo = "Texto" });
        var plantilla = await (await c.GetAsync(new Uri("/productos/importar/plantilla", UriKind.Relative))).Content.ReadAsByteArrayAsync();
        var titulos = LectorExcel.Filas(plantilla).Should().ContainSingle().Which.Celdas;
        titulos.Should().OnlyHaveUniqueItems().And.Contain("Característica Peso neto");

        var campos = (await c.GetFromJsonAsync<JsonElement>("/productos/campos")).EnumerateArray().Where(x => x.GetProperty("exportable").GetBoolean()).ToDictionary(
            x => x.GetProperty("nombre").GetString()!, x => x.GetProperty("clave").GetString()!);
        campos.Keys.Should().Equal(titulos);
        // Con una fila que llene todas las columnas, cada una va a su dato.
        var libro = EscritorExcel.Crear(new HojaExcel("x", titulos.Select(t => new ColumnaExcel(t)).ToList(), [titulos.Select(_ => (object?)"1").ToList()]));
        var r = await LeerAsync<ResultadoResp>(await c.PostAsJsonAsync("/productos/importar", new { ContenidoBase64 = Convert.ToBase64String(libro) }));
        r.Mapa.Should().Equal(titulos.Select((t, i) => (Clave: campos[t], Indice: i)).ToDictionary(x => x.Clave, x => x.Indice));
    }

    [Fact]
    public async Task Los_mismos_datos_se_ponen_en_los_elegidos_o_en_todos_los_de_una_busqueda()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync(c, "/familias", new { Nombre = "Verdura", Codigo = "VER" });
        await ImportarAsync(c, "codigo;nombre;precio;precio de compra;unidad\nP1;Pimiento rojo;2;1;kg\nP2;Pimiento verde;2;1;kg\nC1;Calabacín;1;0,5;kg\n");
        var rojo = Id(await ArticuloAsync(c, "P1"));

        var previo = await LeerAsync<ResultadoResp>(await c.PostAsJsonAsync("/productos/modificar",
            new { Seleccion = new { Texto = "pimiento" }, Valores = new { familia = "VER", precioVenta = "2,5", marca = "Campo" } }));
        previo.Cambian.Should().Be(2);
        previo.De("P1").Cambios.Select(x => (x.Campo, x.Despues)).Should().BeEquivalentTo(new (string, string?)[] { ("Familia", "Verdura"), ("Precio de venta", "2,5"), ("Marca", "Campo") });
        (await ArticuloAsync(c, "P1")).GetProperty("familia").ValueKind.Should().Be(JsonValueKind.Null);

        (await LeerAsync<ResultadoResp>(await c.PostAsJsonAsync("/productos/modificar", new { Seleccion = new { Texto = "pimiento" }, Valores = new { familia = "VER", precioVenta = "2,5" }, Previsualizar = false })))
            .Importadas.Should().Be(2);
        (await ArticulosAsync(c)).Select(a => a.GetProperty("precioUnitario").GetDecimal()).Should().BeEquivalentTo([2.5m, 2.5m, 1m]);
        (await c.GetFromJsonAsync<JsonElement>($"/productos/{rojo}/precios"))[0].GetProperty("proceso").GetString().Should().Be("Modificacion");

        // Vacío, lo quita; «Activo» los da de baja.
        (await LeerAsync<ResultadoResp>(await c.PostAsJsonAsync("/productos/modificar",
            new { Seleccion = new { Ids = new[] { rojo } }, Valores = new Dictionary<string, string?> { ["familia"] = null, ["activo"] = "No" }, Previsualizar = false }))).Importadas.Should().Be(1);
        var ahora = await ArticuloAsync(c, "P1");
        (ahora.GetProperty("activo").GetBoolean(), ahora.GetProperty("familiaId").ValueKind).Should().Be((false, JsonValueKind.Null));

        await ErrorAsync(await c.PostAsJsonAsync("/productos/modificar", new { Seleccion = new { Ids = new[] { rojo } }, Valores = new { codigoBarras = "8410000000016" } }), "articulos.campo_no_valido");
        await ErrorAsync(await c.PostAsJsonAsync("/productos/modificar", new { Seleccion = new { Ids = new[] { rojo } }, Valores = new { inventado = "x" } }), "articulos.campo_no_valido");
        await ErrorAsync(await c.PostAsJsonAsync("/productos/modificar", new { Seleccion = new { Ids = new[] { rojo } } }), "articulos.sin_cambios");
        await ErrorAsync(await c.PostAsJsonAsync("/productos/modificar", new { Seleccion = new { Texto = "no hay ninguno" }, Valores = new { marca = "x" } }), "articulos.ninguno");
    }

    [Fact]
    public async Task Las_copias_llevan_los_datos_del_original_con_otro_nombre_y_su_codigo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync(c, "/familias", new { Nombre = "Agendas", Codigo = "AGE", PrefijoArticulos = "AG" });
        await ImportarAsync(c, "codigo;ean;nombre;precio;precio de compra;familia;peso neto;stock minimo;cuenta de ventas\nAG0001;8410000000016;Agenda 2026 azul;9,5;4;AGE;0,3;20;701\nAG0002;;Calendario;5;2;AGE;;;\n");
        var ids = (await ArticulosAsync(c)).Select(Id).ToArray();

        var r = await LeerAsync<ResultadoResp>(await c.PostAsJsonAsync("/productos/copiar",
            new { Seleccion = new { Ids = ids }, Buscar = "2026", Por = "2027", Valores = new { precioVenta = "10" }, Previsualizar = false }));
        r.Filas.Select(f => (f.Codigo, f.Nombre, f.Estado)).Should().BeEquivalentTo(new (string?, string, string)[] { ("AG0003", "Agenda 2027 azul", "Nueva"), ("AG0004", "Calendario (copia)", "Nueva") });
        var agenda = await ArticuloAsync(c, "AG0003");
        (agenda.GetProperty("precioUnitario").GetDecimal(), agenda.GetProperty("precioCompra").GetDecimal(), agenda.GetProperty("pesoNeto").GetDecimal(), agenda.GetProperty("stockMinimo").GetDecimal())
            .Should().Be((10m, 4m, 0.3m, 20m));
        agenda.GetProperty("codigoBarras").ValueKind.Should().Be(JsonValueKind.Null, "un código de barras es de un solo artículo");
        (await c.GetStringAsync($"/productos/{Id(agenda)}/cuentas")).Should().Contain("701");
        (await ArticuloAsync(c, "AG0001")).GetProperty("precioUnitario").GetDecimal().Should().Be(9.5m);
    }

    [Fact]
    public async Task Se_eliminan_los_que_no_se_han_usado_y_se_dice_por_que_los_demas_no()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ImportarAsync(c, "codigo;nombre;precio\nA1;Uno;1\nA2;Dos;2\n");
        var (uno, dos) = (Id(await ArticuloAsync(c, "A1")), Id(await ArticuloAsync(c, "A2")));
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Cliente", Nif = Ayudas.GenerarNif() });
        await CrearAsync(c, "/facturas", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = uno, Cantidad = 1m, Descripcion = "Uno", PrecioUnitario = 1m, CodigoIva = "IVA21" } } });

        var r = await LeerAsync<JsonElement>(await c.PostAsJsonAsync("/productos/eliminar", new { Seleccion = new { Ids = new[] { uno, dos } } }));
        r.GetProperty("eliminados").GetInt32().Should().Be(1);
        r.GetProperty("enUso").EnumerateArray().Should().ContainSingle().Which.GetProperty("codigo").GetString().Should().Be("A1");
        (await ArticulosAsync(c)).Select(Id).Should().Equal(uno);
        await ErrorAsync(await c.PostAsJsonAsync("/productos/eliminar", new { Seleccion = new { Texto = "Uno" } }), "articulos.ninguno");
    }

    [Fact]
    public async Task Quien_solo_consulta_ve_los_datos_pero_no_importa_ni_cambia()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ImportarAsync(c, "codigo;nombre;precio\nA1;Uno;1\n");
        var email = Ayudas.EmailUnico();
        var invitado = await LeerAsync<JsonElement>(await c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Lee", Rol = "solo_lectura" }));
        var lector = _fabrica.CreateClient();
        await lector.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.GetProperty("enlaceContrasena").GetString(), NuevaContrasena = "contrasena123" });
        async Task ConTokenAsync(HttpResponseMessage r) => lector.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<JsonElement>(r)).GetProperty("token").GetString());
        await ConTokenAsync(await lector.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" }));
        await ConTokenAsync(await lector.PostAsync(new Uri($"/empresas/{empresa}/seleccionar", UriKind.Relative), null));

        (await lector.GetAsync(new Uri("/productos/campos", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        foreach (var ruta in new[] { "importar", "modificar", "copiar", "eliminar" })
        {
            (await lector.PostAsJsonAsync($"/productos/{ruta}", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden, ruta);
        }
    }
}
