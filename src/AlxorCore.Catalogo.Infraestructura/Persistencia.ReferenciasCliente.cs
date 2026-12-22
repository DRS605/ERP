using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Catalogo.Infraestructura;

internal sealed class ConfiguracionReferenciaCliente : IEntityTypeConfiguration<ReferenciaCliente>
{
    public void Configure(EntityTypeBuilder<ReferenciaCliente> builder)
    {
        builder.ToTable("referencia_cliente");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(r => r.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(r => r.ClienteId).HasColumnName("cliente_id");
        builder.Property(r => r.TipoClienteId).HasColumnName("tipo_cliente_id");
        builder.Property(r => r.ProductoId).HasColumnName("producto_id").IsRequired();
        builder.Property(r => r.Codigo).HasColumnName("codigo").HasMaxLength(ReferenciaCliente.LongitudMaximaCodigo).IsRequired();
        builder.Property(r => r.Clave).HasColumnName("clave").HasMaxLength(ReferenciaCliente.LongitudMaximaCodigo).IsRequired();
        builder.Property(r => r.Nombre).HasColumnName("nombre").HasMaxLength(ReferenciaCliente.LongitudMaximaNombre);
        builder.Property(r => r.CodigoBarras).HasColumnName("codigo_barras").HasMaxLength(CodigosBarras.LongitudMaxima);
        builder.Property(r => r.ClaveBarras).HasColumnName("clave_barras").HasMaxLength(CodigosBarras.LongitudMaxima);
        builder.Property(r => r.Desde).HasColumnName("desde");
        builder.Property(r => r.Hasta).HasColumnName("hasta");
        builder.Property(r => r.Notas).HasColumnName("notas").HasMaxLength(ReferenciaCliente.LongitudMaximaNotas);
        builder.Property(r => r.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(r => r.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        // Una por artículo y día de inicio en cada cliente y en cada tipo. También es por donde se buscan las suyas.
        builder.HasIndex(r => new { r.ClienteId, r.ProductoId, r.Desde }).IsUnique().AreNullsDistinct(false).HasFilter("cliente_id IS NOT NULL").HasDatabaseName("ux_referencia_cliente");
        builder.HasIndex(r => new { r.TipoClienteId, r.ProductoId, r.Desde }).IsUnique().AreNullsDistinct(false).HasFilter("tipo_cliente_id IS NOT NULL").HasDatabaseName("ux_referencia_tipo_cliente");
        builder.HasIndex(r => r.ProductoId).HasDatabaseName("ix_referencia_cliente_producto");
        builder.HasOne<Producto>().WithMany().HasForeignKey(r => r.ProductoId).OnDelete(DeleteBehavior.Cascade);
        builder.Ignore(r => r.Dueno);
        builder.Ignore(r => r.EventosDominio);
    }
}

internal sealed class RepositorioReferenciasCliente : IRepositorioReferenciasCliente
{
    private readonly CatalogoDbContext _contexto;

    public RepositorioReferenciasCliente(CatalogoDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<ReferenciaCliente>> DeDuenoAsync(DuenoPrecios dueno, CancellationToken ct = default) =>
        await _contexto.ReferenciasCliente.Where(r => r.ClienteId == dueno.ClienteId && r.TipoClienteId == dueno.TipoClienteId).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<ReferenciaCliente>> DeArticuloAsync(Guid productoId, CancellationToken ct = default) =>
        await _contexto.ReferenciasCliente.Where(r => r.ProductoId == productoId).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<ReferenciaCliente>> ParaVenderAsync(Guid clienteId, Guid? tipoClienteId, IReadOnlyCollection<Guid> productos, CancellationToken ct = default) =>
        productos.Count == 0 ? [] : await DelCliente(clienteId, tipoClienteId).Where(r => productos.Contains(r.ProductoId)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> ArticulosPorCodigoAsync(Guid clienteId, Guid? tipoClienteId, string clave, IReadOnlyList<string> clavesBarras, CancellationToken ct = default) =>
        await DelCliente(clienteId, tipoClienteId).Where(r => r.Clave == clave || (r.ClaveBarras != null && clavesBarras.Contains(r.ClaveBarras)))
            .Select(r => r.ProductoId).Distinct().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> ArticulosConTextoAsync(Guid clienteId, Guid? tipoClienteId, string texto, CancellationToken ct = default)
    {
        var patron = $"%{texto}%";
        return await DelCliente(clienteId, tipoClienteId)
            .Where(r => EF.Functions.ILike(r.Codigo, patron) || (r.Nombre != null && EF.Functions.ILike(r.Nombre, patron)) || (r.CodigoBarras != null && EF.Functions.ILike(r.CodigoBarras, patron)))
            .Select(r => r.ProductoId).Distinct().ToListAsync(ct).ConfigureAwait(false);
    }

    public Task<ReferenciaCliente?> ObtenerAsync(Guid id, CancellationToken ct = default) => _contexto.ReferenciasCliente.SingleOrDefaultAsync(r => r.Id == id, ct);

    public void Agregar(ReferenciaCliente referencia) => _contexto.ReferenciasCliente.Add(referencia);

    public void Eliminar(ReferenciaCliente referencia) => _contexto.ReferenciasCliente.Remove(referencia);

    private IQueryable<ReferenciaCliente> DelCliente(Guid clienteId, Guid? tipoClienteId) =>
        _contexto.ReferenciasCliente.AsNoTracking().Where(r => r.ClienteId == clienteId || (tipoClienteId != null && r.TipoClienteId == tipoClienteId));
}
