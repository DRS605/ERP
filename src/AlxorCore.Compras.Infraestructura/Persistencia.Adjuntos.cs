using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Compras.Infraestructura;

internal sealed class ConfiguracionAdjuntoDeCompra : IEntityTypeConfiguration<AdjuntoDeCompra>
{
    public void Configure(EntityTypeBuilder<AdjuntoDeCompra> builder)
    {
        builder.ToTable("adjunto_compra");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(a => a.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(a => a.Documento).HasColumnName("documento").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(a => a.DocumentoId).HasColumnName("documento_id").IsRequired();
        builder.Property(a => a.Nombre).HasColumnName("nombre").HasMaxLength(AdjuntoDeCompra.LongitudMaximaNombre).IsRequired();
        builder.Property(a => a.Tipo).HasColumnName("tipo").HasMaxLength(50).IsRequired();
        builder.Property(a => a.Tamano).HasColumnName("tamano").IsRequired();
        builder.Property(a => a.Contenido).HasColumnName("contenido").HasColumnType("bytea").IsRequired();
        builder.Property(a => a.Usuario).HasColumnName("usuario").HasMaxLength(Autor.LongitudMaximaNombre).IsRequired();
        builder.Property(a => a.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.HasIndex(a => new { a.DocumentoId, a.Documento }).HasDatabaseName("ix_adjunto_compra_documento");
        builder.Ignore(a => a.EventosDominio);
    }
}

internal sealed class RepositorioAdjuntosCompra : IRepositorioAdjuntosCompra
{
    private readonly ComprasDbContext _contexto;

    public RepositorioAdjuntosCompra(ComprasDbContext contexto) => _contexto = contexto;

    public void Agregar(AdjuntoDeCompra adjunto) => _contexto.AdjuntosDeCompra.Add(adjunto);

    public void Quitar(AdjuntoDeCompra adjunto) => _contexto.AdjuntosDeCompra.Remove(adjunto);

    public Task<bool> ExisteAsync(Guid empresaId, DocumentoDeCompra documento, Guid documentoId, CancellationToken ct = default) => documento switch
    {
        DocumentoDeCompra.Albaran => _contexto.Albaranes.AnyAsync(a => a.EmpresaId == empresaId && a.Id == documentoId, ct),
        DocumentoDeCompra.Devolucion => _contexto.Devoluciones.AnyAsync(d => d.EmpresaId == empresaId && d.Id == documentoId, ct),
        _ => _contexto.Pedidos.AnyAsync(p => p.EmpresaId == empresaId && p.Id == documentoId, ct),
    };

    public Task<AdjuntoDeCompra?> ObtenerAsync(Guid empresaId, DocumentoDeCompra documento, Guid documentoId, Guid adjuntoId, CancellationToken ct = default) =>
        _contexto.AdjuntosDeCompra.SingleOrDefaultAsync(a => a.EmpresaId == empresaId && a.Documento == documento && a.DocumentoId == documentoId && a.Id == adjuntoId, ct);

    public async Task<IReadOnlyList<AdjuntoDeCompraDto>> ListarAsync(Guid empresaId, DocumentoDeCompra documento, Guid documentoId, CancellationToken ct = default) =>
        await _contexto.AdjuntosDeCompra.AsNoTracking().Where(a => a.EmpresaId == empresaId && a.Documento == documento && a.DocumentoId == documentoId).OrderBy(a => a.CreadoEn).ThenBy(a => a.Nombre)
            .Select(a => new AdjuntoDeCompraDto(a.Id, a.Nombre, a.Tipo, a.Tamano, a.Usuario, a.CreadoEn)).ToListAsync(ct).ConfigureAwait(false);
}
