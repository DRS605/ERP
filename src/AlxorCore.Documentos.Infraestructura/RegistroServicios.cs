using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Documentos.Infraestructura.Impresos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>Composición del módulo Documentos (PDF y correo). No tiene persistencia propia.</summary>
public static class RegistroServicios
{
    public static IServiceCollection AgregarModuloDocumentos(this IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        // Licencia Community de QuestPDF (gratuita para facturación de pequeño volumen).
        QuestPDF.Settings.License = LicenseType.Community;

        servicios.AddScoped<ImpresorDeDocumentos>();
        servicios.AddScoped<IMotorImpresos, MotorImpresos>();
        servicios.AddScoped<SelectorDeDisenos>();
        servicios.AddScoped<GestionDisenos>();
        servicios.AddScoped<VistaPreviaDeDisenos>();
        servicios.AddScoped<IGeneradorPdfFactura, GeneradorPdfFacturaQuestPdf>();
        servicios.AddScoped<IGeneradorPdfPresupuesto, GeneradorPdfPresupuestoQuestPdf>();
        servicios.AddScoped<IGeneradorPdfCartaPorte, GeneradorPdfCartaPorteQuestPdf>();
        servicios.AddScoped<AlxorCore.Facturacion.Aplicacion.IGeneradorDeca, GeneradorPdfCartaPorteQuestPdf>();
        servicios.AddScoped<IGeneradorPdfDocumentoCompra, GeneradorPdfDocumentoCompraQuestPdf>();
        servicios.AddScoped<IGeneradorPdfMandato, GeneradorPdfMandatoQuestPdf>();
        servicios.AddScoped<IGeneradorPdfLiquidacionComisiones, GeneradorPdfLiquidacionComisionesQuestPdf>();
        servicios.AddScoped<IGeneradorPdfPedidoVenta, GeneradorPdfPedidoVentaQuestPdf>();
        servicios.AddScoped<IGeneradorPdfAlbaranVenta, GeneradorPdfAlbaranVentaQuestPdf>();
        servicios.AddScoped<IGeneradorPdfDevolucionVenta, GeneradorPdfDevolucionVentaQuestPdf>();
        servicios.AddScoped<IGeneradorPdfPedidoCompra, GeneradorPdfPedidoCompraQuestPdf>();
        servicios.AddScoped<IGeneradorPdfAlbaranCompra, GeneradorPdfAlbaranCompraQuestPdf>();
        servicios.AddScoped<IGeneradorPdfDevolucionCompra, GeneradorPdfDevolucionCompraQuestPdf>();
        servicios.AddScoped<IGeneradorPdfPeticionOferta, GeneradorPdfPeticionOfertaQuestPdf>();
        servicios.AddScoped<IGeneradorPdfReclamacion, GeneradorPdfReclamacionQuestPdf>();
        servicios.AddScoped<IGeneradorPdfInforme, GeneradorPdfInformeQuestPdf>();
        servicios.AddScoped<IGeneradorParte, GeneradorParteQuestPdf>();
        servicios.AddScoped<IGeneradorPdfFicha, GeneradorPdfFichaQuestPdf>();
        servicios.AddScoped<IGeneradorPdfEtiquetas, GeneradorPdfEtiquetasQuestPdf>();

        // Correo real por SMTP si está configurado (sección «Correo»); si no, el stub que registra en el log.
        servicios.AddScoped<IServicioCorreo>(sp =>
        {
            var config = sp.GetRequiredService<IConfiguration>();
            return ServicioCorreoSmtp.EstaConfigurado(config)
                ? new ServicioCorreoSmtp(config, sp.GetRequiredService<ILogger<ServicioCorreoSmtp>>())
                : new ServicioCorreoStub(sp.GetRequiredService<ILogger<ServicioCorreoStub>>());
        });

        servicios.AddScoped<CompositorCorreo>();
        servicios.AddScoped<GenerarPdfCartaPorte>();
        servicios.AddScoped<ImprimirParte>();
        servicios.AddScoped<EnviarDecaPorEmail>();
        servicios.AddScoped<GenerarPdfMandato>();
        servicios.AddScoped<GenerarPdfLiquidacionComisiones>();
        servicios.AddScoped<GenerarPdfFactura>();
        servicios.AddScoped<DestinatariosDocumento>();
        servicios.AddScoped<EnviarFacturaPorEmail>();
        servicios.AddScoped<GenerarPdfPresupuesto>();
        servicios.AddScoped<EnviarPresupuestoPorEmail>();
        servicios.AddScoped<GenerarPdfPedidoVenta>();
        servicios.AddScoped<EnviarPedidoVentaPorEmail>();
        servicios.AddScoped<GenerarPdfAlbaranVenta>();
        servicios.AddScoped<EnviarAlbaranVentaPorEmail>();
        servicios.AddScoped<GenerarPdfDevolucionVenta>();
        servicios.AddScoped<EnviarDevolucionVentaPorEmail>();
        servicios.AddScoped<GenerarPdfPedidoCompra>();
        servicios.AddScoped<GenerarPdfAlbaranCompra>();
        servicios.AddScoped<GenerarPdfDevolucionCompra>();
        servicios.AddScoped<EnviarDevolucionCompraPorEmail>();
        servicios.AddScoped<GenerarPdfPeticionOferta>();
        servicios.AddScoped<EnviarPeticionOfertaPorEmail>();
        servicios.AddScoped<EnviarPedidoCompraPorEmail>();
        servicios.AddScoped<ReclamarPedidoCompraPorEmail>();
        servicios.AddScoped<GenerarPdfReclamacion>();
        servicios.AddScoped<EnviarReclamacionPorEmail>();
        servicios.AddScoped<GenerarPdfInforme>();
        servicios.AddScoped<GenerarPdfFicha>();
        servicios.AddScoped<GenerarPdfEtiquetas>();
        servicios.AddScoped<IGeneradorPdfCatalogo, GeneradorPdfCatalogoQuestPdf>();
        servicios.AddScoped<GenerarPdfCatalogo>();
        servicios.AddScoped<EnviarInformePorEmail>();

        return servicios;
    }
}
