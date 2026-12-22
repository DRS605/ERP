using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Catalogo.Infraestructura;

internal sealed class ConfiguracionTarifa : IEntityTypeConfiguration<Tarifa>
{
    public void Configure(EntityTypeBuilder<Tarifa> builder)
    {
        builder.ToTable("tarifa");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(t => t.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(t => t.Nombre).HasColumnName("nombre").HasMaxLength(Tarifa.LongitudMaximaNombre).IsRequired();
        builder.Property(t => t.Codigo).HasColumnName("codigo").HasMaxLength(Tarifa.LongitudMaximaCodigo);
        builder.Property(t => t.Descripcion).HasColumnName("descripcion").HasMaxLength(Tarifa.LongitudMaximaDescripcion);
        builder.Property(t => t.EsDefecto).HasColumnName("es_defecto").IsRequired();
        builder.Property(t => t.FechaInicio).HasColumnName("fecha_inicio");
        builder.Property(t => t.FechaFin).HasColumnName("fecha_fin");
        builder.Property(t => t.Divisa).HasColumnName("divisa").HasMaxLength(3).IsRequired();
        builder.Property(t => t.PreciosConIva).HasColumnName("precios_con_iva").IsRequired();
        builder.Property(t => t.PermiteCambiarPrecio).HasColumnName("permite_cambiar_precio").IsRequired();
        builder.Property(t => t.EmpresaId).HasColumnName("empresa_id");
        builder.Property(t => t.ClienteId).HasColumnName("cliente_id");
        builder.Property(t => t.TipoClienteId).HasColumnName("tipo_cliente_id");
        builder.Property(t => t.SumaDescuentos).HasColumnName("suma_descuentos").IsRequired();
        builder.Property(t => t.Activa).HasColumnName("activa").IsRequired();
        builder.Property(t => t.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(t => t.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        // Dos empresas del grupo pueden llamar igual a la suya: ninguna ve la de la otra.
        builder.HasIndex(t => new { t.GrupoId, t.EmpresaId, t.Nombre }).IsUnique().AreNullsDistinct(false)
            .HasFilter("cliente_id IS NULL AND tipo_cliente_id IS NULL").HasDatabaseName("ux_tarifa_nombre");
        builder.HasIndex(t => new { t.GrupoId, t.EmpresaId, t.Codigo }).IsUnique().AreNullsDistinct(false).HasFilter("codigo IS NOT NULL").HasDatabaseName("ux_tarifa_codigo");
        // Cada cliente y cada tipo tiene sus precios especiales en un solo sitio por empresa y en otro para todo el grupo.
        builder.HasIndex(t => new { t.ClienteId, t.EmpresaId }).IsUnique().AreNullsDistinct(false).HasFilter("cliente_id IS NOT NULL").HasDatabaseName("ux_tarifa_cliente");
        builder.HasIndex(t => new { t.TipoClienteId, t.EmpresaId }).IsUnique().AreNullsDistinct(false).HasFilter("tipo_cliente_id IS NOT NULL").HasDatabaseName("ux_tarifa_tipo_cliente");
        builder.Ignore(t => t.EsEspecial);
        builder.Ignore(t => t.EventosDominio);
    }
}

internal sealed class ConfiguracionLineaPrecioVenta : IEntityTypeConfiguration<LineaPrecioVenta>
{
    public void Configure(EntityTypeBuilder<LineaPrecioVenta> builder)
    {
        builder.ToTable("linea_precio_venta");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(l => l.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(l => l.TarifaId).HasColumnName("tarifa_id").IsRequired();
        builder.Property(l => l.ProductoId).HasColumnName("producto_id");
        builder.Property(l => l.FamiliaId).HasColumnName("familia_id");
        builder.Property(l => l.Unidad).HasColumnName("unidad").HasMaxLength(20).IsRequired();
        builder.Property(l => l.PrecioPor).HasColumnName("precio_por").HasColumnType("numeric(18,6)").IsRequired();
        builder.Property(l => l.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(l => l.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.HasOne<Tarifa>().WithMany().HasForeignKey(l => l.TarifaId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(l => new { l.TarifaId, l.ProductoId }).IsUnique().HasFilter("producto_id IS NOT NULL").HasDatabaseName("ux_linea_precio_venta_producto");
        builder.HasIndex(l => new { l.TarifaId, l.FamiliaId }).IsUnique().HasFilter("familia_id IS NOT NULL").HasDatabaseName("ux_linea_precio_venta_familia");
        builder.HasIndex(l => l.TarifaId).IsUnique().HasFilter("producto_id IS NULL AND familia_id IS NULL").HasDatabaseName("ux_linea_precio_venta_todos");
        builder.HasIndex(l => l.ProductoId).HasDatabaseName("ix_linea_precio_venta_producto");
        builder.Ignore(l => l.Ambito);
        builder.Ignore(l => l.EventosDominio);
        builder.OwnsMany(l => l.Precios, precio =>
        {
            precio.ToTable("precio_venta");
            precio.WithOwner().HasForeignKey("linea_id");
            precio.HasKey(x => x.Id);
            precio.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            precio.Property(x => x.Desde).HasColumnName("desde").IsRequired();
            precio.Property(x => x.Hasta).HasColumnName("hasta");
            precio.Property(x => x.CantidadDesde).HasColumnName("cantidad_desde").HasColumnType("numeric(14,3)").IsRequired();
            precio.Property(x => x.Precio).HasColumnName("precio").HasColumnType("numeric(14,4)");
            precio.Property(x => x.Variacion).HasColumnName("variacion").HasColumnType("numeric(14,4)").IsRequired();
            precio.Property(x => x.Descuento).HasColumnName("descuento").HasColumnType("numeric(5,2)").IsRequired();
            precio.Property(x => x.Proceso).HasColumnName("proceso").HasMaxLength(15).HasConversion<string>().IsRequired();
            precio.Property(x => x.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
            precio.Ignore(x => x.Datos);
            precio.HasIndex("linea_id", nameof(PrecioVenta.Desde), nameof(PrecioVenta.CantidadDesde)).IsUnique().HasDatabaseName("ux_precio_venta");
        });
    }
}

internal sealed class ConfiguracionCambioPrecioVenta : IEntityTypeConfiguration<CambioPrecioVenta>
{
    public void Configure(EntityTypeBuilder<CambioPrecioVenta> builder)
    {
        builder.ToTable("cambio_precio_venta");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(c => c.TarifaId).HasColumnName("tarifa_id").IsRequired();
        builder.Property(c => c.ProductoId).HasColumnName("producto_id");
        builder.Property(c => c.FamiliaId).HasColumnName("familia_id");
        builder.Property(c => c.Desde).HasColumnName("desde");
        builder.Property(c => c.Hasta).HasColumnName("hasta");
        builder.Property(c => c.CantidadDesde).HasColumnName("cantidad_desde").HasColumnType("numeric(14,3)").IsRequired();
        builder.Property(c => c.Sustituye).HasColumnName("sustituye").IsRequired();
        builder.Property(c => c.PrecioAnterior).HasColumnName("precio_anterior").HasColumnType("numeric(14,4)");
        builder.Property(c => c.VariacionAnterior).HasColumnName("variacion_anterior").HasColumnType("numeric(14,4)");
        builder.Property(c => c.DescuentoAnterior).HasColumnName("descuento_anterior").HasColumnType("numeric(5,2)");
        builder.Property(c => c.UnidadAnterior).HasColumnName("unidad_anterior").HasMaxLength(20);
        builder.Property(c => c.PrecioPorAnterior).HasColumnName("precio_por_anterior").HasColumnType("numeric(18,6)");
        builder.Property(c => c.PrecioNuevo).HasColumnName("precio_nuevo").HasColumnType("numeric(14,4)");
        builder.Property(c => c.VariacionNueva).HasColumnName("variacion_nueva").HasColumnType("numeric(14,4)");
        builder.Property(c => c.DescuentoNuevo).HasColumnName("descuento_nuevo").HasColumnType("numeric(5,2)");
        builder.Property(c => c.UnidadNueva).HasColumnName("unidad_nueva").HasMaxLength(20);
        builder.Property(c => c.PrecioPorNuevo).HasColumnName("precio_por_nuevo").HasColumnType("numeric(18,6)");
        builder.Property(c => c.Proceso).HasColumnName("proceso").HasMaxLength(15).HasConversion<string>().IsRequired();
        builder.Property(c => c.Detalle).HasColumnName("detalle").HasMaxLength(CambioPrecioVenta.LongitudMaximaDetalle);
        builder.Property(c => c.UsuarioId).HasColumnName("usuario_id");
        builder.Property(c => c.Usuario).HasColumnName("usuario").HasMaxLength(CambioPrecioVenta.LongitudMaximaUsuario);
        builder.Property(c => c.RegistradoEn).HasColumnName("registrado_en").IsRequired();
        builder.HasOne<Tarifa>().WithMany().HasForeignKey(c => c.TarifaId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Producto>().WithMany().HasForeignKey(c => c.ProductoId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Familia>().WithMany().HasForeignKey(c => c.FamiliaId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(c => new { c.TarifaId, c.RegistradoEn }).HasDatabaseName("ix_cambio_precio_venta_tarifa");
        builder.HasIndex(c => c.ProductoId).HasDatabaseName("ix_cambio_precio_venta_producto");
        builder.HasIndex(c => c.FamiliaId).HasDatabaseName("ix_cambio_precio_venta_familia");
        builder.Ignore(c => c.EventosDominio);
    }
}

internal sealed class RepositorioTarifas : IRepositorioTarifas
{
    private readonly CatalogoDbContext _contexto;
    private readonly IReloj _reloj;

    public RepositorioTarifas(CatalogoDbContext contexto, IReloj reloj)
    {
        _contexto = contexto;
        _reloj = reloj;
    }

    public Task<Tarifa?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) => _contexto.Tarifas.SingleOrDefaultAsync(t => t.Id == id, ct);

    public async Task<IReadOnlyList<Tarifa>> ListarAsync(CancellationToken ct = default) =>
        await _contexto.Tarifas.Where(t => t.ClienteId == null && t.TipoClienteId == null).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Tarifa>> TodasAsync(CancellationToken ct = default) => await _contexto.Tarifas.AsNoTracking().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Tarifa>> EspecialesAsync(Guid? clienteId, Guid? tipoClienteId, CancellationToken ct = default) =>
        await _contexto.Tarifas.Where(t => (clienteId != null && t.ClienteId == clienteId) || (tipoClienteId != null && t.TipoClienteId == tipoClienteId)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Tarifa>> EspecialesPorIdAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        ids.Count == 0 ? [] : await _contexto.Tarifas.AsNoTracking().Where(t => ids.Contains(t.Id) && (t.ClienteId != null || t.TipoClienteId != null)).ToListAsync(ct).ConfigureAwait(false);

    public void Agregar(Tarifa tarifa) => _contexto.Tarifas.Add(tarifa);

    public void Eliminar(Tarifa tarifa) => _contexto.Tarifas.Remove(tarifa);

    public async Task<IReadOnlyDictionary<Guid, NumeroLineas>> ContarLineasAsync(CancellationToken ct = default) =>
        (await _contexto.LineasPrecioVenta.GroupBy(l => l.TarifaId)
            .Select(g => new { g.Key, Total = g.Count(), Articulos = g.Count(l => l.ProductoId != null), Familias = g.Count(l => l.FamiliaId != null) })
            .ToListAsync(ct).ConfigureAwait(false)).ToDictionary(g => g.Key, g => new NumeroLineas(g.Total, g.Articulos, g.Familias));

    public async Task<IReadOnlyList<LineaPrecioVenta>> LineasAsync(Guid tarifaId, CancellationToken ct = default) =>
        await _contexto.LineasPrecioVenta.AsNoTracking().Where(l => l.TarifaId == tarifaId).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<LineaPrecioVenta>> LineasParaCambiarAsync(Guid tarifaId, CancellationToken ct = default) =>
        await _contexto.LineasPrecioVenta.Where(l => l.TarifaId == tarifaId).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<LineaPrecioVenta>> LineasParaAsync(IReadOnlyCollection<Guid> tarifaIds, IReadOnlyCollection<Guid>? productoIds, CancellationToken ct = default) =>
        tarifaIds.Count == 0 ? [] : await _contexto.LineasPrecioVenta.AsNoTracking()
            .Where(l => tarifaIds.Contains(l.TarifaId) && (productoIds == null || l.ProductoId == null || productoIds.Contains(l.ProductoId.Value)))
            .ToListAsync(ct).ConfigureAwait(false);

    public Task<LineaPrecioVenta?> LineaAsync(Guid tarifaId, Guid? productoId, Guid? familiaId, CancellationToken ct = default) =>
        _contexto.LineasPrecioVenta.SingleOrDefaultAsync(l => l.TarifaId == tarifaId && l.ProductoId == productoId && l.FamiliaId == familiaId, ct);

    public Task<LineaPrecioVenta?> LineaPorIdAsync(Guid lineaId, CancellationToken ct = default) => _contexto.LineasPrecioVenta.SingleOrDefaultAsync(l => l.Id == lineaId, ct);

    public async Task<IReadOnlyList<LineaPrecioVenta>> LineasEspecialesAsync(IReadOnlyCollection<Guid> productoIds, IReadOnlyCollection<Guid> familiaIds, CancellationToken ct = default) =>
        await _contexto.LineasPrecioVenta.AsNoTracking()
            .Where(l => _contexto.Tarifas.Any(t => t.Id == l.TarifaId && (t.ClienteId != null || t.TipoClienteId != null))
                && (l.ProductoId != null ? productoIds.Contains(l.ProductoId.Value) : l.FamiliaId == null || familiaIds.Contains(l.FamiliaId.Value)))
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<LineaPrecioVenta>> LineasDeArticulosAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default) =>
        productoIds.Count == 0 ? [] : await _contexto.LineasPrecioVenta.Where(l => l.ProductoId != null && productoIds.Contains(l.ProductoId.Value)).ToListAsync(ct).ConfigureAwait(false);

    public void AgregarLinea(LineaPrecioVenta linea) => _contexto.LineasPrecioVenta.Add(linea);

    public void EliminarLinea(LineaPrecioVenta linea) => _contexto.LineasPrecioVenta.Remove(linea);

    public void Registrar(IEnumerable<CambioPrecioVenta> cambios) => _contexto.CambiosPrecioVenta.AddRange(cambios);

    public async Task<(IReadOnlyList<CambioPrecioVenta> Cambios, int Total)> HistoricoAsync(IReadOnlyCollection<Guid> tarifaIds, FiltroHistoricoTarifa filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var consulta = _contexto.CambiosPrecioVenta.AsNoTracking().Where(c => tarifaIds.Contains(c.TarifaId)
            && (filtro.ProductoId == null || c.ProductoId == filtro.ProductoId) && (filtro.FamiliaId == null || c.FamiliaId == filtro.FamiliaId));
        if (filtro.Desde is { } desde)
        {
            var inicio = _reloj.Zona.Inicio(desde);
            consulta = consulta.Where(c => c.RegistradoEn >= inicio);
        }

        if (filtro.Hasta is { } hasta)
        {
            var fin = _reloj.Zona.Fin(hasta);
            consulta = consulta.Where(c => c.RegistradoEn < fin);
        }

        var total = await consulta.CountAsync(ct).ConfigureAwait(false);
        var cambios = await consulta.OrderByDescending(c => c.RegistradoEn).ThenByDescending(c => c.Desde).ThenBy(c => c.CantidadDesde).ThenBy(c => c.Id)
            .Take(Math.Clamp(filtro.Limite, 1, FiltroHistoricoTarifa.LimiteMaximo)).ToListAsync(ct).ConfigureAwait(false);
        return (cambios, total);
    }
}
