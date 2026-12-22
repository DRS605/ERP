using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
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
        builder.Property(p => p.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(p => p.Ejercicio).HasColumnName("ejercicio").IsRequired();
        builder.Property(p => p.Numero).HasColumnName("numero").IsRequired();
        builder.Property(p => p.Serie).HasColumnName("serie").HasMaxLength(10);
        builder.Property(p => p.PresupuestoOrigenId).HasColumnName("presupuesto_origen_id");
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
            linea.Property(l => l.Kit).HasColumnName("kit").HasColumnType("jsonb").HasConversion(AlxorCore.Persistencia.ConversionJson.Objeto<KitDeLinea>());
            linea.Property(l => l.ReferenciaCliente).HasColumnName("referencia_cliente").HasMaxLength(InstantaneaDeLinea.LongitudMaximaReferenciaCliente);
        });

        builder.OwnsMany(p => p.Cargos, cargo =>
        {
            cargo.ToTable("linea_cargo_pedido_venta");
            cargo.WithOwner().HasForeignKey("pedido_venta_id");
            cargo.HasKey(c => c.Id);
            cargo.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
            cargo.Property(c => c.Orden).HasColumnName("orden").IsRequired();
            cargo.Property(c => c.Concepto).HasColumnName("concepto").HasMaxLength(200).IsRequired();
            cargo.Property(c => c.Valor).HasColumnName("valor").HasColumnType("numeric(14,4)").IsRequired();
            cargo.Property(c => c.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(AlxorCore.Nucleo.Comun.Impuesto.LongitudMaximaCodigo).IsRequired();
            cargo.Property(c => c.Porcentaje).HasColumnName("porcentaje").IsRequired();
            cargo.Property(c => c.EsAbono).HasColumnName("es_abono").IsRequired();
        });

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
        builder.Ignore(p => p.FacturaIds);
        builder.Ignore(p => p.CargosFijosPendientes);

        builder.HasIndex(p => new { p.EmpresaId, p.Ejercicio, p.Numero }).IsUnique().HasDatabaseName("ux_pedido_venta_empresa_ejercicio_numero");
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
        builder.Property(a => a.PedidoId).HasColumnName("pedido_id").IsRequired();
        builder.Property(a => a.ClienteId).HasColumnName("cliente_id").IsRequired();
        builder.Property(a => a.ClienteNombre).HasColumnName("cliente_nombre").HasMaxLength(200).IsRequired();
        builder.Property(a => a.Numero).HasColumnName("numero").IsRequired();
        builder.Property(a => a.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(a => a.Serie).HasColumnName("serie").HasMaxLength(10);
        builder.Property(a => a.Referencia).HasColumnName("referencia").HasMaxLength(200);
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
        builder.Property(a => a.MencionPlastico).HasColumnName("mencion_plastico").HasMaxLength(Factura.LongitudMaximaMencionPlastico);

        builder.OwnsMany(a => a.Lineas, linea =>
        {
            linea.ToTable("linea_albaran_venta");
            linea.WithOwner().HasForeignKey("albaran_venta_id");
            linea.HasKey(l => l.Id);
            linea.Property(l => l.Id).HasColumnName("id").ValueGeneratedNever();
            linea.Property(l => l.Orden).HasColumnName("orden").IsRequired();
            linea.Property(l => l.LineaPedidoId).HasColumnName("linea_pedido_id").IsRequired();
            linea.Property(l => l.ProductoId).HasColumnName("producto_id");
            linea.Property(l => l.Descripcion).HasColumnName("descripcion").HasMaxLength(300).IsRequired();
            linea.Property(l => l.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            linea.Property(l => l.Kit).HasColumnName("kit").HasColumnType("jsonb").HasConversion(AlxorCore.Persistencia.ConversionJson.Objeto<KitDeLinea>());
            linea.Property(l => l.ReferenciaCliente).HasColumnName("referencia_cliente").HasMaxLength(InstantaneaDeLinea.LongitudMaximaReferenciaCliente);
            linea.Property(l => l.Plastico).HasColumnName("plastico").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
                .HasConversion(AlxorCore.Persistencia.ConversionJson.Lista<PlasticoDeLinea>(), AlxorCore.Persistencia.ConversionJson.ComparadorLista<PlasticoDeLinea>());
            linea.Ignore(l => l.Mercancia);
        });

        builder.HasIndex(a => new { a.EmpresaId, a.PedidoId }).HasDatabaseName("ix_albaran_venta_empresa_pedido");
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
            .ToListAsync(ct).ConfigureAwait(false);

    public void Agregar(PedidoVenta pedido) => _contexto.PedidosVenta.Add(pedido);

    public async Task<IReadOnlyList<PedidoVentaDto>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var pedidos = await _contexto.PedidosVenta.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId)
            .OrderByDescending(p => p.Fecha).ThenByDescending(p => p.Numero).ToListAsync(ct).ConfigureAwait(false);
        return pedidos.Select(PedidoVentaDto.Desde).ToList();
    }

    public async Task<IReadOnlyList<PedidoVenta>> ListarAbiertosAsync(Guid empresaId, Guid? clienteId, CancellationToken ct = default) =>
        await _contexto.PedidosVenta.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId && (p.Estado == EstadoPedidoVenta.Confirmado || p.Estado == EstadoPedidoVenta.Servido)
                        && (clienteId == null || p.ClienteId == clienteId))
            .OrderBy(p => p.Fecha).ThenBy(p => p.Numero).ToListAsync(ct).ConfigureAwait(false);

    public async Task<PedidoVentaDto?> ObtenerDtoAsync(Guid id, CancellationToken ct = default)
    {
        var p = await _contexto.PedidosVenta.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
        return p is null ? null : PedidoVentaDto.Desde(p);
    }

    public Task<PedidoVentaDto?> ObtenerAsync(Guid id, CancellationToken ct = default) => ObtenerDtoAsync(id, ct);

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        var max = await _contexto.PedidosVenta.Where(p => p.EmpresaId == empresaId && p.Ejercicio == ejercicio)
            .Select(p => (int?)p.Numero).MaxAsync(ct).ConfigureAwait(false);
        return (max ?? 0) + 1;
    }
}

internal sealed class RepositorioAlbaranesVenta : IRepositorioAlbaranesVenta, IConsultaAlbaranesVenta
{
    private readonly FacturacionDbContext _contexto;

    public RepositorioAlbaranesVenta(FacturacionDbContext contexto) => _contexto = contexto;

    public void Agregar(AlbaranVenta albaran) => _contexto.AlbaranesVenta.Add(albaran);

    public async Task<AlbaranVentaDto?> ObtenerAsync(Guid empresaId, Guid albaranId, CancellationToken ct = default)
    {
        var a = await _contexto.AlbaranesVenta.AsNoTracking()
            .SingleOrDefaultAsync(x => x.EmpresaId == empresaId && x.Id == albaranId, ct).ConfigureAwait(false);
        return a is null ? null : AlbaranVentaDto.Desde(a);
    }

    public async Task<IReadOnlyList<AlbaranVentaDto>> ListarPorPedidoAsync(Guid empresaId, Guid pedidoId, CancellationToken ct = default)
    {
        var albaranes = await _contexto.AlbaranesVenta.AsNoTracking()
            .Where(a => a.EmpresaId == empresaId && a.PedidoId == pedidoId)
            .OrderBy(a => a.Numero).ToListAsync(ct).ConfigureAwait(false);
        return albaranes.Select(AlbaranVentaDto.Desde).ToList();
    }

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        var max = await _contexto.AlbaranesVenta.Where(a => a.EmpresaId == empresaId && a.Fecha.Year == ejercicio)
            .Select(a => (int?)a.Numero).MaxAsync(ct).ConfigureAwait(false);
        return (max ?? 0) + 1;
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
        builder.Property(c => c.DestinatarioClienteId).HasColumnName("destinatario_cliente_id");
        builder.Property(c => c.DestinatarioNombre).HasColumnName("destinatario_nombre").HasMaxLength(CartaPorte.LongitudMaximaTexto).IsRequired();
        builder.Property(c => c.DestinatarioNif).HasColumnName("destinatario_nif").HasMaxLength(CartaPorte.LongitudMaximaNif);
        builder.Property(c => c.DestinatarioDomicilio).HasColumnName("destinatario_domicilio").HasMaxLength(CartaPorte.LongitudMaximaTexto);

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
        builder.Property(c => c.LugarDestino).HasColumnName("lugar_destino").HasMaxLength(CartaPorte.LongitudMaximaTexto).IsRequired();
        builder.Property(c => c.FechaCarga).HasColumnName("fecha_carga");
        builder.Property(c => c.FechaEntrega).HasColumnName("fecha_entrega");
        builder.Property(c => c.Portes).HasColumnName("portes").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(c => c.Temperatura).HasColumnName("temperatura").HasMaxLength(CartaPorte.LongitudMaximaTemperatura);
        builder.Property(c => c.Observaciones).HasColumnName("observaciones").HasMaxLength(CartaPorte.LongitudMaximaObservaciones);
        builder.Property(c => c.AlbaranId).HasColumnName("albaran_id");
        builder.Property(c => c.AlbaranNumero).HasColumnName("albaran_numero").HasMaxLength(CartaPorte.LongitudMaximaAlbaran);
        builder.Property(c => c.AutorizacionEspecial).HasColumnName("autorizacion_especial").HasMaxLength(CartaPorte.LongitudMaximaAutorizacionEspecial);
        builder.Property(c => c.ExencionDeca).HasColumnName("exencion_deca").HasConversion<string>().HasMaxLength(20).HasDefaultValue(ExencionDeca.Ninguna).IsRequired();
        builder.Property(c => c.DecaClave).HasColumnName("deca_clave").HasMaxLength(CartaPorte.LongitudMaximaClaveDeca);
        builder.Property(c => c.DecaUrl).HasColumnName("deca_url").HasMaxLength(CartaPorte.LongitudMaximaUrlDeca);
        builder.Property(c => c.DecaEmitidoEn).HasColumnName("deca_emitido_en");
        builder.Property(c => c.DecaModificadoEn).HasColumnName("deca_modificado_en");
        builder.Property(c => c.DecaVersion).HasColumnName("deca_version").HasDefaultValue(0).IsRequired();
        builder.Property(c => c.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(c => c.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        builder.OwnsMany(c => c.Lineas, linea =>
        {
            linea.ToTable("linea_carta_porte");
            linea.WithOwner().HasForeignKey("carta_porte_id");
            linea.HasKey(l => l.Id);
            linea.Property(l => l.Id).HasColumnName("id").ValueGeneratedNever();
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
        builder.HasIndex(c => c.AlbaranId).HasDatabaseName("ix_carta_porte_albaran");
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
        await _contexto.CartasPorte.AsNoTracking().SingleOrDefaultAsync(c => c.DecaClave == clave, ct).ConfigureAwait(false) is { } carta ? CartaPorteDto.Desde(carta) : null;

    public Task<CartaPorte?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.CartasPorte.Include(c => c.Lineas).SingleOrDefaultAsync(c => c.Id == id, ct);

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, string? serie, int ejercicio, CancellationToken ct = default)
    {
        var s = string.IsNullOrWhiteSpace(serie) ? null : serie.Trim().ToUpperInvariant();
        var max = await _contexto.CartasPorte
            .Where(c => c.EmpresaId == empresaId && c.Serie == s && c.Ejercicio == ejercicio)
            .Select(c => (int?)c.Numero).MaxAsync(ct).ConfigureAwait(false);
        return (max ?? 0) + 1;
    }

    public async Task<CartaPorteDto?> ObtenerAsync(Guid id, CancellationToken ct = default)
    {
        var carta = await _contexto.CartasPorte.AsNoTracking()
            .Include(c => c.Lineas).SingleOrDefaultAsync(c => c.Id == id, ct).ConfigureAwait(false);
        return carta is null ? null : CartaPorteDto.Desde(carta);
    }

    public async Task<IReadOnlyList<CartaPorteResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var cartas = await _contexto.CartasPorte.AsNoTracking().Include(c => c.Lineas)
            .Where(c => c.EmpresaId == empresaId)
            .OrderByDescending(c => c.FechaExpedicion).ThenByDescending(c => c.Ejercicio).ThenByDescending(c => c.Numero)
            .ToListAsync(ct).ConfigureAwait(false);
        return cartas.Select(CartaPorteResumen.Desde).ToList();
    }

    public async Task<IReadOnlyList<CartaDeAlbaran>> DeAlbaranAsync(Guid empresaId, Guid albaranId, CancellationToken ct = default)
    {
        var cartas = await _contexto.CartasPorte.AsNoTracking().IgnoreAutoIncludes()
            .Where(c => c.EmpresaId == empresaId && c.AlbaranId == albaranId && c.Estado == EstadoCartaPorte.Emitida)
            .OrderBy(c => c.FechaExpedicion).ThenBy(c => c.Numero).ToListAsync(ct).ConfigureAwait(false);
        return cartas.Select(c => new CartaDeAlbaran(c.Id, c.NumeroCompleto, c.FechaExpedicion)).ToList();
    }

    public async Task<IReadOnlyList<AlbaranSinCarta>> AlbaranesSinCartaAsync(Guid empresaId, DateOnly desde, CancellationToken ct = default)
    {
        var albaranes = await _contexto.AlbaranesVenta.AsNoTracking()
            .Where(a => a.EmpresaId == empresaId && a.Fecha >= desde && !_contexto.CartasPorte.Any(c => c.AlbaranId == a.Id && c.Estado == EstadoCartaPorte.Emitida))
            .OrderByDescending(a => a.Fecha).ThenByDescending(a => a.Numero)
            .ToListAsync(ct).ConfigureAwait(false);
        return albaranes.Select(a => new AlbaranSinCarta(a.Id, a.NumeroCompleto, a.Fecha, a.Referencia, a.ClienteNombre, a.DireccionEnvio, a.TransportistaNombre, a.Lineas.Count)).ToList();
    }
}
