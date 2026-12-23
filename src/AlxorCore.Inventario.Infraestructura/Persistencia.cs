using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Inventario.Infraestructura;

/// <summary>Contexto de persistencia del módulo Inventario.</summary>
public sealed class InventarioDbContext : DbContextEmpresaBase, IUnidadDeTrabajoInventario
{
    public InventarioDbContext(DbContextOptions<InventarioDbContext> opciones, IPublicadorEventos publicador, IContextoEmpresa contexto)
        : base(opciones, publicador, contexto)
    {
    }

    public const string Esquema = "inventario";

    public DbSet<Almacen> Almacenes => Set<Almacen>();
    public DbSet<Ubicacion> Ubicaciones => Set<Ubicacion>();
    public DbSet<Existencia> Existencias => Set<Existencia>();
    public DbSet<MovimientoInventario> Movimientos => Set<MovimientoInventario>();
    public DbSet<UbicacionDefecto> UbicacionesDefecto => Set<UbicacionDefecto>();
    public DbSet<NivelStock> NivelesStock => Set<NivelStock>();
    public DbSet<Lote> Lotes => Set<Lote>();
    public DbSet<Finca> Fincas => Set<Finca>();
    public DbSet<Partida> Partidas => Set<Partida>();
    public DbSet<Clasificacion> Clasificaciones => Set<Clasificacion>();

    public DbSet<ReservaStock> Reservas => Set<ReservaStock>();
    public DbSet<Recuento> Recuentos => Set<Recuento>();
    public DbSet<MensajeSalida> MensajesSalida => Set<MensajeSalida>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Esquema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InventarioDbContext).Assembly);
        AplicarFiltroMultiempresa(modelBuilder);
    }
}

internal sealed class ConfiguracionAlmacen : IEntityTypeConfiguration<Almacen>
{
    public void Configure(EntityTypeBuilder<Almacen> b)
    {
        b.ToTable("almacen");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(x => x.GrupoId).HasColumnName("grupo_id").IsRequired();
        b.Property(x => x.EsCompartido).HasColumnName("es_compartido").IsRequired();
        b.Property(x => x.Codigo).HasColumnName("codigo").HasMaxLength(Almacen.LongitudMaximaCodigo).IsRequired();
        b.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(Almacen.LongitudMaximaNombre).IsRequired();
        b.Property(x => x.Activo).HasColumnName("activo").IsRequired();
        // Código único en todo el grupo (equivale a por-empresa en instalaciones de una sola empresa).
        b.HasIndex(x => new { x.GrupoId, x.Codigo }).IsUnique().HasDatabaseName("ux_almacen_grupo_codigo");
        b.Ignore(x => x.EventosDominio);
    }
}

internal sealed class ConfiguracionUbicacion : IEntityTypeConfiguration<Ubicacion>
{
    public void Configure(EntityTypeBuilder<Ubicacion> b)
    {
        b.ToTable("ubicacion");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(x => x.GrupoId).HasColumnName("grupo_id").IsRequired();
        b.Property(x => x.EsCompartido).HasColumnName("es_compartido").IsRequired();
        b.Property(x => x.AlmacenId).HasColumnName("almacen_id").IsRequired();
        b.Property(x => x.Codigo).HasColumnName("codigo").HasMaxLength(40).IsRequired();
        b.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(120).IsRequired();
        // El almacén ya es único en el grupo, así que (almacén, código) basta para unicidad de ubicación.
        b.HasIndex(x => new { x.AlmacenId, x.Codigo }).IsUnique().HasDatabaseName("ux_ubicacion_almacen_codigo");
        b.Ignore(x => x.EventosDominio);
    }
}

internal sealed class ConfiguracionExistencia : IEntityTypeConfiguration<Existencia>
{
    public void Configure(EntityTypeBuilder<Existencia> b)
    {
        b.ToTable("existencia");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(x => x.ProductoId).HasColumnName("producto_id").IsRequired();
        b.Property(x => x.AlmacenId).HasColumnName("almacen_id").IsRequired();
        b.Property(x => x.UbicacionId).HasColumnName("ubicacion_id");
        b.Property(x => x.Lote).HasColumnName("lote").HasMaxLength(80);
        b.Property(x => x.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
        b.HasIndex(x => new { x.EmpresaId, x.ProductoId, x.AlmacenId, x.UbicacionId, x.Lote }).HasDatabaseName("ix_existencia_clave");
        b.Ignore(x => x.EventosDominio);
    }
}

internal sealed class ConfiguracionReservaStock : IEntityTypeConfiguration<ReservaStock>
{
    public void Configure(EntityTypeBuilder<ReservaStock> b)
    {
        b.ToTable("reserva_stock");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(x => x.ProductoId).HasColumnName("producto_id").IsRequired();
        b.Property(x => x.AlmacenId).HasColumnName("almacen_id").IsRequired();
        b.Property(x => x.UbicacionId).HasColumnName("ubicacion_id");
        b.Property(x => x.Lote).HasColumnName("lote").HasMaxLength(80);
        b.Property(x => x.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
        b.Property(x => x.OrigenTipo).HasColumnName("origen_tipo").HasMaxLength(40).IsRequired();
        b.Property(x => x.OrigenId).HasColumnName("origen_id");
        b.Property(x => x.Referencia).HasColumnName("referencia").HasMaxLength(ReservaStock.LongitudMaximaReferencia);
        b.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(10).HasConversion<string>().IsRequired();
        b.Property(x => x.CreadoEn).HasColumnName("creado_en").IsRequired();
        b.Property(x => x.ResueltoEn).HasColumnName("resuelto_en");
        b.HasIndex(x => new { x.EmpresaId, x.ProductoId, x.AlmacenId, x.Estado }).HasDatabaseName("ix_reserva_producto_almacen_estado");
        b.Ignore(x => x.EventosDominio);
    }
}

internal sealed class ConfiguracionMovimiento : IEntityTypeConfiguration<MovimientoInventario>
{
    public void Configure(EntityTypeBuilder<MovimientoInventario> b)
    {
        b.ToTable("movimiento_inventario");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(x => x.ProductoId).HasColumnName("producto_id").IsRequired();
        b.Property(x => x.AlmacenId).HasColumnName("almacen_id").IsRequired();
        b.Property(x => x.UbicacionId).HasColumnName("ubicacion_id");
        b.Property(x => x.Tipo).HasColumnName("tipo").HasMaxLength(20).HasConversion<string>().IsRequired();
        b.Property(x => x.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
        b.Property(x => x.Fecha).HasColumnName("fecha").IsRequired();
        b.Property(x => x.Motivo).HasColumnName("motivo").HasMaxLength(MovimientoInventario.LongitudMaximaMotivo);
        b.Property(x => x.Referencia).HasColumnName("referencia").HasMaxLength(MovimientoInventario.LongitudMaximaReferencia);
        b.Property(x => x.Lote).HasColumnName("lote").HasMaxLength(80);
        b.Property(x => x.CosteUnitario).HasColumnName("coste_unitario").HasColumnType("numeric(14,4)");
        b.Property(x => x.CentroCosteId).HasColumnName("centro_coste_id");
        b.Property(x => x.CentroOrigenId).HasColumnName("centro_origen_id");
        b.Property(x => x.ProyectoId).HasColumnName("proyecto_id");
        b.Property(x => x.ImputacionId).HasColumnName("imputacion_id");
        b.Property(x => x.AnulaMovimientoId).HasColumnName("anula_movimiento_id");
        b.Property(x => x.CreadoEn).HasColumnName("creado_en").IsRequired();
        b.HasIndex(x => new { x.EmpresaId, x.ProductoId }).HasDatabaseName("ix_movimiento_empresa_producto");
        b.HasIndex(x => new { x.EmpresaId, x.Tipo, x.Fecha }).HasDatabaseName("ix_movimiento_empresa_tipo_fecha");
        // Un consumo se anula una sola vez, aunque se pida dos a la vez.
        b.HasIndex(x => x.AnulaMovimientoId).IsUnique().HasFilter("anula_movimiento_id IS NOT NULL").HasDatabaseName("ux_movimiento_anula");
        b.Ignore(x => x.Importe);
        b.Ignore(x => x.EventosDominio);
    }
}

internal sealed class ConfiguracionLote : IEntityTypeConfiguration<Lote>
{
    public void Configure(EntityTypeBuilder<Lote> b)
    {
        b.ToTable("lote");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(x => x.ProductoId).HasColumnName("producto_id").IsRequired();
        b.Property(x => x.Codigo).HasColumnName("codigo").HasMaxLength(Lote.LongitudMaximaCodigo).IsRequired();
        b.Property(x => x.Caducidad).HasColumnName("caducidad");
        b.Property(x => x.FechaFabricacion).HasColumnName("fecha_fabricacion");
        b.Property(x => x.Origen).HasColumnName("origen").HasMaxLength(Lote.LongitudMaximaOrigen);
        b.Property(x => x.ProveedorId).HasColumnName("proveedor_id");
        b.Property(x => x.LoteProveedor).HasColumnName("lote_proveedor").HasMaxLength(Lote.LongitudMaximaCodigo);
        b.Property(x => x.PartidaId).HasColumnName("partida_id");
        b.Property(x => x.Observaciones).HasColumnName("observaciones").HasMaxLength(Lote.LongitudMaximaObservaciones);
        b.Property(x => x.FechaAlta).HasColumnName("fecha_alta").IsRequired();
        b.Property(x => x.CreadoEn).HasColumnName("creado_en").IsRequired();
        b.HasIndex(x => new { x.EmpresaId, x.ProductoId, x.Codigo }).IsUnique().HasDatabaseName("ux_lote_clave");
        b.HasIndex(x => new { x.EmpresaId, x.Caducidad }).HasDatabaseName("ix_lote_caducidad");
        b.Ignore(x => x.EventosDominio);
    }
}

internal sealed class ConfiguracionFinca : IEntityTypeConfiguration<Finca>
{
    public void Configure(EntityTypeBuilder<Finca> b)
    {
        b.ToTable("finca");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(x => x.Codigo).HasColumnName("codigo").HasMaxLength(Finca.LongitudMaximaCodigo).IsRequired();
        b.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(Finca.LongitudMaximaNombre).IsRequired();
        b.Property(x => x.Provincia).HasColumnName("provincia").HasMaxLength(80);
        b.Property(x => x.ReferenciaSigpac).HasColumnName("referencia_sigpac").HasMaxLength(80);
        b.Property(x => x.SuperficieHa).HasColumnName("superficie_ha").HasColumnType("numeric(12,4)");
        b.Property(x => x.Activa).HasColumnName("activa").IsRequired();
        b.HasIndex(x => new { x.EmpresaId, x.Codigo }).IsUnique().HasDatabaseName("ux_finca_codigo");
        b.Ignore(x => x.EventosDominio);
    }
}

internal sealed class ConfiguracionPartida : IEntityTypeConfiguration<Partida>
{
    public void Configure(EntityTypeBuilder<Partida> b)
    {
        b.ToTable("partida");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(x => x.Codigo).HasColumnName("codigo").HasMaxLength(Partida.LongitudMaximaCodigo).IsRequired();
        b.Property(x => x.ProductoId).HasColumnName("producto_id");
        b.Property(x => x.FincaId).HasColumnName("finca_id");
        b.Property(x => x.Cultivo).HasColumnName("cultivo").HasMaxLength(120);
        b.Property(x => x.FechaRecoleccion).HasColumnName("fecha_recoleccion");
        b.Property(x => x.Campania).HasColumnName("campania");
        b.Property(x => x.Observaciones).HasColumnName("observaciones").HasMaxLength(500);
        b.Property(x => x.CreadoEn).HasColumnName("creado_en").IsRequired();
        b.HasIndex(x => new { x.EmpresaId, x.Codigo }).IsUnique().HasDatabaseName("ux_partida_codigo");
        b.HasIndex(x => new { x.EmpresaId, x.FincaId }).HasDatabaseName("ix_partida_finca");
        b.Ignore(x => x.EventosDominio);
    }
}

internal sealed class ConfiguracionClasificacion : IEntityTypeConfiguration<Clasificacion>
{
    public void Configure(EntityTypeBuilder<Clasificacion> b)
    {
        b.ToTable("clasificacion");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(x => x.PartidaId).HasColumnName("partida_id").IsRequired();
        b.Property(x => x.ProductoOrigenId).HasColumnName("producto_origen_id").IsRequired();
        b.Property(x => x.AlmacenId).HasColumnName("almacen_id").IsRequired();
        b.Property(x => x.CantidadOrigen).HasColumnName("cantidad_origen").HasColumnType("numeric(14,3)").IsRequired();
        b.Property(x => x.Merma).HasColumnName("merma").HasColumnType("numeric(14,3)").IsRequired();
        b.Property(x => x.Fecha).HasColumnName("fecha").IsRequired();
        b.Property(x => x.CreadoEn).HasColumnName("creado_en").IsRequired();
        b.HasIndex(x => new { x.EmpresaId, x.PartidaId }).HasDatabaseName("ix_clasificacion_partida");
        b.Ignore(x => x.EventosDominio);

        b.OwnsMany(x => x.Lineas, l =>
        {
            l.ToTable("linea_clasificacion");
            l.WithOwner().HasForeignKey(x => x.ClasificacionId);
            l.HasKey(x => x.Id);
            l.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            l.Property(x => x.ClasificacionId).HasColumnName("clasificacion_id").IsRequired();
            l.Property(x => x.Orden).HasColumnName("orden").IsRequired();
            l.Property(x => x.ProductoDestinoId).HasColumnName("producto_destino_id").IsRequired();
            l.Property(x => x.Categoria).HasColumnName("categoria").HasMaxLength(80);
            l.Property(x => x.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            l.Property(x => x.LoteDestino).HasColumnName("lote_destino").HasMaxLength(80);
        });
    }
}

internal sealed class ConfiguracionRecuento : IEntityTypeConfiguration<Recuento>
{
    public void Configure(EntityTypeBuilder<Recuento> b)
    {
        b.ToTable("recuento");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(x => x.AlmacenId).HasColumnName("almacen_id").IsRequired();
        b.Property(x => x.Descripcion).HasColumnName("descripcion").HasMaxLength(200);
        b.Property(x => x.Fecha).HasColumnName("fecha").IsRequired();
        b.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(12).HasConversion<string>().IsRequired();
        b.Property(x => x.CreadoEn).HasColumnName("creado_en").IsRequired();
        b.Property(x => x.AplicadoEn).HasColumnName("aplicado_en");
        b.HasIndex(x => new { x.EmpresaId, x.AlmacenId }).HasDatabaseName("ix_recuento_almacen");
        b.Ignore(x => x.EventosDominio);

        b.OwnsMany(x => x.Lineas, l =>
        {
            l.ToTable("linea_recuento");
            l.WithOwner().HasForeignKey(x => x.RecuentoId);
            l.HasKey(x => x.Id);
            l.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            l.Property(x => x.RecuentoId).HasColumnName("recuento_id").IsRequired();
            l.Property(x => x.Orden).HasColumnName("orden").IsRequired();
            l.Property(x => x.ProductoId).HasColumnName("producto_id").IsRequired();
            l.Property(x => x.UbicacionId).HasColumnName("ubicacion_id");
            l.Property(x => x.Lote).HasColumnName("lote").HasMaxLength(80);
            l.Property(x => x.StockTeorico).HasColumnName("stock_teorico").HasColumnType("numeric(14,3)").IsRequired();
            l.Property(x => x.CantidadContada).HasColumnName("cantidad_contada").HasColumnType("numeric(14,3)");
            l.Ignore(x => x.Contada);
            l.Ignore(x => x.Diferencia);
        });
    }
}

internal sealed class ConfiguracionUbicacionDefecto : IEntityTypeConfiguration<UbicacionDefecto>
{
    public void Configure(EntityTypeBuilder<UbicacionDefecto> b)
    {
        b.ToTable("ubicacion_defecto", t => t.HasCheckConstraint("ck_ubidef_de_quien", "(producto_id IS NULL) <> (familia_id IS NULL)"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(x => x.ProductoId).HasColumnName("producto_id");
        b.Property(x => x.FamiliaId).HasColumnName("familia_id");
        b.Property(x => x.AlmacenId).HasColumnName("almacen_id").IsRequired();
        b.Property(x => x.ProveedorId).HasColumnName("proveedor_id");
        b.Property(x => x.UbicacionId).HasColumnName("ubicacion_id").IsRequired();
        b.HasIndex(x => new { x.EmpresaId, x.ProductoId, x.FamiliaId, x.AlmacenId, x.ProveedorId }).IsUnique().AreNullsDistinct(false).HasDatabaseName("ux_ubidef_clave");
        b.Ignore(x => x.EventosDominio);
    }
}

internal sealed class ConfiguracionNivelStock : IEntityTypeConfiguration<NivelStock>
{
    public void Configure(EntityTypeBuilder<NivelStock> b)
    {
        b.ToTable("nivel_stock");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(x => x.ProductoId).HasColumnName("producto_id").IsRequired();
        b.Property(x => x.AlmacenId).HasColumnName("almacen_id");
        b.Property(x => x.DesdeMes).HasColumnName("desde_mes");
        b.Property(x => x.HastaMes).HasColumnName("hasta_mes");
        b.Property(x => x.Minimo).HasColumnName("minimo").HasPrecision(18, 3).IsRequired();
        b.Property(x => x.Maximo).HasColumnName("maximo").HasPrecision(18, 3).IsRequired();
        b.Property(x => x.StockSeguridad).HasColumnName("stock_seguridad").HasPrecision(18, 3).IsRequired();
        b.Property(x => x.PuntoPedido).HasColumnName("punto_pedido").HasPrecision(18, 3);
        b.Property(x => x.PlazoEntregaDias).HasColumnName("plazo_entrega_dias");
        b.Property(x => x.Multiplo).HasColumnName("multiplo").HasPrecision(18, 3).IsRequired();
        b.Property(x => x.Reponer).HasColumnName("reponer").HasConversion<string>().HasMaxLength(12).IsRequired();
        b.Property(x => x.AlmacenOrigenId).HasColumnName("almacen_origen_id");
        b.Property(x => x.ProveedorId).HasColumnName("proveedor_id");
        b.HasIndex(x => new { x.EmpresaId, x.ProductoId, x.AlmacenId, x.DesdeMes }).IsUnique().AreNullsDistinct(false).HasDatabaseName("ux_nivel_stock_clave");
        b.Ignore(x => x.DeTemporada);
        b.Ignore(x => x.EventosDominio);
    }
}

internal sealed class RepositorioAlmacenes : IRepositorioAlmacenes
{
    private readonly InventarioDbContext _ctx;
    public RepositorioAlmacenes(InventarioDbContext ctx) => _ctx = ctx;

    public void Agregar(Almacen almacen) => _ctx.Almacenes.Add(almacen);
    public Task<Almacen?> ObtenerAsync(Guid id, CancellationToken ct = default) => _ctx.Almacenes.SingleOrDefaultAsync(a => a.Id == id, ct);
    public void AgregarUbicacion(Ubicacion ubicacion) => _ctx.Ubicaciones.Add(ubicacion);

    public async Task<IReadOnlyList<AlmacenDto>> ListarAsync(CancellationToken ct = default)
    {
        // El filtro global (compartible) ya restringe a los propios de la empresa y los compartidos del grupo.
        var lista = await _ctx.Almacenes.AsNoTracking().OrderBy(a => a.Codigo).ToListAsync(ct).ConfigureAwait(false);
        return lista.Select(AlmacenDto.Desde).ToList();
    }

    public async Task<IReadOnlyList<UbicacionDto>> ListarUbicacionesAsync(Guid? almacenId = null, CancellationToken ct = default)
    {
        var q = _ctx.Ubicaciones.AsNoTracking().AsQueryable();
        if (almacenId is { } aid)
        {
            q = q.Where(u => u.AlmacenId == aid);
        }

        var lista = await q.OrderBy(u => u.Codigo).ToListAsync(ct).ConfigureAwait(false);
        return lista.Select(UbicacionDto.Desde).ToList();
    }

    public async Task<IReadOnlyList<Ubicacion>> CargarUbicacionesAsync(Guid almacenId, CancellationToken ct = default)
    {
        return await _ctx.Ubicaciones.Where(u => u.AlmacenId == almacenId).ToListAsync(ct).ConfigureAwait(false);
    }

    public Task<Almacen?> ObtenerPorDefectoAsync(Guid empresaId, CancellationToken ct = default) =>
        // El filtro global ya deja solo los propios y los compartidos del grupo; primero los propios.
        _ctx.Almacenes.Where(a => a.Activo)
            .OrderByDescending(a => a.EmpresaId == empresaId)
            .ThenBy(a => a.Codigo)
            .FirstOrDefaultAsync(ct);
}

internal sealed class RepositorioExistencias : IRepositorioExistencias
{
    private readonly InventarioDbContext _ctx;
    public RepositorioExistencias(InventarioDbContext ctx) => _ctx = ctx;

    public async Task<Existencia?> ObtenerAsync(Guid empresaId, Guid productoId, Guid almacenId, Guid? ubicacionId, string? lote, CancellationToken ct = default)
    {
        // Primero la que ya lleva esta unidad de trabajo (p. ej. creada por un movimiento anterior sin guardar).
        var local = _ctx.Existencias.Local.FirstOrDefault(e => e.EmpresaId == empresaId && e.ProductoId == productoId
            && e.AlmacenId == almacenId && e.UbicacionId == ubicacionId && string.Equals(e.Lote, lote, StringComparison.Ordinal));
        return local ?? await _ctx.Existencias.FirstOrDefaultAsync(e => e.EmpresaId == empresaId && e.ProductoId == productoId
            && e.AlmacenId == almacenId && e.UbicacionId == ubicacionId && e.Lote == lote, ct).ConfigureAwait(false);
    }

    public void Agregar(Existencia existencia) => _ctx.Existencias.Add(existencia);

    public async Task<IReadOnlyList<Existencia>> CargarPorProductoAsync(Guid empresaId, Guid productoId, Guid? almacenId, CancellationToken ct = default)
    {
        var consulta = _ctx.Existencias.Where(e => e.EmpresaId == empresaId && e.ProductoId == productoId);
        if (almacenId is { } aid)
        {
            consulta = consulta.Where(e => e.AlmacenId == aid);
        }

        // Las ya seguidas conservan sus valores en memoria; se suman las añadidas en esta unidad de trabajo.
        var cargadas = await consulta.ToListAsync(ct).ConfigureAwait(false);
        var vistas = new HashSet<Existencia>(cargadas, ReferenceEqualityComparer.Instance);
        var nuevas = _ctx.Existencias.Local
            .Where(e => e.EmpresaId == empresaId && e.ProductoId == productoId && (almacenId == null || e.AlmacenId == almacenId) && !vistas.Contains(e))
            .ToList();
        return [.. cargadas, .. nuevas];
    }

    public Task<IReadOnlyList<ExistenciaDto>> ListarPorProductoAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) =>
        ProyectarAsync(_ctx.Existencias.AsNoTracking().Where(e => e.EmpresaId == empresaId && e.ProductoId == productoId), ct);

    public Task<IReadOnlyList<ExistenciaDto>> ListarPorAlmacenAsync(Guid empresaId, Guid almacenId, CancellationToken ct = default) =>
        ProyectarAsync(_ctx.Existencias.AsNoTracking().Where(e => e.EmpresaId == empresaId && e.AlmacenId == almacenId), ct);

    public Task<IReadOnlyList<ExistenciaDto>> ListarPorLoteAsync(Guid empresaId, Guid productoId, string lote, CancellationToken ct = default) =>
        ProyectarAsync(_ctx.Existencias.AsNoTracking().Where(e => e.EmpresaId == empresaId && e.ProductoId == productoId && e.Lote == lote && e.Cantidad != 0m), ct);

    private async Task<IReadOnlyList<ExistenciaDto>> ProyectarAsync(IQueryable<Existencia> origen, CancellationToken ct)
    {
        var consulta =
            from e in origen
            join a in _ctx.Almacenes.AsNoTracking() on e.AlmacenId equals a.Id
            join u in _ctx.Ubicaciones.AsNoTracking() on e.UbicacionId equals u.Id into uj
            from u in uj.DefaultIfEmpty()
            select new ExistenciaDto(e.ProductoId, e.AlmacenId, a.Nombre, e.UbicacionId, u != null ? u.Codigo : null, e.Cantidad, e.Lote);
        return await consulta.ToListAsync(ct).ConfigureAwait(false);
    }
}

internal sealed class RepositorioRecuentos : IRepositorioRecuentos
{
    private readonly InventarioDbContext _ctx;
    public RepositorioRecuentos(InventarioDbContext ctx) => _ctx = ctx;

    public void Agregar(Recuento recuento) => _ctx.Recuentos.Add(recuento);

    public Task<Recuento?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _ctx.Recuentos.FirstOrDefaultAsync(r => r.EmpresaId == empresaId && r.Id == id, ct);

    public async Task<IReadOnlyList<Recuento>> ListarAsync(Guid empresaId, Guid? almacenId, CancellationToken ct = default)
    {
        var q = _ctx.Recuentos.AsNoTracking().Where(r => r.EmpresaId == empresaId);
        if (almacenId is { } aid)
        {
            q = q.Where(r => r.AlmacenId == aid);
        }

        return await q.OrderByDescending(r => r.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
    }
}

internal sealed class RepositorioReservas : IRepositorioReservas
{
    private readonly InventarioDbContext _ctx;
    public RepositorioReservas(InventarioDbContext ctx) => _ctx = ctx;

    public void Agregar(ReservaStock reserva) => _ctx.Reservas.Add(reserva);

    public Task<ReservaStock?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _ctx.Reservas.FirstOrDefaultAsync(r => r.EmpresaId == empresaId && r.Id == id, ct);

    public async Task<IReadOnlyDictionary<Guid, decimal>> ReservadoActivoPorAlmacenAsync(Guid empresaId, Guid productoId, CancellationToken ct = default)
    {
        var filas = await _ctx.Reservas.AsNoTracking()
            .Where(r => r.EmpresaId == empresaId && r.ProductoId == productoId && r.Estado == EstadoReserva.Activa)
            .GroupBy(r => r.AlmacenId)
            .Select(g => new { AlmacenId = g.Key, Reservado = g.Sum(x => x.Cantidad) })
            .ToListAsync(ct).ConfigureAwait(false);
        return filas.ToDictionary(f => f.AlmacenId, f => f.Reservado);
    }

    public async Task<IReadOnlyList<ReservaStock>> ListarActivasPorOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default)
    {
        var lista = await _ctx.Reservas
            .Where(r => r.EmpresaId == empresaId && r.OrigenTipo == origenTipo && r.OrigenId == origenId && r.Estado == EstadoReserva.Activa)
            .ToListAsync(ct).ConfigureAwait(false);
        return lista;
    }

    public async Task<IReadOnlyList<ReservaStockDto>> ListarAsync(Guid empresaId, string? estado, Guid? productoId, CancellationToken ct = default)
    {
        var origen = _ctx.Reservas.AsNoTracking().Where(r => r.EmpresaId == empresaId);
        if (productoId is { } p)
        {
            origen = origen.Where(r => r.ProductoId == p);
        }

        if (!string.IsNullOrWhiteSpace(estado) && Enum.TryParse<EstadoReserva>(estado, ignoreCase: true, out var e))
        {
            origen = origen.Where(r => r.Estado == e);
        }

        var consulta =
            from r in origen
            join a in _ctx.Almacenes.AsNoTracking() on r.AlmacenId equals a.Id into aj
            from a in aj.DefaultIfEmpty()
            orderby r.CreadoEn descending
            select new ReservaStockDto(r.Id, r.ProductoId, r.AlmacenId, a != null ? a.Nombre : "—", r.UbicacionId, r.Lote,
                r.Cantidad, r.OrigenTipo, r.OrigenId, r.Referencia, r.Estado.ToString(), r.CreadoEn);
        return await consulta.ToListAsync(ct).ConfigureAwait(false);
    }
}

internal sealed class RepositorioMovimientos : IRepositorioMovimientos
{
    private readonly InventarioDbContext _ctx;
    public RepositorioMovimientos(InventarioDbContext ctx) => _ctx = ctx;

    public void Agregar(MovimientoInventario movimiento) => _ctx.Movimientos.Add(movimiento);

    public async Task<IReadOnlyList<MovimientoDto>> ListarPorProductoAsync(Guid empresaId, Guid productoId, CancellationToken ct = default)
    {
        var lista = await _ctx.Movimientos.AsNoTracking()
            .Where(m => m.EmpresaId == empresaId && m.ProductoId == productoId)
            .OrderByDescending(m => m.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
        return lista.Select(Proyectar).ToList();
    }

    public async Task<IReadOnlyList<MovimientoDto>> ListarPorLoteAsync(Guid empresaId, Guid productoId, string lote, CancellationToken ct = default)
    {
        var lista = await _ctx.Movimientos.AsNoTracking()
            .Where(m => m.EmpresaId == empresaId && m.ProductoId == productoId && m.Lote == lote)
            .OrderByDescending(m => m.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
        return lista.Select(Proyectar).ToList();
    }

    public async Task<IReadOnlyList<MovimientoDto>> ListarParaKardexAsync(Guid empresaId, Guid productoId, Guid? almacenId, string? lote, CancellationToken ct = default)
    {
        var q = _ctx.Movimientos.AsNoTracking().Where(m => m.EmpresaId == empresaId && m.ProductoId == productoId);
        if (almacenId is { } aid)
        {
            q = q.Where(m => m.AlmacenId == aid);
        }

        if (!string.IsNullOrWhiteSpace(lote))
        {
            q = q.Where(m => m.Lote == lote);
        }

        var lista = await q.OrderBy(m => m.Fecha).ThenBy(m => m.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
        return lista.Select(Proyectar).ToList();
    }

    public async Task<IReadOnlyList<MovimientoDto>> ListarVentasPorReferenciaAsync(Guid empresaId, Guid productoId, string referencia, CancellationToken ct = default)
    {
        var lista = await _ctx.Movimientos.AsNoTracking()
            .Where(m => m.EmpresaId == empresaId && m.ProductoId == productoId && m.Referencia == referencia
                && (m.Tipo == TipoMovimientoInventario.Venta || m.Tipo == TipoMovimientoInventario.DevolucionVenta))
            .OrderBy(m => m.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
        return lista.Select(Proyectar).ToList();
    }

    private static MovimientoDto Proyectar(MovimientoInventario m) =>
        new(m.Id, m.ProductoId, m.AlmacenId, m.UbicacionId, m.Tipo.ToString(), m.Cantidad, m.Fecha, m.Motivo, m.Referencia, m.Lote, m.CreadoEn);
}

/// <summary>Consumos internos: los movimientos de tipo Consumo y sus anulaciones.</summary>
internal sealed class RepositorioConsumos : IRepositorioConsumos
{
    private readonly InventarioDbContext _ctx;
    public RepositorioConsumos(InventarioDbContext ctx) => _ctx = ctx;

    public Task<MovimientoInventario?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _ctx.Movimientos.AsNoTracking().SingleOrDefaultAsync(m => m.EmpresaId == empresaId && m.Id == id, ct);

    public Task<bool> EstaAnuladoAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _ctx.Movimientos.AnyAsync(m => m.EmpresaId == empresaId && m.AnulaMovimientoId == id, ct);

    public async Task<IReadOnlyList<FilaConsumo>> ListarAsync(Guid empresaId, FiltroConsumos filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var consumos = EntreFechas(empresaId, filtro.Desde, filtro.Hasta).Where(m => m.AnulaMovimientoId == null
            && (filtro.CentroCosteId == null || m.CentroCosteId == filtro.CentroCosteId)
            && (!filtro.SinCentro || m.CentroCosteId == null)
            && (filtro.ProyectoId == null || m.ProyectoId == filtro.ProyectoId)
            && (filtro.ProductoId == null || m.ProductoId == filtro.ProductoId)
            && (filtro.AlmacenId == null || m.AlmacenId == filtro.AlmacenId));
        var filas = await (
                from m in consumos
                join a in _ctx.Almacenes.AsNoTracking() on m.AlmacenId equals a.Id into almacenes
                from a in almacenes.DefaultIfEmpty()
                join x in _ctx.Movimientos.AsNoTracking() on m.Id equals x.AnulaMovimientoId into anulaciones
                from x in anulaciones.DefaultIfEmpty()
                orderby m.Fecha descending, m.CreadoEn descending
                select new { Movimiento = m, Almacen = a == null ? null : a.Nombre, AnuladoEl = x == null ? (DateOnly?)null : x.Fecha })
            .ToListAsync(ct).ConfigureAwait(false);
        return filas.Select(f => new FilaConsumo(f.Movimiento, f.Almacen ?? "(almacén)", f.AnuladoEl)).ToList();
    }

    public async Task<IReadOnlyList<TotalCentroConsumo>> TotalesPorCentroAsync(Guid empresaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default)
    {
        // Lo que consume un centro con artículos cuya compra ya cargó él no cambia nada.
        var traspasos = await EntreFechas(empresaId, desde, hasta).Where(m => m.CentroCosteId != m.CentroOrigenId)
            .GroupBy(m => new { m.CentroCosteId, m.CentroOrigenId })
            // Cada consumo se redondea a céntimos, como en el listado y en el asiento.
            .Select(g => new { g.Key.CentroCosteId, g.Key.CentroOrigenId, Importe = g.Sum(m => -Math.Round(m.Cantidad * (m.CosteUnitario ?? 0m), 2)) })
            .ToListAsync(ct).ConfigureAwait(false);
        return traspasos.SelectMany(t => new[] { (Centro: t.CentroCosteId, t.Importe), (Centro: t.CentroOrigenId, Importe: -t.Importe) })
            .GroupBy(x => x.Centro)
            .Select(g => new TotalCentroConsumo(g.Key, g.Sum(x => x.Importe)))
            .Where(t => t.Importe != 0m).ToList();
    }

    private IQueryable<MovimientoInventario> EntreFechas(Guid empresaId, DateOnly? desde, DateOnly? hasta) =>
        _ctx.Movimientos.AsNoTracking().Where(m => m.EmpresaId == empresaId && m.Tipo == TipoMovimientoInventario.Consumo
            && (desde == null || m.Fecha >= desde) && (hasta == null || m.Fecha <= hasta));
}

internal sealed class RepositorioNivelesStock : IRepositorioNivelesStock
{
    private readonly InventarioDbContext _ctx;
    public RepositorioNivelesStock(InventarioDbContext ctx) => _ctx = ctx;

    public void Agregar(NivelStock nivel) => _ctx.NivelesStock.Add(nivel);

    public void Quitar(NivelStock nivel) => _ctx.NivelesStock.Remove(nivel);

    public async Task<IReadOnlyList<NivelStock>> CargarAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) =>
        await _ctx.NivelesStock.Where(n => n.EmpresaId == empresaId && n.ProductoId == productoId).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<NivelStock>> ListarAsync(Guid empresaId, Guid? productoId = null, CancellationToken ct = default) =>
        await _ctx.NivelesStock.AsNoTracking().Where(n => n.EmpresaId == empresaId && (productoId == null || n.ProductoId == productoId)).ToListAsync(ct).ConfigureAwait(false);
}

internal sealed class RepositorioUbicacionesDefecto : IRepositorioUbicacionesDefecto
{
    private readonly InventarioDbContext _ctx;
    public RepositorioUbicacionesDefecto(InventarioDbContext ctx) => _ctx = ctx;

    public void Agregar(UbicacionDefecto regla) => _ctx.UbicacionesDefecto.Add(regla);

    public void Quitar(UbicacionDefecto regla) => _ctx.UbicacionesDefecto.Remove(regla);

    public async Task<IReadOnlyList<UbicacionDefecto>> CargarAsync(Guid empresaId, Guid? productoId, Guid? familiaId, CancellationToken ct = default) =>
        await _ctx.UbicacionesDefecto.Where(r => r.EmpresaId == empresaId && r.ProductoId == productoId && r.FamiliaId == familiaId).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<UbicacionDefecto>> DeAlmacenAsync(Guid empresaId, Guid almacenId, Guid productoId, CancellationToken ct = default) =>
        await _ctx.UbicacionesDefecto.AsNoTracking()
            .Where(r => r.EmpresaId == empresaId && r.AlmacenId == almacenId && (r.ProductoId == productoId || r.ProductoId == null))
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<UbicacionDefectoDto>> ListarAsync(Guid empresaId, Guid? productoId, IReadOnlyCollection<Guid> familiaIds, CancellationToken ct = default)
    {
        var familias = familiaIds.ToList();
        var consulta =
            from r in _ctx.UbicacionesDefecto.AsNoTracking().Where(r => r.EmpresaId == empresaId
                && ((productoId != null && r.ProductoId == productoId) || (r.FamiliaId != null && familias.Contains(r.FamiliaId.Value))))
            join a in _ctx.Almacenes.AsNoTracking() on r.AlmacenId equals a.Id
            join u in _ctx.Ubicaciones.AsNoTracking() on r.UbicacionId equals u.Id
            orderby a.Codigo, r.ProveedorId == null ? 0 : 1, u.Codigo
            select new UbicacionDefectoDto(r.Id, r.ProductoId, r.AlmacenId, a.Nombre, r.ProveedorId, r.UbicacionId, u.Codigo, r.FamiliaId, u.Nombre);
        return await consulta.ToListAsync(ct).ConfigureAwait(false);
    }
}

internal sealed class RepositorioLotes : IRepositorioLotes
{
    private readonly InventarioDbContext _ctx;
    public RepositorioLotes(InventarioDbContext ctx) => _ctx = ctx;

    public void Agregar(Lote lote) => _ctx.Lotes.Add(lote);

    // Primero la que ya lleva esta unidad de trabajo: dos líneas de un documento pueden traer el mismo lote nuevo.
    public async Task<Lote?> ObtenerAsync(Guid empresaId, Guid productoId, string codigo, CancellationToken ct = default) =>
        _ctx.Lotes.Local.FirstOrDefault(l => l.EmpresaId == empresaId && l.ProductoId == productoId && string.Equals(l.Codigo, codigo, StringComparison.Ordinal))
        ?? await _ctx.Lotes.FirstOrDefaultAsync(l => l.EmpresaId == empresaId && l.ProductoId == productoId && l.Codigo == codigo, ct).ConfigureAwait(false);

    public Task<Lote?> ObtenerPorIdAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _ctx.Lotes.FirstOrDefaultAsync(l => l.EmpresaId == empresaId && l.Id == id, ct);

    public async Task<IReadOnlyDictionary<string, FechasLote>> FechasAsync(Guid empresaId, Guid productoId, CancellationToken ct = default)
    {
        var fichas = await _ctx.Lotes.AsNoTracking()
            .Where(l => l.EmpresaId == empresaId && l.ProductoId == productoId)
            .Select(l => new { l.Codigo, l.Caducidad, l.FechaAlta })
            .ToListAsync(ct).ConfigureAwait(false);
        var resultado = fichas.ToDictionary(f => f.Codigo, f => new FechasLote(f.Caducidad, f.FechaAlta), StringComparer.Ordinal);

        // Los que ha dado de alta o corregido esta unidad de trabajo, que aún no están guardados.
        foreach (var l in _ctx.Lotes.Local.Where(l => l.EmpresaId == empresaId && l.ProductoId == productoId))
        {
            resultado[l.Codigo] = new FechasLote(l.Caducidad, l.FechaAlta);
        }

        return resultado;
    }

    public async Task<IReadOnlyList<LoteStockDto>> ListarConStockAsync(Guid empresaId, Guid? productoId, Guid? almacenId, DateOnly? caducaHasta, CancellationToken ct = default)
    {
        // Stock por (artículo, lote): suma de existencias con lote y cantidad > 0.
        var consulta = _ctx.Existencias.AsNoTracking()
            .Where(e => e.EmpresaId == empresaId && e.Lote != null && e.Cantidad > 0m);
        if (productoId is { } pid)
        {
            consulta = consulta.Where(e => e.ProductoId == pid);
        }

        if (almacenId is { } aid)
        {
            consulta = consulta.Where(e => e.AlmacenId == aid);
        }

        var stock = await consulta
            .GroupBy(e => new { e.ProductoId, e.Lote })
            .Select(g => new { g.Key.ProductoId, Lote = g.Key.Lote!, Stock = g.Sum(x => x.Cantidad) })
            .ToListAsync(ct).ConfigureAwait(false);
        if (stock.Count == 0)
        {
            return [];
        }

        // Caducidad desde la ficha maestra del lote (puede no existir en lotes antiguos).
        var fichas = await _ctx.Lotes.AsNoTracking()
            .Where(l => l.EmpresaId == empresaId && (productoId == null || l.ProductoId == productoId))
            .ToListAsync(ct).ConfigureAwait(false);
        var porClave = fichas.ToDictionary(f => (f.ProductoId, f.Codigo));

        IEnumerable<LoteStockDto> filas = stock.Select(s =>
        {
            var f = porClave.GetValueOrDefault((s.ProductoId, s.Lote));
            return new LoteStockDto(s.ProductoId, s.Lote, f?.Caducidad, s.Stock, f?.Id, f?.FechaAlta, f?.FechaFabricacion, f?.Origen, f?.LoteProveedor, f?.Observaciones);
        });

        if (caducaHasta is { } hasta)
        {
            filas = filas.Where(f => f.Caducidad is { } c && c <= hasta);
        }

        // FEFO: antes lo que antes caduca; los sin caducidad, al final.
        return filas
            .OrderBy(f => f.Caducidad is null ? 1 : 0)
            .ThenBy(f => f.Caducidad)
            .ThenBy(f => f.Lote, StringComparer.Ordinal)
            .ToList();
    }
}

internal sealed class RepositorioFincas : IRepositorioFincas
{
    private readonly InventarioDbContext _ctx;
    public RepositorioFincas(InventarioDbContext ctx) => _ctx = ctx;

    public void Agregar(Finca finca) => _ctx.Fincas.Add(finca);

    public Task<Finca?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _ctx.Fincas.FirstOrDefaultAsync(f => f.EmpresaId == empresaId && f.Id == id, ct);

    public Task<bool> ExisteCodigoAsync(Guid empresaId, string codigo, CancellationToken ct = default) =>
        _ctx.Fincas.AnyAsync(f => f.EmpresaId == empresaId && f.Codigo == codigo, ct);

    public async Task<IReadOnlyList<FincaDto>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var lista = await _ctx.Fincas.AsNoTracking().Where(f => f.EmpresaId == empresaId).OrderBy(f => f.Codigo).ToListAsync(ct).ConfigureAwait(false);
        return lista.Select(FincaDto.Desde).ToList();
    }
}

internal sealed class RepositorioPartidas : IRepositorioPartidas
{
    private readonly InventarioDbContext _ctx;
    public RepositorioPartidas(InventarioDbContext ctx) => _ctx = ctx;

    public void Agregar(Partida partida) => _ctx.Partidas.Add(partida);

    public Task<bool> ExisteCodigoAsync(Guid empresaId, string codigo, CancellationToken ct = default) =>
        _ctx.Partidas.AnyAsync(p => p.EmpresaId == empresaId && p.Codigo == codigo, ct);

    public async Task<PartidaDto?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var consulta =
            from p in _ctx.Partidas.AsNoTracking().Where(p => p.EmpresaId == empresaId && p.Id == id)
            join f in _ctx.Fincas.AsNoTracking() on p.FincaId equals f.Id into fj
            from f in fj.DefaultIfEmpty()
            select new PartidaDto(p.Id, p.Codigo, p.ProductoId, p.FincaId, f != null ? f.Nombre : null, p.Cultivo, p.FechaRecoleccion, p.Campania, p.Observaciones);
        return await consulta.FirstOrDefaultAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PartidaDto>> ListarAsync(Guid empresaId, Guid? fincaId, CancellationToken ct = default)
    {
        var consulta =
            from p in _ctx.Partidas.AsNoTracking().Where(p => p.EmpresaId == empresaId && (fincaId == null || p.FincaId == fincaId))
            join f in _ctx.Fincas.AsNoTracking() on p.FincaId equals f.Id into fj
            from f in fj.DefaultIfEmpty()
            orderby p.CreadoEn descending
            select new PartidaDto(p.Id, p.Codigo, p.ProductoId, p.FincaId, f != null ? f.Nombre : null, p.Cultivo, p.FechaRecoleccion, p.Campania, p.Observaciones);
        return await consulta.ToListAsync(ct).ConfigureAwait(false);
    }
}

internal sealed class RepositorioClasificaciones : IRepositorioClasificaciones
{
    private readonly InventarioDbContext _ctx;
    public RepositorioClasificaciones(InventarioDbContext ctx) => _ctx = ctx;

    public void Agregar(Clasificacion clasificacion) => _ctx.Clasificaciones.Add(clasificacion);

    public async Task<IReadOnlyList<ClasificacionDto>> ListarPorPartidaAsync(Guid empresaId, Guid partidaId, CancellationToken ct = default)
    {
        var lista = await _ctx.Clasificaciones.AsNoTracking().Include(c => c.Lineas)
            .Where(c => c.EmpresaId == empresaId && c.PartidaId == partidaId)
            .OrderByDescending(c => c.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
        return lista.Select(ClasificacionDto.Desde).ToList();
    }
}

/// <summary>Factoría en tiempo de diseño para migraciones.</summary>
public sealed class InventarioDbContextFactory : IDesignTimeDbContextFactory<InventarioDbContext>
{
    public InventarioDbContext CreateDbContext(string[] args)
    {
        var conexion = Environment.GetEnvironmentVariable("ALXOR_MIGRACIONES_CONEXION")
            ?? "Host=localhost;Port=5432;Database=alxor;Username=postgres;Password=postgres";
        var opciones = new DbContextOptionsBuilder<InventarioDbContext>().UseNpgsql(conexion).Options;
        return new InventarioDbContext(opciones, new PublicadorInactivo(), new ContextoVacio());
    }

    private sealed class PublicadorInactivo : IPublicadorEventos
    {
        public Task PublicarAsync(IReadOnlyCollection<IEventoDominio> eventos, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class ContextoVacio : IContextoEmpresa
    {
        public Guid? EmpresaId => null;
    }
}
