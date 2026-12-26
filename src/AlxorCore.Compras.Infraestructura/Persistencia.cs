using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Compras.Infraestructura;

/// <summary>Contexto de persistencia del módulo Compras.</summary>
public sealed class ComprasDbContext : DbContextEmpresaBase, IUnidadDeTrabajoCompras
{
    public ComprasDbContext(DbContextOptions<ComprasDbContext> opciones, IPublicadorEventos publicador, IContextoEmpresa contexto)
        : base(opciones, publicador, contexto)
    {
    }

    public const string Esquema = "compras";

    public DbSet<SolicitudCompra> Solicitudes => Set<SolicitudCompra>();

    public DbSet<PedidoCompra> Pedidos => Set<PedidoCompra>();

    public DbSet<AlbaranCompra> Albaranes => Set<AlbaranCompra>();

    public DbSet<DevolucionCompra> Devoluciones => Set<DevolucionCompra>();

    public DbSet<ConceptoPorDefecto> ConceptosPorDefecto => Set<ConceptoPorDefecto>();

    public DbSet<AlxorCore.Compras.Dominio.MensajeSalida> MensajesSalida => Set<AlxorCore.Compras.Dominio.MensajeSalida>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Esquema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ComprasDbContext).Assembly);
        AplicarFiltroMultiempresa(modelBuilder);
    }
}

internal sealed class ConfiguracionSolicitud : IEntityTypeConfiguration<SolicitudCompra>
{
    public void Configure(EntityTypeBuilder<SolicitudCompra> builder)
    {
        builder.ToTable("solicitud_compra");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(s => s.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(s => s.ProveedorSugerido).HasColumnName("proveedor_sugerido").HasMaxLength(SolicitudCompra.LongitudMaximaTexto);
        builder.Property(s => s.Notas).HasColumnName("notas").HasMaxLength(500);
        builder.Property(s => s.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(s => s.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.OwnsMany(s => s.Lineas, l =>
        {
            l.ToTable("linea_solicitud");
            l.WithOwner().HasForeignKey("solicitud_id");
            l.HasKey(x => x.Id);
            l.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            l.Property(x => x.Orden).HasColumnName("orden").IsRequired();
            l.Property(x => x.Descripcion).HasColumnName("descripcion").HasMaxLength(SolicitudCompra.LongitudMaximaTexto).IsRequired();
            l.Property(x => x.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
        });
        builder.HasIndex(s => new { s.EmpresaId, s.Estado }).HasDatabaseName("ix_solicitud_empresa_estado");
        builder.Ignore(s => s.EventosDominio);
    }
}

internal sealed class ConfiguracionPedido : IEntityTypeConfiguration<PedidoCompra>
{
    public void Configure(EntityTypeBuilder<PedidoCompra> builder)
    {
        builder.ToTable("pedido_compra");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(p => p.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(p => p.ProveedorId).HasColumnName("proveedor_id");
        builder.Property(p => p.ProveedorTexto).HasColumnName("proveedor_texto").HasMaxLength(PedidoCompra.LongitudMaximaTexto).IsRequired();
        builder.Property(p => p.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(p => p.Ejercicio).HasColumnName("ejercicio").IsRequired();
        builder.Property(p => p.Numero).HasColumnName("numero").IsRequired();
        builder.Property(p => p.Serie).HasColumnName("serie").HasMaxLength(10);
        builder.Ignore(p => p.NumeroCompleto);
        builder.Property(p => p.SolicitudOrigenId).HasColumnName("solicitud_origen_id");
        builder.Property(p => p.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(p => p.CreadoEn).HasColumnName("creado_en").IsRequired();

        // Cabecera de gestión y logística del pedido (todas opcionales; el albarán la hereda).
        builder.Property(p => p.AlmacenId).HasColumnName("almacen_id");
        builder.Property(p => p.AlmacenNombre).HasColumnName("almacen_nombre").HasMaxLength(PedidoCompra.LongitudMaximaTexto);
        builder.Property(p => p.Incoterm).HasColumnName("incoterm").HasMaxLength(3);
        builder.Property(p => p.TransportistaId).HasColumnName("transportista_id");
        builder.Property(p => p.TransportistaNombre).HasColumnName("transportista_nombre").HasMaxLength(PedidoCompra.LongitudMaximaTexto);
        builder.Property(p => p.Portes).HasColumnName("portes").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(p => p.CentroCosteId).HasColumnName("centro_coste_id");
        builder.Property(p => p.Observaciones).HasColumnName("observaciones").HasMaxLength(PedidoCompra.LongitudMaximaObservaciones);
        builder.Property(p => p.NotasInternas).HasColumnName("notas_internas").HasMaxLength(PedidoCompra.LongitudMaximaObservaciones);
        builder.Property(p => p.ProveedorNif).HasColumnName("proveedor_nif").HasMaxLength(20);
        builder.Property(p => p.ProveedorDomicilio).HasColumnName("proveedor_domicilio").HasMaxLength(PedidoCompra.LongitudMaximaDomicilio);
        builder.Property(p => p.FechaPrevista).HasColumnName("fecha_prevista");
        builder.Property(p => p.DireccionEntrega).HasColumnName("direccion_entrega").HasMaxLength(PedidoCompra.LongitudMaximaDireccionEntrega);
        builder.Property(p => p.CompradorId).HasColumnName("comprador_id");
        builder.Property(p => p.CompradorNombre).HasColumnName("comprador_nombre").HasMaxLength(Autor.LongitudMaximaNombre);
        builder.Property(p => p.AtencionDe).HasColumnName("atencion_de").HasMaxLength(PedidoCompra.LongitudMaximaPersona);
        builder.Property(p => p.Referencia).HasColumnName("referencia").HasMaxLength(PedidoCompra.LongitudMaximaReferenciaPedido);
        builder.Property(p => p.FormaPagoId).HasColumnName("forma_pago_id");
        builder.Property(p => p.FormaPagoNombre).HasColumnName("forma_pago_nombre").HasMaxLength(PedidoCompra.LongitudMaximaTexto);
        builder.EnSuMoneda();
        builder.Property(p => p.EnviadoEn).HasColumnName("enviado_en");
        builder.Property(p => p.EnviadoA).HasColumnName("enviado_a").HasMaxLength(PedidoCompra.LongitudMaximaDestinatarios);
        builder.Property(p => p.EnviadoPor).HasColumnName("enviado_por").HasMaxLength(20).HasConversion<string>();
        builder.Property(p => p.ModificadoEn).HasColumnName("modificado_en");

        builder.OwnsMany(p => p.Lineas, l =>
        {
            l.ToTable("linea_pedido");
            l.WithOwner().HasForeignKey("pedido_id");
            l.LineaDeCompra();
            l.Property(x => x.CantidadRecibida).HasColumnName("cantidad_recibida").HasColumnType("numeric(14,3)").IsRequired();
            l.Property(x => x.CantidadFacturada).HasColumnName("cantidad_facturada").HasColumnType("numeric(14,3)").IsRequired();
            l.Property(x => x.CantidadSinFactura).HasColumnName("cantidad_sin_factura").HasColumnType("numeric(14,3)").HasDefaultValue(0m).IsRequired();
            l.Property(x => x.CantidadAnulada).HasColumnName("cantidad_anulada").HasColumnType("numeric(14,3)").HasDefaultValue(0m).IsRequired();
            l.Property(x => x.MotivoAnulada).HasColumnName("motivo_anulada").HasMaxLength(PedidoCompra.LongitudMaximaMotivo);
            l.Property(x => x.FechaPrevista).HasColumnName("fecha_prevista");
        });

        builder.OwnsMany(p => p.Conceptos, c =>
        {
            c.ToTable("concepto_pedido_compra");
            c.WithOwner().HasForeignKey("pedido_id");
            c.ConceptoDeCompra();
        });
        builder.Ignore(p => p.ConceptosAparte);

        // Lo que cada factura de compra (gasto) facturó de cada línea y de cada concepto adicional (para deshacerlo si se anula).
        builder.OwnsMany(p => p.Facturaciones, f =>
        {
            f.ToTable("facturacion_pedido_compra");
            f.WithOwner().HasForeignKey("pedido_id");
            f.HasKey(x => x.Id);
            f.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            f.Property(x => x.Orden).HasColumnName("orden").IsRequired();
            f.Property(x => x.GastoId).HasColumnName("gasto_id").IsRequired();
            f.Property(x => x.LineaPedidoId).HasColumnName("linea_pedido_id");
            f.Property(x => x.ConceptoId).HasColumnName("concepto_id");
            f.Property(x => x.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)");
            f.Property(x => x.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            f.HasIndex(x => x.GastoId).HasDatabaseName("ix_facturacion_pedido_compra_gasto");
        });
        builder.Ignore(p => p.GastoIds);

        builder.HasIndex(p => new { p.EmpresaId, p.Estado }).HasDatabaseName("ix_pedido_empresa_estado");
        // Con el proveedor: antes cada uno llevaba su cuenta, y hay números repetidos de proveedores distintos.
        builder.HasIndex(p => new { p.EmpresaId, p.Serie, p.Ejercicio, p.ProveedorId, p.Numero })
            .IsUnique().AreNullsDistinct(false).HasFilter("proveedor_id IS NOT NULL").HasDatabaseName("ux_pedido_serie_proveedor");
        builder.HasIndex(p => new { p.EmpresaId, p.Fecha }).HasDatabaseName("ix_pedido_empresa_fecha");
        builder.Ignore(p => p.EventosDominio);
    }
}

internal sealed class RepositorioSolicitudes : IRepositorioSolicitudes
{
    private readonly ComprasDbContext _contexto;
    public RepositorioSolicitudes(ComprasDbContext contexto) => _contexto = contexto;

    public Task<SolicitudCompra?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Solicitudes.SingleOrDefaultAsync(s => s.Id == id, ct);

    public void Agregar(SolicitudCompra solicitud) => _contexto.Solicitudes.Add(solicitud);

    public async Task<IReadOnlyList<SolicitudDto>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var lista = await _contexto.Solicitudes.AsNoTracking().Where(s => s.EmpresaId == empresaId)
            .OrderByDescending(s => s.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
        return lista.Select(SolicitudDto.Desde).ToList();
    }

    public async Task<SolicitudDto?> ObtenerDtoAsync(Guid id, CancellationToken ct = default)
    {
        var s = await _contexto.Solicitudes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
        return s is null ? null : SolicitudDto.Desde(s);
    }
}

internal sealed class RepositorioPedidos : IRepositorioPedidos
{
    private readonly ComprasDbContext _contexto;
    public RepositorioPedidos(ComprasDbContext contexto) => _contexto = contexto;

    public Task<PedidoCompra?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Pedidos.SingleOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<PedidoCompra>> ListarPorGastoAsync(Guid gastoId, CancellationToken ct = default) =>
        await _contexto.Pedidos.Where(p => p.Facturaciones.Any(f => f.GastoId == gastoId)).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<PedidoCompra>> DeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, CancellationToken ct = default) =>
        await _contexto.Pedidos.Where(p => p.EmpresaId == empresaId && p.Lineas.Any(l => lineaIds.Contains(l.Id))).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<PedidoCompra>> DeLineasYConceptosAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, IReadOnlyCollection<Guid> conceptoIds, CancellationToken ct = default) =>
        await _contexto.Pedidos.Where(p => p.EmpresaId == empresaId && (p.Lineas.Any(l => lineaIds.Contains(l.Id)) || p.Conceptos.Any(c => conceptoIds.Contains(c.Id)))).OrderBy(p => p.Fecha).ThenBy(p => p.Numero)
            .AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<PedidoCompra>> PorRecibirAsync(Guid empresaId, Guid proveedorId, CancellationToken ct = default) =>
        await DeRecibir(_contexto.Pedidos.AsNoTracking().Where(p => p.EmpresaId == empresaId && p.ProveedorId == proveedorId))
            .OrderBy(p => p.Fecha).ThenBy(p => p.Numero).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<Guid, string>> NumerosAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        ids.Count == 0 ? new Dictionary<Guid, string>()
            : (await _contexto.Pedidos.AsNoTracking().Where(p => p.EmpresaId == empresaId && ids.Contains(p.Id)).Select(p => new { p.Id, p.Serie, p.Ejercicio, p.Numero }).ToListAsync(ct).ConfigureAwait(false))
                .ToDictionary(p => p.Id, p => PedidoCompra.NumeroDe(p.Serie, p.Ejercicio, p.Numero));

    public void Agregar(PedidoCompra pedido) => _contexto.Pedidos.Add(pedido);

    public async Task<IReadOnlyList<PedidoDto>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var lista = await _contexto.Pedidos.AsNoTracking().Where(p => p.EmpresaId == empresaId)
            .OrderByDescending(p => p.CreadoEn).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        return lista.Select(PedidoDto.Desde).ToList();
    }

    public async Task<ListaPedidosCompra> BuscarAsync(Guid empresaId, FiltroPedidosCompra filtro, DateOnly hoy, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var consulta = _contexto.Pedidos.AsNoTracking().Where(p => p.EmpresaId == empresaId
            && (filtro.Desde == null || p.Fecha >= filtro.Desde)
            && (filtro.Hasta == null || p.Fecha <= filtro.Hasta)
            && (filtro.ProveedorId == null || p.ProveedorId == filtro.ProveedorId)
            && (filtro.Estado == null || p.Estado == filtro.Estado)
            && (filtro.AlmacenId == null || p.AlmacenId == filtro.AlmacenId || p.Lineas.Any(l => l.AlmacenId == filtro.AlmacenId))
            && (filtro.CompradorId == null || p.CompradorId == filtro.CompradorId));
        if (filtro.EntregaHasta is { } entrega)
        {
            consulta = SeEsperan(consulta, entrega);
        }

        consulta = filtro.Pendientes switch
        {
            PedidosCompraPendientes.DeRecibir => DeRecibir(consulta),
            PedidosCompraPendientes.Retrasados => SeEsperan(consulta, hoy.AddDays(-1)),
            PedidosCompraPendientes.DeFacturar => consulta.Where(p =>
                (p.Estado == EstadoPedido.Confirmado || p.Estado == EstadoPedido.Recibido) && p.Lineas.Any(l => l.CantidadRecibida > l.CantidadFacturada + l.CantidadSinFactura)),
            PedidosCompraPendientes.DeEnviar => consulta.Where(p => (p.Estado == EstadoPedido.Confirmado || p.Estado == EstadoPedido.Recibido) && (p.EnviadoEn == null || p.ModificadoEn > p.EnviadoEn)),
            _ => consulta,
        };

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{MapeoDeCompras.Literal(filtro.Texto.Trim())}%";
            consulta = consulta.Where(p => EF.Functions.ILike(p.ProveedorTexto, patron, "\\")
                || (p.Referencia != null && EF.Functions.ILike(p.Referencia, patron, "\\"))
                || (p.CompradorNombre != null && EF.Functions.ILike(p.CompradorNombre, patron, "\\"))
                || EF.Functions.ILike(p.Serie == null ? p.Numero.ToString() : p.Serie + p.Ejercicio.ToString() + "/" + p.Numero.ToString().PadLeft(5, '0'), patron, "\\")
                || p.Lineas.Any(l => EF.Functions.ILike(l.Descripcion, patron, "\\") || (l.ReferenciaProveedor != null && EF.Functions.ILike(l.ReferenciaProveedor, patron, "\\"))));
        }

        var pedidos = await consulta.OrderByDescending(p => p.Fecha).ThenByDescending(p => p.Ejercicio).ThenByDescending(p => p.Numero)
            .Take(FiltroPedidosCompra.Maximo + 1).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        return new ListaPedidosCompra(pedidos.Take(FiltroPedidosCompra.Maximo).Select(p => PedidoCompraResumen.De(p, hoy)).ToList(), pedidos.Count > FiltroPedidosCompra.Maximo);
    }

    /// <summary>Los que tienen algo por recibir: lo mismo que <see cref="PedidoCompra.SeEspera"/>.</summary>
    private static IQueryable<PedidoCompra> DeRecibir(IQueryable<PedidoCompra> pedidos) => pedidos.Where(p =>
        ((p.Estado == EstadoPedido.Confirmado || p.Estado == EstadoPedido.Recibido) && p.Lineas.Any(l => l.Cantidad - l.CantidadAnulada - l.CantidadRecibida > 0m))
        || (p.Estado == EstadoPedido.Facturado && p.Lineas.Any(l => l.ProductoId != null && l.Cantidad - l.CantidadAnulada - l.CantidadRecibida > 0m)));

    /// <summary>Los que tienen algo por recibir que se espera ese día o antes. Lo que no tiene fecha no sale.</summary>
    private static IQueryable<PedidoCompra> SeEsperan(IQueryable<PedidoCompra> pedidos, DateOnly hasta) => pedidos.Where(p =>
        ((p.Estado == EstadoPedido.Confirmado || p.Estado == EstadoPedido.Recibido) && p.Lineas.Any(l => l.Cantidad - l.CantidadAnulada - l.CantidadRecibida > 0m && (l.FechaPrevista ?? p.FechaPrevista) <= hasta))
        || (p.Estado == EstadoPedido.Facturado && p.Lineas.Any(l => l.ProductoId != null && l.Cantidad - l.CantidadAnulada - l.CantidadRecibida > 0m && (l.FechaPrevista ?? p.FechaPrevista) <= hasta)));

    public async Task<string?> OtroConReferenciaAsync(Guid empresaId, Guid proveedorId, string referencia, Guid salvo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        var suya = MapeoDeCompras.Literal(referencia.Trim());
        var otro = await _contexto.Pedidos.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId && p.ProveedorId == proveedorId && p.Id != salvo && p.Estado != EstadoPedido.Cancelado && p.Referencia != null && EF.Functions.ILike(p.Referencia, suya, "\\"))
            .OrderByDescending(p => p.Fecha).ThenByDescending(p => p.Numero).Select(p => new { p.Serie, p.Ejercicio, p.Numero }).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return otro is null ? null : PedidoCompra.NumeroDe(otro.Serie, otro.Ejercicio, otro.Numero);
    }

    public async Task<IReadOnlyList<PedidoCompra>> ListarAbiertosAsync(Guid empresaId, Guid? proveedorId, CancellationToken ct = default) =>
        await _contexto.Pedidos.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId
                        && (p.Estado == EstadoPedido.Confirmado || p.Estado == EstadoPedido.Recibido || p.Estado == EstadoPedido.PendienteAprobacion)
                        && (proveedorId == null || p.ProveedorId == proveedorId))
            .OrderBy(p => p.Fecha).ThenBy(p => p.Numero).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<PedidoDto?> ObtenerDtoAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var p = await _contexto.Pedidos.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.EmpresaId == empresaId, ct).ConfigureAwait(false);
        return p is null ? null : PedidoDto.Desde(p);
    }

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serie);
        await _contexto.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        var prefijo = serie.PrefijoONulo;
        return NumeracionDocumentos.EnEntero(await _contexto.SiguienteNumeroAsync<PedidoCompra>("pedido_compra", empresaId, serie, p => p.EmpresaId == empresaId && p.Serie == prefijo, p => p.Ejercicio, p => p.Numero, ct)
            .ConfigureAwait(false));
    }

    public async Task<IReadOnlyList<SugerenciaArticuloCompra>> ArticulosFrecuentesDeProveedorAsync(Guid empresaId, Guid proveedorId, int limite, CancellationToken ct = default)
    {
        // Líneas (con artículo) de todos los pedidos a este proveedor; se agregan por artículo.
        var filas = await _contexto.Pedidos.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId && p.ProveedorId == proveedorId)
            .SelectMany(p => p.Lineas.Where(l => l.ProductoId != null)
                .Select(l => new { l.ProductoId, l.Descripcion, l.PrecioUnitario, l.Conceptos, p.Cambio, l.Descuento, l.Descuento2, l.Unidad, p.Fecha, p.CreadoEn }))
            .ToListAsync(ct).ConfigureAwait(false);

        return filas.GroupBy(x => x.ProductoId!.Value)
            .Select(g =>
            {
                var ultima = g.OrderByDescending(x => x.Fecha).ThenByDescending(x => x.CreadoEn).First();
                return new SugerenciaArticuloCompra(g.Key, ultima.Descripcion, g.Count(), Neto(ultima.PrecioUnitario, ultima.Conceptos, ultima.Cambio, ultima.Descuento, ultima.Descuento2), ultima.Fecha, ultima.Unidad);
            })
            .OrderByDescending(s => s.Veces).ThenByDescending(s => s.UltimaFecha)
            .Take(limite).ToList();
    }

    public async Task<IReadOnlyList<SugerenciaProveedorCompra>> ProveedoresFrecuentesDeArticuloAsync(Guid empresaId, Guid productoId, int limite, CancellationToken ct = default)
    {
        var filas = await _contexto.Pedidos.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId && p.ProveedorId != null)
            .SelectMany(p => p.Lineas.Where(l => l.ProductoId == productoId)
                .Select(l => new { p.ProveedorId, p.ProveedorTexto, l.PrecioUnitario, l.Conceptos, p.Cambio, l.Descuento, l.Descuento2, l.Unidad, p.Fecha, p.CreadoEn }))
            .ToListAsync(ct).ConfigureAwait(false);

        return filas.GroupBy(x => x.ProveedorId!.Value)
            .Select(g =>
            {
                var ultima = g.OrderByDescending(x => x.Fecha).ThenByDescending(x => x.CreadoEn).First();
                return new SugerenciaProveedorCompra(g.Key, ultima.ProveedorTexto ?? string.Empty, g.Count(), Neto(ultima.PrecioUnitario, ultima.Conceptos, ultima.Cambio, ultima.Descuento, ultima.Descuento2), ultima.Fecha, ultima.Unidad);
            })
            .OrderByDescending(s => s.Veces).ThenByDescending(s => s.UltimaFecha)
            .Take(limite).ToList();
    }

    /// <summary>Lo que dio el proveedor por una unidad, en euros: sin los conceptos adicionales que ese pedido llevaba en el precio.</summary>
    private static decimal Neto(decimal precio, IReadOnlyList<CargoDeLinea> conceptos, decimal cambio, decimal descuento, decimal descuento2) =>
        Math.Round((precio - CalculoCargos.EnElPrecio(conceptos)) * cambio * (1m - (descuento / 100m)) * (1m - (descuento2 / 100m)), PedidoCompra.DecimalesPrecio, MidpointRounding.AwayFromZero);

    public async Task<IReadOnlyList<CompraPendiente>> PendienteRecibirAsync(Guid empresaId, CancellationToken ct = default)
    {
        EstadoPedido[] enBorrador = [EstadoPedido.Borrador, EstadoPedido.PendienteAprobacion];
        EstadoPedido[] vivos = [EstadoPedido.Confirmado, EstadoPedido.Recibido, EstadoPedido.Facturado, .. enBorrador];
        var filas = await _contexto.Pedidos.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId && vivos.Contains(p.Estado))
            .SelectMany(p => p.Lineas.Where(l => l.ProductoId != null)
                .Select(l => new { ProductoId = l.ProductoId!.Value, AlmacenId = l.AlmacenId ?? p.AlmacenId, p.Estado, Pendiente = (l.Cantidad - l.CantidadAnulada - l.CantidadRecibida) * l.FactorUnidad }))
            .Where(x => x.Pendiente > 0m)
            .ToListAsync(ct).ConfigureAwait(false);

        return filas
            .GroupBy(x => (x.ProductoId, x.AlmacenId))
            .Select(g => new CompraPendiente(g.Key.ProductoId, g.Key.AlmacenId, Suma(g.Where(x => !enBorrador.Contains(x.Estado)).Select(x => x.Pendiente)),
                Suma(g.Where(x => enBorrador.Contains(x.Estado)).Select(x => x.Pendiente))))
            .ToList();

        static decimal Suma(IEnumerable<decimal> cantidades) => Math.Round(cantidades.Sum(), 3, MidpointRounding.AwayFromZero);
    }
}

/// <summary>Factoría en tiempo de diseño para migraciones.</summary>
public sealed class ComprasDbContextFactory : IDesignTimeDbContextFactory<ComprasDbContext>
{
    public ComprasDbContext CreateDbContext(string[] args)
    {
        var conexion = Environment.GetEnvironmentVariable("ALXOR_MIGRACIONES_CONEXION")
            ?? "Host=localhost;Port=5432;Database=alxor;Username=postgres;Password=postgres";
        var opciones = new DbContextOptionsBuilder<ComprasDbContext>().UseNpgsql(conexion).Options;
        return new ComprasDbContext(opciones, new PublicadorInactivo(), new ContextoVacio());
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
