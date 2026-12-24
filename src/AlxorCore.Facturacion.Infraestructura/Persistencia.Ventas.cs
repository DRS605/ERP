using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>Mapeo EF Core del pedido de venta y sus líneas.</summary>
internal sealed class ConfiguracionPedidoVenta : IEntityTypeConfiguration<PedidoVenta>
{
    public void Configure(EntityTypeBuilder<PedidoVenta> builder)
    {
        builder.ToTable("pedido_venta");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(p => p.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(p => p.ClienteId).HasColumnName("cliente_id").IsRequired();
        builder.Property(p => p.ClienteNombre).HasColumnName("cliente_nombre").HasMaxLength(PedidoVenta.LongitudMaximaTexto).IsRequired();
        builder.Property(p => p.FacturarAId).HasColumnName("facturar_a_id");
        builder.Property(p => p.FacturarANombre).HasColumnName("facturar_a_nombre").HasMaxLength(200);
        builder.Ignore(p => p.PagadorId);
        builder.Ignore(p => p.PagadorNombre);
        builder.EnSuMoneda();
        builder.HasIndex(p => p.FacturarAId).HasDatabaseName("ix_pedido_venta_facturar_a").HasFilter("facturar_a_id IS NOT NULL");
        builder.Property(p => p.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(p => p.FechaEntrega).HasColumnName("fecha_entrega");
        builder.Property(p => p.Referencia).HasColumnName("referencia").HasMaxLength(PedidoVenta.LongitudMaximaReferencia);
        builder.Ignore(p => p.ParaCuando);
        builder.Property(p => p.Ejercicio).HasColumnName("ejercicio").IsRequired();
        builder.Property(p => p.Numero).HasColumnName("numero").IsRequired();
        builder.Property(p => p.Serie).HasColumnName("serie").HasMaxLength(10);
        builder.Property(p => p.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(p => p.FacturaId).HasColumnName("factura_id");
        builder.Property(p => p.CreadoEn).HasColumnName("creado_en").IsRequired();

        // Cabecera de gestión y logística del pedido (todas opcionales; el albarán y la factura la heredan).
        builder.Property(p => p.ComercialId).HasColumnName("comercial_id");
        builder.Property(p => p.ComercialNombre).HasColumnName("comercial_nombre").HasMaxLength(PedidoVenta.LongitudMaximaTexto);
        builder.Property(p => p.AlmacenId).HasColumnName("almacen_id");
        builder.Property(p => p.AlmacenNombre).HasColumnName("almacen_nombre").HasMaxLength(PedidoVenta.LongitudMaximaTexto);
        builder.Property(p => p.DireccionEnvio).HasColumnName("direccion_envio").HasMaxLength(PedidoVenta.LongitudMaximaDireccionEnvio);
        builder.Property(p => p.Incoterm).HasColumnName("incoterm").HasMaxLength(3);
        builder.Property(p => p.TransportistaId).HasColumnName("transportista_id");
        builder.Property(p => p.TransportistaNombre).HasColumnName("transportista_nombre").HasMaxLength(PedidoVenta.LongitudMaximaTexto);
        builder.Property(p => p.Portes).HasColumnName("portes").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(p => p.CentroCosteId).HasColumnName("centro_coste_id");
        builder.Property(p => p.Observaciones).HasColumnName("observaciones").HasMaxLength(PedidoVenta.LongitudMaximaObservaciones);
        builder.Property(p => p.NotasInternas).HasColumnName("notas_internas").HasMaxLength(PedidoVenta.LongitudMaximaObservaciones);
        builder.Property(p => p.FormaPagoId).HasColumnName("forma_pago_id");
        builder.Property(p => p.FormaPagoNombre).HasColumnName("forma_pago_nombre").HasMaxLength(PedidoVenta.LongitudMaximaTexto);
        builder.Property(p => p.SolicitadoPor).HasColumnName("solicitado_por").HasMaxLength(PedidoVenta.LongitudMaximaSolicitante);
        builder.Property(p => p.Via).HasColumnName("via").HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Urgente).HasColumnName("urgente").HasDefaultValue(false).IsRequired();

        builder.OwnsMany(p => p.Lineas, linea =>
        {
            linea.ToTable("linea_pedido_venta");
            linea.WithOwner().HasForeignKey("pedido_venta_id");
            linea.HasKey(l => l.Id);
            linea.Property(l => l.Id).HasColumnName("id").ValueGeneratedNever();
            linea.Property(l => l.Orden).HasColumnName("orden").IsRequired();
            linea.Property(l => l.ProductoId).HasColumnName("producto_id");
            linea.Property(l => l.Descripcion).HasColumnName("descripcion").HasMaxLength(300).IsRequired();
            linea.Property(l => l.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            linea.Property(l => l.PrecioUnitario).HasColumnName("precio_unitario").HasColumnType("numeric(18,6)").IsRequired();
            linea.Property(l => l.PorcentajeDescuento).HasColumnName("descuento").HasColumnType("numeric(5,2)").IsRequired();
            linea.Property(l => l.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(AlxorCore.Nucleo.Comun.Impuesto.LongitudMaximaCodigo).IsRequired();
            linea.Property(l => l.CantidadServida).HasColumnName("cantidad_servida").HasColumnType("numeric(14,3)").IsRequired();
            linea.Property(l => l.CantidadFacturada).HasColumnName("cantidad_facturada").HasColumnType("numeric(14,3)").IsRequired();
            linea.Property(l => l.CantidadSinFactura).HasColumnName("cantidad_sin_factura").HasColumnType("numeric(14,3)").HasDefaultValue(0m).IsRequired();
            linea.Property(l => l.CantidadAnulada).HasColumnName("cantidad_anulada").HasColumnType("numeric(14,3)").HasDefaultValue(0m).IsRequired();
            linea.Property(l => l.MotivoAnulada).HasColumnName("motivo_anulada").HasMaxLength(PedidoVenta.LongitudMaximaMotivo);
            linea.Property(l => l.PresupuestoId).HasColumnName("presupuesto_id");
            linea.Property(l => l.LineaPresupuestoId).HasColumnName("linea_presupuesto_id");
            linea.Property(l => l.CantidadPresupuesto).HasColumnName("cantidad_presupuesto").HasColumnType("numeric(14,3)").HasDefaultValue(0m).IsRequired();
            linea.HasIndex(l => l.PresupuestoId).HasDatabaseName("ix_linea_pedido_venta_presupuesto").HasFilter("presupuesto_id IS NOT NULL");
            linea.Property(l => l.Kit).HasColumnName("kit").HasColumnType("jsonb").HasConversion(AlxorCore.Persistencia.ConversionJson.Objeto<KitDeLinea>());
            linea.Property(l => l.ReferenciaCliente).HasColumnName("referencia_cliente").HasMaxLength(InstantaneaDeLinea.LongitudMaximaReferenciaCliente);
            linea.MedidasYCargos();
        });

        builder.OwnsMany(p => p.Cargos, cargo => cargo.Cargos("linea_cargo_pedido_venta", "pedido_venta_id"));

        // Lo que cada factura del pedido facturó de cada línea (para deshacerlo si se anula).
        builder.OwnsMany(p => p.Facturaciones, f =>
        {
            f.ToTable("facturacion_pedido_venta");
            f.WithOwner().HasForeignKey("pedido_venta_id");
            f.HasKey(x => x.Id);
            f.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            f.Property(x => x.Orden).HasColumnName("orden").IsRequired();
            f.Property(x => x.FacturaId).HasColumnName("factura_id").IsRequired();
            f.Property(x => x.LineaPedidoId).HasColumnName("linea_pedido_id").IsRequired();
            f.Property(x => x.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            f.Property(x => x.CantidadServidaConFactura).HasColumnName("cantidad_servida_con_factura").HasColumnType("numeric(14,3)").IsRequired();
            f.HasIndex(x => x.FacturaId).HasDatabaseName("ix_facturacion_pedido_venta_factura");
        });
        builder.Property(p => p.FacturaCargosId).HasColumnName("factura_cargos_id");
        builder.Ignore(p => p.PresupuestoIds);
        builder.Ignore(p => p.FacturaIds);
        builder.Ignore(p => p.CargosAparte);
        builder.Ignore(p => p.HayEntregas);
        builder.Ignore(p => p.Situacion);
        builder.Ignore(p => p.ConMovimiento);
        builder.Ignore(p => p.Carga);

        builder.HasIndex(p => new { p.EmpresaId, p.Serie, p.Ejercicio, p.Numero }).IsUnique().AreNullsDistinct(false).HasDatabaseName("ux_pedido_venta_empresa_serie_ejercicio_numero");
        builder.Ignore(p => p.EventosDominio);
    }
}

/// <summary>Mapeo EF Core del albarán de venta y sus líneas.</summary>
internal sealed class ConfiguracionAlbaranVenta : IEntityTypeConfiguration<AlbaranVenta>
{
    public void Configure(EntityTypeBuilder<AlbaranVenta> builder)
    {
        builder.ToTable("albaran_venta");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(a => a.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(a => a.PedidoId).HasColumnName("pedido_id");
        builder.Property(a => a.ClienteId).HasColumnName("cliente_id").IsRequired();
        builder.Property(a => a.ClienteNombre).HasColumnName("cliente_nombre").HasMaxLength(200).IsRequired();
        builder.Property(a => a.FacturarAId).HasColumnName("facturar_a_id");
        builder.Property(a => a.FacturarANombre).HasColumnName("facturar_a_nombre").HasMaxLength(200);
        builder.Ignore(a => a.PagadorId);
        builder.Ignore(a => a.PagadorNombre);
        builder.EnSuMoneda();
        builder.HasIndex(a => a.FacturarAId).HasDatabaseName("ix_albaran_venta_facturar_a").HasFilter("facturar_a_id IS NOT NULL");
        builder.Property(a => a.Numero).HasColumnName("numero").IsRequired();
        builder.Property(a => a.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(a => a.Serie).HasColumnName("serie").HasMaxLength(10);
        builder.Property(a => a.Referencia).HasColumnName("referencia").HasMaxLength(AlbaranVenta.LongitudMaximaReferencia);
        builder.Property(a => a.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(a => a.MotivoCierre).HasColumnName("motivo_cierre").HasMaxLength(AlbaranVenta.LongitudMaximaMotivo);
        builder.Property(a => a.CerradoEn).HasColumnName("cerrado_en");
        builder.Property(a => a.ContableId).HasColumnName("contable_id").IsRequired();
        builder.Property(a => a.CreadoEn).HasColumnName("creado_en").IsRequired();

        // Cabecera de gestión y logística del albarán (todas opcionales).
        builder.Property(a => a.ComercialId).HasColumnName("comercial_id");
        builder.Property(a => a.ComercialNombre).HasColumnName("comercial_nombre").HasMaxLength(AlbaranVenta.LongitudMaximaTexto);
        builder.Property(a => a.AlmacenId).HasColumnName("almacen_id");
        builder.Property(a => a.AlmacenNombre).HasColumnName("almacen_nombre").HasMaxLength(AlbaranVenta.LongitudMaximaTexto);
        builder.Property(a => a.DireccionEnvio).HasColumnName("direccion_envio").HasMaxLength(AlbaranVenta.LongitudMaximaDireccionEnvio);
        builder.Property(a => a.Incoterm).HasColumnName("incoterm").HasMaxLength(3);
        builder.Property(a => a.TransportistaId).HasColumnName("transportista_id");
        builder.Property(a => a.TransportistaNombre).HasColumnName("transportista_nombre").HasMaxLength(AlbaranVenta.LongitudMaximaTexto);
        builder.Property(a => a.Portes).HasColumnName("portes").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(a => a.Matricula).HasColumnName("matricula").HasMaxLength(AlbaranVenta.LongitudMaximaTexto);
        builder.Property(a => a.Conductor).HasColumnName("conductor").HasMaxLength(AlbaranVenta.LongitudMaximaTexto);
        builder.Property(a => a.FechaSalida).HasColumnName("fecha_salida");
        builder.Property(a => a.FechaLlegada).HasColumnName("fecha_llegada");
        builder.Property(a => a.CentroCosteId).HasColumnName("centro_coste_id");
        builder.Property(a => a.Observaciones).HasColumnName("observaciones").HasMaxLength(AlbaranVenta.LongitudMaximaObservaciones);
        builder.Property(a => a.NotasInternas).HasColumnName("notas_internas").HasMaxLength(AlbaranVenta.LongitudMaximaObservaciones);
        builder.Property(a => a.FormaPagoId).HasColumnName("forma_pago_id");
        builder.Property(a => a.FormaPagoNombre).HasColumnName("forma_pago_nombre").HasMaxLength(AlbaranVenta.LongitudMaximaTexto);
        builder.Property(a => a.Bultos).HasColumnName("bultos");
        builder.Property(a => a.PesoKg).HasColumnName("peso_kg").HasColumnType("numeric(14,3)");
        builder.Property(a => a.MencionPlastico).HasColumnName("mencion_plastico").HasMaxLength(Factura.LongitudMaximaMencionPlastico);

        builder.OwnsMany(a => a.Lineas, linea =>
        {
            linea.ToTable("linea_albaran_venta");
            linea.WithOwner().HasForeignKey("albaran_venta_id");
            linea.HasKey(l => l.Id);
            linea.Property(l => l.Id).HasColumnName("id").ValueGeneratedNever();
            linea.Property(l => l.Orden).HasColumnName("orden").IsRequired();
            linea.Property(l => l.PedidoId).HasColumnName("pedido_id");
            linea.Property(l => l.LineaPedidoId).HasColumnName("linea_pedido_id");
            linea.Property(l => l.PresupuestoId).HasColumnName("presupuesto_id");
            linea.Property(l => l.LineaPresupuestoId).HasColumnName("linea_presupuesto_id");
            linea.Property(l => l.Lote).HasColumnName("lote").HasMaxLength(LineaAlbaranVenta.LongitudMaximaLote);
            linea.Property(l => l.ProductoId).HasColumnName("producto_id");
            linea.Property(l => l.Descripcion).HasColumnName("descripcion").HasMaxLength(300).IsRequired();
            linea.Property(l => l.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            linea.Property(l => l.PrecioUnitario).HasColumnName("precio_unitario").HasColumnType("numeric(18,6)");
            linea.Property(l => l.PorcentajeDescuento).HasColumnName("descuento").HasColumnType("numeric(5,2)").IsRequired();
            linea.Property(l => l.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(AlxorCore.Nucleo.Comun.Impuesto.LongitudMaximaCodigo).IsRequired();
            linea.Property(l => l.CosteUnitario).HasColumnName("coste_unitario").HasColumnType("numeric(14,4)");
            linea.Property(l => l.CantidadFacturada).HasColumnName("cantidad_facturada").HasColumnType("numeric(14,3)").IsRequired();
            linea.Property(l => l.CantidadDevuelta).HasColumnName("cantidad_devuelta").HasColumnType("numeric(14,3)").HasDefaultValue(0m).IsRequired();
            linea.Property(l => l.CantidadAbonada).HasColumnName("cantidad_abonada").HasColumnType("numeric(14,3)").HasDefaultValue(0m).IsRequired();
            linea.Ignore(l => l.CantidadDescontada);
            linea.Property(l => l.Kit).HasColumnName("kit").HasColumnType("jsonb").HasConversion(AlxorCore.Persistencia.ConversionJson.Objeto<KitDeLinea>());
            linea.Property(l => l.ReferenciaCliente).HasColumnName("referencia_cliente").HasMaxLength(InstantaneaDeLinea.LongitudMaximaReferenciaCliente);
            linea.MedidasYCargos();
            linea.Property(l => l.Plastico).HasColumnName("plastico").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
                .HasConversion(AlxorCore.Persistencia.ConversionJson.Lista<PlasticoDeLinea>(), AlxorCore.Persistencia.ConversionJson.ComparadorLista<PlasticoDeLinea>());
            linea.Ignore(l => l.Mercancia);
            linea.HasIndex(l => l.PedidoId).HasDatabaseName("ix_linea_albaran_venta_pedido");
        });

        // Lo que cada factura facturó de cada línea (para deshacerlo si se anula).
        builder.OwnsMany(a => a.Facturaciones, f =>
        {
            f.ToTable("facturacion_albaran_venta");
            f.WithOwner().HasForeignKey("albaran_venta_id");
            f.HasKey(x => x.Id);
            f.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            f.Property(x => x.Orden).HasColumnName("orden").IsRequired();
            f.Property(x => x.FacturaId).HasColumnName("factura_id").IsRequired();
            f.Property(x => x.LineaAlbaranId).HasColumnName("linea_albaran_id").IsRequired();
            f.Property(x => x.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            f.HasIndex(x => x.FacturaId).HasDatabaseName("ix_facturacion_albaran_venta_factura");
        });

        // Lo que el cliente ha devuelto de cada línea con cada devolución (para deshacerlo si se anula).
        builder.OwnsMany(a => a.Devoluciones, d =>
        {
            d.ToTable("devolucion_albaran_venta");
            d.WithOwner().HasForeignKey("albaran_venta_id");
            d.HasKey(x => x.Id);
            d.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            d.Property(x => x.Orden).HasColumnName("orden").IsRequired();
            d.Property(x => x.DevolucionId).HasColumnName("devolucion_id").IsRequired();
            d.Property(x => x.LineaDevolucionId).HasColumnName("linea_devolucion_id").IsRequired();
            d.Property(x => x.LineaAlbaranId).HasColumnName("linea_albaran_id").IsRequired();
            d.Property(x => x.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            d.Property(x => x.Abonada).HasColumnName("abonada").HasColumnType("numeric(14,3)").IsRequired();
            d.HasIndex(x => x.DevolucionId).HasDatabaseName("ix_devolucion_albaran_venta_devolucion");
        });
        builder.Ignore(a => a.DevolucionIds);
        builder.OwnsMany(a => a.Cargos, cargo => cargo.Cargos("linea_cargo_albaran_venta", "albaran_venta_id"));
        builder.Property(a => a.FacturaCargosId).HasColumnName("factura_cargos_id");
        builder.Ignore(a => a.CargosAparte);
        builder.Ignore(a => a.FacturaIds);
        builder.Ignore(a => a.PedidoIds);
        builder.Ignore(a => a.PresupuestoIds);
        builder.Ignore(a => a.Base);
        builder.Ignore(a => a.BasePendiente);
        builder.Ignore(a => a.AdmiteFactura);

        builder.HasIndex(a => new { a.EmpresaId, a.PedidoId }).HasDatabaseName("ix_albaran_venta_empresa_pedido");
        builder.HasIndex(a => new { a.EmpresaId, a.ClienteId, a.Estado }).HasDatabaseName("ix_albaran_venta_empresa_cliente_estado");
        builder.Ignore(a => a.EventosDominio);
    }
}

internal sealed class RepositorioPedidosVenta : IRepositorioPedidosVenta, IConsultaPedidosVenta
{
    private readonly FacturacionDbContext _contexto;

    public RepositorioPedidosVenta(FacturacionDbContext contexto) => _contexto = contexto;

    public Task<PedidoVenta?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.PedidosVenta.SingleOrDefaultAsync(p => p.Id == id, ct);

    public async Task<IReadOnlyList<PedidoVenta>> ListarPorFacturaAsync(Guid facturaId, CancellationToken ct = default) =>
        await _contexto.PedidosVenta.Where(p => p.Facturaciones.Any(f => f.FacturaId == facturaId))
            .AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<PedidoVenta>> ListarPorIdsAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        ids.Count == 0 ? [] : await _contexto.PedidosVenta.Where(p => p.EmpresaId == empresaId && ids.Contains(p.Id))
            .OrderBy(p => p.Fecha).ThenBy(p => p.Numero).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public void Agregar(PedidoVenta pedido) => _contexto.PedidosVenta.Add(pedido);

    public async Task<IReadOnlyList<PedidoVentaDto>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var pedidos = await _contexto.PedidosVenta.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId)
            .OrderByDescending(p => p.Fecha).ThenByDescending(p => p.Numero).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        return pedidos.Select(PedidoVentaDto.Desde).ToList();
    }

    public async Task<ListaPedidosVenta> BuscarAsync(Guid empresaId, FiltroPedidosVenta filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var consulta = _contexto.PedidosVenta.AsNoTracking().Where(p => p.EmpresaId == empresaId
            && (filtro.Desde == null || p.Fecha >= filtro.Desde)
            && (filtro.Hasta == null || p.Fecha <= filtro.Hasta)
            && (filtro.EntregaHasta == null || (p.FechaEntrega ?? p.Fecha) <= filtro.EntregaHasta)
            && (filtro.ClienteId == null || p.ClienteId == filtro.ClienteId || p.FacturarAId == filtro.ClienteId)
            && (filtro.Estado == null || p.Estado == filtro.Estado)
            && (!filtro.Urgentes || p.Urgente)
            && (filtro.AlmacenId == null || p.AlmacenId == filtro.AlmacenId)
            && (filtro.ComercialId == null || p.ComercialId == filtro.ComercialId)
            && (filtro.TransportistaId == null || p.TransportistaId == filtro.TransportistaId)
            && (filtro.Via == null || p.Via == filtro.Via));
        if (filtro.Pendientes is { } pendientes)
        {
            consulta = consulta.Where(p => p.Estado == EstadoPedidoVenta.Confirmado || p.Estado == EstadoPedidoVenta.Servido);

            // Lo mismo que PendienteServir y ServidoSinFacturar.
            consulta = pendientes == PedidosPendientes.DeServir ? consulta.Where(p => p.Lineas.Any(l => l.Cantidad - l.CantidadServida - l.CantidadAnulada > 0m))
                : consulta.Where(p => p.Lineas.Any(l => l.CantidadServida - l.CantidadFacturada - l.CantidadSinFactura > 0m));
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{Literal(filtro.Texto.Trim())}%";
            consulta = consulta.Where(p => EF.Functions.ILike(p.ClienteNombre, patron, "\\")
                || (p.FacturarANombre != null && EF.Functions.ILike(p.FacturarANombre, patron, "\\"))
                || (p.Referencia != null && EF.Functions.ILike(p.Referencia, patron, "\\"))
                || (p.SolicitadoPor != null && EF.Functions.ILike(p.SolicitadoPor, patron, "\\"))
                || EF.Functions.ILike(p.Serie == null ? p.Numero.ToString() : p.Serie + p.Ejercicio.ToString() + "/" + p.Numero.ToString().PadLeft(5, '0'), patron, "\\")
                || p.Lineas.Any(l => EF.Functions.ILike(l.Descripcion, patron, "\\")));
        }

        var pedidos = await consulta.OrderByDescending(p => p.Fecha).ThenByDescending(p => p.Ejercicio).ThenByDescending(p => p.Numero)
            .Take(FiltroPedidosVenta.Maximo + 1).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        return new ListaPedidosVenta(pedidos.Take(FiltroPedidosVenta.Maximo).Select(PedidoVentaResumen.De).ToList(), pedidos.Count > FiltroPedidosVenta.Maximo);
    }

    public async Task<string?> OtroConReferenciaAsync(Guid empresaId, Guid clienteId, string referencia, Guid salvo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        var suya = Literal(referencia.Trim());
        var otro = await _contexto.PedidosVenta.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId && p.ClienteId == clienteId && p.Id != salvo && p.Estado != EstadoPedidoVenta.Cancelado && p.Referencia != null && EF.Functions.ILike(p.Referencia, suya, "\\"))
            .OrderByDescending(p => p.Fecha).ThenByDescending(p => p.Numero).Select(p => new { p.Serie, p.Ejercicio, p.Numero }).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return otro is null ? null : PedidoVenta.NumeroDe(otro.Serie, otro.Ejercicio, otro.Numero);
    }

    /// <summary>El texto tal cual, sin que sus «%» y «_» hagan de comodín.</summary>
    internal static string Literal(string texto) =>
        texto.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

    public async Task<IReadOnlyList<PedidoVenta>> ListarAbiertosAsync(Guid empresaId, Guid? clienteId, PapelCliente papel, CancellationToken ct = default)
    {
        var (recibe, paga) = (papel != PapelCliente.Paga, papel != PapelCliente.Recibe);
        return await _contexto.PedidosVenta.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId && (p.Estado == EstadoPedidoVenta.Confirmado || p.Estado == EstadoPedidoVenta.Servido)
                        && (clienteId == null || (recibe && p.ClienteId == clienteId) || (paga && (p.FacturarAId == clienteId || (p.FacturarAId == null && p.ClienteId == clienteId)))))
            .OrderBy(p => p.Fecha).ThenBy(p => p.Numero).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<PedidoVentaDto?> ObtenerDtoAsync(Guid id, CancellationToken ct = default)
    {
        var p = await _contexto.PedidosVenta.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
        if (p is null)
        {
            return null;
        }

        var suyos = p.PresupuestoIds;
        var presupuestos = suyos.Count == 0 ? [] : await _contexto.Presupuestos.AsNoTracking().Where(x => suyos.Contains(x.Id)).OrderBy(x => x.Fecha).ThenBy(x => x.NumeroCompleto)
            .Select(x => new DocumentoVinculado(x.Id, x.NumeroCompleto, x.Estado.ToString(), null)).ToListAsync(ct).ConfigureAwait(false);
        return PedidoVentaDto.Desde(p) with { Presupuestos = presupuestos };
    }

    public Task<PedidoVentaDto?> ObtenerAsync(Guid id, CancellationToken ct = default) => ObtenerDtoAsync(id, ct);

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serie);
        var prefijo = serie.PrefijoONulo;
        return NumeracionDocumentos.EnEntero(await _contexto.SiguienteNumeroAsync<PedidoVenta>("pedido_venta", empresaId, serie, p => p.EmpresaId == empresaId && p.Serie == prefijo, p => p.Ejercicio, p => p.Numero, ct)
            .ConfigureAwait(false));
    }
}

internal sealed class RepositorioAlbaranesVenta : IRepositorioAlbaranesVenta, IConsultaAlbaranesVenta
{
    private readonly FacturacionDbContext _contexto;

    public RepositorioAlbaranesVenta(FacturacionDbContext contexto) => _contexto = contexto;

    public async Task BloquearAsync(Guid empresaId, CancellationToken ct = default)
    {
        await _contexto.BloquearAsync(Turnos.De("albaranes", empresaId), ct).ConfigureAwait(false);
    }

    public void Agregar(AlbaranVenta albaran) => _contexto.AlbaranesVenta.Add(albaran);

    public Task<AlbaranVenta?> ObtenerPorIdAsync(Guid empresaId, Guid albaranId, CancellationToken ct = default) =>
        _contexto.AlbaranesVenta.SingleOrDefaultAsync(a => a.EmpresaId == empresaId && a.Id == albaranId, ct);

    public async Task<IReadOnlyList<AlbaranVenta>> ListarPorIdsAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        await _contexto.AlbaranesVenta.Where(a => a.EmpresaId == empresaId && ids.Contains(a.Id))
            .OrderBy(a => a.Fecha).ThenBy(a => a.Numero).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<AlbaranVenta>> DePedidoAsync(Guid empresaId, Guid pedidoId, CancellationToken ct = default) =>
        await _contexto.AlbaranesVenta.Where(a => a.EmpresaId == empresaId && a.Lineas.Any(l => l.PedidoId == pedidoId))
            .OrderBy(a => a.Fecha).ThenBy(a => a.Numero).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<AlbaranVenta>> ListarPorFacturaAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default) =>
        await _contexto.AlbaranesVenta.Where(a => a.EmpresaId == empresaId && a.Facturaciones.Any(f => f.FacturaId == facturaId))
            .OrderBy(a => a.Fecha).ThenBy(a => a.Numero).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<AlbaranVenta>> ListarPendientesAsync(Guid empresaId, Guid? clienteId, PapelCliente papel, CancellationToken ct = default)
    {
        var (recibe, paga) = (papel != PapelCliente.Paga, papel != PapelCliente.Recibe);
        return await Pendientes(_contexto.AlbaranesVenta.AsNoTracking().Where(a => a.EmpresaId == empresaId
                && (clienteId == null || (recibe && a.ClienteId == clienteId) || (paga && (a.FacturarAId == clienteId || (a.FacturarAId == null && a.ClienteId == clienteId))))))
            .OrderBy(a => a.Fecha).ThenBy(a => a.Numero).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
    }

    private static IQueryable<AlbaranVenta> Pendientes(IQueryable<AlbaranVenta> albaranes) => albaranes.Where(a =>
        a.Estado == EstadoAlbaranVenta.PendienteValorar || a.Estado == EstadoAlbaranVenta.PendienteFacturar || a.Estado == EstadoAlbaranVenta.FacturadoParcial);

    public async Task<AlbaranVentaDto?> ObtenerAsync(Guid empresaId, Guid albaranId, CancellationToken ct = default)
    {
        var a = await _contexto.AlbaranesVenta.AsNoTracking()
            .SingleOrDefaultAsync(x => x.EmpresaId == empresaId && x.Id == albaranId, ct).ConfigureAwait(false);
        return a is null ? null : (await ConVinculosAsync([a], ct).ConfigureAwait(false))[0];
    }

    public async Task<IReadOnlyList<AlbaranVentaDto>> ListarPorPedidoAsync(Guid empresaId, Guid pedidoId, CancellationToken ct = default)
    {
        var albaranes = await _contexto.AlbaranesVenta.AsNoTracking()
            .Where(a => a.EmpresaId == empresaId && a.Lineas.Any(l => l.PedidoId == pedidoId))
            .OrderBy(a => a.Numero).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        return await ConVinculosAsync(albaranes, ct).ConfigureAwait(false);
    }

    public async Task<ListaAlbaranesVenta> ListarAsync(Guid empresaId, FiltroAlbaranesVenta filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var consulta = _contexto.AlbaranesVenta.AsNoTracking().Where(a => a.EmpresaId == empresaId
            && (filtro.Desde == null || a.Fecha >= filtro.Desde)
            && (filtro.Hasta == null || a.Fecha <= filtro.Hasta)
            && (filtro.ClienteId == null || a.ClienteId == filtro.ClienteId || a.FacturarAId == filtro.ClienteId)
            && (filtro.Estado == null || a.Estado == filtro.Estado)
            && (filtro.AlmacenId == null || a.AlmacenId == filtro.AlmacenId)
            && (filtro.ComercialId == null || a.ComercialId == filtro.ComercialId)
            && (filtro.TransportistaId == null || a.TransportistaId == filtro.TransportistaId));
        if (filtro.PedidoId is { } pedido)
        {
            consulta = consulta.Where(a => a.Lineas.Any(l => l.PedidoId == pedido));
        }

        if (filtro.Pendientes)
        {
            consulta = Pendientes(consulta);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{RepositorioPedidosVenta.Literal(filtro.Texto.Trim())}%";
            consulta = consulta.Where(a => EF.Functions.ILike(a.ClienteNombre, patron, "\\")
                || (a.FacturarANombre != null && EF.Functions.ILike(a.FacturarANombre, patron, "\\"))
                || (a.Referencia != null && EF.Functions.ILike(a.Referencia, patron, "\\"))
                || EF.Functions.ILike(a.Serie == null ? a.Numero.ToString() : a.Serie + a.Fecha.Year.ToString() + "/" + a.Numero.ToString().PadLeft(5, '0'), patron, "\\")
                || a.Lineas.Any(l => EF.Functions.ILike(l.Descripcion, patron, "\\")));
        }

        var albaranes = await consulta.OrderByDescending(a => a.Fecha).ThenByDescending(a => a.Numero).ThenBy(a => a.Id)
            .Take(FiltroAlbaranesVenta.Maximo + 1).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        var hayMas = albaranes.Count > FiltroAlbaranesVenta.Maximo;
        var dtos = await ConVinculosAsync(hayMas ? albaranes[..FiltroAlbaranesVenta.Maximo] : albaranes, ct).ConfigureAwait(false);
        return new ListaAlbaranesVenta(dtos.Select(a => new AlbaranVentaResumen(a.Id, a.NumeroCompleto, a.Fecha, a.ClienteId, a.ClienteNombre, a.Referencia, a.Estado,
            a.ComercialNombre, a.AlmacenNombre, a.TransportistaNombre, a.DireccionEnvio, a.Lineas.Count, a.Lineas.Count(l => l.PrecioUnitario is null), a.BaseEuros, a.BasePendienteEuros,
            a.Pedidos, a.Facturas, a.FormaPagoNombre, a.FacturarAId, a.FacturarANombre, a.Divisa, AlxorCore.Nucleo.Comun.DivisasConocidas.EsEuro(a.Divisa) ? null : a.Base,
            AlxorCore.Nucleo.Comun.DivisasConocidas.EsEuro(a.Divisa) ? null : a.BasePendiente) { CentroCosteId = a.CentroCosteId }).ToList(), hayMas);
    }

    /// <summary>Con sus pedidos, sus facturas y sus devoluciones.</summary>
    private async Task<List<AlbaranVentaDto>> ConVinculosAsync(IReadOnlyList<AlbaranVenta> albaranes, CancellationToken ct)
    {
        var deLosPedidos = albaranes.SelectMany(a => a.PedidoIds).Distinct().ToList();
        var pedidos = deLosPedidos.Count == 0 ? [] : (await _contexto.PedidosVenta.AsNoTracking().Where(p => deLosPedidos.Contains(p.Id))
                .Select(p => new { p.Id, p.Serie, p.Ejercicio, p.Numero, p.Estado, p.Referencia }).ToListAsync(ct).ConfigureAwait(false))
            .ToDictionary(p => p.Id, p => new DocumentoVinculado(p.Id, PedidoVenta.NumeroDe(p.Serie, p.Ejercicio, p.Numero), p.Estado.ToString(), p.Referencia));
        var deLosPresupuestos = albaranes.SelectMany(a => a.PresupuestoIds).Distinct().ToList();
        var presupuestos = deLosPresupuestos.Count == 0 ? [] : (await _contexto.Presupuestos.AsNoTracking().Where(p => deLosPresupuestos.Contains(p.Id))
                .Select(p => new { p.Id, p.NumeroCompleto, p.Estado }).ToListAsync(ct).ConfigureAwait(false))
            .ToDictionary(p => p.Id, p => new DocumentoVinculado(p.Id, p.NumeroCompleto, p.Estado.ToString()));
        var deLasFacturas = albaranes.SelectMany(a => a.FacturaIds).Distinct().ToList();
        var facturas = deLasFacturas.Count == 0 ? [] : (await _contexto.Facturas.AsNoTracking().Where(f => deLasFacturas.Contains(f.Id))
                .Select(f => new { f.Id, f.NumeroCompleto, f.Estado }).ToListAsync(ct).ConfigureAwait(false))
            .ToDictionary(f => f.Id, f => new DocumentoVinculado(f.Id, f.NumeroCompleto, f.Estado.ToString()));
        var deLasDevoluciones = albaranes.SelectMany(a => a.DevolucionIds).Distinct().ToList();
        var devoluciones = deLasDevoluciones.Count == 0 ? [] : (await _contexto.DevolucionesVenta.AsNoTracking().Where(d => deLasDevoluciones.Contains(d.Id))
                .Select(d => new { d.Id, d.Serie, d.Fecha, d.Numero, d.Estado, d.Referencia }).ToListAsync(ct).ConfigureAwait(false))
            .ToDictionary(d => d.Id, d => new DocumentoVinculado(d.Id, DevolucionVenta.NumeroDe(d.Serie, d.Fecha, d.Numero), d.Estado.ToString(), d.Referencia));
        return albaranes.Select(a => AlbaranVentaDto.Desde(a) with
        {
            Devoluciones = a.DevolucionIds.Select(id => devoluciones.GetValueOrDefault(id)).OfType<DocumentoVinculado>().ToList(),
            Pedidos = a.PedidoIds.Select(id => pedidos.GetValueOrDefault(id)).OfType<DocumentoVinculado>().ToList(),
            Presupuestos = a.PresupuestoIds.Select(id => presupuestos.GetValueOrDefault(id)).OfType<DocumentoVinculado>().ToList(),
            Facturas = a.FacturaIds.Select(id => facturas.GetValueOrDefault(id)).OfType<DocumentoVinculado>().ToList(),
        }).ToList();
    }

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serie);
        var prefijo = serie.PrefijoONulo;
        return NumeracionDocumentos.EnEntero(await _contexto.SiguienteNumeroAsync<AlbaranVenta>("albaran_venta", empresaId, serie, a => a.EmpresaId == empresaId && a.Serie == prefijo, a => a.Fecha.Year, a => a.Numero, ct)
            .ConfigureAwait(false));
    }
}

/// <summary>Mapeo EF Core de la carta de porte y sus líneas de mercancía.</summary>
internal sealed class ConfiguracionCartaPorte : IEntityTypeConfiguration<CartaPorte>
{
    public void Configure(EntityTypeBuilder<CartaPorte> builder)
    {
        builder.ToTable("carta_porte");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(c => c.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(c => c.Serie).HasColumnName("serie").HasMaxLength(10);
        builder.Property(c => c.Ejercicio).HasColumnName("ejercicio").IsRequired();
        builder.Property(c => c.Numero).HasColumnName("numero").IsRequired();
        builder.Property(c => c.FechaExpedicion).HasColumnName("fecha_expedicion").IsRequired();
        builder.Property(c => c.Estado).HasColumnName("estado").HasConversion<string>().HasMaxLength(12).IsRequired();
        builder.Property(c => c.MotivoAnulacion).HasColumnName("motivo_anulacion").HasMaxLength(CartaPorte.LongitudMaximaMotivo);
        builder.Property(c => c.AnuladaEn).HasColumnName("anulada_en");

        builder.Property(c => c.RemitenteNombre).HasColumnName("remitente_nombre").HasMaxLength(CartaPorte.LongitudMaximaTexto).IsRequired();
        builder.Property(c => c.RemitenteNif).HasColumnName("remitente_nif").HasMaxLength(CartaPorte.LongitudMaximaNif);
        builder.Property(c => c.RemitenteDomicilio).HasColumnName("remitente_domicilio").HasMaxLength(CartaPorte.LongitudMaximaTexto);

        builder.Property(c => c.Modalidad).HasColumnName("modalidad").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(c => c.TransportistaId).HasColumnName("transportista_id");
        builder.Property(c => c.TransportistaNombre).HasColumnName("transportista_nombre").HasMaxLength(CartaPorte.LongitudMaximaTexto);
        builder.Property(c => c.TransportistaNif).HasColumnName("transportista_nif").HasMaxLength(CartaPorte.LongitudMaximaNif);
        builder.Property(c => c.TransportistaDomicilio).HasColumnName("transportista_domicilio").HasMaxLength(CartaPorte.LongitudMaximaTexto);
        builder.Property(c => c.TransportistaAutorizacion).HasColumnName("transportista_autorizacion").HasMaxLength(CartaPorte.LongitudMaximaAutorizacion);
        builder.Property(c => c.Matricula).HasColumnName("matricula").HasMaxLength(CartaPorte.LongitudMaximaMatricula);
        builder.Property(c => c.VehiculoDescripcion).HasColumnName("vehiculo_descripcion").HasMaxLength(CartaPorte.LongitudMaximaDescripcionVehiculo);
        builder.Property(c => c.RequiereRemolque).HasColumnName("requiere_remolque").IsRequired();
        builder.Property(c => c.MatriculaRemolque).HasColumnName("matricula_remolque").HasMaxLength(CartaPorte.LongitudMaximaMatricula);
        builder.Property(c => c.RemolqueDescripcion).HasColumnName("remolque_descripcion").HasMaxLength(CartaPorte.LongitudMaximaDescripcionVehiculo);
        builder.Property(c => c.ConductorNombre).HasColumnName("conductor_nombre").HasMaxLength(CartaPorte.LongitudMaximaConductor);
        builder.Property(c => c.ConductorDocumento).HasColumnName("conductor_documento").HasMaxLength(CartaPorte.LongitudMaximaDocumento);
        builder.Property(c => c.ConductorAdrHasta).HasColumnName("conductor_adr_hasta");

        builder.Property(c => c.LugarOrigen).HasColumnName("lugar_origen").HasMaxLength(CartaPorte.LongitudMaximaTexto).IsRequired();
        builder.Property(c => c.FechaCarga).HasColumnName("fecha_carga");
        builder.Property(c => c.FechaEntrega).HasColumnName("fecha_entrega");
        builder.Property(c => c.Portes).HasColumnName("portes").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(c => c.Temperatura).HasColumnName("temperatura").HasMaxLength(CartaPorte.LongitudMaximaTemperatura);
        builder.Property(c => c.Observaciones).HasColumnName("observaciones").HasMaxLength(CartaPorte.LongitudMaximaObservaciones);
        builder.Property(c => c.AutorizacionEspecial).HasColumnName("autorizacion_especial").HasMaxLength(CartaPorte.LongitudMaximaAutorizacionEspecial);
        builder.Property(c => c.ExencionDeca).HasColumnName("exencion_deca").HasConversion<string>().HasMaxLength(20).HasDefaultValue(ExencionDeca.Ninguna).IsRequired();
        builder.Property(c => c.DecaClave).HasColumnName("deca_clave").HasMaxLength(CartaPorte.LongitudMaximaClaveDeca);
        builder.Property(c => c.DecaUrl).HasColumnName("deca_url").HasMaxLength(CartaPorte.LongitudMaximaUrlDeca);
        builder.Property(c => c.DecaEmitidoEn).HasColumnName("deca_emitido_en");
        builder.Property(c => c.DecaModificadoEn).HasColumnName("deca_modificado_en");
        builder.Property(c => c.DecaVersion).HasColumnName("deca_version").HasDefaultValue(0).IsRequired();
        builder.Property(c => c.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(c => c.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        builder.OwnsMany(c => c.Envios, envio =>
        {
            envio.ToTable("envio_carta_porte");
            envio.WithOwner().HasForeignKey("carta_porte_id");
            envio.HasKey(e => e.Id);
            envio.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
            envio.Property(e => e.Orden).HasColumnName("orden").IsRequired();
            envio.Property(e => e.DestinatarioClienteId).HasColumnName("destinatario_cliente_id");
            envio.Property(e => e.DestinatarioNombre).HasColumnName("destinatario_nombre").HasMaxLength(CartaPorte.LongitudMaximaTexto).IsRequired();
            envio.Property(e => e.DestinatarioNif).HasColumnName("destinatario_nif").HasMaxLength(CartaPorte.LongitudMaximaNif);
            envio.Property(e => e.DestinatarioDomicilio).HasColumnName("destinatario_domicilio").HasMaxLength(CartaPorte.LongitudMaximaTexto);
            envio.Property(e => e.LugarOrigen).HasColumnName("lugar_origen").HasMaxLength(CartaPorte.LongitudMaximaTexto);
            envio.Property(e => e.LugarDestino).HasColumnName("lugar_destino").HasMaxLength(CartaPorte.LongitudMaximaTexto).IsRequired();
            envio.Property(e => e.FechaEntrega).HasColumnName("fecha_entrega");
            envio.Property(e => e.Portes).HasColumnName("portes").HasConversion<string>().HasMaxLength(20);
            envio.Property(e => e.AlbaranId).HasColumnName("albaran_id");
            envio.Property(e => e.AlbaranNumero).HasColumnName("albaran_numero").HasMaxLength(CartaPorte.LongitudMaximaAlbaran);
            envio.Property(e => e.FacturaId).HasColumnName("factura_id");
            envio.Property(e => e.FacturaNumero).HasColumnName("factura_numero").HasMaxLength(CartaPorte.LongitudMaximaAlbaran);
            envio.Property(e => e.Referencia).HasColumnName("referencia").HasMaxLength(EnvioCarta.LongitudMaximaReferencia);
            envio.HasIndex("carta_porte_id", nameof(EnvioCarta.Orden)).IsUnique().HasDatabaseName("ux_envio_carta_porte_orden");
            envio.HasIndex(e => e.AlbaranId).HasDatabaseName("ix_envio_carta_porte_albaran");
            envio.HasIndex(e => e.FacturaId).HasDatabaseName("ix_envio_carta_porte_factura");
            envio.HasIndex(e => e.DestinatarioClienteId).HasDatabaseName("ix_envio_carta_porte_cliente");
        });
        builder.Navigation(c => c.Envios).HasField("_envios").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.OwnsMany(c => c.Lineas, linea =>
        {
            linea.ToTable("linea_carta_porte");
            linea.WithOwner().HasForeignKey("carta_porte_id");
            linea.HasKey(l => l.Id);
            linea.Property(l => l.Id).HasColumnName("id").ValueGeneratedNever();
            linea.Property(l => l.Envio).HasColumnName("envio").IsRequired();
            linea.Property(l => l.Orden).HasColumnName("orden").IsRequired();
            linea.Property(l => l.Descripcion).HasColumnName("descripcion").HasMaxLength(LineaCartaPorte.LongitudMaximaDescripcion).IsRequired();
            linea.Property(l => l.Bultos).HasColumnName("bultos").IsRequired();
            linea.Property(l => l.PesoKg).HasColumnName("peso_kg").HasColumnType("numeric(14,3)").IsRequired();
            linea.Property(l => l.Lote).HasColumnName("lote").HasMaxLength(LineaCartaPorte.LongitudMaximaLote);
            linea.Property(l => l.Embalaje).HasColumnName("embalaje").HasMaxLength(LineaCartaPorte.LongitudMaximaEmbalaje);
            linea.Property(l => l.ProductoId).HasColumnName("producto_id");
            linea.Property(l => l.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(18,4)");
            linea.Property(l => l.Unidad).HasColumnName("unidad").HasMaxLength(LineaCartaPorte.LongitudMaximaUnidad);
            linea.Property(l => l.VolumenM3).HasColumnName("volumen_m3").HasColumnType("numeric(12,3)");
            linea.Property(l => l.AdrTexto).HasColumnName("adr_texto").HasMaxLength(LineaCartaPorte.LongitudMaximaAdr);
            linea.Property(l => l.AdrNumeroOnu).HasColumnName("adr_numero_onu").HasMaxLength(4);
            linea.Property(l => l.AdrCategoria).HasColumnName("adr_categoria");
            linea.Property(l => l.AdrCantidad).HasColumnName("adr_cantidad").HasColumnType("numeric(14,3)");
            linea.Property(l => l.AdrMedida).HasColumnName("adr_medida").HasConversion<string>().HasMaxLength(10);
            linea.Property(l => l.AdrRegimen).HasColumnName("adr_regimen").HasConversion<string>().HasMaxLength(20);
            linea.Ignore(l => l.Adr);
            linea.HasIndex(l => l.ProductoId).HasDatabaseName("ix_linea_carta_porte_producto");
        });
        builder.Navigation(c => c.Lineas).HasField("_lineas").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.OwnsMany(c => c.CambiosDeca, cambio =>
        {
            cambio.ToTable("cambio_deca");
            cambio.WithOwner().HasForeignKey("carta_porte_id");
            cambio.HasKey(x => x.Id);
            cambio.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            cambio.Property(x => x.Version).HasColumnName("version").IsRequired();
            cambio.Property(x => x.Orden).HasColumnName("orden").IsRequired();
            cambio.Property(x => x.Momento).HasColumnName("momento").IsRequired();
            cambio.Property(x => x.Motivo).HasColumnName("motivo").HasMaxLength(CartaPorte.LongitudMaximaMotivo).IsRequired();
            cambio.Property(x => x.Dato).HasColumnName("dato").HasMaxLength(60).IsRequired();
            cambio.Property(x => x.Antes).HasColumnName("antes");
            cambio.Property(x => x.Ahora).HasColumnName("ahora");
        });
        builder.Navigation(c => c.CambiosDeca).HasField("_cambiosDeca").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(c => c.DecaClave).IsUnique().HasDatabaseName("ux_carta_porte_deca_clave");
        builder.HasIndex(c => new { c.EmpresaId, c.Serie, c.Ejercicio, c.Numero })
            .IsUnique().HasDatabaseName("ux_carta_porte_empresa_serie_ejercicio_numero");
        builder.HasIndex(c => c.TransportistaId).HasDatabaseName("ix_carta_porte_transportista");
        builder.Ignore(c => c.EventosDominio);
        builder.Ignore(c => c.TotalVolumenM3);
        builder.Ignore(c => c.Adr);
        builder.Ignore(c => c.TotalBultos);
        builder.Ignore(c => c.TotalPesoKg);
        builder.Ignore(c => c.NumeroCompleto);
        builder.Ignore(c => c.DatosPendientes);
        builder.Ignore(c => c.EstadoDeca);
        builder.Ignore(c => c.DescargaDecaHasta);
    }
}

internal sealed class ConfiguracionFicheroDeca : IEntityTypeConfiguration<FicheroDeca>
{
    public void Configure(EntityTypeBuilder<FicheroDeca> builder)
    {
        builder.ToTable("fichero_deca");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(f => f.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(f => f.CartaPorteId).HasColumnName("carta_porte_id").IsRequired();
        builder.Property(f => f.Version).HasColumnName("version").IsRequired();
        builder.Property(f => f.Contenido).HasColumnName("contenido").IsRequired();
        builder.Property(f => f.GeneradoEn).HasColumnName("generado_en").IsRequired();
        builder.HasOne<CartaPorte>().WithMany().HasForeignKey(f => f.CartaPorteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(f => new { f.CartaPorteId, f.Version }).IsUnique().HasDatabaseName("ux_fichero_deca_carta_version");
        builder.Ignore(f => f.EventosDominio);
    }
}

internal sealed class RepositorioCartasPorte : IRepositorioCartasPorte, IConsultaCartasPorte
{
    private readonly FacturacionDbContext _contexto;

    public RepositorioCartasPorte(FacturacionDbContext contexto) => _contexto = contexto;

    public void Agregar(CartaPorte cartaPorte) => _contexto.CartasPorte.Add(cartaPorte);

    public void Agregar(FicheroDeca fichero) => _contexto.FicherosDeca.Add(fichero);

    public Task<byte[]?> FicheroDecaAsync(Guid cartaPorteId, int? version = null, CancellationToken ct = default) =>
        _contexto.FicherosDeca.AsNoTracking().Where(f => f.CartaPorteId == cartaPorteId && (version == null || f.Version == version))
            .OrderByDescending(f => f.Version).Select(f => f.Contenido).FirstOrDefaultAsync(ct);

    public async Task<CartaPorteDto?> PorClaveDecaAsync(string clave, CancellationToken ct = default) =>
        await _contexto.CartasPorte.AsNoTracking().AsSplitQuery().SingleOrDefaultAsync(c => c.DecaClave == clave, ct).ConfigureAwait(false) is { } carta ? CartaPorteDto.Desde(carta) : null;

    public Task<CartaPorte?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.CartasPorte.AsSplitQuery().SingleOrDefaultAsync(c => c.Id == id, ct);

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serie);
        var prefijo = serie.PrefijoONulo;
        return NumeracionDocumentos.EnEntero(await _contexto.SiguienteNumeroAsync<CartaPorte>("carta_porte", empresaId, serie, c => c.EmpresaId == empresaId && c.Serie == prefijo, c => c.Ejercicio, c => c.Numero, ct)
            .ConfigureAwait(false));
    }

    public async Task<CartaPorteDto?> ObtenerAsync(Guid id, CancellationToken ct = default)
    {
        var carta = await _contexto.CartasPorte.AsNoTracking().AsSplitQuery().SingleOrDefaultAsync(c => c.Id == id, ct).ConfigureAwait(false);
        return carta is null ? null : CartaPorteDto.Desde(carta);
    }

    public async Task<IReadOnlyList<CartaPorteResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var cartas = await _contexto.CartasPorte.AsNoTracking().AsSplitQuery()
            .Where(c => c.EmpresaId == empresaId)
            .OrderByDescending(c => c.FechaExpedicion).ThenByDescending(c => c.Ejercicio).ThenByDescending(c => c.Numero)
            .ToListAsync(ct).ConfigureAwait(false);
        return cartas.Select(CartaPorteResumen.Desde).ToList();
    }

    public async Task<IReadOnlyList<CartaDeEntrega>> DeEntregasAsync(Guid empresaId, IReadOnlyCollection<Guid> albaranIds, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(albaranIds);
        ArgumentNullException.ThrowIfNull(facturaIds);
        var documentos = albaranIds.Concat(facturaIds).ToHashSet();
        var cartas = await _contexto.CartasPorte.AsNoTracking().AsSplitQuery()
            .Where(c => c.EmpresaId == empresaId && c.Estado == EstadoCartaPorte.Emitida
                && c.Envios.Any(e => (e.AlbaranId != null && albaranIds.Contains(e.AlbaranId.Value)) || (e.FacturaId != null && facturaIds.Contains(e.FacturaId.Value))))
            .OrderBy(c => c.FechaExpedicion).ThenBy(c => c.Numero).ToListAsync(ct).ConfigureAwait(false);
        return cartas.SelectMany(c => c.Envios.Where(e => (e.AlbaranId ?? e.FacturaId) is { } id && documentos.Contains(id))
            .Select(e => new CartaDeEntrega(c.Id, c.NumeroCompleto, c.FechaExpedicion, e.AlbaranNumero ?? e.FacturaNumero ?? string.Empty, c.Envios.Count))).ToList();
    }

    public async Task<IReadOnlyList<EntregaSinCarta>> EntregasSinCartaAsync(Guid empresaId, DateOnly desde, CancellationToken ct = default)
    {
        var emitidas = _contexto.CartasPorte.Where(c => c.EmpresaId == empresaId && c.Estado == EstadoCartaPorte.Emitida);
        var albaranes = await _contexto.AlbaranesVenta.AsNoTracking().AsSplitQuery()
            .Where(a => a.EmpresaId == empresaId && a.Fecha >= desde && a.Estado != EstadoAlbaranVenta.Anulado && !emitidas.Any(c => c.Envios.Any(e => e.AlbaranId == a.Id)))
            .ToListAsync(ct).ConfigureAwait(false);

        // De una factura sin albarán, los artículos los ha entregado ella. Lo de un ticket se lo lleva el cliente.
        var facturas = await _contexto.Facturas.AsNoTracking()
            .Where(f => f.EmpresaId == empresaId && f.FechaOperacion >= desde && f.TipoFactura == TipoFactura.Ordinaria && !f.EsCanje && f.Estado != EstadoFactura.Anulada
                && f.Lineas.Any(l => l.ProductoId != null && l.AlbaranId == null && l.Cantidad > 0m) && !emitidas.Any(c => c.Envios.Any(e => e.FacturaId == f.Id)))
            .Select(f => new { f.Id, f.NumeroCompleto, f.FechaOperacion, f.Referencia, f.ClienteNombre, f.DireccionEnvio, f.TransportistaNombre, Lineas = f.Lineas.Count(l => l.ProductoId != null && l.AlbaranId == null),
                Reciben = f.Lineas.Where(l => l.ProductoId != null && l.AlbaranId == null).Select(l => l.EntregadoANombre).ToList() })
            .ToListAsync(ct).ConfigureAwait(false);
        return albaranes.Select(a => new EntregaSinCarta(a.Id, DocumentoVenta.Albaran, a.NumeroCompleto, a.Fecha, a.Referencia, a.ClienteNombre, a.DireccionEnvio, a.TransportistaNombre, a.Lineas.Count))
            .Concat(facturas.Select(f => new EntregaSinCarta(f.Id, DocumentoVenta.Factura, f.NumeroCompleto, f.FechaOperacion, f.Referencia,
                string.Join(", ", f.Reciben.Select(r => r ?? f.ClienteNombre).Distinct(StringComparer.Ordinal)), f.DireccionEnvio, f.TransportistaNombre, f.Lineas)))
            .OrderByDescending(e => e.Fecha).ThenBy(e => e.Tipo).ThenByDescending(e => e.NumeroCompleto, StringComparer.Ordinal).ToList();
    }
}
