using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Comun;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Gastos.Infraestructura;

internal sealed class ConfiguracionAdjuntoGasto : IEntityTypeConfiguration<AdjuntoGasto>
{
    public void Configure(EntityTypeBuilder<AdjuntoGasto> builder)
    {
        builder.ToTable("adjunto_gasto");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(a => a.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(a => a.GastoId).HasColumnName("gasto_id").IsRequired();
        builder.Property(a => a.Nombre).HasColumnName("nombre").HasMaxLength(AdjuntoGasto.LongitudMaximaNombre).IsRequired();
        builder.Property(a => a.Tipo).HasColumnName("tipo").HasMaxLength(50).IsRequired();
        builder.Property(a => a.Tamano).HasColumnName("tamano").IsRequired();
        builder.Property(a => a.Contenido).HasColumnName("contenido").HasColumnType("bytea").IsRequired();
        builder.Property(a => a.Usuario).HasColumnName("usuario").HasMaxLength(Autor.LongitudMaximaNombre).IsRequired();
        builder.Property(a => a.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.HasOne<Gasto>().WithMany().HasForeignKey(a => a.GastoId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(a => a.GastoId).HasDatabaseName("ix_adjunto_gasto_gasto");
        builder.Ignore(a => a.EventosDominio);
    }
}

internal sealed class RepositorioAdjuntosGasto : IRepositorioAdjuntosGasto
{
    private readonly GastosDbContext _contexto;

    public RepositorioAdjuntosGasto(GastosDbContext contexto) => _contexto = contexto;

    public void Agregar(AdjuntoGasto adjunto) => _contexto.Adjuntos.Add(adjunto);

    public void Quitar(AdjuntoGasto adjunto) => _contexto.Adjuntos.Remove(adjunto);

    public Task<AdjuntoGasto?> ObtenerAsync(Guid empresaId, Guid gastoId, Guid adjuntoId, CancellationToken ct = default) =>
        _contexto.Adjuntos.SingleOrDefaultAsync(a => a.EmpresaId == empresaId && a.GastoId == gastoId && a.Id == adjuntoId, ct);

    public async Task<IReadOnlyList<AdjuntoGastoDto>> ListarAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default) =>
        await _contexto.Adjuntos.AsNoTracking().Where(a => a.EmpresaId == empresaId && a.GastoId == gastoId).OrderBy(a => a.CreadoEn).ThenBy(a => a.Id)
            .Select(a => new AdjuntoGastoDto(a.Id, a.Nombre, a.Tipo, a.Tamano, a.Usuario, a.CreadoEn)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<FicheroDeGasto?> LeerAsync(Guid empresaId, Guid gastoId, Guid adjuntoId, CancellationToken ct = default) =>
        await _contexto.Adjuntos.AsNoTracking().Where(a => a.EmpresaId == empresaId && a.GastoId == gastoId && a.Id == adjuntoId)
            .Select(a => new FicheroDeGasto(a.Nombre, a.Tipo, a.Contenido)).SingleOrDefaultAsync(ct).ConfigureAwait(false);
}
