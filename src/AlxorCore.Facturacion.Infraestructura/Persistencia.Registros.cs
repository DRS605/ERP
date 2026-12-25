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
        builder.Property(r => r.CorrigeId).HasColumnName("corrige_id");
        builder.Property(r => r.SinConstar).HasColumnName("sin_constar").HasDefaultValue(false).IsRequired();
        builder.Property(r => r.Entorno).HasColumnName("entorno").HasMaxLength(20).HasConversion<string>();
        // Sin valor por defecto en el modelo: EF tomaría el primero del enumerado por «sin indicar».
        builder.Property(r => r.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(r => r.EnvioId).HasColumnName("envio_id");
        builder.Property(r => r.Intentos).HasColumnName("intentos").HasDefaultValue(0).IsRequired();
        builder.Property(r => r.ContestadoEn).HasColumnName("contestado_en");
        builder.Property(r => r.CodigoError).HasColumnName("codigo_error");
        builder.Property(r => r.DescripcionError).HasColumnName("descripcion_error").HasMaxLength(EnvioVerifactu.LongitudMaximaMensaje);
        builder.Property(r => r.RevisadoEn).HasColumnName("revisado_en");
        builder.Property(r => r.RevisadoPor).HasColumnName("revisado_por").HasMaxLength(200);
        builder.Ignore(r => r.Referencia);
        builder.Ignore(r => r.Consta);
        builder.Ignore(r => r.SinRespuesta);
        builder.Ignore(r => r.RequiereAtencion);
        builder.Ignore(r => r.Generacion);
        builder.Ignore(r => r.Factura);
        builder.Ignore(r => r.Anterior);
        builder.Ignore(r => r.HuellaCorrecta);
        builder.Ignore(r => r.EventosDominio);
        builder.HasIndex(r => new { r.EmpresaId, r.Orden }).IsUnique().HasDatabaseName("ux_registro_facturacion_empresa_orden");
        builder.HasIndex(r => new { r.EmpresaId, r.FacturaId }).HasDatabaseName("ix_registro_facturacion_empresa_factura");
        builder.HasIndex(r => r.EnvioId).HasDatabaseName("ix_registro_facturacion_envio").HasFilter("envio_id IS NOT NULL");
        // La cola: unos pocos de entre todos.
        builder.HasIndex(r => new { r.EmpresaId, r.Orden, r.Estado }).HasDatabaseName("ix_registro_facturacion_cola").HasFilter("estado IN ('Pendiente', 'EnCurso')");
        builder.HasIndex(r => new { r.EmpresaId, r.Estado }).HasDatabaseName("ix_registro_facturacion_estado").HasFilter("estado IN ('Rechazado', 'AceptadoConErrores')");
    }
}

internal sealed class ConfiguracionEnvioVerifactu : IEntityTypeConfiguration<EnvioVerifactu>
{
    public void Configure(EntityTypeBuilder<EnvioVerifactu> builder)
    {
        builder.ToTable("envio_verifactu");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(e => e.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(e => e.Entorno).HasColumnName("entorno").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(e => e.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(e => e.IniciadoEn).HasColumnName("iniciado_en").IsRequired();
        builder.Property(e => e.TerminadoEn).HasColumnName("terminado_en");
        builder.Property(e => e.Registros).HasColumnName("registros").IsRequired();
        builder.Property(e => e.PrimerOrden).HasColumnName("primer_orden").IsRequired();
        builder.Property(e => e.UltimoOrden).HasColumnName("ultimo_orden").IsRequired();
        builder.Property(e => e.Incidencia).HasColumnName("incidencia").IsRequired();
        builder.Property(e => e.Aceptados).HasColumnName("aceptados").IsRequired();
        builder.Property(e => e.ConErrores).HasColumnName("con_errores").IsRequired();
        builder.Property(e => e.Rechazados).HasColumnName("rechazados").IsRequired();
        builder.Property(e => e.Csv).HasColumnName("csv").HasMaxLength(60);
        builder.Property(e => e.PresentadoEn).HasColumnName("presentado_en");
        builder.Property(e => e.Codigo).HasColumnName("codigo");
        builder.Property(e => e.Mensaje).HasColumnName("mensaje").HasMaxLength(EnvioVerifactu.LongitudMaximaMensaje);
        builder.Property(e => e.Respuesta).HasColumnName("respuesta");
        builder.Ignore(e => e.EventosDominio);
        builder.HasIndex(e => new { e.EmpresaId, e.IniciadoEn }).HasDatabaseName("ix_envio_verifactu_empresa_iniciado");
    }
}

internal sealed class ConfiguracionDeVerifactu : IEntityTypeConfiguration<ConfiguracionVerifactu>
{
    public void Configure(EntityTypeBuilder<ConfiguracionVerifactu> builder)
    {
        builder.ToTable("configuracion_verifactu");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(c => c.Entorno).HasColumnName("entorno").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.OwnsOne(c => c.Certificado, k =>
        {
            k.Property(x => x.Cifrado).HasColumnName("certificado_cifrado").IsRequired();
            k.Property(x => x.Titular).HasColumnName("certificado_titular").HasMaxLength(200).IsRequired();
            k.Property(x => x.Nif).HasColumnName("certificado_nif").HasMaxLength(20);
            k.Property(x => x.Emisor).HasColumnName("certificado_emisor").HasMaxLength(200).IsRequired();
            k.Property(x => x.Desde).HasColumnName("certificado_desde").IsRequired();
            k.Property(x => x.Hasta).HasColumnName("certificado_hasta").IsRequired();
            k.Property(x => x.DeSello).HasColumnName("certificado_de_sello").IsRequired();
            k.Property(x => x.Huella).HasColumnName("certificado_huella").HasMaxLength(64).IsRequired();
            k.Property(x => x.CargadoEn).HasColumnName("certificado_cargado_en").IsRequired();
        });
        builder.Property(c => c.RepresentanteNif).HasColumnName("representante_nif").HasMaxLength(20);
        builder.Property(c => c.RepresentanteNombre).HasColumnName("representante_nombre").HasMaxLength(120);
        builder.Property(c => c.ResponsableId).HasColumnName("responsable_id");
        builder.Property(c => c.FinRemision).HasColumnName("fin_remision");
        builder.Property(c => c.EnProduccionDesde).HasColumnName("en_produccion_desde");
        builder.Property(c => c.Espera).HasColumnName("espera").IsRequired();
        builder.Property(c => c.ProximoEnvio).HasColumnName("proximo_envio");
        builder.Property(c => c.IncidenciaDesde).HasColumnName("incidencia_desde");
        builder.Property(c => c.Incidencia).HasColumnName("incidencia").HasMaxLength(EnvioVerifactu.LongitudMaximaMensaje);
        builder.Property(c => c.Fallos).HasColumnName("fallos").IsRequired();
        builder.Property(c => c.RegistrosPorEnvio).HasColumnName("registros_por_envio").IsRequired();
        builder.Property(c => c.CaducidadAvisada).HasColumnName("caducidad_avisada");
        builder.Ignore(c => c.EventosDominio);
        builder.HasIndex(c => c.EmpresaId).IsUnique().HasDatabaseName("ux_configuracion_verifactu_empresa");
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
