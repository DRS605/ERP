using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Persistencia;
using AlxorCore.Nucleo.Tiempo;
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
    public DbSet<AlmacenPrincipal> AlmacenesPrincipales => Set<AlmacenPrincipal>();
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
    public DbSet<MotivoAlmacen> MotivosAlmacen => Set<MotivoAlmacen>();
    public DbSet<DocumentoAlmacen> DocumentosAlmacen => Set<DocumentoAlmacen>();
    public DbSet<MensajeSalida> MensajesSalida => Set<MensajeSalida>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Esquema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InventarioDbContext).Assembly);
        AplicarFiltroMultiempresa(modelBuilder);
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
        b.Property(x => x.VenceEl).HasColumnName("vence_el");
        b.Property(x => x.ClienteId).HasColumnName("cliente_id");
        b.Property(x => x.Observaciones).HasColumnName("observaciones").HasMaxLength(ReservaStock.LongitudMaximaObservaciones);
        b.Property(x => x.UsuarioId).HasColumnName("usuario_id");
        b.Property(x => x.ResueltaPor).HasColumnName("resuelta_por");
        b.Property(x => x.Servido).HasColumnName("servido").HasColumnType("numeric(14,3)").HasDefaultValue(0m).IsRequired();
        b.Property(x => x.DocumentoId).HasColumnName("documento_id");
        b.HasIndex(x => new { x.EmpresaId, x.ProductoId, x.AlmacenId, x.Estado }).HasDatabaseName("ix_reserva_producto_almacen_estado");
        b.HasIndex(x => new { x.EmpresaId, x.CreadoEn }).HasDatabaseName("ix_reserva_empresa_creada");
        b.HasIndex(x => x.OrigenId).HasFilter("origen_id IS NOT NULL").HasDatabaseName("ix_reserva_origen");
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
        b.Property(x => x.OperacionId).HasColumnName("operacion_id");
        b.Property(x => x.CosteEstimado).HasColumnName("coste_estimado").IsRequired();
        b.Property(x => x.UsuarioId).HasColumnName("usuario_id");
        b.Property(x => x.OrigenTipo).HasColumnName("origen_tipo").HasMaxLength(OrigenesMovimiento.LongitudMaxima);
        b.Property(x => x.OrigenId).HasColumnName("origen_id");
        b.Property(x => x.CreadoEn).HasColumnName("creado_en").IsRequired();
        b.HasIndex(x => new { x.EmpresaId, x.ProductoId }).HasDatabaseName("ix_movimiento_empresa_producto");
        b.HasIndex(x => new { x.EmpresaId, x.Tipo, x.Fecha }).HasDatabaseName("ix_movimiento_empresa_tipo_fecha");
        b.HasIndex(x => new { x.EmpresaId, x.Fecha }).HasDatabaseName("ix_movimiento_empresa_fecha");
        b.HasIndex(x => x.OrigenId).HasFilter("origen_id IS NOT NULL").HasDatabaseName("ix_movimiento_origen");
        b.HasIndex(x => x.OperacionId).HasFilter("operacion_id IS NOT NULL").HasDatabaseName("ix_movimiento_operacion");
        // Un movimiento se anula una sola vez, aunque se pida dos a la vez.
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

        b.OwnsMany(x => x.Bloqueos, l =>
        {
            l.ToTable("lote_bloqueo");
            l.WithOwner().HasForeignKey(x => x.LoteId);
            l.HasKey(x => x.Id);
            l.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            l.Property(x => x.LoteId).HasColumnName("lote_id").IsRequired();
            l.Property(x => x.Tipo).HasColumnName("tipo").HasMaxLength(12).HasConversion<string>().IsRequired();
            l.Property(x => x.Motivo).HasColumnName("motivo").HasMaxLength(BloqueoLote.LongitudMaximaMotivo).IsRequired();
            l.Property(x => x.Desde).HasColumnName("desde").IsRequired();
            l.Property(x => x.Hasta).HasColumnName("hasta");
            l.Property(x => x.UsuarioId).HasColumnName("usuario_id");
            l.Property(x => x.CreadoEn).HasColumnName("creado_en").IsRequired();
            l.Property(x => x.LevantadoEn).HasColumnName("levantado_en");
            l.Property(x => x.LevantadoPor).HasColumnName("levantado_por");
            l.Property(x => x.Resultado).HasColumnName("resultado").HasMaxLength(BloqueoLote.LongitudMaximaMotivo);
            l.HasIndex(x => x.LoteId).HasDatabaseName("ix_lote_bloqueo_lote");
        });
        b.Navigation(x => x.Bloqueos).UsePropertyAccessMode(PropertyAccessMode.Field);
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
        b.Property(x => x.Ejercicio).HasColumnName("ejercicio").IsRequired();
        b.Property(x => x.Numero).HasColumnName("numero").IsRequired();
        b.Property(x => x.NumeroCompleto).HasColumnName("numero_completo").HasMaxLength(20).IsRequired();
        b.Property(x => x.Alcance).HasColumnName("alcance").HasMaxLength(Recuento.LongitudMaximaAlcance);
        b.Property(x => x.Ciego).HasColumnName("ciego").IsRequired();
        b.Property(x => x.AlmacenEnMarcha).HasColumnName("almacen_en_marcha").IsRequired();
        b.Property(x => x.CreadoPor).HasColumnName("creado_por");
        b.Property(x => x.CreadoEn).HasColumnName("creado_en").IsRequired();
        b.Property(x => x.AplicadoPor).HasColumnName("aplicado_por");
        b.Property(x => x.AplicadoEn).HasColumnName("aplicado_en");
        b.Property(x => x.RegularizacionId).HasColumnName("regularizacion_id");
        b.Property(x => x.SinContarACero).HasColumnName("sin_contar_a_cero").IsRequired();
        b.Ignore(x => x.EnCurso);
        b.Ignore(x => x.SinVerTeorico);
        b.HasIndex(x => new { x.EmpresaId, x.AlmacenId }).HasDatabaseName("ix_recuento_almacen");
        b.HasIndex(x => new { x.EmpresaId, x.Ejercicio, x.Numero }).IsUnique().HasDatabaseName("ux_recuento_numero");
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
            l.Property(x => x.ConteoAnterior).HasColumnName("conteo_anterior").HasColumnType("numeric(14,3)");
            l.Property(x => x.Anadida).HasColumnName("anadida").IsRequired();
            l.Property(x => x.Caducidad).HasColumnName("caducidad");
            l.Property(x => x.ContadoPor).HasColumnName("contado_por");
            l.Property(x => x.ContadoEn).HasColumnName("contado_en");
            l.Property(x => x.Observaciones).HasColumnName("observaciones").HasMaxLength(LineaRecuento.LongitudMaximaObservaciones);
            l.Property(x => x.CosteUnitario).HasColumnName("coste_unitario").HasColumnType("numeric(18,4)");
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

    public Task<IReadOnlyList<ExistenciaDto>> ListarPorProductosAsync(Guid empresaId, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default) =>
        ProyectarAsync(_ctx.Existencias.AsNoTracking().Where(e => e.EmpresaId == empresaId && productoIds.Contains(e.ProductoId)), ct);

    public Task<IReadOnlyList<ExistenciaDto>> ListarPorAlmacenAsync(Guid empresaId, Guid almacenId, CancellationToken ct = default) =>
        ProyectarAsync(_ctx.Existencias.AsNoTracking().Where(e => e.EmpresaId == empresaId && e.AlmacenId == almacenId), ct);

    public Task<IReadOnlyList<ExistenciaDto>> ListarPorLoteAsync(Guid empresaId, Guid productoId, string lote, CancellationToken ct = default) =>
        ProyectarAsync(_ctx.Existencias.AsNoTracking().Where(e => e.EmpresaId == empresaId && e.ProductoId == productoId && e.Lote == lote && e.Cantidad != 0m), ct);

    public async Task<IReadOnlyList<ExistenciaDto>> ListarPorAlmacenEnFechaAsync(Guid empresaId, Guid almacenId, DateOnly fecha, CancellationToken ct = default)
    {
        var ahora = await ListarPorAlmacenAsync(empresaId, almacenId, ct).ConfigureAwait(false);
        var despues = await _ctx.Movimientos.AsNoTracking().Where(m => m.EmpresaId == empresaId && m.AlmacenId == almacenId && m.Fecha > fecha)
            .GroupBy(m => new { m.ProductoId, m.UbicacionId, m.Lote }).Select(g => new { g.Key.ProductoId, g.Key.UbicacionId, g.Key.Lote, Cantidad = g.Sum(m => m.Cantidad) }).ToListAsync(ct).ConfigureAwait(false);
        if (despues.Count == 0)
        {
            return ahora.Where(e => e.Cantidad != 0m).ToList();
        }

        var almacen = await _ctx.Almacenes.AsNoTracking().Where(a => a.Id == almacenId).Select(a => a.Nombre).FirstOrDefaultAsync(ct).ConfigureAwait(false) ?? string.Empty;
        var codigos = await _ctx.Ubicaciones.AsNoTracking().Where(u => u.AlmacenId == almacenId).ToDictionaryAsync(u => u.Id, u => u.Codigo, ct).ConfigureAwait(false);
        return ahora.Select(e => (Sitio: (e.ProductoId, e.UbicacionId, e.Lote), e.Cantidad)).Concat(despues.Select(m => (Sitio: (m.ProductoId, m.UbicacionId, m.Lote), Cantidad: -m.Cantidad)))
            .GroupBy(x => x.Sitio).Select(g => new ExistenciaDto(g.Key.ProductoId, almacenId, almacen, g.Key.UbicacionId, g.Key.UbicacionId is { } u ? codigos.GetValueOrDefault(u) : null, g.Sum(x => x.Cantidad), g.Key.Lote))
            .Where(e => e.Cantidad != 0m).ToList();
    }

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

internal sealed class RepositorioReservas : IRepositorioReservas
{
    private readonly InventarioDbContext _ctx;
    private readonly IReloj _reloj;

    public RepositorioReservas(InventarioDbContext ctx, IReloj reloj)
    {
        _ctx = ctx;
        _reloj = reloj;
    }

    public void Agregar(ReservaStock reserva) => _ctx.Reservas.Add(reserva);

    public Task<ReservaStock?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _ctx.Reservas.FirstOrDefaultAsync(r => r.EmpresaId == empresaId && r.Id == id, ct);

    public Task BloquearAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) => _ctx.BloquearAsync($"reserva:{empresaId:N}:{productoId:N}", ct);

    public async Task<IReadOnlyList<ReservaStock>> VivasAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) =>
        await Vivas(_ctx, empresaId, _reloj.Hoy).Where(r => r.ProductoId == productoId).OrderBy(r => r.CreadoEn).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<ReservaStock>> VivasDeVariosAsync(Guid empresaId, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default) =>
        await Vivas(_ctx, empresaId, _reloj.Hoy).Where(r => productoIds.Contains(r.ProductoId)).OrderBy(r => r.CreadoEn).ToListAsync(ct).ConfigureAwait(false);

    /// <summary>Las que apartan mercancía ese día: activas y sin vencer.</summary>
    internal static IQueryable<ReservaStock> Vivas(InventarioDbContext ctx, Guid empresaId, DateOnly hoy) =>
        ctx.Reservas.AsNoTracking().Where(r => r.EmpresaId == empresaId && r.Estado == EstadoReserva.Activa && (r.VenceEl == null || r.VenceEl >= hoy));

    public async Task<IReadOnlyList<ReservaStock>> ListarActivasPorOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default)
    {
        var lista = await _ctx.Reservas
            .Where(r => r.EmpresaId == empresaId && r.OrigenTipo == origenTipo && r.OrigenId == origenId && r.Estado == EstadoReserva.Activa)
            .ToListAsync(ct).ConfigureAwait(false);
        return lista;
    }

    public async Task<(IReadOnlyList<FilaReserva> Reservas, bool HayMas)> BuscarAsync(Guid empresaId, FiltroReservas filtro, int maximo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var hoy = _reloj.Hoy;
        var reservas = _ctx.Reservas.AsNoTracking().Where(r => r.EmpresaId == empresaId && (filtro.ProductoId == null || r.ProductoId == filtro.ProductoId)
            && (filtro.AlmacenId == null || r.AlmacenId == filtro.AlmacenId) && (filtro.ClienteId == null || r.ClienteId == filtro.ClienteId)
            && (filtro.DePedido == null || (r.OrigenTipo == ReservaStock.DePedidoVenta) == filtro.DePedido));
        if (string.Equals(filtro.Estado, FiltroReservas.Pendiente, StringComparison.OrdinalIgnoreCase))
        {
            reservas = reservas.Where(r => r.Estado == EstadoReserva.Activa);
        }
        else if (string.Equals(filtro.Estado, ReservaStockDto.Vencida, StringComparison.OrdinalIgnoreCase))
        {
            reservas = reservas.Where(r => r.Estado == EstadoReserva.Activa && r.VenceEl < hoy);
        }
        else if (Enum.TryParse<EstadoReserva>(filtro.Estado, ignoreCase: true, out var estado))
        {
            reservas = reservas.Where(r => r.Estado == estado && (estado != EstadoReserva.Activa || r.VenceEl == null || r.VenceEl >= hoy));
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = PatronBusqueda(filtro.Texto);
            var articulos = filtro.ArticulosDelTexto.ToList();
            reservas = reservas.Where(r => articulos.Contains(r.ProductoId) || (r.Lote != null && EF.Functions.ILike(r.Lote, patron, "\\"))
                || (r.Referencia != null && EF.Functions.ILike(r.Referencia, patron, "\\")) || (r.Observaciones != null && EF.Functions.ILike(r.Observaciones, patron, "\\")));
        }

        var filas = await (from r in reservas.OrderByDescending(r => r.CreadoEn).ThenBy(r => r.Id).Take(maximo + 1)
                           join a in _ctx.Almacenes.AsNoTracking() on r.AlmacenId equals a.Id into suyo
                           from a in suyo.DefaultIfEmpty()
                           join u in _ctx.Ubicaciones.AsNoTracking() on r.UbicacionId equals u.Id into sitio
                           from u in sitio.DefaultIfEmpty()
                           select new { Reserva = r, Almacen = a == null ? null : a.Nombre, Ubicacion = u == null ? null : u.Codigo }).ToListAsync(ct).ConfigureAwait(false);
        var productos = filas.Where(f => f.Reserva.Lote is not null).Select(f => f.Reserva.ProductoId).Distinct().ToList();
        var codigos = filas.Where(f => f.Reserva.Lote is not null).Select(f => f.Reserva.Lote!).Distinct().ToList();
        var lotes = codigos.Count == 0 ? [] : (await _ctx.Lotes.AsNoTracking().Where(l => l.EmpresaId == empresaId && productos.Contains(l.ProductoId) && codigos.Contains(l.Codigo))
            .Select(l => new { l.ProductoId, l.Codigo, l.Id, l.Caducidad }).ToListAsync(ct).ConfigureAwait(false)).ToDictionary(l => (l.ProductoId, l.Codigo));
        return (filas.OrderByDescending(f => f.Reserva.CreadoEn).Take(maximo).Select(f =>
        {
            var lote = f.Reserva.Lote is { } codigo ? lotes.GetValueOrDefault((f.Reserva.ProductoId, codigo)) : null;
            return new FilaReserva(f.Reserva, f.Almacen, f.Ubicacion, lote?.Id, lote?.Caducidad);
        }).ToList(), filas.Count > maximo);
    }

    private static string PatronBusqueda(string texto) =>
        $"%{texto.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
}

internal sealed class RepositorioMovimientos : IRepositorioMovimientos
{
    private readonly InventarioDbContext _ctx;
    private readonly IContextoEmpresa _contexto;

    public RepositorioMovimientos(InventarioDbContext ctx, IContextoEmpresa contexto)
    {
        _ctx = ctx;
        _contexto = contexto;
    }

    public void Agregar(MovimientoInventario movimiento)
    {
        ArgumentNullException.ThrowIfNull(movimiento);
        movimiento.HechoPor(_contexto.UsuarioId);
        _ctx.Movimientos.Add(movimiento);
    }

    public async Task<IReadOnlyList<MovimientoInventario>> DelDocumentoAsync(Guid empresaId, DocumentoOrigen documento, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(documento);
        return await _ctx.Movimientos.AsNoTracking()
            .Where(m => m.EmpresaId == empresaId && m.OrigenId == documento.Id && m.OrigenTipo == documento.Tipo && m.AnulaMovimientoId == null)
            .OrderBy(m => m.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<MovimientoInventario>> VigentesDelDocumentoAsync(Guid empresaId, DocumentoOrigen documento, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(documento);
        return await _ctx.Movimientos
            .Where(m => m.EmpresaId == empresaId && m.OrigenId == documento.Id && m.OrigenTipo == documento.Tipo && m.AnulaMovimientoId == null
                && !_ctx.Movimientos.Any(a => a.AnulaMovimientoId == m.Id))
            .OrderBy(m => m.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
    }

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

    public async Task<IReadOnlyList<MovimientoDto>> ListarPorOperacionesAsync(Guid empresaId, IReadOnlyCollection<Guid> operaciones, CancellationToken ct = default)
    {
        var lista = await _ctx.Movimientos.AsNoTracking()
            .Where(m => m.EmpresaId == empresaId && m.OperacionId != null && operaciones.Contains(m.OperacionId.Value))
            .OrderBy(m => m.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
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
        new(m.Id, m.ProductoId, m.AlmacenId, m.UbicacionId, m.Tipo.ToString(), m.Cantidad, m.Fecha, m.Motivo, m.Referencia, m.Lote, m.CreadoEn, m.OperacionId, m.OrigenTipo, m.OrigenId, m.AnulaMovimientoId);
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
    private readonly IReloj _reloj;

    public RepositorioLotes(InventarioDbContext ctx, IReloj reloj)
    {
        _ctx = ctx;
        _reloj = reloj;
    }

    public void Agregar(Lote lote) => _ctx.Lotes.Add(lote);

    // Primero la que ya lleva esta unidad de trabajo: dos líneas de un documento pueden traer el mismo lote nuevo.
    public async Task<Lote?> ObtenerAsync(Guid empresaId, Guid productoId, string codigo, CancellationToken ct = default) =>
        _ctx.Lotes.Local.FirstOrDefault(l => l.EmpresaId == empresaId && l.ProductoId == productoId && string.Equals(l.Codigo, codigo, StringComparison.Ordinal))
        ?? await _ctx.Lotes.FirstOrDefaultAsync(l => l.EmpresaId == empresaId && l.ProductoId == productoId && l.Codigo == codigo, ct).ConfigureAwait(false);

    public Task<Lote?> ObtenerPorIdAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _ctx.Lotes.FirstOrDefaultAsync(l => l.EmpresaId == empresaId && l.Id == id, ct);

    public async Task<IReadOnlyDictionary<string, FechasLote>> FechasAsync(Guid empresaId, Guid productoId, DateOnly hoy, CancellationToken ct = default) =>
        (await FechasDeVariosAsync(empresaId, [productoId], hoy, ct).ConfigureAwait(false)).ToDictionary(f => f.Key.Lote, f => f.Value, StringComparer.Ordinal);

    public async Task<IReadOnlyDictionary<(Guid ProductoId, string Lote), FechasLote>> FechasDeVariosAsync(Guid empresaId, IReadOnlyCollection<Guid> productoIds, DateOnly hoy, CancellationToken ct = default)
    {
        var fichas = await _ctx.Lotes.AsNoTracking()
            .Where(l => l.EmpresaId == empresaId && productoIds.Contains(l.ProductoId))
            .ToListAsync(ct).ConfigureAwait(false);
        var resultado = fichas.ToDictionary(f => (f.ProductoId, f.Codigo), f => FechasDe(f, hoy));

        // Los que ha dado de alta o corregido esta unidad de trabajo, que aún no están guardados.
        foreach (var l in _ctx.Lotes.Local.Where(l => l.EmpresaId == empresaId && productoIds.Contains(l.ProductoId)))
        {
            resultado[(l.ProductoId, l.Codigo)] = FechasDe(l, hoy);
        }

        return resultado;
    }

    internal static FechasLote FechasDe(Lote l, DateOnly hoy) => new(l.Caducidad, l.FechaAlta, l.Retenido(hoy)) { LoteId = l.Id };

    public async Task<IReadOnlyList<LoteStockDto>> ListarConStockAsync(Guid empresaId, Guid? productoId, Guid? almacenId, DateOnly? caducaHasta, DateOnly hoy, CancellationToken ct = default)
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
            return new LoteStockDto(s.ProductoId, s.Lote, f?.Caducidad, s.Stock, f?.Id, f?.FechaAlta, f?.FechaFabricacion, f?.Origen, f?.LoteProveedor, f?.Observaciones, f?.Retenido(hoy));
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

    public async Task<(IReadOnlyList<FilaLote> Lotes, bool HayMas)> BuscarAsync(Guid empresaId, FiltroLotes filtro, DateOnly hoy, int maximo, CancellationToken ct = default)
    {
        var lotes = _ctx.Lotes.AsNoTracking().Where(l => l.EmpresaId == empresaId
            && (filtro.ProductoId == null || l.ProductoId == filtro.ProductoId)
            && (filtro.ProveedorId == null || l.ProveedorId == filtro.ProveedorId)
            && (filtro.CaducaDesde == null || l.Caducidad >= filtro.CaducaDesde)
            && (filtro.CaducaHasta == null || l.Caducidad <= filtro.CaducaHasta));
        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var texto = filtro.Texto.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
            var patron = $"%{texto}%";
            var articulos = filtro.ArticulosDelTexto.ToList();
            lotes = lotes.Where(l => articulos.Contains(l.ProductoId) || EF.Functions.ILike(l.Codigo, patron, "\\")
                || (l.LoteProveedor != null && EF.Functions.ILike(l.LoteProveedor, patron, "\\")) || (l.Origen != null && EF.Functions.ILike(l.Origen, patron, "\\"))
                || (l.Observaciones != null && EF.Functions.ILike(l.Observaciones, patron, "\\")));
        }

        if (filtro.Bloqueados)
        {
            lotes = lotes.Where(l => l.Bloqueos.Any(b => b.LevantadoEn == null && b.Desde <= hoy && (b.Hasta == null || b.Hasta >= hoy)));
        }

        if (!filtro.Agotados || filtro.AlmacenId is not null)
        {
            lotes = lotes.Where(l => _ctx.Existencias.Any(e => e.EmpresaId == empresaId && e.ProductoId == l.ProductoId && e.Lote == l.Codigo && e.Cantidad != 0m
                && (filtro.AlmacenId == null || e.AlmacenId == filtro.AlmacenId)));
        }

        var elegidos = await lotes.OrderByDescending(l => l.FechaAlta).ThenByDescending(l => l.CreadoEn).ThenBy(l => l.Codigo).Take(maximo + 1).ToListAsync(ct).ConfigureAwait(false);
        var hayMas = elegidos.Count > maximo;
        return (await ConStockAsync(empresaId, hayMas ? elegidos[..maximo] : elegidos, filtro.AlmacenId, ct).ConfigureAwait(false), hayMas);
    }

    public async Task<IReadOnlyList<FilaLote>> ConStockAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        await ConStockAsync(empresaId, await _ctx.Lotes.AsNoTracking().Where(l => l.EmpresaId == empresaId && ids.Contains(l.Id)).ToListAsync(ct).ConfigureAwait(false), null, ct).ConfigureAwait(false);

    private async Task<List<FilaLote>> ConStockAsync(Guid empresaId, List<Lote> lotes, Guid? almacenId, CancellationToken ct)
    {
        var productos = lotes.Select(l => l.ProductoId).Distinct().ToList();
        var stock = await _ctx.Existencias.AsNoTracking()
            .Where(e => e.EmpresaId == empresaId && e.Lote != null && productos.Contains(e.ProductoId) && (almacenId == null || e.AlmacenId == almacenId))
            .GroupBy(e => new { e.ProductoId, e.Lote }).Select(g => new { g.Key.ProductoId, Lote = g.Key.Lote!, Cantidad = g.Sum(x => x.Cantidad) })
            .ToDictionaryAsync(x => (x.ProductoId, x.Lote), x => x.Cantidad, ct).ConfigureAwait(false);
        var reservado = await RepositorioReservas.Vivas(_ctx, empresaId, _reloj.Hoy)
            .Where(r => r.Lote != null && productos.Contains(r.ProductoId) && (almacenId == null || r.AlmacenId == almacenId))
            .GroupBy(r => new { r.ProductoId, r.Lote }).Select(g => new { g.Key.ProductoId, Lote = g.Key.Lote!, Cantidad = g.Sum(x => x.Cantidad) })
            .ToDictionaryAsync(x => (x.ProductoId, x.Lote), x => x.Cantidad, ct).ConfigureAwait(false);
        return lotes.ConvertAll(l => new FilaLote(l, stock.GetValueOrDefault((l.ProductoId, l.Codigo)), reservado.GetValueOrDefault((l.ProductoId, l.Codigo))));
    }

    public async Task<IReadOnlyList<Lote>> PorIdsAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        await _ctx.Lotes.Where(l => l.EmpresaId == empresaId && ids.Contains(l.Id)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<(Guid ProductoId, string Codigo), Lote>> PorCodigosAsync(Guid empresaId, IReadOnlyCollection<(Guid ProductoId, string Codigo)> lotes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lotes);
        var productos = lotes.Select(l => l.ProductoId).Distinct().ToList();
        var codigos = lotes.Select(l => l.Codigo).Distinct().ToList();
        return (await _ctx.Lotes.AsNoTracking().Where(l => l.EmpresaId == empresaId && productos.Contains(l.ProductoId) && codigos.Contains(l.Codigo)).ToListAsync(ct).ConfigureAwait(false))
            .ToDictionary(l => (l.ProductoId, l.Codigo));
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
