using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;

namespace AlxorCore.IntegrationTests;

/// <summary>Lo que comparten las pruebas de los análisis de cada área.</summary>
internal static class AnalisisDePrueba
{
    public static readonly DateOnly Enero = new(Ayudas.Hoy.Year, 1, 1);
    public static readonly DateOnly Diciembre = new(Ayudas.Hoy.Year, 12, 31);

    public static async Task<JsonElement> JsonAsync(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0} {1}", r.RequestMessage!.RequestUri, await r.Content.ReadAsStringAsync());
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    public static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object datos) => await JsonAsync(await c.PostAsJsonAsync(ruta, datos));

    public static async Task<JsonElement> LeerAsync(HttpClient c, string ruta) => await JsonAsync(await c.GetAsync(ruta));

    public static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    public static decimal? N(JsonElement e) => e.ValueKind == JsonValueKind.Null ? null : e.GetDecimal();

    public static string? T(JsonElement e, string nombre) => e.GetProperty(nombre).GetString();

    public static JsonElement[] L(JsonElement e, string nombre) => e.GetProperty(nombre).EnumerateArray().ToArray();

    /// <summary>Una fila del resultado: su nivel, su nombre y sus medidas.</summary>
    public sealed record Fila(int Nivel, string Nombre, string? Codigo, decimal?[] Medidas, decimal?[] Anteriores);

    public static List<Fila> Filas(JsonElement resultado) => L(resultado, "filas").Select(f => new Fila(
        f.GetProperty("nivel").GetInt32(), T(f.GetProperty("valor"), "nombre")!, T(f.GetProperty("valor"), "codigo"), L(f, "medidas").Select(N).ToArray(),
        f.GetProperty("anteriores").ValueKind == JsonValueKind.Null ? [] : L(f, "anteriores").Select(N).ToArray())).ToList();

    public static async Task<List<Fila>> ConsultarAsync(HttpClient c, object consulta) => Filas(await CrearAsync(c, "/informes/analisis/consulta", consulta));

    public static object Consulta(string datos, string[] filas, string[] medidas, object[]? filtros = null, string? comparar = null) =>
        new { Datos = datos, Filas = filas, Medidas = medidas, Desde = Enero, Hasta = Diciembre, Filtros = filtros, Comparar = comparar ?? "Ninguna" };

    public static async Task<string> RechazoAsync(HttpClient c, string ruta, object datos)
    {
        var r = await c.PostAsJsonAsync(ruta, datos);
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest, await r.Content.ReadAsStringAsync());
        return T(await r.Content.ReadFromJsonAsync<JsonElement>(), "codigo")!;
    }

    /// <summary>Pide cada medida por meses y por <paramref name="columna"/>, y cada dimensión en filas, en un filtro y en sus registros.</summary>
    public static async Task ComprobarTodoAsync(HttpClient c, string area, string columna)
    {
        var catalogo = await LeerAsync(c, $"/informes/analisis/catalogo?area={area}");
        L(catalogo, "informes").Should().HaveCountGreaterThan(30);
        foreach (var datos in L(catalogo, "datos"))
        {
            var clave = T(datos, "clave")!;
            var medidas = L(datos, "medidas").Select(m => T(m, "clave")!).ToList();
            foreach (var fecha in L(datos, "fechas"))
            {
                foreach (var tanda in medidas.Chunk(12))
                {
                    await CrearAsync(c, "/informes/analisis/consulta", new { Datos = clave, Filas = new[] { "mes" }, Medidas = tanda, Columna = columna, Fecha = T(fecha, "clave"), Desde = Enero, Hasta = Diciembre, Comparar = "PeriodoAnterior" });
                }
            }

            foreach (var dimension in L(datos, "dimensiones").Select(x => T(x, "clave")!))
            {
                var medida = medidas[0];
                var filas = await ConsultarAsync(c, new { Datos = clave, Filas = new[] { dimension }, Medidas = new[] { medida }, Condiciones = new[] { new { Medida = medida, Operador = "MayorQue", Valor = -1m } }, Participacion = true });
                var valores = (await LeerAsync(c, $"/informes/analisis/{clave}/valores?dimension={dimension}")).EnumerateArray().Select(v => v.GetProperty("valor")).ToList();
                valores.Select(v => T(v, "nombre")).Should().BeEquivalentTo(filas.Skip(1).Select(f => f.Nombre), "{0} de {1}", dimension, clave);

                // Filtrando por cada valor sale lo suyo, y se ven sus registros.
                foreach (var valor in valores)
                {
                    var filtro = new { Dimension = dimension, Valores = new[] { T(valor, "clave") ?? "" } };
                    var registros = await CrearAsync(c, "/informes/analisis/registros", new { Datos = clave, Filas = new[] { dimension }, Medidas = new[] { medida }, Filtros = new[] { filtro } });
                    L(registros, "filas").Should().NotBeEmpty("{0} de {1}", dimension, clave);
                }
            }
        }
    }
}
