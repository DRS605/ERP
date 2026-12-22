using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Catalogo.Infraestructura;

internal sealed class ConfiguracionProveedorArticulo : IEntityTypeConfiguration<ProveedorArticulo>
{
    public void Configure(EntityTypeBuilder<ProveedorArticulo> builder)
    {
        builder.ToTable("proveedor_articulo");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(p => p.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(p => p.ProductoId).HasColumnName("producto_id").IsRequired();
        builder.Property(p => p.ProveedorId).HasColumnName("proveedor_id").IsRequired();
        builder.Property(p => p.Referencia).HasColumnName("referencia_proveedor").HasMaxLength(ProveedorArticulo.LongitudMaximaReferencia);
        builder.Property(p => p.Descripcion).HasColumnName("descripcion_proveedor").HasMaxLength(ProveedorArticulo.LongitudMaximaDescripcion);
        builder.Property(p => p.Activo).HasColumnName("activo").IsRequired();
        builder.Property(p => p.UnidadPedido).HasColumnName("unidad_pedido").HasMaxLength(20).IsRequired();
        builder.Property(p => p.CantidadMinima).HasColumnName("cantidad_minima").HasColumnType("numeric(14,3)").IsRequired();
        builder.Property(p => p.Multiplo).HasColumnName("multiplo").HasColumnType("numeric(14,3)").IsRequired();
        builder.Property(p => p.PlazoEntregaDias).HasColumnName("plazo_entrega_dias").IsRequired();
        builder.Property(p => p.UnidadPrecio).HasColumnName("unidad_precio").HasMaxLength(20).IsRequired();
        builder.Property(p => p.PrecioPor).HasColumnName("precio_por").HasColumnType("numeric(18,6)").IsRequired();
        builder.Property(p => p.Divisa).HasColumnName("divisa").HasMaxLength(3).IsRequired();
        builder.Property(p => p.Observaciones).HasColumnName("observaciones").HasMaxLength(ProveedorArticulo.LongitudMaximaObservaciones);
        builder.Property(p => p.UltimaCompraFecha).HasColumnName("ultima_compra_fecha");
        builder.Property(p => p.UltimaCompraPrecio).HasColumnName("ultima_compra_precio").HasColumnType("numeric(18,6)");
        builder.Property(p => p.UltimaCompraCantidad).HasColumnName("ultima_compra_cantidad").HasColumnType("numeric(18,3)");
        builder.Property(p => p.UltimaCompraDocumento).HasColumnName("ultima_compra_documento").HasMaxLength(60);
        builder.Property(p => p.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(p => p.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.HasOne<Producto>().WithMany().HasForeignKey(p => p.ProductoId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(p => new { p.ProductoId, p.ProveedorId }).IsUnique().HasDatabaseName("ix_proveedor_articulo_unico");
        builder.HasIndex(p => new { p.GrupoId, p.ProveedorId }).HasDatabaseName("ix_proveedor_articulo_proveedor");
        builder.Ignore(p => p.EventosDominio);
        builder.OwnsMany(p => p.Precios, precio =>
        {
            precio.ToTable("precio_proveedor_articulo");
            precio.WithOwner().HasForeignKey("proveedor_articulo_id");
            precio.HasKey(x => x.Id);
            precio.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            precio.Property(x => x.Desde).HasColumnName("desde").IsRequired();
            precio.Property(x => x.Hasta).HasColumnName("hasta");
            precio.Property(x => x.CantidadDesde).HasColumnName("cantidad_desde").HasColumnType("numeric(14,3)").IsRequired();
            precio.Property(x => x.Precio).HasColumnName("precio").HasColumnType("numeric(14,4)").IsRequired();
            precio.Property(x => x.Descuento).HasColumnName("descuento").HasColumnType("numeric(5,2)").IsRequired();
            precio.Property(x => x.Descuento2).HasColumnName("descuento2").HasColumnType("numeric(5,2)").IsRequired();
            precio.Property(x => x.PvpRecomendado).HasColumnName("pvp_recomendado").HasColumnType("numeric(14,4)");
            precio.Property(x => x.Origen).HasColumnName("origen").HasMaxLength(15).HasConversion<string>().IsRequired();
            precio.Property(x => x.Documento).HasColumnName("documento").HasMaxLength(60);
            precio.Property(x => x.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
            precio.HasIndex("proveedor_articulo_id", nameof(PrecioProveedor.Desde), nameof(PrecioProveedor.CantidadDesde)).IsUnique().HasDatabaseName("ux_precio_proveedor_articulo");
        });
    }
}

internal sealed class RepositorioProveedoresArticulo : IRepositorioProveedoresArticulo
{
    private readonly CatalogoDbContext _contexto;

    public RepositorioProveedoresArticulo(CatalogoDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<ProveedorArticulo>> DeArticulosAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default) =>
        productoIds.Count == 0 ? [] : await _contexto.ProveedoresArticulo.Where(p => productoIds.Contains(p.ProductoId)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<ProveedorArticulo>> DeProveedorAsync(Guid proveedorId, CancellationToken ct = default) =>
        await _contexto.ProveedoresArticulo.Where(p => p.ProveedorId == proveedorId).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<ProveedorArticulo>> ListarAsync(Guid? proveedorId = null, CancellationToken ct = default) =>
        await _contexto.ProveedoresArticulo.AsNoTracking().Where(p => proveedorId == null || p.ProveedorId == proveedorId).ToListAsync(ct).ConfigureAwait(false);

    public void Agregar(ProveedorArticulo condiciones) => _contexto.ProveedoresArticulo.Add(condiciones);

    public void Eliminar(ProveedorArticulo condiciones) => _contexto.ProveedoresArticulo.Remove(condiciones);
}
