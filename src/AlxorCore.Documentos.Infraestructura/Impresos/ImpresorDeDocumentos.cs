using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Drawing.Exceptions;
using QuestPDF.Fluent;

namespace AlxorCore.Documentos.Infraestructura.Impresos;

/// <summary>Imprime los documentos de venta y de compra, cada uno con su diseño o, si no tiene, con el estándar.</summary>
internal sealed class ImpresorDeDocumentos(IReloj reloj, IAvisosPeticion avisos)
{
    /// <summary>Un solo PDF con esos documentos, uno detrás de otro. Cada uno numera sus propias páginas.</summary>
    public byte[] Pdf(IReadOnlyList<(DocumentoVisto Documento, AjusteImpreso? Ajuste)> documentos)
    {
        try
        {
            return Unir(documentos.Select(d => Dibujar(d.Documento, d.Ajuste)).ToList());
        }
        catch (DocumentLayoutException)
        {
            return Unir(documentos.Select(d => QueQuepa(d.Documento, d.Ajuste)).ToList());
        }
    }

    public Document Dibujar(DocumentoVisto documento, AjusteImpreso? ajuste, MarcasDeZona? marcas = null, bool sinJuntar = false) => new DibujanteDeImpreso(
        ajuste?.Diseno ?? DisenosEstandar.De(documento.Tipo), documento, ajuste?.Imagenes ?? new Dictionary<Guid, byte[]>(), ajuste?.Apoyo.CamposPropios ?? [], reloj.Hoy, marcas, sinJuntar).Documento();

    private static byte[] Unir(List<Document> documentos) => documentos is [var solo] ? solo.GeneratePdf() : Document.Merge(documentos).UseOriginalPageNumbers().GeneratePdf();

    /// <summary>Un documento no puede quedarse sin imprimir porque su diseño no quepa en la página: se parte lo que iba junto y, si aun así no cabe, sale con el estándar.</summary>
    private Document QueQuepa(DocumentoVisto documento, AjusteImpreso? ajuste)
    {
        foreach (var (suyo, sinJuntar) in new[] { (ajuste, false), (ajuste, true), (null, false) })
        {
            var dibujado = Dibujar(documento, suyo, sinJuntar: sinJuntar);
            if (!Cabe(dibujado))
            {
                continue;
            }

            if (ajuste is not null && suyo is null)
            {
                avisos.Avisar($"{documento.Titulo.Documento} {documento.Titulo.Numero}: impreso con el diseño estándar. El contenido no cabe en la página con el diseño «{ajuste.Nombre}».");
            }

            return dibujado;
        }

        return Dibujar(documento, null, sinJuntar: true);
    }

    private static bool Cabe(Document documento)
    {
        try
        {
            documento.GeneratePdf();
            return true;
        }
        catch (DocumentLayoutException)
        {
            return false;
        }
    }
}

/// <summary>Los presupuestos, con sus precios, sus impuestos y hasta cuándo valen.</summary>
internal sealed class GeneradorPdfPresupuestoQuestPdf(ImpresorDeDocumentos impresor) : IGeneradorPdfPresupuesto
{
    public byte[] Generar(IReadOnlyList<PresupuestoImpreso> presupuestos, EmpresaDto emisor) => impresor.Pdf(presupuestos.Select(p => (VistasDeDocumentos.De(p, emisor), p.Ajuste)).ToList());
}

/// <summary>Los pedidos de venta: la confirmación que recibe el cliente.</summary>
internal sealed class GeneradorPdfPedidoVentaQuestPdf(ImpresorDeDocumentos impresor) : IGeneradorPdfPedidoVenta
{
    public byte[] Generar(IReadOnlyList<PedidoImpreso> pedidos, EmpresaDto emisor) => impresor.Pdf(pedidos.Select(p => (VistasDeDocumentos.De(p, emisor), p.Ajuste)).ToList());
}

/// <summary>Los albaranes: lo entregado con sus lotes y el transporte. Sin importes o, si se piden valorados, con los precios y los totales con IVA.</summary>
internal sealed class GeneradorPdfAlbaranVentaQuestPdf(ImpresorDeDocumentos impresor) : IGeneradorPdfAlbaranVenta
{
    public byte[] Generar(IReadOnlyList<AlbaranImpreso> albaranes, EmpresaDto emisor) => impresor.Pdf(albaranes.Select(a => (VistasDeDocumentos.De(a, emisor), a.Ajuste)).ToList());
}

/// <summary>Los pedidos de compra: lo que se le pide al proveedor, con sus referencias y dónde y cuándo se entrega.</summary>
internal sealed class GeneradorPdfPedidoCompraQuestPdf(ImpresorDeDocumentos impresor) : IGeneradorPdfPedidoCompra
{
    public byte[] Generar(IReadOnlyList<PedidoCompraImpreso> pedidos, EmpresaDto emisor) => impresor.Pdf(pedidos.Select(p => (VistasDeDocumentos.De(p, emisor), p.Ajuste)).ToList());
}

/// <summary>Los albaranes de compra: lo recibido del proveedor con sus lotes, el transporte y, si se piden valorados, los precios y los totales con IVA.</summary>
internal sealed class GeneradorPdfAlbaranCompraQuestPdf(ImpresorDeDocumentos impresor) : IGeneradorPdfAlbaranCompra
{
    public byte[] Generar(IReadOnlyList<AlbaranCompraImpreso> albaranes, EmpresaDto emisor) => impresor.Pdf(albaranes.Select(a => (VistasDeDocumentos.De(a, emisor), a.Ajuste)).ToList());
}

/// <summary>Las devoluciones a proveedor: la mercancía que sale con sus lotes, el motivo, la compensación que se pide y, si se piden valoradas, los importes sin IVA.</summary>
internal sealed class GeneradorPdfDevolucionCompraQuestPdf(ImpresorDeDocumentos impresor) : IGeneradorPdfDevolucionCompra
{
    public byte[] Generar(IReadOnlyList<DevolucionCompraImpresa> devoluciones, EmpresaDto emisor) => impresor.Pdf(devoluciones.Select(d => (VistasDeDocumentos.De(d, emisor), d.Ajuste)).ToList());
}

/// <summary>Las peticiones de oferta: lo que se quiere comprar, con las especificaciones, dónde y para cuándo, y sitio para los precios y las condiciones del proveedor.</summary>
internal sealed class GeneradorPdfPeticionOfertaQuestPdf(ImpresorDeDocumentos impresor) : IGeneradorPdfPeticionOferta
{
    public byte[] Generar(IReadOnlyList<PeticionOfertaImpresa> peticiones, EmpresaDto emisor) => impresor.Pdf(peticiones.Select(p => (VistasDeDocumentos.De(p, emisor), p.Ajuste)).ToList());
}

/// <summary>El justificante de una devolución: lo que vuelve y por qué. No lleva importes.</summary>
internal sealed class GeneradorPdfDevolucionVentaQuestPdf(ImpresorDeDocumentos impresor) : IGeneradorPdfDevolucionVenta
{
    public byte[] Generar(DevolucionImpresa devolucion, EmpresaDto emisor) => impresor.Pdf([(VistasDeDocumentos.De(devolucion, emisor), devolucion.Ajuste)]);
}
