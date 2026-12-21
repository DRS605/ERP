using AlxorCore.Contabilidad.Aplicacion;
using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Contabilidad.Infraestructura;

internal sealed class ConfiguracionRegularizacionExistencias : IEntityTypeConfiguration<RegularizacionExistencias>
{
    public void Configure(EntityTypeBuilder<RegularizacionExistencias> builder)
    {
        builder.ToTable("regularizacion_existencias");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(r => r.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(r => r.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(r => r.Metodo).HasColumnName("metodo").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(r => r.Inicial).HasColumnName("inicial").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(r => r.Final).HasColumnName("final").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(r => r.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(r => r.AsientoId).HasColumnName("asiento_id").IsRequired();
        builder.Property(r => r.AsientoNumero).HasColumnName("asiento_numero").IsRequired();
        builder.Property(r => r.AnulacionId).HasColumnName("anulacion_id");
        builder.Property(r => r.AnulacionNumero).HasColumnName("anulacion_numero");
        builder.Property(r => r.Lineas).HasColumnName("lineas").HasColumnType("jsonb").IsRequired()
            .HasConversion(ConversionJson.Lista<LineaRegularizacion>(), ConversionJson.ComparadorLista<LineaRegularizacion>());
        builder.Property(r => r.Articulos).HasColumnName("articulos").HasColumnType("jsonb").IsRequired()
            .HasConversion(ConversionJson.Lista<ArticuloRegularizado>(), ConversionJson.ComparadorLista<ArticuloRegularizado>());
        builder.Property(r => r.CreadoEn).HasColumnName("creado_en").IsRequired();

        // Una sola vigente por fecha: dos usuarios a la vez no pueden duplicar el asiento.
        builder.HasIndex(r => new { r.EmpresaId, r.Fecha }).IsUnique().HasFilter("estado = 'Contabilizada'").HasDatabaseName("ux_regularizacion_existencias_fecha");
        builder.Ignore(r => r.EventosDominio);
    }
}

internal sealed class RepositorioRegularizaciones : IRepositorioRegularizaciones
{
    private readonly ContabilidadDbContext _contexto;

    public RepositorioRegularizaciones(ContabilidadDbContext contexto) => _contexto = contexto;

    public void Agregar(RegularizacionExistencias regularizacion) => _contexto.RegularizacionesExistencias.Add(regularizacion);

    public Task<RegularizacionExistencias?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _contexto.RegularizacionesExistencias.SingleOrDefaultAsync(r => r.EmpresaId == empresaId && r.Id == id, ct);

    public Task<RegularizacionExistencias?> UltimaAsync(Guid empresaId, CancellationToken ct = default) =>
        _contexto.RegularizacionesExistencias.Where(r => r.EmpresaId == empresaId && r.Estado == EstadoRegularizacion.Contabilizada)
            .OrderByDescending(r => r.Fecha).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<RegularizacionResumenDto>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        (await _contexto.RegularizacionesExistencias.AsNoTracking().Where(r => r.EmpresaId == empresaId)
            .OrderByDescending(r => r.Fecha).ThenByDescending(r => r.CreadoEn)
            .Select(r => new { r.Id, r.Fecha, r.Metodo, r.Inicial, r.Final, r.Estado, r.AsientoId, r.AsientoNumero, r.AnulacionNumero, r.CreadoEn })
            .ToListAsync(ct).ConfigureAwait(false))
        .ConvertAll(r => new RegularizacionResumenDto(r.Id, r.Fecha, r.Metodo.ToString(), r.Inicial, r.Final, r.Estado.ToString(), r.AsientoId, r.AsientoNumero, r.AnulacionNumero, r.CreadoEn));
}
