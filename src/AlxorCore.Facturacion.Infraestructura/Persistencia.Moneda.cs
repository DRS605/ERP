using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>Mapeo de la moneda de un documento de venta: igual en presupuestos, pedidos, albaranes y facturas.</summary>
internal static class MapeoMoneda
{
    public static void EnSuMoneda<TDocumento>(this EntityTypeBuilder<TDocumento> documento)
        where TDocumento : class, IDocumentoConMoneda
    {
        documento.Property<string>("Divisa").HasColumnName("divisa").HasMaxLength(3).HasDefaultValue(DivisasConocidas.Euro).IsRequired();
        documento.Property<decimal>("Cambio").HasColumnName("cambio").HasColumnType("numeric(24,14)").HasDefaultValue(1m).IsRequired();
        documento.Property<bool>("CambioPactado").HasColumnName("cambio_pactado").HasDefaultValue(false).IsRequired();
        documento.Ignore(d => d.Moneda);
    }
}
