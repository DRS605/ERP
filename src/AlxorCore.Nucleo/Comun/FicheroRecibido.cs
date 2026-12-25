using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Comun;

/// <summary>Un fichero que llega en Base64 para adjuntarlo a un documento. Su tipo se reconoce por el contenido, no por el nombre ni por lo que diga quien lo envía.</summary>
/// <param name="Tipo"><c>image/jpeg</c>, <c>image/png</c>, <c>image/webp</c>, <c>application/pdf</c> o <c>application/xml</c>.</param>
public sealed record FicheroRecibido(string Tipo, byte[] Contenido)
{
    private const string Xml = "application/xml";

    /// <param name="base64">El contenido, con o sin el prefijo <c>data:</c>.</param>
    /// <param name="modulo">Con lo que empiezan los códigos de error: «reclamacion», «gasto»…</param>
    /// <param name="maximo">Los bytes que puede ocupar.</param>
    /// <param name="conXml">Admite también facturas electrónicas.</param>
    public static Resultado<FicheroRecibido> Leer(string? base64, string modulo, int maximo, bool conXml = false)
    {
        if (string.IsNullOrWhiteSpace(base64))
        {
            return NoVale("adjunto_vacio", "El fichero está vacío.");
        }

        var limpio = base64.AsSpan().Trim();
        if (limpio.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && limpio.IndexOf(',') is > 0 and var coma)
        {
            limpio = limpio[(coma + 1)..];
        }

        var grande = $"El fichero ocupa más de {maximo / 1024 / 1024} MB: redúcelo antes de subirlo.";
        if (limpio.Length > (maximo / 3 * 4) + 8)
        {
            return NoVale("adjunto_grande", grande);
        }

        var buffer = new byte[(limpio.Length * 3 / 4) + 3];
        if (!Convert.TryFromBase64Chars(limpio, buffer, out var escritos) || escritos == 0)
        {
            return NoVale("adjunto_invalido", "El fichero no se ha recibido correctamente: vuelve a subirlo.");
        }

        var tipo = TipoDe(buffer.AsSpan(0, escritos));
        return escritos > maximo ? NoVale("adjunto_grande", grande)
            : tipo is null || (tipo == Xml && !conXml) ? NoVale("adjunto_formato", $"Solo se pueden adjuntar fotos (JPEG, PNG o WebP){(conXml ? ", documentos PDF y facturas electrónicas en XML" : " y documentos PDF")}.")
            : Resultado.Ok(new FicheroRecibido(tipo, buffer[..escritos]));

        Resultado<FicheroRecibido> NoVale(string codigo, string mensaje) => Resultado.Fallo<FicheroRecibido>(Error.Validacion($"{modulo}.{codigo}", mensaje));
    }

    /// <summary>De qué tipo es un fichero, por su contenido. Null si no es de los admitidos.</summary>
    public static string? TipoDe(ReadOnlySpan<byte> contenido)
    {
        if (contenido.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return "image/jpeg";
        }

        if (contenido.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]))
        {
            return "image/png";
        }

        if (contenido.StartsWith("RIFF"u8) && contenido.Length > 12 && contenido[8..].StartsWith("WEBP"u8))
        {
            return "image/webp";
        }

        if (contenido.StartsWith("%PDF-"u8))
        {
            return "application/pdf";
        }

        var texto = contenido.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? contenido[3..] : contenido;
        return texto.TrimStart(" \r\n\t"u8).StartsWith("<?xml"u8) ? Xml : null;
    }

    /// <summary>El nombre con el que se guarda, sin carpetas y con su extensión aunque haya que recortarlo.</summary>
    public static string Nombre(string? nombre, int maximo)
    {
        var limpio = nombre?.Split('/', '\\')[^1].Trim();
        return string.IsNullOrEmpty(limpio) ? "Sin nombre" : limpio.Length > maximo ? limpio[^maximo..] : limpio;
    }
}
