using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>Los registros de facturación de cada empresa, en el orden en que se encadenan.</summary>
internal sealed class ConfiguracionRegistroFacturacion : IEntityTypeConfiguration<RegistroFacturacion>
{
    public void Configure(EntityTypeBuilder<RegistroFacturacion> builder)
    {
        builder.ToTable("registro_facturacion");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(r => r.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(r => r.Orden).HasColumnName("orden").IsRequired();
        builder.Property(r => r.Clase).HasColumnName("clase").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(r => r.FacturaId).HasColumnName("factura_id").IsRequired();
        builder.Property(r => r.NifEmisor).HasColumnName("nif_emisor").HasMaxLength(20).IsRequired();
        builder.Property(r => r.NumeroFactura).HasColumnName("numero_factura").HasMaxLength(60).IsRequired();
        builder.Property(r => r.FechaFactura).HasColumnName("fecha_factura").IsRequired();
        builder.Property(r => r.TipoFactura).HasColumnName("tipo_factura").HasMaxLength(2);
        builder.Property(r => r.CuotaTotal).HasColumnName("cuota_total").HasColumnType("numeric(14,2)");
        builder.Property(r => r.ImporteTotal).HasColumnName("importe_total").HasColumnType("numeric(14,2)");
        builder.Property(r => r.NifAnterior).HasColumnName("nif_anterior").HasMaxLength(20);
        builder.Property(r => r.NumeroAnterior).HasColumnName("numero_anterior").HasMaxLength(60);
        builder.Property(r => r.FechaAnterior).HasColumnName("fecha_anterior");
        builder.Property(r => r.HuellaAnterior).HasColumnName("huella_anterior").HasMaxLength(128);
        builder.Property(r => r.GeneradoEn).HasColumnName("generado_en").IsRequired();
        builder.Property(r => r.Huso).HasColumnName("huso").IsRequired();
        builder.Property(r => r.Huella).HasColumnName("huella").HasMaxLength(128).IsRequired();
        builder.Property(r => r.Modalidad).HasColumnName("modalidad").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(r => r.Xml).HasColumnName("xml");
        builder.Ignore(r => r.Generacion);
        builder.Ignore(r => r.Factura);
        builder.Ignore(r => r.Anterior);
        builder.Ignore(r => r.HuellaCorrecta);
        builder.Ignore(r => r.EventosDominio);
        builder.HasIndex(r => new { r.EmpresaId, r.Orden }).IsUnique().HasDatabaseName("ux_registro_facturacion_empresa_orden");
        builder.HasIndex(r => new { r.EmpresaId, r.FacturaId }).HasDatabaseName("ix_registro_facturacion_empresa_factura");
    }
}

internal sealed class RepositorioRegistros(FacturacionDbContext contexto) : IRepositorioRegistros
{
    public async Task<UltimoRegistro?> UltimoAsync(Guid empresaId, CancellationToken ct = default)
    {
        // Dos emisiones simultáneas de la misma empresa leerían el mismo último y se encadenarían las dos con él. El turno dura hasta que se guarda el
        // nuevo: la otra espera y lee ya ese.
        await contexto.BloquearAsync(Turnos.De("verifactu", empresaId), ct).ConfigureAwait(false);
        return UltimoRegistro.De(await contexto.RegistrosFacturacion.AsNoTracking().Where(r => r.EmpresaId == empresaId)
            .OrderByDescending(r => r.Orden).FirstOrDefaultAsync(ct).ConfigureAwait(false));
    }

    public void Agregar(RegistroFacturacion registro) => contexto.RegistrosFacturacion.Add(registro);

    public Task<RegistroFacturacion?> DeFacturaAsync(Guid facturaId, ClaseRegistro clase, CancellationToken ct = default) =>
        contexto.RegistrosFacturacion.Where(r => r.FacturaId == facturaId && r.Clase == clase).OrderByDescending(r => r.Orden).FirstOrDefaultAsync(ct);
}
