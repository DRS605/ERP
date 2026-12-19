using System.Text.Json;
using System.Text.Json.Nodes;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Comun;

/// <summary>
/// Semántica de actualización de las fichas maestras (cliente, proveedor, artículo, familia…): el cuerpo
/// de un <c>PUT</c> solo cambia los campos que trae. Los campos que no vienen conservan su valor actual;
/// para vaciar uno hay que enviarlo explícitamente a <c>null</c>.
/// </summary>
/// <remarks>
/// Es la fusión de JSON Merge Patch (RFC 7396) a un nivel: se parte de la vista actual de la ficha
/// (su DTO de lectura), se sobrescriben con el cuerpo las propiedades presentes y el resultado se lee
/// como los datos de actualización del caso de uso. Así una pantalla, una importación o una integración
/// que no conoce un campo no lo borra al guardar. Requisito: el DTO de lectura expone, con el mismo
/// nombre, todos los campos que acepta la actualización (lo comprueban los tests de ida y vuelta).
/// </remarks>
public static class ActualizacionParcial
{
    /// <summary>Carga la vista actual con un caso de uso <c>Obtener…</c> y fusiona el cuerpo sobre ella.</summary>
    public static async Task<Resultado<TDatos>> FusionarAsync<TActual, TDatos>(Task<Resultado<TActual>> actual, JsonElement cambios, JsonSerializerOptions opciones)
    {
        ArgumentNullException.ThrowIfNull(actual);
        var leido = await actual.ConfigureAwait(false);
        return leido.EsFallo ? Resultado.Fallo<TDatos>(leido.Error) : Fusionar<TActual, TDatos>(leido.Valor, cambios, opciones);
    }

    /// <summary>Carga la vista actual con una consulta (null = no existe) y fusiona el cuerpo sobre ella.</summary>
    public static async Task<Resultado<TDatos>> FusionarAsync<TActual, TDatos>(Task<TActual?> actual, Error siNoExiste, JsonElement cambios, JsonSerializerOptions opciones)
        where TActual : class
    {
        ArgumentNullException.ThrowIfNull(actual);
        var leido = await actual.ConfigureAwait(false);
        return leido is null ? Resultado.Fallo<TDatos>(siNoExiste) : Fusionar<TActual, TDatos>(leido, cambios, opciones);
    }

    /// <summary>
    /// Fusiona el cuerpo recibido sobre la vista actual y lo devuelve como <typeparamref name="TDatos"/>.
    /// Falla con un error de validación si el cuerpo no es un objeto JSON o no encaja en los datos.
    /// </summary>
    public static Resultado<TDatos> Fusionar<TActual, TDatos>(TActual actual, JsonElement cambios, JsonSerializerOptions opciones)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        if (cambios.ValueKind != JsonValueKind.Object)
        {
            return Resultado.Fallo<TDatos>(Error.Validacion("peticion.cuerpo_invalido", "El cuerpo de la petición debe ser un objeto JSON."));
        }

        var fusion = JsonSerializer.SerializeToNode(actual, opciones) as JsonObject ?? new JsonObject();
        foreach (var propiedad in cambios.EnumerateObject())
        {
            // La vista actual se serializa en camelCase; el cliente puede enviar otra capitalización.
            var existente = fusion.Select(p => p.Key)
                .FirstOrDefault(clave => string.Equals(clave, propiedad.Name, StringComparison.OrdinalIgnoreCase));
            if (existente is not null)
            {
                fusion.Remove(existente);
            }

            fusion[propiedad.Name] = JsonNode.Parse(propiedad.Value.GetRawText());
        }

        try
        {
            var datos = fusion.Deserialize<TDatos>(opciones);
            return datos is null
                ? Resultado.Fallo<TDatos>(Error.Validacion("peticion.cuerpo_invalido", "El cuerpo de la petición está vacío."))
                : Resultado.Ok(datos);
        }
        catch (JsonException ex)
        {
            return Resultado.Fallo<TDatos>(Error.Validacion("peticion.json_invalido", $"Algún campo no tiene el formato esperado: {ex.Message}"));
        }
    }
}
