using System.Net.Http.Json;
using AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones;
using FluentAssertions;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// B0-7 (corrección): la interfaz clásica guardaba todo artículo nuevo como «Servicio», y el tipo decide
/// ahora si la línea lleva recargo de equivalencia. La migración <c>ArticulosFisicosComoBien</c>
/// reclasifica como «Bien» los que delatan mercancía física y deja los servicios de verdad.
/// </summary>
public sealed class ArticulosFisicosComoBienTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ArticulosFisicosComoBienTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ProductoResp(Guid Id, string Nombre, string Tipo);

    [Fact]
    public async Task Reclasifica_como_bien_los_articulos_fisicos_guardados_como_servicio()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        async Task<Guid> Crear(object datos) =>
            (await (await c.PostAsJsonAsync("/productos", datos)).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var conStock = await Crear(new { Nombre = "Saco de abono", PrecioUnitario = 20m, Tipo = "Servicio", CodigoIva = "IVA10", ControlarStock = true });
        var conPeso = await Crear(new { Nombre = "Caja de naranjas", PrecioUnitario = 12m, Tipo = "Servicio", CodigoIva = "IVA4", PesoNeto = 10m });
        var conLote = await Crear(new { Nombre = "Fitosanitario", PrecioUnitario = 40m, Tipo = "Servicio", CodigoIva = "IVA21", Seguimiento = "Lote" });
        var servicio = await Crear(new { Nombre = "Asesoría técnica", PrecioUnitario = 60m, Tipo = "Servicio", CodigoIva = "IVA21" });

        var sql = string.Concat(new ArticulosFisicosComoBien().UpOperations.OfType<SqlOperation>().Select(o => o.Sql));
        sql.Should().Contain("UPDATE catalogo.producto");
        // Esta migración corre antes que UnidadesYCodigosBarras, que retira la columna del código de barras
        // (hoy es una lista aparte). Sobre el esquema actual se prueba el resto del criterio.
        sql = sql.Replace("p.codigo_barras", "NULL::text", StringComparison.Ordinal);
        await using (var conexion = new NpgsqlConnection(FabricaApiPruebas.Conexion))
        {
            await conexion.OpenAsync();
            await using var comando = new NpgsqlCommand(sql, conexion);
            await comando.ExecuteNonQueryAsync();
        }

        var lista = (await c.GetFromJsonAsync<List<ProductoResp>>("/productos"))!.ToDictionary(p => p.Id, p => p.Tipo);
        lista[conStock].Should().Be("Bien");
        lista[conPeso].Should().Be("Bien");
        lista[conLote].Should().Be("Bien");
        lista[servicio].Should().Be("Servicio");
    }
}
