using System.IO.Compression;
using AlxorCore.Recepcion.Aplicacion;
using AlxorCore.Recepcion.Dominio;
using MimeKit;
using MimeKit.Tnef;

namespace AlxorCore.Recepcion.Infraestructura;

/// <summary>Los documentos de un correo: adjuntos, dentro del cuerpo, en los correos que lleva reenviados, comprimidos en un ZIP o en el «winmail.dat» de Outlook.</summary>
internal static class AdjuntosDeCorreo
{
    /// <summary>Un correo reenviado dentro de otro, y este en otro.</summary>
    private const int ProfundidadReenvios = 3;

    /// <summary>De un ZIP, como mucho, estos documentos y este tamaño ya descomprimidos.</summary>
    internal const int MaximoEnZip = 100;
    private const long TamanoMaximoDescomprimido = 50L * 1024 * 1024;

    private static readonly string[] Documentos = [".pdf", ".xml", ".xsig"];

    /// <summary>Lo que puede ser una factura y no se sabe leer: se entrega tal cual, para que conste que no se ha recogido.</summary>
    private static readonly string[] SinLeer = [".rar", ".7z", ".doc", ".docx", ".odt", ".rtf", ".xls", ".xlsx", ".ods", ".tif", ".tiff", ".heic"];

    public static List<FicheroEntrante> De(MimeMessage mensaje) => De(mensaje, 0);

    private static List<FicheroEntrante> De(MimeMessage mensaje, int nivel) => mensaje.BodyParts.Concat(mensaje.Attachments).Distinct().SelectMany(p => De(p, nivel)).ToList();

    private static List<FicheroEntrante> De(MimeEntity parte, int nivel)
    {
        switch (parte)
        {
            case MessagePart { Message: { } reenviado }:
                return nivel < ProfundidadReenvios ? De(reenviado, nivel + 1) : [];
            case TnefPart outlook:
                return nivel < ProfundidadReenvios ? outlook.ExtractAttachments().SelectMany(a => De(a, nivel + 1)).ToList() : [];
            case MimePart { Content: not null } fichero:
                var nombre = string.IsNullOrWhiteSpace(fichero.FileName) ? "documento" : fichero.FileName;
                if (EsZip(fichero))
                {
                    return DelZip(new FicheroEntrante(nombre, Leer(fichero)));
                }

                return EsDocumento(fichero) || Tiene(fichero.FileName, SinLeer) ? [new FicheroEntrante(nombre, Leer(fichero))] : [];
            default:
                return [];
        }
    }

    /// <summary>Los documentos de un ZIP. Si no los tiene, tiene contraseña, está dañado o descomprimido ocupa demasiado, el propio ZIP.</summary>
    private static List<FicheroEntrante> DelZip(FicheroEntrante zip)
    {
        if (zip.Contenido.Length > FacturaRecibida.TamanoMaximo)
        {
            return [zip];
        }

        try
        {
            using var comprimido = new ZipArchive(new MemoryStream(zip.Contenido), ZipArchiveMode.Read);
            var entradas = comprimido.Entries.Where(e => Tiene(e.Name, Documentos) && !e.FullName.StartsWith("__MACOSX/", StringComparison.Ordinal)).ToList();
            if (entradas.Count is 0 or > MaximoEnZip || entradas.Exists(e => e.IsEncrypted))
            {
                return [zip];
            }

            var (documentos, total) = (new List<FicheroEntrante>(), 0L);
            foreach (var entrada in entradas)
            {
                using var abierta = entrada.Open();
                var contenido = Leer(abierta);
                // El tamaño que declara el ZIP puede no ser el suyo: cuenta lo que se ha leído.
                if ((total += contenido.Length) > TamanoMaximoDescomprimido)
                {
                    return [zip];
                }

                documentos.Add(new FicheroEntrante(entrada.Name, contenido));
            }

            return documentos;
        }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or IOException)
        {
            return [zip];
        }
    }

    private static bool EsZip(MimePart p) =>
        Tiene(p.FileName, [".zip"]) || p.ContentType.IsMimeType("application", "zip") || p.ContentType.IsMimeType("application", "x-zip-compressed");

    /// <summary>Hay quien envía los PDF y los XML como «octet-stream», o dentro del cuerpo en lugar de adjuntos.</summary>
    private static bool EsDocumento(MimePart p) =>
        p.ContentType.IsMimeType("application", "pdf") || p.ContentType.IsMimeType("application", "xml") || p.ContentType.IsMimeType("text", "xml")
        || Tiene(p.FileName, Documentos) || (p.IsAttachment && p.ContentType.IsMimeType("image", "*"));

    private static bool Tiene(string? nombre, string[] extensiones) =>
        Path.GetExtension(nombre ?? string.Empty) is { Length: > 0 } suya && Array.Exists(extensiones, e => e.Equals(suya, StringComparison.OrdinalIgnoreCase));

    private static byte[] Leer(MimePart fichero)
    {
        using var abierto = fichero.Content!.Open();
        return Leer(abierto);
    }

    /// <summary>Lo que pasa del máximo no hace falta leerlo entero para saber que no cabe.</summary>
    private static byte[] Leer(Stream de)
    {
        const int Maximo = FacturaRecibida.TamanoMaximo + 1;
        using var memoria = new MemoryStream();
        var buffer = new byte[81920];
        int leidos;
        while (memoria.Length < Maximo && (leidos = de.Read(buffer, 0, Math.Min(buffer.Length, Maximo - (int)memoria.Length))) > 0)
        {
            memoria.Write(buffer, 0, leidos);
        }

        return memoria.ToArray();
    }
}
