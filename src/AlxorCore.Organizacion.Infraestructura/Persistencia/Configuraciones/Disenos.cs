using AlxorCore.Organizacion.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Configuraciones;

internal sealed class ConfiguracionDisenoImpreso : IEntityTypeConfiguration<DisenoImpreso>
{
    public void Configure(EntityTypeBuilder<DisenoImpreso> builder)
    {
        builder.ToTable("diseno_impreso");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).HasColumnName("id");
        builder.Property(d => d.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(d => d.Documento).HasColumnName("documento").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(d => d.Nombre).HasColumnName("nombre").HasMaxLength(DisenoImpreso.LongitudMaximaNombre).IsRequired();
        builder.Property(d => d.Contenido).HasColumnName("contenido").IsRequired();
        builder.Property(d => d.Correcto).HasColumnName("correcto").IsRequired();
        builder.Property(d => d.Version).HasColumnName("version").IsRequired();
        builder.Property(d => d.CambiadoPor).HasColumnName("cambiado_por").HasMaxLength(200);
        builder.Property(d => d.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(d => d.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.HasIndex(d => new { d.EmpresaId, d.Documento, d.Nombre }).IsUnique().HasDatabaseName("ux_diseno_impreso_nombre");
        builder.Ignore(d => d.EventosDominio);
    }
}

internal sealed class ConfiguracionVersionDiseno : IEntityTypeConfiguration<VersionDiseno>
{
    public void Configure(EntityTypeBuilder<VersionDiseno> builder)
    {
        builder.ToTable("version_diseno_impreso");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).HasColumnName("id");
        builder.Property(v => v.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(v => v.DisenoId).HasColumnName("diseno_id").IsRequired();
        builder.Property(v => v.Numero).HasColumnName("numero").IsRequired();
        builder.Property(v => v.Contenido).HasColumnName("contenido").IsRequired();
        builder.Property(v => v.Nota).HasColumnName("nota").HasMaxLength(DisenoImpreso.LongitudMaximaNota);
        builder.Property(v => v.GuardadoPor).HasColumnName("guardado_por").HasMaxLength(200);
        builder.Property(v => v.GuardadoEn).HasColumnName("guardado_en").IsRequired();
        builder.HasOne<DisenoImpreso>().WithMany().HasForeignKey(v => v.DisenoId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(v => new { v.DisenoId, v.Numero }).IsUnique().HasDatabaseName("ux_version_diseno_impreso_numero");
        builder.Ignore(v => v.EventosDominio);
    }
}

internal sealed class ConfiguracionAsignacionDiseno : IEntityTypeConfiguration<AsignacionDiseno>
{
    public void Configure(EntityTypeBuilder<AsignacionDiseno> builder)
    {
        builder.ToTable("asignacion_diseno");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasColumnName("id");
        builder.Property(a => a.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(a => a.Documento).HasColumnName("documento").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(a => a.Ambito).HasColumnName("ambito").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(a => a.SerieId).HasColumnName("serie_id");
        builder.Property(a => a.ClienteId).HasColumnName("cliente_id");
        builder.Property(a => a.ProveedorId).HasColumnName("proveedor_id");
        builder.Property(a => a.DisenoId).HasColumnName("diseno_id");
        builder.Property(a => a.CreadoEn).HasColumnName("creado_en").IsRequired();

        // Un diseño asignado no se borra; si se borra una serie, se va con ella su asignación.
        builder.HasOne<DisenoImpreso>().WithMany().HasForeignKey(a => a.DisenoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SerieNumeracion>().WithMany().HasForeignKey(a => a.SerieId).OnDelete(DeleteBehavior.Cascade);

        // PostgreSQL no compara los nulos de un índice único: uno por ámbito.
        builder.HasIndex(a => new { a.EmpresaId, a.Documento }).IsUnique().HasFilter("ambito = 'Empresa'").HasDatabaseName("ux_asignacion_diseno_empresa");
        builder.HasIndex(a => new { a.EmpresaId, a.Documento, a.SerieId }).IsUnique().HasFilter("serie_id IS NOT NULL").HasDatabaseName("ux_asignacion_diseno_serie");
        builder.HasIndex(a => new { a.EmpresaId, a.Documento, a.ClienteId }).IsUnique().HasFilter("cliente_id IS NOT NULL").HasDatabaseName("ux_asignacion_diseno_cliente");
        builder.HasIndex(a => new { a.EmpresaId, a.Documento, a.ProveedorId }).IsUnique().HasFilter("proveedor_id IS NOT NULL").HasDatabaseName("ux_asignacion_diseno_proveedor");
        builder.Ignore(a => a.EventosDominio);
    }
}

internal sealed class ConfiguracionImagenImpreso : IEntityTypeConfiguration<ImagenImpreso>
{
    public void Configure(EntityTypeBuilder<ImagenImpreso> builder)
    {
        builder.ToTable("imagen_impreso");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).HasColumnName("id");
        builder.Property(i => i.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(i => i.Nombre).HasColumnName("nombre").HasMaxLength(ImagenImpreso.LongitudMaximaNombre).IsRequired();
        builder.Property(i => i.Tipo).HasColumnName("tipo").HasMaxLength(20).IsRequired();
        builder.Property(i => i.Contenido).HasColumnName("contenido").IsRequired();
        builder.Property(i => i.Tamano).HasColumnName("tamano").IsRequired();
        builder.Property(i => i.Ancho).HasColumnName("ancho").IsRequired();
        builder.Property(i => i.Alto).HasColumnName("alto").IsRequired();
        builder.Property(i => i.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.HasIndex(i => i.EmpresaId).HasDatabaseName("ix_imagen_impreso_empresa");
        builder.Ignore(i => i.EventosDominio);
    }
}
