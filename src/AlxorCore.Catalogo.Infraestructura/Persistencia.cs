using System.Globalization;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Catalogo.Infraestructura;

/// <summary>Contexto de persistencia del módulo Catálogo.</summary>
public sealed class CatalogoDbContext : DbContextEmpresaBase
{
    public CatalogoDbContext(DbContextOptions<CatalogoDbContext> opciones, IPublicadorEventos publicador, IContextoEmpresa contexto)
        : base(opciones, publicador, contexto)
    {
    }

    public const string Esquema = "catalogo";

    public DbSet<Producto> Productos => Set<Producto>();

    public DbSet<Familia> Familias => Set<Familia>();

    public DbSet<HistoricoPrecio> HistoricoPrecios => Set<HistoricoPrecio>();

    /// <summary>Histórico del stock «simple» anterior al libro único de Inventario. Ya no se escribe; se conserva como archivo.</summary>
    public DbSet<MovimientoStock> MovimientosStock => Set<MovimientoStock>();

    /// <summary>Stock «simple» anterior al libro único de Inventario, trasladado a él por la migración de unificación. Ya no se escribe.</summary>
    public DbSet<ExistenciaSimple> Existencias => Set<ExistenciaSimple>();

    public DbSet<TipoIva> TiposIva => Set<TipoIva>();

    public DbSet<TipoImpositivo> TiposImpositivos => Set<TipoImpositivo>();

    public DbSet<Tarifa> Tarifas => Set<Tarifa>();

    public DbSet<LineaPrecioVenta> LineasPrecioVenta => Set<LineaPrecioVenta>();

    public DbSet<CambioPrecioVenta> CambiosPrecioVenta => Set<CambioPrecioVenta>();

    public DbSet<UnidadMedida> UnidadesMedida => Set<UnidadMedida>();

    public DbSet<Marca> Marcas => Set<Marca>();

    public DbSet<Fabricante> Fabricantes => Set<Fabricante>();

    public DbSet<CodigoMercancia> CodigosMercancia => Set<CodigoMercancia>();

    public DbSet<CuentaArticulo> CuentasArticulo => Set<CuentaArticulo>();

    public DbSet<CentroCosteArticulo> CentrosCosteArticulo => Set<CentroCosteArticulo>();

    public DbSet<MercanciaPeligrosa> MercanciasPeligrosas => Set<MercanciaPeligrosa>();

    public DbSet<Caracteristica> Caracteristicas => Set<Caracteristica>();

    public DbSet<CaracteristicaArticulo> CaracteristicasArticulo => Set<CaracteristicaArticulo>();

    public DbSet<ProveedorArticulo> ProveedoresArticulo => Set<ProveedorArticulo>();

    public DbSet<ReferenciaCliente> ReferenciasCliente => Set<ReferenciaCliente>();

    /// <summary>Imagen de cada artículo, aparte de la ficha para no cargarla al listar.</summary>
    internal DbSet<FilaImagenArticulo> ImagenesArticulo => Set<FilaImagenArticulo>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Esquema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CatalogoDbContext).Assembly);
        AplicarFiltroMultiempresa(modelBuilder);
    }
}

internal sealed class ConfiguracionProducto : IEntityTypeConfiguration<Producto>
{
    public void Configure(EntityTypeBuilder<Producto> builder)
    {
        builder.ToTable("producto");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasColumnName("id");
        builder.Property(p => p.GrupoId).HasColumnName("grupo_id").IsRequired();
        // La ficha admite códigos de hasta 40 caracteres; la columna conserva los 60 de antes para no recortar códigos ya dados.
        builder.Property(p => p.Referencia).HasColumnName("referencia").HasMaxLength(60).IsRequired();
        builder.Property(p => p.Clase).HasColumnName("clase").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(p => p.DescripcionCorta).HasColumnName("descripcion_corta").HasMaxLength(Producto.LongitudMaximaDescripcionCorta);
        builder.Property(p => p.Descripcion).HasColumnName("descripcion").HasMaxLength(Producto.LongitudMaximaDescripcion);
        builder.Property(p => p.Alias).HasColumnName("alias").HasMaxLength(Producto.LongitudMaximaAlias);
        builder.Property(p => p.Observaciones).HasColumnName("observaciones").HasMaxLength(Producto.LongitudMaximaObservaciones);
        builder.Property(p => p.SeVende).HasColumnName("se_vende").IsRequired().HasDefaultValue(true);
        builder.Property(p => p.SeCompra).HasColumnName("se_compra").IsRequired().HasDefaultValue(true);
        builder.Property(p => p.TieneImagen).HasColumnName("tiene_imagen").IsRequired().HasDefaultValue(false);
        builder.Property(p => p.Nombre).HasColumnName("nombre").HasMaxLength(Producto.LongitudMaximaNombre).IsRequired();
        builder.Property(p => p.NombreEnIdiomas).HasColumnName("nombre_idiomas").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'{}'::jsonb")
            .HasConversion(ConversionJson.Textos(), ConversionJson.ComparadorTextos());
        builder.Property(p => p.Familia).HasColumnName("familia").HasMaxLength(Producto.LongitudMaximaFamilia);
        builder.Property(p => p.FamiliaId).HasColumnName("familia_id");
        builder.Property(p => p.Tipo).HasColumnName("tipo").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(p => p.PrecioUnitario).HasColumnName("precio_unitario").HasColumnType("numeric(14,4)").IsRequired();
        builder.Property(p => p.PrecioCompra).HasColumnName("precio_compra").HasColumnType("numeric(14,4)").IsRequired();
        builder.Property(p => p.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(TipoIva.LongitudMaximaCodigo).IsRequired();
        builder.Property(p => p.CodigoIvaCompra).HasColumnName("codigo_iva_compra").HasMaxLength(TipoIva.LongitudMaximaCodigo);
        builder.Property(p => p.SinRecargo).HasColumnName("sin_recargo").IsRequired().HasDefaultValue(false);
        builder.Property(p => p.Unidad).HasColumnName("unidad").HasMaxLength(20).IsRequired();
        builder.Property(p => p.UnidadCompra).HasColumnName("unidad_compra").HasMaxLength(20);
        builder.Property(p => p.FactorCompra).HasColumnName("factor_compra").HasColumnType("numeric(18,6)").IsRequired();
        builder.Property(p => p.UnidadVenta).HasColumnName("unidad_venta").HasMaxLength(20);
        builder.Property(p => p.FactorVenta).HasColumnName("factor_venta").HasColumnType("numeric(18,6)").IsRequired();
        builder.Property(p => p.Seguimiento).HasColumnName("seguimiento").HasMaxLength(10).HasConversion<string>().IsRequired();
        builder.Property(p => p.VidaUtilDias).HasColumnName("vida_util_dias");
        builder.Property(p => p.DiasMinimosVida).HasColumnName("dias_minimos_vida");
        builder.Property(p => p.SalidaLotes).HasColumnName("salida_lotes").HasMaxLength(12).HasConversion<string>().IsRequired().HasDefaultValue(OrdenSalidaLote.Caducidad);
        builder.Property(p => p.EsCompuesto).HasColumnName("es_compuesto").IsRequired();
        builder.Property(p => p.Composicion).HasColumnName("tipo_composicion").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(p => p.PrecioSegunComponentes).HasColumnName("precio_segun_componentes").IsRequired();
        builder.Property(p => p.AjustePrecioComponentes).HasColumnName("ajuste_precio_componentes").HasColumnType("numeric(6,2)").IsRequired();
        builder.Property(p => p.CosteSegunComponentes).HasColumnName("coste_segun_componentes").IsRequired();
        builder.Property(p => p.DesglosarEnDocumentos).HasColumnName("desglosar_en_documentos").IsRequired();
        builder.Ignore(p => p.EsKit);
        builder.Property(p => p.ProductoPadreId).HasColumnName("producto_padre_id");
        builder.Property(p => p.EsPlantilla).HasColumnName("es_plantilla").IsRequired();
        builder.Property(p => p.ProveedorHabitualId).HasColumnName("proveedor_habitual_id");
        builder.Property(p => p.ControlarStock).HasColumnName("controlar_stock").IsRequired();
        builder.Property(p => p.StockMinimo).HasColumnName("stock_minimo").HasColumnType("numeric(14,3)").IsRequired();
        builder.Property(p => p.StockMaximo).HasColumnName("stock_maximo").HasColumnType("numeric(14,3)").IsRequired();
        builder.Property(p => p.PlazoEntregaDias).HasColumnName("plazo_entrega_dias").IsRequired().HasDefaultValue(0);
        builder.Property(p => p.StockSeguridad).HasColumnName("stock_seguridad").HasColumnType("numeric(14,3)").IsRequired().HasDefaultValue(0m);
        builder.Property(p => p.ActividadNegocioId).HasColumnName("actividad_negocio_id");
        builder.Ignore(p => p.OtrasActividades);
        builder.Property<List<Guid>>("_otrasActividades").HasColumnName("otras_actividades").IsRequired().HasDefaultValueSql("'{}'::uuid[]");
        builder.Property(p => p.ComisionVenta).HasColumnName("comision_venta").HasColumnType("numeric(5,2)");
        builder.Property(p => p.PesoNeto).HasColumnName("peso_neto").HasColumnType("numeric(12,3)");
        builder.Property(p => p.PesoBruto).HasColumnName("peso_bruto").HasColumnType("numeric(12,3)");
        builder.Property(p => p.Alto).HasColumnName("alto").HasColumnType("numeric(10,2)");
        builder.Property(p => p.Ancho).HasColumnName("ancho").HasColumnType("numeric(10,2)");
        builder.Property(p => p.Fondo).HasColumnName("fondo").HasColumnType("numeric(10,2)");
        builder.Property(p => p.PaisOrigen).HasColumnName("pais_origen").HasMaxLength(2);
        builder.Property(p => p.CodigoIntrastat).HasColumnName("codigo_intrastat").HasMaxLength(20);
        builder.Property(p => p.FactorSuplementario).HasColumnName("factor_suplementario").HasColumnType("numeric(18,6)");
        builder.Property(p => p.MarcaId).HasColumnName("marca_id");
        builder.Property(p => p.Marca).HasColumnName("marca").HasMaxLength(Marca.LongitudMaximaNombre);
        builder.Property(p => p.FabricanteId).HasColumnName("fabricante_id");
        builder.Property(p => p.Fabricante).HasColumnName("fabricante").HasMaxLength(Fabricante.LongitudMaximaNombre);
        builder.Property(p => p.Volumen).HasColumnName("volumen").HasColumnType("numeric(14,3)");
        builder.Property(p => p.UnidadBulto).HasColumnName("unidad_bulto").HasMaxLength(UnidadMedida.LongitudMaximaCodigo);
        builder.Property(p => p.MercanciaPeligrosaId).HasColumnName("mercancia_peligrosa_id");
        builder.Property(p => p.AdrNombreTecnico).HasColumnName("adr_nombre_tecnico").HasMaxLength(Producto.LongitudMaximaNombreTecnico);
        builder.Property(p => p.AdrRegimen).HasColumnName("adr_regimen").HasMaxLength(20).HasConversion<string>();
        builder.Property(p => p.AdrCantidad).HasColumnName("adr_cantidad").HasColumnType("numeric(18,6)");
        builder.Property(p => p.AdrContaminante).HasColumnName("adr_contaminante").IsRequired().HasDefaultValue(false);
        builder.Property(p => p.PlasticoClave).HasColumnName("plastico_clave").HasMaxLength(20).HasConversion<string>();
        builder.Property(p => p.PlasticoKg).HasColumnName("plastico_kg").HasColumnType("numeric(14,6)");
        builder.Property(p => p.PlasticoKgReciclado).HasColumnName("plastico_kg_reciclado").HasColumnType("numeric(14,6)");
        builder.Property(p => p.PlasticoRegimen).HasColumnName("plastico_regimen").HasMaxLength(30).HasConversion<string>();
        builder.Property(p => p.PlasticoCertificado).HasColumnName("plastico_certificado").HasMaxLength(Producto.LongitudMaximaCertificadoPlastico);
        builder.Property(p => p.PlasticoFabricado).HasColumnName("plastico_fabricado").IsRequired().HasDefaultValue(false);
        builder.HasOne<MercanciaPeligrosa>().WithMany().HasForeignKey(p => p.MercanciaPeligrosaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Marca>().WithMany().HasForeignKey(p => p.MarcaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Fabricante>().WithMany().HasForeignKey(p => p.FabricanteId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(p => p.Activo).HasColumnName("activo").IsRequired();
        builder.Property(p => p.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(p => p.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        builder.HasIndex(p => new { p.GrupoId, p.Nombre }).HasDatabaseName("ix_producto_grupo_nombre");
        builder.HasIndex(p => p.FamiliaId).HasDatabaseName("ix_producto_familia");
        builder.Ignore(p => p.EventosDominio);
        // Propiedades calculadas (no se persisten).
        builder.Ignore(p => p.CodigoBarras);
        builder.Ignore(p => p.UnidadCompraEfectiva);
        builder.Ignore(p => p.UnidadVentaEfectiva);
        builder.Ignore(p => p.PrecioCompraPorUnidadCompra);
        builder.Ignore(p => p.PrecioVentaPorUnidadVenta);
        builder.Ignore(p => p.RequiereLoteOSerie);
        builder.Ignore(p => p.EsVariante);
        builder.Ignore(p => p.ResumenVariante);
        builder.Ignore(p => p.VolumenEfectivo);
        builder.Ignore(p => p.UnidadBultoEfectiva);
        builder.Ignore(p => p.Adr);
        builder.Ignore(p => p.Plastico);
        builder.OwnsMany(p => p.Componentes, c =>
        {
            c.ToTable("componente_articulo");
            c.WithOwner().HasForeignKey("producto_id");
            c.HasKey(x => x.Id);
            c.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            c.Property(x => x.Orden).HasColumnName("orden").IsRequired();
            c.Property(x => x.ComponenteId).HasColumnName("componente_id").IsRequired();
            c.Property(x => x.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(18,6)").IsRequired();
            c.Property(x => x.Merma).HasColumnName("merma").HasColumnType("numeric(6,2)").IsRequired();
            c.Property(x => x.AjustePrecio).HasColumnName("ajuste_precio").HasColumnType("numeric(6,2)").IsRequired();
            c.Ignore(x => x.CantidadConMerma);
        });
        builder.OwnsMany(p => p.Unidades, u =>
        {
            u.ToTable("unidad_articulo");
            u.WithOwner().HasForeignKey("producto_id");
            u.HasKey(x => x.Id);
            u.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            u.Property(x => x.GrupoId).HasColumnName("grupo_id").IsRequired();
            u.Property(x => x.Unidad).HasColumnName("unidad").HasMaxLength(UnidadMedida.LongitudMaximaCodigo).IsRequired();
            u.Property(x => x.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(18,6)").IsRequired();
            u.Property(x => x.EnUnidad).HasColumnName("en_unidad").HasMaxLength(UnidadMedida.LongitudMaximaCodigo);
            u.Property(x => x.Factor).HasColumnName("factor").HasColumnType("numeric(18,6)").IsRequired();
            u.Property(x => x.Tara).HasColumnName("tara").HasColumnType("numeric(12,3)");
            u.Property(x => x.Volumen).HasColumnName("volumen").HasColumnType("numeric(14,3)");
            u.HasIndex("producto_id", nameof(UnidadArticulo.Unidad)).IsUnique().HasDatabaseName("ux_unidad_articulo_unidad");
        });
        // Un código de barras es de un solo artículo del grupo: si no, al leerlo no se sabría cuál es.
        builder.OwnsMany(p => p.CodigosBarras, c =>
        {
            c.ToTable("codigo_barras_articulo");
            c.WithOwner().HasForeignKey("producto_id");
            c.HasKey(x => x.Id);
            c.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            c.Property(x => x.GrupoId).HasColumnName("grupo_id").IsRequired();
            c.Property(x => x.Codigo).HasColumnName("codigo").HasMaxLength(CodigosBarras.LongitudMaxima).IsRequired();
            c.Property(x => x.Clave).HasColumnName("clave").HasMaxLength(CodigosBarras.LongitudMaxima).IsRequired();
            c.Property(x => x.Tipo).HasColumnName("tipo").HasMaxLength(10).HasConversion<string>().IsRequired();
            c.Property(x => x.Unidad).HasColumnName("unidad").HasMaxLength(UnidadMedida.LongitudMaximaCodigo);
            c.Property(x => x.Principal).HasColumnName("principal").IsRequired();
            c.HasIndex(x => new { x.GrupoId, x.Clave }).IsUnique().HasDatabaseName("ux_codigo_barras_grupo_clave");
        });
        builder.Ignore(p => p.AtributosEnOrden);
        builder.OwnsMany(p => p.Atributos, a =>
        {
            a.ToTable("atributo_variante");
            a.WithOwner().HasForeignKey("producto_id");
            a.HasKey(x => x.Id);
            a.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            a.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(60).IsRequired();
            a.Property(x => x.Valor).HasColumnName("valor").HasMaxLength(80).IsRequired();
            a.Property(x => x.CaracteristicaId).HasColumnName("caracteristica_id");
            a.Property(x => x.Orden).HasColumnName("orden").IsRequired();
            a.HasOne<Caracteristica>().WithMany().HasForeignKey(x => x.CaracteristicaId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

internal sealed class ConfiguracionUnidadMedida : IEntityTypeConfiguration<UnidadMedida>
{
    public void Configure(EntityTypeBuilder<UnidadMedida> builder)
    {
        builder.ToTable("unidad_medida");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(u => u.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(u => u.Codigo).HasColumnName("codigo").HasMaxLength(UnidadMedida.LongitudMaximaCodigo).IsRequired();
        builder.Property(u => u.Nombre).HasColumnName("nombre").HasMaxLength(UnidadMedida.LongitudMaximaNombre).IsRequired();
        builder.Property(u => u.Plural).HasColumnName("plural").HasMaxLength(UnidadMedida.LongitudMaximaNombre);
        builder.Property(u => u.Sinonimos).HasColumnName("sinonimos").HasMaxLength(UnidadMedida.LongitudMaximaSinonimos);
        builder.Property(u => u.CodigoEdi).HasColumnName("codigo_edi").HasMaxLength(UnidadMedida.LongitudMaximaCodigoEdi);
        builder.Property(u => u.Magnitud).HasColumnName("magnitud").HasMaxLength(15).HasConversion<string>().IsRequired();
        builder.Property(u => u.Equivalencia).HasColumnName("equivalencia").HasColumnType("numeric(18,6)");
        builder.Property(u => u.Decimales).HasColumnName("decimales").IsRequired();
        builder.Property(u => u.CodigoEstandar).HasColumnName("codigo_estandar").HasMaxLength(UnidadMedida.LongitudMaximaCodigo);
        builder.Property(u => u.Activa).HasColumnName("activa").IsRequired();
        builder.Property(u => u.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(u => u.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.Ignore(u => u.Estandar);
        builder.Ignore(u => u.EventosDominio);
    }
}

/// <summary>Imagen de un artículo (una por artículo).</summary>
internal sealed class FilaImagenArticulo : IEntidadGrupo
{
    public Guid ProductoId { get; set; }

    public Guid GrupoId { get; set; }

    public byte[] Contenido { get; set; } = [];

    public string TipoContenido { get; set; } = "";

    public DateTimeOffset ActualizadoEn { get; set; }
}

internal sealed class ConfiguracionImagenArticulo : IEntityTypeConfiguration<FilaImagenArticulo>
{
    public void Configure(EntityTypeBuilder<FilaImagenArticulo> builder)
    {
        builder.ToTable("imagen_articulo");
        builder.HasKey(i => i.ProductoId);
        builder.Property(i => i.ProductoId).HasColumnName("producto_id").ValueGeneratedNever();
        builder.Property(i => i.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(i => i.Contenido).HasColumnName("contenido").HasColumnType("bytea").IsRequired();
        builder.Property(i => i.TipoContenido).HasColumnName("tipo_contenido").HasMaxLength(30).IsRequired();
        builder.Property(i => i.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        builder.HasOne<Producto>().WithMany().HasForeignKey(i => i.ProductoId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ConfiguracionFamilia : IEntityTypeConfiguration<Familia>
{
    public void Configure(EntityTypeBuilder<Familia> builder)
    {
        builder.ToTable("familia");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).HasColumnName("id");
        builder.Property(f => f.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(f => f.Nombre).HasColumnName("nombre").HasMaxLength(Familia.LongitudMaximaNombre).IsRequired();
        // Único en el grupo sin distinguir mayúsculas: índice ux_familia_grupo_codigo sobre lower(codigo), creado en la migración.
        builder.Property(f => f.Codigo).HasColumnName("codigo").HasMaxLength(Familia.LongitudMaximaCodigo).IsRequired();
        builder.Property(f => f.Observaciones).HasColumnName("observaciones").HasMaxLength(Familia.LongitudMaximaObservaciones);
        builder.Property(f => f.PadreId).HasColumnName("padre_id");
        builder.Property(f => f.Activo).HasColumnName("activo").IsRequired();
        builder.Property(f => f.CodigoIvaDefecto).HasColumnName("codigo_iva_defecto").HasMaxLength(TipoIva.LongitudMaximaCodigo);
        builder.Property(f => f.CodigoIvaCompraDefecto).HasColumnName("codigo_iva_compra_defecto").HasMaxLength(TipoIva.LongitudMaximaCodigo);
        builder.Property(f => f.ProveedorHabitualId).HasColumnName("proveedor_habitual_id");
        builder.Property(f => f.MargenObjetivo).HasColumnName("margen_objetivo").HasColumnType("numeric(5,2)");
        builder.Property(f => f.ComisionVenta).HasColumnName("comision_venta").HasColumnType("numeric(5,2)");
        builder.Property(f => f.PrefijoArticulos).HasColumnName("prefijo_articulos").HasMaxLength(ValoresFamilia.LongitudMaximaPrefijo);
        builder.Property(f => f.Clase).HasColumnName("clase").HasConversion<string>().HasMaxLength(20);
        builder.Property(f => f.Unidad).HasColumnName("unidad").HasMaxLength(UnidadMedida.LongitudMaximaCodigo);
        builder.Property(f => f.ControlarStock).HasColumnName("controlar_stock");
        builder.Property(f => f.Seguimiento).HasColumnName("seguimiento").HasConversion<string>().HasMaxLength(20);
        builder.Property(f => f.VidaUtilDias).HasColumnName("vida_util_dias");
        builder.Property(f => f.DiasMinimosVida).HasColumnName("dias_minimos_vida");
        builder.Property(f => f.SalidaLotes).HasColumnName("salida_lotes").HasMaxLength(12).HasConversion<string>();
        builder.Property(f => f.SeVende).HasColumnName("se_vende");
        builder.Property(f => f.SeCompra).HasColumnName("se_compra");
        builder.Property(f => f.CodigoIntrastat).HasColumnName("codigo_intrastat").HasMaxLength(10);
        builder.Property(f => f.PaisOrigen).HasColumnName("pais_origen").HasMaxLength(2);
        builder.Ignore(f => f.Valores);
        // En una columna jsonb: son pocas, van en orden y se leen siempre con la familia.
        builder.Property(f => f.Caracteristicas).HasColumnName("caracteristicas").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(ConversionJson.Lista<CaracteristicaDeFamilia>(), ConversionJson.ComparadorLista<CaracteristicaDeFamilia>());
        builder.Property(f => f.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(f => f.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        builder.HasIndex(f => new { f.GrupoId, f.PadreId }).HasDatabaseName("ix_familia_grupo_padre");
        builder.Ignore(f => f.EventosDominio);
    }
}

internal sealed class ConfiguracionHistoricoPrecio : IEntityTypeConfiguration<HistoricoPrecio>
{
    public void Configure(EntityTypeBuilder<HistoricoPrecio> builder)
    {
        builder.ToTable("historico_precio");
        builder.HasKey(h => h.Id);
        builder.Property(h => h.Id).HasColumnName("id");
        builder.Property(h => h.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(h => h.ProductoId).HasColumnName("producto_id").IsRequired();
        builder.Property(h => h.PrecioVenta).HasColumnName("precio_venta").HasColumnType("numeric(14,4)").IsRequired();
        builder.Property(h => h.PrecioCompra).HasColumnName("precio_compra").HasColumnType("numeric(14,4)").IsRequired();
        builder.Property(h => h.RegistradoEn).HasColumnName("registrado_en").IsRequired();
        builder.Property(h => h.UsuarioId).HasColumnName("usuario_id");
        builder.Property(h => h.Usuario).HasColumnName("usuario").HasMaxLength(CambioPrecioVenta.LongitudMaximaUsuario);
        builder.Property(h => h.Proceso).HasColumnName("proceso").HasMaxLength(20).HasConversion<string>().IsRequired().HasDefaultValue(ProcesoPrecio.Manual).HasSentinel((ProcesoPrecio)0);
        builder.Property(h => h.Detalle).HasColumnName("detalle").HasMaxLength(CambioPrecioVenta.LongitudMaximaDetalle);

        builder.HasIndex(h => new { h.GrupoId, h.RegistradoEn }).HasDatabaseName("ix_historico_precio_fecha");
        builder.HasIndex(h => new { h.GrupoId, h.ProductoId, h.RegistradoEn }).HasDatabaseName("ix_historico_precio_producto");
        builder.Ignore(h => h.EventosDominio);
    }
}

internal sealed class ConfiguracionMovimientoStock : IEntityTypeConfiguration<MovimientoStock>
{
    public void Configure(EntityTypeBuilder<MovimientoStock> builder)
    {
        builder.ToTable("movimiento_stock");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).HasColumnName("id");
        builder.Property(m => m.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(m => m.ProductoId).HasColumnName("producto_id").IsRequired();
        builder.Property(m => m.Tipo).HasColumnName("tipo").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(m => m.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
        builder.Property(m => m.StockResultante).HasColumnName("stock_resultante").HasColumnType("numeric(14,3)").IsRequired();
        builder.Property(m => m.Motivo).HasColumnName("motivo").HasMaxLength(200);
        builder.Property(m => m.CreadoEn).HasColumnName("creado_en").IsRequired();

        builder.HasIndex(m => new { m.EmpresaId, m.ProductoId, m.CreadoEn }).HasDatabaseName("ix_movimiento_stock_producto");
        builder.Ignore(m => m.EventosDominio);
    }
}

internal sealed class ConfiguracionTipoIva : IEntityTypeConfiguration<TipoIva>
{
    public void Configure(EntityTypeBuilder<TipoIva> builder)
    {
        builder.ToTable("tipo_iva");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).HasColumnName("id");
        builder.Property(t => t.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(t => t.Codigo).HasColumnName("codigo").HasMaxLength(TipoIva.LongitudMaximaCodigo).IsRequired();
        builder.Property(t => t.Nombre).HasColumnName("nombre").HasMaxLength(TipoIva.LongitudMaximaNombre).IsRequired();
        builder.Property(t => t.Porcentaje).HasColumnName("porcentaje").HasColumnType("numeric(5,2)").IsRequired();
        builder.Property(t => t.RecargoEquivalencia).HasColumnName("recargo_equivalencia").HasColumnType("numeric(5,2)").IsRequired();
        builder.Property(t => t.Clase).HasColumnName("clase").HasMaxLength(30).HasConversion<string>().IsRequired();
        builder.Property(t => t.MencionFactura).HasColumnName("mencion_factura").HasMaxLength(TipoIva.LongitudMaximaMencion);
        builder.Property(t => t.ClaveRegimen).HasColumnName("clave_regimen").HasMaxLength(2);
        builder.Property(t => t.Calificacion).HasColumnName("calificacion").HasMaxLength(2);
        builder.Property(t => t.Activo).HasColumnName("activo").IsRequired();
        builder.Property(t => t.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(t => t.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        builder.HasIndex(t => new { t.EmpresaId, t.Codigo }).IsUnique().HasDatabaseName("ux_tipo_iva_empresa_codigo");
        builder.Ignore(t => t.EventosDominio);
        builder.Ignore(t => t.PorcentajeRepercutido);
    }
}

internal sealed class RepositorioTiposIva : IRepositorioTiposIva, IResolverIvaEmpresa, AlxorCore.Nucleo.Aplicacion.IResolverIvaBasico
{
    private readonly CatalogoDbContext _contexto;

    // Los de la empresa, para resolver códigos: cada línea de cada documento pregunta por el suyo.
    private (Guid Empresa, Dictionary<string, IvaResuelto> PorCodigo)? _resueltos;

    public RepositorioTiposIva(CatalogoDbContext contexto) => _contexto = contexto;

    public void Agregar(TipoIva tipo)
    {
        _resueltos = null;
        _contexto.TiposIva.Add(tipo);
    }

    public Task<TipoIva?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.TiposIva.SingleOrDefaultAsync(t => t.Id == id, ct);

    public Task<TipoIva?> ObtenerPorCodigoAsync(Guid empresaId, string codigo, CancellationToken ct = default)
    {
        var c = codigo.Trim().ToUpperInvariant();
        return _contexto.TiposIva.SingleOrDefaultAsync(t => t.EmpresaId == empresaId && t.Codigo == c, ct);
    }

    public async Task<IReadOnlyList<TipoIva>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        await _contexto.TiposIva.Where(t => t.EmpresaId == empresaId).OrderBy(t => t.Codigo).ToListAsync(ct).ConfigureAwait(false);

    public Task<bool> ExisteCodigoAsync(Guid empresaId, string codigo, CancellationToken ct = default)
    {
        var c = codigo.Trim().ToUpperInvariant();
        return _contexto.TiposIva.AnyAsync(t => t.EmpresaId == empresaId && t.Codigo == c, ct);
    }

    public async Task<IvaResuelto?> ResolverAsync(Guid empresaId, string codigo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(codigo);
        if (_resueltos is not { } leidos || leidos.Empresa != empresaId)
        {
            leidos = (empresaId, (await _contexto.TiposIva.AsNoTracking().Where(t => t.EmpresaId == empresaId).ToListAsync(ct).ConfigureAwait(false))
                .ToDictionary(t => t.Codigo, t => new IvaResuelto(t.Codigo, t.Porcentaje, t.RecargoEquivalencia, t.Clase, t.PorcentajeRepercutido, t.MencionFactura)
                {
                    ClaveRegimen = t.ClaveRegimen,
                    Calificacion = t.Calificacion,
                }, StringComparer.Ordinal));
            _resueltos = leidos;
        }

        return leidos.PorCodigo.Count == 0 ? DelCatalogoEstandar(codigo) : leidos.PorCodigo.GetValueOrDefault(codigo.Trim().ToUpperInvariant());
    }

    // Puerto básico de Núcleo (solo el número): misma búsqueda en el catálogo de la empresa. Implementación
    // explícita para no chocar con ResolverAsync(IvaResuelto?) de la variante rica.
    async Task<AlxorCore.Nucleo.Aplicacion.IvaBasico?> AlxorCore.Nucleo.Aplicacion.IResolverIvaBasico.ResolverAsync(
        Guid empresaId, string codigo, CancellationToken ct)
    {
        var t = await ResolverAsync(empresaId, codigo, ct).ConfigureAwait(false);
        return t is null ? null : new AlxorCore.Nucleo.Aplicacion.IvaBasico(t.Codigo, t.Porcentaje, t.RecargoEquivalencia);
    }

    /// <summary>
    /// Una empresa cuyo catálogo aún no se ha sembrado (se siembra al abrir Tipos de IVA) tendrá el estándar:
    /// mientras tanto, sus códigos (NOSUJETO, REAGP12, INTRA…) se resuelven con él. Con el catálogo ya
    /// sembrado manda el de la empresa: un código que borró o no tiene no existe.
    /// </summary>
    private static IvaResuelto? DelCatalogoEstandar(string codigo)
    {
        var c = codigo.Trim().ToUpperInvariant();
        foreach (var p in TipoIva.Predeterminados)
        {
            if (p.Codigo == c)
            {
                return new IvaResuelto(p.Codigo, p.Porcentaje, p.Recargo, p.Clase, p.Clase.Repercute() ? p.Porcentaje : 0m, p.Mencion);
            }
        }

        return null;
    }
}

/// <summary>El catálogo de IVA de la empresa activa. Se lee una vez por petición (los listados de artículos lo piden por cada página).</summary>
internal sealed class CatalogoIvaEmpresa : ICatalogoIvaEmpresa
{
    // CatalogoAjustes.VentasIvaDefecto de Organización: Catálogo solo conoce el puerto de ajustes de Núcleo.
    private const string AjusteIvaDefecto = "ventas.iva_defecto";

    private readonly CatalogoDbContext _contexto;
    private readonly IContextoEmpresa _empresa;
    private readonly AlxorCore.Nucleo.Aplicacion.IAjustes _ajustes;
    private (Guid Empresa, CatalogoIva Catalogo)? _leido;

    public CatalogoIvaEmpresa(CatalogoDbContext contexto, IContextoEmpresa empresa, AlxorCore.Nucleo.Aplicacion.IAjustes ajustes)
    {
        _contexto = contexto;
        _empresa = empresa;
        _ajustes = ajustes;
    }

    public async Task<CatalogoIva> ObtenerAsync(CancellationToken ct = default)
    {
        if (_empresa.EmpresaId is not { } empresaId)
        {
            return CatalogoIva.Estandar;
        }

        if (_leido is { } leido && leido.Empresa == empresaId)
        {
            return leido.Catalogo;
        }

        var tipos = await _contexto.TiposIva.AsNoTracking().Where(t => t.EmpresaId == empresaId).ToListAsync(ct).ConfigureAwait(false);
        var catalogo = CatalogoIva.De(tipos);
        _leido = (empresaId, catalogo);
        return catalogo;
    }

    public async Task<string> GeneralAsync(CancellationToken ct = default)
    {
        var catalogo = await ObtenerAsync(ct).ConfigureAwait(false);
        if (_empresa.EmpresaId is { } empresaId)
        {
            var ajuste = await _ajustes.ObtenerTextoAsync(_empresa.GrupoId ?? Guid.Empty, empresaId, AjusteIvaDefecto, ct).ConfigureAwait(false);
            if (catalogo.Buscar(ajuste) is { Activo: true } elegido)
            {
                return elegido.Codigo;
            }
        }

        return catalogo.PorDefecto;
    }
}

internal sealed class ConfiguracionTipoImpositivo : IEntityTypeConfiguration<TipoImpositivo>
{
    public void Configure(EntityTypeBuilder<TipoImpositivo> builder)
    {
        builder.ToTable("tipo_impositivo");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).HasColumnName("id");
        builder.Property(t => t.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(t => t.TipoIvaId).HasColumnName("tipo_iva_id").IsRequired();
        builder.Property(t => t.CentroId).HasColumnName("centro_id");
        builder.Property(t => t.FechaAplicacion).HasColumnName("fecha_aplicacion").IsRequired();
        builder.Property(t => t.Orden).HasColumnName("orden").IsRequired();
        builder.Property(t => t.PorcentajeIva).HasColumnName("porcentaje_iva").HasColumnType("numeric(8,5)").IsRequired();
        builder.Property(t => t.PorcentajeRecargo).HasColumnName("porcentaje_recargo").HasColumnType("numeric(8,5)").IsRequired();
        builder.Property(t => t.Territorio).HasColumnName("territorio").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(t => t.Regimen).HasColumnName("regimen").HasMaxLength(25).HasConversion<string>().IsRequired();
        builder.Property(t => t.Libro).HasColumnName("libro").HasMaxLength(15).HasConversion<string>().IsRequired();
        builder.Property(t => t.EsDeducible).HasColumnName("es_deducible").IsRequired();
        builder.Property(t => t.EsOperacionAsimilada).HasColumnName("es_operacion_asimilada").IsRequired();
        builder.Property(t => t.CuentaIva).HasColumnName("cuenta_iva").HasMaxLength(TipoImpositivo.LongitudMaximaCuenta);
        builder.Property(t => t.CuentaRecargo).HasColumnName("cuenta_recargo").HasMaxLength(TipoImpositivo.LongitudMaximaCuenta);
        builder.Property(t => t.CuentaGastosIngresos).HasColumnName("cuenta_gastos_ingresos").HasMaxLength(TipoImpositivo.LongitudMaximaCuenta);
        builder.Property(t => t.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(t => t.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        builder.HasIndex(t => new { t.TipoIvaId, t.FechaAplicacion }).HasDatabaseName("ix_tipo_impositivo_tipoiva_fecha");
        builder.Ignore(t => t.EventosDominio);
    }
}

internal sealed class RepositorioTiposImpositivos : IRepositorioTiposImpositivos
{
    private readonly CatalogoDbContext _contexto;

    public RepositorioTiposImpositivos(CatalogoDbContext contexto) => _contexto = contexto;

    public Task<TipoImpositivo?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.TiposImpositivos.SingleOrDefaultAsync(t => t.Id == id, ct);

    public async Task<IReadOnlyList<TipoImpositivo>> ListarPorTipoIvaAsync(Guid tipoIvaId, CancellationToken ct = default) =>
        await _contexto.TiposImpositivos.Where(t => t.TipoIvaId == tipoIvaId).ToListAsync(ct).ConfigureAwait(false);

    public void Agregar(TipoImpositivo tipo) => _contexto.TiposImpositivos.Add(tipo);

    public void Eliminar(TipoImpositivo tipo) => _contexto.TiposImpositivos.Remove(tipo);
}

/// <summary>
/// Al guardar cualquier cambio del catálogo recalcula antes los compuestos cuyo precio o coste sale de sus componentes: van en la misma
/// transacción, así que nunca quedan con los de ayer.
/// </summary>
internal sealed class UnidadDeTrabajoCatalogo : IUnidadDeTrabajoCatalogo
{
    private readonly CatalogoDbContext _contexto;
    private readonly RecalculoDeCompuestos _recalculo;

    public UnidadDeTrabajoCatalogo(CatalogoDbContext contexto, RecalculoDeCompuestos recalculo)
    {
        _contexto = contexto;
        _recalculo = recalculo;
    }

    public async Task<int> GuardarCambiosAsync(CancellationToken ct = default)
    {
        await _recalculo.EjecutarAsync(ct).ConfigureAwait(false);
        return await _contexto.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }

    public Task BloquearAsync(string clave, CancellationToken ct = default) => _contexto.BloquearAsync(clave, ct);

    public void Olvidar() => _contexto.ChangeTracker.Clear();
}

internal sealed class ConfiguracionExistenciaSimple : IEntityTypeConfiguration<ExistenciaSimple>
{
    public void Configure(EntityTypeBuilder<ExistenciaSimple> builder)
    {
        builder.ToTable("existencia_simple");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).HasColumnName("id");
        builder.Property(e => e.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(e => e.ProductoId).HasColumnName("producto_id").IsRequired();
        builder.Property(e => e.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
        builder.Property(e => e.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        builder.HasIndex(e => new { e.EmpresaId, e.ProductoId }).IsUnique().HasDatabaseName("ux_existencia_simple_empresa_producto");
        builder.Ignore(e => e.EventosDominio);
    }
}

internal sealed class RepositorioHistoricoPrecios : IRepositorioHistoricoPrecios, IConsultaHistoricoPrecios
{
    private readonly CatalogoDbContext _contexto;

    private readonly IContextoEmpresa _quien;
    private readonly IPermisosUsuario _usuario;

    public RepositorioHistoricoPrecios(CatalogoDbContext contexto, IContextoEmpresa quien, IPermisosUsuario usuario)
    {
        _contexto = contexto;
        _quien = quien;
        _usuario = usuario;
    }

    public void Agregar(HistoricoPrecio historico)
    {
        ArgumentNullException.ThrowIfNull(historico);
        historico.Firmar(new AutorCambio(_quien.UsuarioId, _usuario.NombreUsuario));
        _contexto.HistoricoPrecios.Add(historico);
    }

    public async Task EliminarDeProductoAsync(Guid productoId, CancellationToken ct = default)
    {
        var filas = await _contexto.HistoricoPrecios.Where(h => h.ProductoId == productoId).ToListAsync(ct).ConfigureAwait(false);
        _contexto.HistoricoPrecios.RemoveRange(filas);
    }

    public async Task<IReadOnlyList<HistoricoPrecioDto>> ListarPorProductoAsync(Guid productoId, CancellationToken ct = default)
    {
        var filas = await _contexto.HistoricoPrecios
            .Where(h => h.ProductoId == productoId)
            .OrderByDescending(h => h.RegistradoEn)
            .ToListAsync(ct).ConfigureAwait(false);
        return filas.Select(HistoricoPrecioDto.Desde).ToList();
    }

    public async Task<IReadOnlyList<CambioDeFicha>> CambiosDeVentaAsync(Guid grupoId, DateOnly desde, DateOnly hasta, Guid? productoId, int maximo, CancellationToken ct = default)
    {
        var (inicio, fin) = (_quien.Zona.Inicio(desde), _quien.Zona.Fin(hasta));
        return await _contexto.HistoricoPrecios.AsNoTracking()
            .Where(h => h.GrupoId == grupoId && h.RegistradoEn >= inicio && h.RegistradoEn < fin && (productoId == null || h.ProductoId == productoId))
            .Select(h => new
            {
                h.ProductoId,
                h.PrecioVenta,
                h.RegistradoEn,
                h.Usuario,
                h.Proceso,
                h.Detalle,
                Anterior = _contexto.HistoricoPrecios.Where(a => a.GrupoId == grupoId && a.ProductoId == h.ProductoId && a.RegistradoEn < h.RegistradoEn)
                    .OrderByDescending(a => a.RegistradoEn).Select(a => (decimal?)a.PrecioVenta).FirstOrDefault(),
            })
            .Where(x => x.Anterior != null && x.Anterior != x.PrecioVenta)
            .OrderByDescending(x => x.RegistradoEn).Take(maximo)
            .Select(x => new CambioDeFicha(x.ProductoId, x.Anterior!.Value, x.PrecioVenta, x.RegistradoEn, x.Usuario, x.Proceso, x.Detalle))
            .ToListAsync(ct).ConfigureAwait(false);
    }
}

/// <summary>
/// Datos de varios artículos para el almacén. Es una clase aparte del repositorio porque la usa el propio libro de
/// existencias, del que depende el repositorio.
/// </summary>
internal sealed class ConsultaArticulosValorables : IConsultaArticulosValorables
{
    private readonly CatalogoDbContext _contexto;

    public ConsultaArticulosValorables(CatalogoDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyDictionary<Guid, ArticuloValorable>> PorIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var pedidos = ids.Distinct().ToList();
        return await _contexto.Productos.AsNoTracking().Where(p => pedidos.Contains(p.Id))
            .Select(p => new ArticuloValorable(p.Id, p.Referencia, p.Nombre, p.Clase, p.PrecioCompra, p.Unidad, p.Seguimiento,
                new ReglasLote(p.VidaUtilDias, p.DiasMinimosVida, p.SalidaLotes)) { Kilos = p.PesoBruto ?? p.PesoNeto, Metros = p.Volumen })
            .ToDictionaryAsync(p => p.Id, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Guid>> QueCoincidenAsync(string texto, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var patron = $"%{RepositorioProductos.EscaparLike(texto.Trim())}%";
        return await _contexto.Productos.AsNoTracking()
            .Where(p => EF.Functions.ILike(p.Nombre, patron, "\\") || (p.Referencia != null && EF.Functions.ILike(p.Referencia, patron, "\\")) || (p.Alias != null && EF.Functions.ILike(p.Alias, patron, "\\")))
            .Select(p => p.Id).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Guid>> FamiliasDeArticuloAsync(Guid productoId, CancellationToken ct = default) =>
        await _contexto.Productos.AsNoTracking().Where(p => p.Id == productoId).Select(p => p.FamiliaId).FirstOrDefaultAsync(ct).ConfigureAwait(false) is { } familia
            ? await FamiliasDesdeAsync(familia, ct).ConfigureAwait(false)
            : [];

    public async Task<IReadOnlyList<Guid>> FamiliasDesdeAsync(Guid familiaId, CancellationToken ct = default)
    {
        var padres = await _contexto.Familias.AsNoTracking().Select(f => new { f.Id, f.PadreId }).ToDictionaryAsync(f => f.Id, f => f.PadreId, ct).ConfigureAwait(false);
        var rama = new List<Guid>();
        for (Guid? actual = familiaId; actual is { } id && padres.TryGetValue(id, out var padre) && !rama.Contains(id); actual = padre)
        {
            rama.Add(id);
        }

        return rama;
    }

    public async Task<(IReadOnlyList<Guid> Articulos, IReadOnlyList<string> Familias)> DeFamiliasAsync(IReadOnlyCollection<Guid> familias, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(familias);
        var todas = await _contexto.Familias.AsNoTracking().Select(f => new { f.Id, f.PadreId, f.Nombre }).ToListAsync(ct).ConfigureAwait(false);
        var hijas = todas.Where(f => f.PadreId is not null).ToLookup(f => f.PadreId!.Value, f => f.Id);
        var rama = new HashSet<Guid>();
        var porVer = new Queue<Guid>(familias);
        while (porVer.TryDequeue(out var id))
        {
            if (rama.Add(id))
            {
                foreach (var hija in hijas[id])
                {
                    porVer.Enqueue(hija);
                }
            }
        }

        var ids = rama.ToList();
        return (await _contexto.Productos.AsNoTracking().Where(p => p.FamiliaId != null && ids.Contains(p.FamiliaId.Value)).Select(p => p.Id).ToListAsync(ct).ConfigureAwait(false),
            todas.Where(f => familias.Contains(f.Id)).Select(f => f.Nombre).Order(StringComparer.OrdinalIgnoreCase).ToList());
    }
}

internal sealed class RepositorioProductos : IRepositorioProductos, IConsultaProductos, IArticulosPlastico, IFotosArticulos
{
    private readonly CatalogoDbContext _contexto;
    private readonly ILibroExistencias _existencias;
    private readonly ICatalogoIvaEmpresa _iva;
    private readonly IContextoEmpresa _empresa;

    public RepositorioProductos(CatalogoDbContext contexto, ILibroExistencias existencias, ICatalogoIvaEmpresa iva, IContextoEmpresa empresa)
    {
        _iva = iva;
        _contexto = contexto;
        _existencias = existencias;
        _empresa = empresa;
    }

    // Las colecciones de la ficha (unidades, códigos, componentes, proveedores…) se leen en consultas aparte: juntas en
    // una multiplicarían las filas entre sí.
    public Task<Producto?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Productos.AsSplitQuery().SingleOrDefaultAsync(p => p.Id == id, ct);

    public void Agregar(Producto producto) => _contexto.Productos.Add(producto);

    public void Eliminar(Producto producto) => _contexto.Productos.Remove(producto);

    // Única sin distinguir mayúsculas (índice ux_producto_grupo_codigo sobre lower(referencia)). Incluye los dados de baja.
    public async Task<string?> NombreConCodigoAsync(Guid grupoId, string codigo, Guid? excluir, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(codigo);
        await _contexto.BloquearAsync(Turnos.Articulos(grupoId), ct).ConfigureAwait(false);
        var exacto = EscaparLike(codigo);
        return await _contexto.Productos
            .Where(p => EF.Functions.ILike(p.Referencia!, exacto, "\\") && (excluir == null || p.Id != excluir))
            .Select(p => p.Nombre)
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
    }

    public async Task<string> SiguienteCodigoAsync(Guid grupoId, string prefijo, CancellationToken ct = default)
    {
        await _contexto.BloquearAsync(Turnos.Articulos(grupoId), ct).ConfigureAwait(false);
        return await CodigoPropuestoAsync(prefijo, ct).ConfigureAwait(false);
    }

    public async Task<string> CodigoPropuestoAsync(string prefijo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(prefijo);
        var patron = EscaparLike(prefijo) + "%";
        var codigos = await _contexto.Productos
            .Where(p => EF.Functions.ILike(p.Referencia!, patron, "\\"))
            .Select(p => p.Referencia!)
            .ToListAsync(ct).ConfigureAwait(false);
        return CodigosArticulo.Siguiente(codigos, prefijo);
    }

    public async Task<CodigoBarrasOcupado?> CodigoBarrasOcupadoAsync(IReadOnlyCollection<string> claves, Guid? excluir, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(claves);
        var buscadas = claves.ToList();
        return await _contexto.Productos
            .Where(p => excluir == null || p.Id != excluir)
            .SelectMany(p => p.CodigosBarras.Where(c => buscadas.Contains(c.Clave)).Select(c => new CodigoBarrasOcupado(c.Codigo, p.Nombre)))
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
    }

    public Task<bool> TieneVariantesAsync(Guid productoId, CancellationToken ct = default) =>
        _contexto.Productos.AnyAsync(p => p.ProductoPadreId == productoId, ct);

    public async Task<IReadOnlyList<Producto>> VariantesDeAsync(Guid plantillaId, CancellationToken ct = default) =>
        await _contexto.Productos.Where(p => p.ProductoPadreId == plantillaId).OrderBy(p => p.Id).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Producto>> DeFamiliasAsync(IReadOnlyCollection<Guid> familias, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(familias);
        var ids = familias.Select(f => (Guid?)f).ToList();
        return await _contexto.Productos.Where(p => ids.Contains(p.FamiliaId)).OrderBy(p => p.Id).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Producto>> PorVariosIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var pedidos = ids.Distinct().ToList();
        return await _contexto.Productos.Where(p => pedidos.Contains(p.Id)).OrderBy(p => p.Id).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Producto>> PorCodigosAsync(IReadOnlyCollection<string> codigos, IReadOnlyCollection<string> clavesBarras, CancellationToken ct = default) =>
        codigos.Count == 0 && clavesBarras.Count == 0 ? []
            : await _contexto.Productos.Where(p => codigos.Contains(p.Referencia!.ToUpper()) || p.CodigosBarras.Any(c => clavesBarras.Contains(c.Clave)))
                .OrderBy(p => p.Id).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Producto>> CompuestosConAsync(IReadOnlyCollection<Guid> componentes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(componentes);
        var ids = componentes.ToList();
        return await _contexto.Productos.Where(p => p.Componentes.Any(c => ids.Contains(c.ComponenteId))).OrderBy(p => p.Id).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Producto>> CompuestosSoloDeAsync(IReadOnlyCollection<Guid> componentes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(componentes);
        var ids = componentes.ToList();
        return await _contexto.Productos.Where(p => p.EsCompuesto && p.Componentes.Count == ids.Count && p.Componentes.All(c => ids.Contains(c.ComponenteId)))
            .OrderBy(p => p.Id).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
    }

    public (IReadOnlyCollection<Guid> ConOtroPrecio, IReadOnlyCollection<Producto> Compuestos) CambiosDePrecioSinGuardar()
    {
        var tocados = _contexto.ChangeTracker.Entries<Producto>().Where(e => e.State is EntityState.Added or EntityState.Modified).ToList();
        return (tocados.Where(e => e.State == EntityState.Modified && (e.Property(p => p.PrecioUnitario).IsModified || e.Property(p => p.PrecioCompra).IsModified)).Select(e => e.Entity.Id).ToList(),
            tocados.Select(e => e.Entity).Where(p => p.PrecioSegunComponentes || p.CosteSegunComponentes).ToList());
    }

    public async Task<IReadOnlyDictionary<Guid, KitVendido>> KitsAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productoIds);
        var ids = productoIds.ToList();
        var kits = ids.Count == 0 ? [] : await _contexto.Productos.Where(p => ids.Contains(p.Id) && p.EsCompuesto && p.Composicion == TipoComposicion.Kit).Select(p => p.Id).ToListAsync(ct).ConfigureAwait(false);
        if (kits.Count == 0)
        {
            return new Dictionary<Guid, KitVendido>();
        }

        var arbol = await ArbolComposiciones.AbrirAsync(this, kits, soloKits: true, ct).ConfigureAwait(false);
        return kits.ToDictionary(id => id, id => arbol.Kit(id)!);
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<Guid>>> FamiliasAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productoIds);
        var ids = productoIds.Distinct().ToList();
        var suyas = await _contexto.Productos.AsNoTracking().Where(p => p.FamiliaId != null && ids.Contains(p.Id)).Select(p => new { p.Id, FamiliaId = p.FamiliaId!.Value }).ToListAsync(ct).ConfigureAwait(false);
        if (suyas.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<Guid>>();
        }

        var padres = (await _contexto.Familias.AsNoTracking().Select(f => new { f.Id, f.PadreId }).ToListAsync(ct).ConfigureAwait(false)).ToDictionary(f => f.Id, f => f.PadreId);
        var ramas = suyas.Select(p => p.FamiliaId).Distinct().ToDictionary(id => id, Rama);
        return suyas.ToDictionary(p => p.Id, p => (IReadOnlyList<Guid>)ramas[p.FamiliaId]);

        List<Guid> Rama(Guid familia)
        {
            var rama = new List<Guid>();
            for (Guid? actual = familia; actual is { } id && !rama.Contains(id); actual = padres.GetValueOrDefault(id))
            {
                rama.Add(id);
            }

            return rama;
        }
    }

    public async Task<IReadOnlyDictionary<Guid, MedidasDeArticulo>> MedidasAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productoIds);
        var ids = productoIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, MedidasDeArticulo>();
        }

        var articulos = await _contexto.Productos.AsNoTracking().Where(p => ids.Contains(p.Id) && p.Tipo != TipoProducto.Servicio).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        var unidades = await _contexto.UnidadesMedida.AsNoTracking().ToListAsync(ct).ConfigureAwait(false);
        decimal? Kilos(string unidad, decimal? pesoNeto) => CantidadAdr.PorUnidadBase(MedidaAdr.Kilos, UnidadMedida.Buscar(unidades, unidad), pesoNeto);

        // Un kit sin peso propio pesa lo que lleva dentro.
        var kits = await KitsAsync(articulos.Where(p => Kilos(p.Unidad, p.PesoNeto) is null && p.Composicion == TipoComposicion.Kit).Select(p => p.Id).ToList(), ct).ConfigureAwait(false);
        var componentes = kits.Values.SelectMany(k => k.Componentes).Select(c => c.ProductoId).Distinct().ToList();
        var pesos = componentes.Count == 0 ? []
            : (await _contexto.Productos.AsNoTracking().Where(p => componentes.Contains(p.Id)).Select(p => new { p.Id, p.Unidad, p.PesoNeto, p.Tipo }).ToListAsync(ct).ConfigureAwait(false))
                .ToDictionary(p => p.Id, p => p.Tipo == TipoProducto.Servicio ? 0m : Kilos(p.Unidad, p.PesoNeto));
        return articulos.ToDictionary(p => p.Id, p => new MedidasDeArticulo(
            Kilos(p.Unidad, p.PesoNeto) ?? (kits.TryGetValue(p.Id, out var kit) && kit.Componentes.All(c => pesos.GetValueOrDefault(c.ProductoId) is not null)
                ? kit.Componentes.Sum(c => c.Cantidad * pesos[c.ProductoId]!.Value) : null),
            p.UnidadesPorBulto,
            p.UnidadesPorPale(unidades)));
    }

    public async Task<IReadOnlyDictionary<Guid, PlasticoDeArticulo>> PlasticosAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productoIds);
        var ids = productoIds.ToList();
        return ids.Count == 0 ? new Dictionary<Guid, PlasticoDeArticulo>()
            : (await LeerPlasticoAsync(_contexto.Productos.Where(p => ids.Contains(p.Id)), ct).ConfigureAwait(false)).ToDictionary(e => e.Articulo.ProductoId, e => e.Articulo);
    }

    public async Task<IReadOnlyList<EnvaseFabricado>> FabricadosAsync(CancellationToken ct = default) =>
        await LeerPlasticoAsync(_contexto.Productos.Where(p => p.PlasticoFabricado), ct).ConfigureAwait(false);

    private static async Task<List<EnvaseFabricado>> LeerPlasticoAsync(IQueryable<Producto> productos, CancellationToken ct) =>
        (await productos.AsNoTracking().Where(p => p.PlasticoClave != null).OrderBy(p => p.Nombre)
            .Select(p => new { p.Id, p.Nombre, Clave = p.PlasticoClave!.Value, p.PlasticoKg, p.PlasticoKgReciclado, p.PlasticoRegimen, p.PlasticoCertificado, p.PlasticoFabricado, p.ControlarStock })
            .ToListAsync(ct).ConfigureAwait(false))
        .ConvertAll(f => new EnvaseFabricado(new PlasticoDeArticulo(f.Id, f.Nombre,
            new DatosPlastico(f.Clave, f.PlasticoKg ?? 0m, f.PlasticoKgReciclado ?? 0m, f.PlasticoRegimen ?? RegimenPlastico.Sujeto, f.PlasticoCertificado, f.PlasticoFabricado)), f.ControlarStock));

    public async Task<IReadOnlySet<Guid>> ConExistenciasAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var pedidos = ids.ToArray();
        return (await _contexto.Database.SqlQuery<Guid>($"SELECT producto_id AS \"Value\" FROM public.alxor_articulos_con_existencias({pedidos}) AS producto_id")
            .ToListAsync(ct).ConfigureAwait(false)).ToHashSet();
    }

    public async Task<ImagenArticulo?> ImagenAsync(Guid productoId, CancellationToken ct = default)
    {
        var fila = await _contexto.ImagenesArticulo.AsNoTracking().SingleOrDefaultAsync(i => i.ProductoId == productoId, ct).ConfigureAwait(false);
        return fila is null ? null : new ImagenArticulo(fila.Contenido, fila.TipoContenido);
    }

    async Task<IReadOnlyDictionary<Guid, byte[]>?> IFotosArticulos.ObtenerAsync(IReadOnlyCollection<Guid> productoIds, long maximo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(productoIds);
        if (productoIds.Count == 0)
        {
            return new Dictionary<Guid, byte[]>();
        }

        var ids = productoIds.ToList();
        var suyas = _contexto.ImagenesArticulo.AsNoTracking().Where(i => ids.Contains(i.ProductoId));
        return await suyas.SumAsync(i => (long)i.Contenido.Length, ct).ConfigureAwait(false) > maximo ? null
            : await suyas.ToDictionaryAsync(i => i.ProductoId, i => i.Contenido, ct).ConfigureAwait(false);
    }

    public async Task GuardarImagenAsync(Guid productoId, ImagenArticulo imagen, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(imagen);
        var fila = await _contexto.ImagenesArticulo.SingleOrDefaultAsync(i => i.ProductoId == productoId, ct).ConfigureAwait(false);
        if (fila is null)
        {
            var grupoId = await _contexto.Productos.Where(p => p.Id == productoId).Select(p => p.GrupoId).SingleAsync(ct).ConfigureAwait(false);
            fila = new FilaImagenArticulo { ProductoId = productoId, GrupoId = grupoId };
            _contexto.ImagenesArticulo.Add(fila);
        }

        fila.Contenido = imagen.Contenido;
        fila.TipoContenido = imagen.TipoContenido;
        fila.ActualizadoEn = DateTimeOffset.UtcNow;
    }

    public async Task QuitarImagenAsync(Guid productoId, CancellationToken ct = default)
    {
        var fila = await _contexto.ImagenesArticulo.SingleOrDefaultAsync(i => i.ProductoId == productoId, ct).ConfigureAwait(false);
        if (fila is not null)
        {
            _contexto.ImagenesArticulo.Remove(fila);
        }
    }

    internal static string EscaparLike(string texto) =>
        texto.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

    public Task<ProductoDto?> ObtenerAsync(Guid productoId, CancellationToken ct = default) =>
        UnoAsync(_contexto.Productos.Where(p => p.Id == productoId), ct);

    // Todos en una consulta: un documento lleva muchas líneas, y un proceso en bloque, muchos documentos.
    public async Task<IReadOnlyDictionary<Guid, ProductoDto>> ObtenerVariosAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productoIds);
        return productoIds.Count == 0 ? new Dictionary<Guid, ProductoDto>()
            : (await ConDtoAsync(await PorVariosIdsAsync(productoIds, ct).ConfigureAwait(false), ct).ConfigureAwait(false)).ToDictionary(p => p.Id);
    }

    public Task<ProductoDto?> PorCodigoBarrasAsync(IReadOnlyList<string> claves, CancellationToken ct = default) =>
        claves.Count == 0 ? Task.FromResult<ProductoDto?>(null)
            : UnoAsync(_contexto.Productos.Where(p => p.CodigosBarras.Any(c => claves.Contains(c.Clave))), ct);

    public Task<ProductoDto?> PorReferenciaAsync(string referencia, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        var exacto = EscaparLike(referencia.Trim());
        return UnoAsync(_contexto.Productos.Where(p => EF.Functions.ILike(p.Referencia!, exacto, "\\")), ct);
    }

    private async Task<ProductoDto?> UnoAsync(IQueryable<Producto> consulta, CancellationToken ct)
    {
        var producto = await consulta.OrderBy(p => p.Id).AsSplitQuery().FirstOrDefaultAsync(ct).ConfigureAwait(false);
        if (producto is null)
        {
            return null;
        }

        var stocks = await StocksAsync([producto], ct).ConfigureAwait(false);
        return ProductoDto.Desde(producto, await _iva.ObtenerAsync(ct).ConfigureAwait(false), stocks.GetValueOrDefault(producto.Id));
    }

    // El catálogo se comparte por grupo (filtro global); las existencias son por empresa y las lleva el
    // libro único de Inventario: el stock de cada artículo es el de la empresa activa.
    public async Task<IReadOnlyList<ProductoDto>> ListarAsync(Guid grupoId, bool incluirInactivos = false, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default)
    {
        var consulta = _contexto.Productos.AsQueryable();
        if (!incluirInactivos)
        {
            consulta = consulta.Where(p => p.Activo);
        }

        consulta = FiltrarPorActividad(consulta, actividadesPermitidas);

        var productos = await consulta.OrderBy(p => p.Nombre).ThenBy(p => p.Id).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        return await ConDtoAsync(productos, ct).ConfigureAwait(false);
    }

    public async Task<PaginaResultado<ProductoDto>> BuscarAsync(Guid grupoId, FiltroProductos filtro, Paginacion paginacion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(paginacion);
        var consulta = await FiltrarAsync(filtro, ct).ConfigureAwait(false);
        var total = await consulta.CountAsync(ct).ConfigureAwait(false);
        var productos = await consulta
            .OrderBy(p => p.Nombre).ThenBy(p => p.Id)
            .Skip(paginacion.Saltar).Take(paginacion.TamanoPagina)
            .AsSplitQuery()
            .ToListAsync(ct).ConfigureAwait(false);
        return PaginaResultado<ProductoDto>.Crear(await ConDtoAsync(productos, ct).ConfigureAwait(false), total, paginacion);
    }

    public async Task<IReadOnlyList<Guid>> IdsAsync(FiltroProductos filtro, CancellationToken ct = default) =>
        await (await FiltrarAsync(filtro, ct).ConfigureAwait(false)).OrderBy(p => p.Nombre).ThenBy(p => p.Id).Select(p => p.Id).ToListAsync(ct).ConfigureAwait(false);

    private async Task<IQueryable<Producto>> FiltrarAsync(FiltroProductos filtro, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var consulta = _contexto.Productos.AsQueryable();
        if (!filtro.IncluirInactivos)
        {
            consulta = consulta.Where(p => p.Activo);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            // Nombre, código, alias, descripción corta, marca o cualquiera de sus códigos de barras.
            var patron = $"%{filtro.Texto.Trim()}%";
            var delCliente = filtro.ComoLosLlamaElCliente ?? [];
            consulta = consulta.Where(p =>
                delCliente.Contains(p.Id) ||
                EF.Functions.ILike(p.Nombre, patron) ||
                (p.Referencia != null && EF.Functions.ILike(p.Referencia, patron)) ||
                (p.Alias != null && EF.Functions.ILike(p.Alias, patron)) ||
                (p.DescripcionCorta != null && EF.Functions.ILike(p.DescripcionCorta, patron)) ||
                (p.Marca != null && EF.Functions.ILike(p.Marca, patron)) ||
                p.CodigosBarras.Any(c => EF.Functions.ILike(c.Codigo, patron)));
        }

        consulta = filtro.Uso switch
        {
            UsoArticulo.Venta => consulta.Where(p => p.SeVende),
            UsoArticulo.Compra => consulta.Where(p => p.SeCompra),
            _ => consulta,
        };

        if (filtro.Clase is { } clase)
        {
            consulta = consulta.Where(p => p.Clase == clase);
        }

        if (filtro.MarcaId is { } marcaId)
        {
            consulta = consulta.Where(p => p.MarcaId == marcaId);
        }

        if (filtro.FabricanteId is { } fabricanteId)
        {
            consulta = consulta.Where(p => p.FabricanteId == fabricanteId);
        }

        if (filtro.ActividadId is { } actividadId)
        {
            consulta = consulta.Where(p => p.ActividadNegocioId == actividadId || EF.Property<List<Guid>>(p, "_otrasActividades").Contains(actividadId));
        }

        if (filtro.SinFamilia)
        {
            consulta = consulta.Where(p => p.FamiliaId == null);
        }
        else if (filtro.FamiliaId is Guid familiaId)
        {
            if (filtro.SoloEsaFamilia)
            {
                consulta = consulta.Where(p => p.FamiliaId == familiaId);
            }
            else
            {
                var familias = ArbolFamilias.ConSubfamilias(familiaId, await _contexto.Familias.AsNoTracking().ToListAsync(ct).ConfigureAwait(false))
                    .Select(f => (Guid?)f.Id).ToList();
                consulta = consulta.Where(p => familias.Contains(p.FamiliaId));
            }
        }

        foreach (var caracteristica in filtro.Caracteristicas ?? [])
        {
            consulta = consulta.ConCaracteristica(_contexto, caracteristica);
        }

        return FiltrarPorActividad(consulta, filtro.ActividadesPermitidas);
    }

    public async Task<IReadOnlyList<ProductoDto>> ListarVariantesAsync(Guid padreId, CancellationToken ct = default)
    {
        var variantes = await _contexto.Productos.Where(p => p.ProductoPadreId == padreId)
            .OrderBy(p => p.Nombre).ThenBy(p => p.Id).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

        // En el orden de los valores de cada característica (S, M, L) y no en el alfabético.
        var usadas = variantes.SelectMany(v => v.Atributos).Select(a => a.CaracteristicaId).OfType<Guid>().Distinct().ToList();
        var valores = await _contexto.Caracteristicas.AsNoTracking().Where(x => usadas.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Valores, ct).ConfigureAwait(false);
        string Puesto(AtributoVariante a)
        {
            var i = a.CaracteristicaId is { } id && valores.TryGetValue(id, out var lista) ? lista.ToList().FindIndex(v => Caracteristica.Igual(v, a.Valor)) : -1;
            return i < 0 ? "9999" : i.ToString("D4", CultureInfo.InvariantCulture);
        }

        var enOrden = variantes.OrderBy(v => string.Join('·', v.AtributosEnOrden.Select(Puesto)), StringComparer.Ordinal).ToList();
        return await ConDtoAsync(enOrden, ct).ConfigureAwait(false);
    }

    // Visibilidad por actividad (área Artículos): null => sin restricción; con conjunto => solo esas
    // actividades más los artículos sin actividad (visibles siempre).
    private static IQueryable<Producto> FiltrarPorActividad(IQueryable<Producto> consulta, IReadOnlyCollection<Guid>? actividadesPermitidas)
    {
        if (actividadesPermitidas is null)
        {
            return consulta;
        }

        var ids = actividadesPermitidas as IReadOnlyList<Guid> ?? actividadesPermitidas.ToList();
        return consulta.Where(p => p.ActividadNegocioId == null || ids.Contains(p.ActividadNegocioId.Value) || EF.Property<List<Guid>>(p, "_otrasActividades").Any(a => ids.Contains(a)));
    }

    // Completa cada DTO con las existencias de la empresa activa (una consulta para todos los ids).
    private async Task<IReadOnlyList<ProductoDto>> ConDtoAsync(IReadOnlyList<Producto> productos, CancellationToken ct)
    {
        if (productos.Count == 0)
        {
            return Array.Empty<ProductoDto>();
        }

        var stocks = await StocksAsync(productos, ct).ConfigureAwait(false);
        var iva = await _iva.ObtenerAsync(ct).ConfigureAwait(false);
        return productos.Select(p => ProductoDto.Desde(p, iva, stocks.GetValueOrDefault(p.Id))).ToList();
    }

    // Sin empresa activa (petición solo de grupo) no hay existencias que mostrar. Las de un kit, los que se pueden servir con sus componentes.
    private async Task<IReadOnlyDictionary<Guid, decimal>> StocksAsync(IReadOnlyCollection<Producto> productos, CancellationToken ct)
    {
        if (_empresa.EmpresaId is not { } empresaId)
        {
            return new Dictionary<Guid, decimal>();
        }

        var kits = productos.Where(p => p.EsKit).ToList();
        if (kits.Count == 0)
        {
            return await _existencias.TotalesAsync(empresaId, productos.Select(p => p.Id).ToList(), ct).ConfigureAwait(false);
        }

        var arbol = await ArbolComposiciones.AbrirAsync(this, kits.ConvertAll(p => p.Id), soloKits: true, ct).ConfigureAwait(false);
        var stocks = await _existencias.TotalesAsync(empresaId, productos.Select(p => p.Id).Union(arbol.Ids).ToList(), ct).ConfigureAwait(false);
        var conKits = new Dictionary<Guid, decimal>(stocks);
        foreach (var kit in kits)
        {
            conKits[kit.Id] = arbol.Disponible(kit, stocks) ?? 0m;
        }

        return conKits;
    }
}

internal sealed class RepositorioUnidadesMedida : IRepositorioUnidadesMedida
{
    private readonly CatalogoDbContext _contexto;

    public RepositorioUnidadesMedida(CatalogoDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<UnidadMedida>> ListarAsync(Guid grupoId, CancellationToken ct = default) =>
        await _contexto.UnidadesMedida.OrderBy(u => u.Codigo).ToListAsync(ct).ConfigureAwait(false);

    public Task<UnidadMedida?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.UnidadesMedida.SingleOrDefaultAsync(u => u.Id == id, ct);

    public void Agregar(UnidadMedida unidad) => _contexto.UnidadesMedida.Add(unidad);

    public void Eliminar(UnidadMedida unidad) => _contexto.UnidadesMedida.Remove(unidad);

    // El índice único (grupo, código sin mayúsculas) decide: lo que ya esté, o lo que esté sembrando otra petición a la
    // vez, se queda como está.
    public async Task InsertarSiFaltanAsync(IReadOnlyCollection<UnidadMedida> unidades, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(unidades);
        foreach (var u in unidades)
        {
            var magnitud = u.Magnitud.ToString();
            await _contexto.Database.ExecuteSqlAsync($"""
                INSERT INTO catalogo.unidad_medida (id, grupo_id, codigo, nombre, plural, sinonimos, codigo_edi, magnitud, equivalencia, decimales, codigo_estandar, activa, creado_en, actualizado_en)
                VALUES ({u.Id}, {u.GrupoId}, {u.Codigo}, {u.Nombre}, {u.Plural}, {u.Sinonimos}, {u.CodigoEdi}, {magnitud}, {u.Equivalencia}, {u.Decimales}, {u.CodigoEstandar}, {u.Activa}, {u.CreadoEn}, {u.ActualizadoEn})
                ON CONFLICT DO NOTHING
                """, ct).ConfigureAwait(false);
        }
    }

    public async Task<IReadOnlyList<UnidadEnUso>> EnUsoAsync(CancellationToken ct = default)
    {
        // La unidad de compra y la de venta están siempre entre las del artículo.
        var bases = await _contexto.Productos.GroupBy(p => p.Unidad)
            .Select(g => new { Codigo = g.Key, Articulos = g.Count() }).ToListAsync(ct).ConfigureAwait(false);
        var otras = await _contexto.Productos.SelectMany(p => p.Unidades).GroupBy(u => u.Unidad)
            .Select(g => new { Codigo = g.Key, Articulos = g.Count() }).ToListAsync(ct).ConfigureAwait(false);
        return bases.Select(b => new UnidadEnUso(b.Codigo, b.Articulos, true))
            .Concat(otras.Select(o => new UnidadEnUso(o.Codigo, o.Articulos, false)))
            .OrderByDescending(u => u.Articulos).ThenBy(u => u.Codigo, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<IReadOnlyList<Producto>> ArticulosConAsync(string codigo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(codigo);
        // Sin comodines: un código puede llevar «%» o «_».
        var exacto = codigo.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
        return await _contexto.Productos
            .Where(p => EF.Functions.ILike(p.Unidad, exacto, "\\") || p.Unidades.Any(u => EF.Functions.ILike(u.Unidad, exacto, "\\")))
            .OrderBy(p => p.Id)
            .AsSplitQuery()
            .ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Familia>> FamiliasConAsync(string codigo, CancellationToken ct = default) =>
        (await _contexto.Familias.Where(f => f.Unidad != null).OrderBy(f => f.Nombre).ToListAsync(ct).ConfigureAwait(false))
            .Where(f => string.Equals(f.Unidad, codigo, StringComparison.OrdinalIgnoreCase)).ToList();
}

internal sealed class RepositorioFamilias : IRepositorioFamilias, IConsultaFamilias
{
    private readonly CatalogoDbContext _contexto;

    public RepositorioFamilias(CatalogoDbContext contexto) => _contexto = contexto;

    public Task<Familia?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Familias.SingleOrDefaultAsync(f => f.Id == id, ct);

    public async Task<IReadOnlyList<Familia>> ListarTodasAsync(Guid grupoId, CancellationToken ct = default) =>
        await _contexto.Familias.ToListAsync(ct).ConfigureAwait(false);

    public void Agregar(Familia familia) => _contexto.Familias.Add(familia);

    public void Eliminar(Familia familia) => _contexto.Familias.Remove(familia);

    public async Task<IReadOnlyDictionary<Guid, int>> ArticulosPorFamiliaAsync(CancellationToken ct = default) =>
        await _contexto.Productos.Where(p => p.FamiliaId != null).GroupBy(p => p.FamiliaId!.Value)
            .Select(g => new { g.Key, Articulos = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Articulos, ct).ConfigureAwait(false);

    public async Task RenombrarAsync(Guid familiaId, string anterior, string nuevo, bool quedaOtra, CancellationToken ct = default)
    {
        await _contexto.AbrirTransaccionAsync(ct).ConfigureAwait(false);
        await _contexto.Productos.Where(p => p.FamiliaId == familiaId)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.Familia, nuevo), ct).ConfigureAwait(false);
        await _contexto.Database.SqlQuery<int>($"SELECT public.alxor_renombrar_familia({anterior}, {nuevo}, {quedaOtra}) AS \"Value\"")
            .SingleAsync(ct).ConfigureAwait(false);
    }

    public Task<int> ReglasConNombreAsync(string nombre, CancellationToken ct = default) =>
        _contexto.Database.SqlQuery<int>($"SELECT public.alxor_reglas_de_familia({nombre}) AS \"Value\"").SingleAsync(ct);

    public async Task<IReadOnlyList<FamiliaDto>> ListarAsync(CancellationToken ct = default)
    {
        var porId = (await _contexto.Familias.AsNoTracking().ToListAsync(ct).ConfigureAwait(false)).ToDictionary(f => f.Id);
        return porId.Values.Select(f => FamiliaDto.Desde(f, porId)).ToList();
    }

    public async Task<FamiliaDto?> ObtenerAsync(Guid familiaId, CancellationToken ct = default)
    {
        var familia = await _contexto.Familias.SingleOrDefaultAsync(f => f.Id == familiaId, ct).ConfigureAwait(false);
        if (familia is null)
        {
            return null;
        }

        var todas = await _contexto.Familias.ToListAsync(ct).ConfigureAwait(false);
        return FamiliaDto.Desde(familia, todas.ToDictionary(f => f.Id));
    }
}

/// <summary>Factoría en tiempo de diseño para migraciones.</summary>
public sealed class CatalogoDbContextFactory : IDesignTimeDbContextFactory<CatalogoDbContext>
{
    public CatalogoDbContext CreateDbContext(string[] args)
    {
        var conexion = Environment.GetEnvironmentVariable("ALXOR_MIGRACIONES_CONEXION")
            ?? "Host=localhost;Port=5432;Database=alxor;Username=postgres;Password=postgres";
        var opciones = new DbContextOptionsBuilder<CatalogoDbContext>().UseNpgsql(conexion).Options;
        return new CatalogoDbContext(opciones, new PublicadorInactivo(), new ContextoVacio());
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
