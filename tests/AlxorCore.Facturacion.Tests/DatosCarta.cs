using AlxorCore.Facturacion.Dominio;

namespace AlxorCore.Facturacion.Tests;

/// <summary>Los datos de una carta de porte con un solo envío, que es la de casi siempre.</summary>
internal static class DatosCarta
{
    public static DatosCartaPorte DeUnEnvio(DateOnly fecha, string? destinatario, string? nif, string? domicilio, string? origen, string? destino, IReadOnlyList<DatosLineaCartaPorte> lineas) =>
        new(fecha, origen, [new(destinatario, destino, lineas) { DestinatarioNif = nif, DestinatarioDomicilio = domicilio }]);

    /// <summary>La misma carta con su (primer) envío cambiado.</summary>
    public static DatosCartaPorte Con(this DatosCartaPorte datos, Func<DatosEnvioCarta, DatosEnvioCarta> cambio) => datos with { Envios = [cambio(datos.Envios[0]), .. datos.Envios.Skip(1)] };

    public static DatosCartaPorte ConLineas(this DatosCartaPorte datos, params DatosLineaCartaPorte[] lineas) => datos.Con(e => e with { Lineas = lineas });
}
