using System.IO.Compression;
using System.Text;
using AlxorCore.Recepcion.Dominio;
using AlxorCore.Recepcion.Infraestructura;
using FluentAssertions;
using MimeKit;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Qué documentos se sacan de un correo del buzón de facturas.</summary>
public sealed class AdjuntosDeCorreoTests
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4 factura");

    [Fact]
    public void Se_recogen_los_adjuntos_los_del_cuerpo_y_los_de_los_correos_reenviados()
    {
        var reenviado = Correo(b => b.Attachments.Add("Factura 2.pdf", Pdf));
        var correo = Correo(b =>
        {
            b.Attachments.Add("Factura 1.pdf", Pdf, new ContentType("application", "octet-stream"));
            b.LinkedResources.Add("FACTURA.XML", Pdf);
            b.Attachments.Add("cita.ics", Pdf);
            b.Attachments.Add(new MessagePart("rfc822", reenviado));
        });

        Nombres(correo).Should().BeEquivalentTo("Factura 1.pdf", "FACTURA.XML", "Factura 2.pdf");
    }

    [Fact]
    public void De_un_zip_se_recogen_sus_facturas()
    {
        var zip = Zip(("facturas/F-1.xml", Pdf), ("facturas/F-1.pdf", Pdf), ("leeme.txt", Pdf), ("__MACOSX/facturas/._F-1.pdf", Pdf));

        var documentos = AdjuntosDeCorreo.De(Correo(b => b.Attachments.Add("diciembre.zip", zip)));

        documentos.Select(d => d.Nombre).Should().Equal("F-1.xml", "F-1.pdf");
        documentos.Should().OnlyContain(d => d.Contenido.SequenceEqual(Pdf));
    }

    [Fact]
    public void Lo_que_no_se_puede_leer_se_entrega_tal_cual_para_que_conste()
    {
        var demasiados = Zip([.. Enumerable.Range(1, AdjuntosDeCorreo.MaximoEnZip + 1).Select(n => ($"{n}.pdf", Pdf))]);
        // Seis documentos de diez megas de ceros caben en un ZIP de unos pocos kilobytes.
        var bomba = Zip([.. Enumerable.Range(1, 6).Select(n => ($"{n}.pdf", new byte[FacturaRecibida.TamanoMaximo]))]);
        bomba.Length.Should().BeLessThan(100_000);

        Nombres(Correo(b =>
        {
            b.Attachments.Add("sin facturas.zip", Zip(("leeme.txt", Pdf)));
            b.Attachments.Add("dañado.zip", Pdf);
            b.Attachments.Add("con contraseña.zip", ConContrasena(Zip(("F-1.pdf", Pdf))));
            b.Attachments.Add("demasiados.zip", demasiados);
            b.Attachments.Add("bomba.zip", bomba);
            b.Attachments.Add("Factura.docx", Pdf);
        })).Should().Equal("sin facturas.zip", "dañado.zip", "con contraseña.zip", "demasiados.zip", "bomba.zip", "Factura.docx");
    }

    private static MimeMessage Correo(Action<BodyBuilder> con)
    {
        var cuerpo = new BodyBuilder { TextBody = "Adjuntamos la factura.", HtmlBody = "<p>Adjuntamos la factura.</p>" };
        con(cuerpo);
        return new MimeMessage([new MailboxAddress("Proveedor", "facturas@proveedor.example")], [new MailboxAddress("Compras", "compras@empresa.example")], "Factura", cuerpo.ToMessageBody());
    }

    private static List<string> Nombres(MimeMessage correo) => AdjuntosDeCorreo.De(correo).ConvertAll(d => d.Nombre);

    private static byte[] Zip(params (string Ruta, byte[] Contenido)[] ficheros)
    {
        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (ruta, contenido) in ficheros)
            {
                using var entrada = zip.CreateEntry(ruta).Open();
                entrada.Write(contenido);
            }
        }

        return memoria.ToArray();
    }

    /// <summary>La marca de cifrado de la primera entrada: en su cabecera y en el índice del final.</summary>
    private static byte[] ConContrasena(byte[] zip)
    {
        zip[6] |= 1;
        zip[zip.AsSpan().LastIndexOf("PK\u0001\u0002"u8) + 8] |= 1;
        return zip;
    }
}
