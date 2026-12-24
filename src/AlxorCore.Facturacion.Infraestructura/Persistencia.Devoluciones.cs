using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Facturacion.Infraestructura;

internal sealed class ConfiguracionMotivoIncidencia : IEntityTypeConfiguration<MotivoIncidencia>
{
    public void Configure(EntityTypeBuilder<MotivoIncidencia> builder)
    {
        builder.ToTable("motivo_incidencia");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(m => m.GrupoId).HasColumnName("grupo_id").IsRequired();
        builder.Property(m => m.Codigo).HasColumnName("codigo").HasMaxLength(MotivoIncidencia.LongitudMaximaCodigo).IsRequired();
        builder.Property(m => m.Nombre).HasColumnName("nombre").HasMaxLength(MotivoIncidencia.LongitudMaximaNombre).IsRequired();
        builder.Property(m => m.ParaDevoluciones).HasColumnName("para_devoluciones").IsRequired();
        builder.Property(m => m.ParaReclamaciones).HasColumnName("para_reclamaciones").IsRequired();
        builder.Property(m => m.Destino).HasColumnName("destino").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(m => m.EsDeEnvases).HasColumnName("es_de_envases").IsRequired();
        builder.Property(m => m.PideExplicacion).HasColumnName("pide_explicacion").IsRequired();
        builder.Property(m => m.EsFalta).HasColumnName("es_falta").IsRequired();
        builder.Property(m => m.Compensacion).HasColumnName("compensacion").HasMaxLength(20).HasConversion<string>();
        builder.Property(m => m.Activo).HasColumnName("activo").IsRequired();
        builder.HasIndex(m => new { m.GrupoId, m.Codigo }).IsUnique().HasDatabaseName("ux_motivo_incidencia_codigo");
        builder.Ignore(m => m.EventosDominio);
    }
}

internal sealed class ConfiguracionDevolucionVenta : IEntityTypeConfiguration<DevolucionVenta>
{
    public void Configure(EntityTypeBuilder<DevolucionVenta> builder)
    {
        builder.ToTable("devolucion_venta");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(d => d.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(d => d.ClienteId).HasColumnName("cliente_id");
        builder.Property(d => d.ClienteNombre).HasColumnName("cliente_nombre").HasMaxLength(200).IsRequired();
        builder.Property(d => d.FacturarAId).HasColumnName("facturar_a_id");
        builder.Property(d => d.FacturarANombre).HasColumnName("facturar_a_nombre").HasMaxLength(200);
        builder.Property(d => d.Serie).HasColumnName("serie").HasMaxLength(10).IsRequired();
        builder.Property(d => d.Ejercicio).HasColumnName("ejercicio").IsRequired();
        builder.Property(d => d.Numero).HasColumnName("numero").IsRequired();
        builder.Property(d => d.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(d => d.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(d => d.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(d => d.FechaRecepcion).HasColumnName("fecha_recepcion");
        builder.Property(d => d.Divisa).HasColumnName("divisa").HasMaxLength(3).IsRequired();
        builder.Property(d => d.Cambio).HasColumnName("cambio").HasColumnType("numeric(24,14)").IsRequired();
        builder.Property(d => d.MotivoId).HasColumnName("motivo_id").IsRequired();
        builder.Property(d => d.MotivoNombre).HasColumnName("motivo_nombre").HasMaxLength(MotivoIncidencia.LongitudMaximaNombre).IsRequired();
        builder.Property(d => d.EsDeEnvases).HasColumnName("es_de_envases").IsRequired();
        builder.Property(d => d.EsFalta).HasColumnName("es_falta").IsRequired();
        builder.Property(d => d.ReclamacionId).HasColumnName("reclamacion_id");
        builder.Property(d => d.ReclamacionNumero).HasColumnName("reclamacion_numero").HasMaxLength(30);
        builder.Property(d => d.Explicacion).HasColumnName("explicacion").HasMaxLength(DevolucionVenta.LongitudMaximaExplicacion);
        builder.Property(d => d.Referencia).HasColumnName("referencia").HasMaxLength(DevolucionVenta.LongitudMaximaReferencia);
        builder.Property(d => d.AlmacenId).HasColumnName("almacen_id");
        builder.Property(d => d.AlmacenNombre).HasColumnName("almacen_nombre").HasMaxLength(DevolucionVenta.LongitudMaximaTexto);
        builder.Property(d => d.TransportistaId).HasColumnName("transportista_id");
        builder.Property(d => d.TransportistaNombre).HasColumnName("transportista_nombre").HasMaxLength(DevolucionVenta.LongitudMaximaTexto);
        builder.Property(d => d.Matricula).HasColumnName("matricula").HasMaxLength(DevolucionVenta.LongitudMaximaMatricula);
        builder.Property(d => d.Bultos).HasColumnName("bultos");
        builder.Property(d => d.Observaciones).HasColumnName("observaciones").HasMaxLength(DevolucionVenta.LongitudMaximaObservaciones);
        builder.Property(d => d.NotasInternas).HasColumnName("notas_internas").HasMaxLength(DevolucionVenta.LongitudMaximaObservaciones);
        builder.Property(d => d.MotivoCierre).HasColumnName("motivo_cierre").HasMaxLength(DevolucionVenta.LongitudMaximaExplicacion);
        builder.Property(d => d.CerradaEn).HasColumnName("cerrada_en");
        builder.Ignore(d => d.NumeroCompleto);
        builder.Ignore(d => d.Moneda);
        builder.Ignore(d => d.Base);
        builder.Ignore(d => d.BasePorAbonar);
        builder.Ignore(d => d.Recibida);
        builder.Ignore(d => d.AlbaranIds);
        builder.Ignore(d => d.EventosDominio);

        builder.OwnsMany(d => d.Lineas, linea =>
        {
            linea.ToTable("linea_devolucion_venta");
            linea.WithOwner().HasForeignKey("devolucion_venta_id");
            linea.HasKey(l => l.Id);
            linea.Property(l => l.Id).HasColumnName("id").ValueGeneratedNever();
            linea.Property(l => l.Orden).HasColumnName("orden").IsRequired();
            linea.Property(l => l.AlbaranId).HasColumnName("albaran_id");
            linea.Property(l => l.LineaAlbaranId).HasColumnName("linea_albaran_id");
            linea.Property(l => l.AlbaranNumero).HasColumnName("albaran_numero").HasMaxLength(CartaPorte.LongitudMaximaAlbaran);
            linea.Property(l => l.AlbaranFecha).HasColumnName("albaran_fecha");
            linea.Property(l => l.FacturaId).HasColumnName("factura_id");
            linea.Property(l => l.LineaFacturaId).HasColumnName("linea_factura_id");
            linea.Property(l => l.FacturaNumero).HasColumnName("factura_numero").HasMaxLength(30);
            linea.Property(l => l.FacturaFecha).HasColumnName("factura_fecha");
            linea.Property(l => l.ProductoId).HasColumnName("producto_id");
            linea.Property(l => l.Descripcion).HasColumnName("descripcion").HasMaxLength(300).IsRequired();
            linea.Property(l => l.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            linea.Property(l => l.Destino).HasColumnName("destino").HasMaxLength(20).HasConversion<string>().IsRequired();
            linea.Property(l => l.Lote).HasColumnName("lote").HasMaxLength(LineaAlbaranVenta.LongitudMaximaLote);
            linea.Property(l => l.PrecioUnitario).HasColumnName("precio_unitario").HasColumnType("numeric(18,6)");
            linea.Property(l => l.PorcentajeDescuento).HasColumnName("descuento").HasColumnType("numeric(5,2)").IsRequired();
            linea.Property(l => l.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(Impuesto.LongitudMaximaCodigo).IsRequired();
            linea.Property(l => l.Kit).HasColumnName("kit").HasColumnType("jsonb").HasConversion(ConversionJson.Objeto<KitDeLinea>());
            linea.Property(l => l.ReferenciaCliente).HasColumnName("referencia_cliente").HasMaxLength(InstantaneaDeLinea.LongitudMaximaReferenciaCliente);
            linea.Medidas();
            linea.Property(l => l.Plastico).HasColumnName("plastico").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
                .HasConversion(ConversionJson.Lista<PlasticoDeLinea>(), ConversionJson.ComparadorLista<PlasticoDeLinea>());
            linea.Property(l => l.MotivoId).HasColumnName("motivo_id");
            linea.Property(l => l.MotivoNombre).HasColumnName("motivo_nombre").HasMaxLength(MotivoIncidencia.LongitudMaximaNombre);
            linea.Property(l => l.CantidadDescontada).HasColumnName("cantidad_descontada").HasColumnType("numeric(14,3)").IsRequired();
            linea.Property(l => l.CantidadAbonada).HasColumnName("cantidad_abonada").HasColumnType("numeric(14,3)").IsRequired();
            linea.Ignore(l => l.PorAbonar);
            linea.Ignore(l => l.Base);
            linea.Ignore(l => l.Mercancia);
            linea.HasIndex(l => l.AlbaranId).HasDatabaseName("ix_linea_devolucion_venta_albaran").HasFilter("albaran_id IS NOT NULL");
            linea.HasIndex(l => l.FacturaId).HasDatabaseName("ix_linea_devolucion_venta_factura").HasFilter("factura_id IS NOT NULL");
        });

        builder.OwnsMany(d => d.Abonos, abono =>
        {
            abono.ToTable("abono_devolucion_venta");
            abono.WithOwner().HasForeignKey("devolucion_venta_id");
            abono.HasKey(a => a.Id);
            abono.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
            abono.Property(a => a.FacturaId).HasColumnName("factura_id").IsRequired();
            abono.Property(a => a.FacturaNumero).HasColumnName("factura_numero").HasMaxLength(30).IsRequired();
            abono.Property(a => a.LineaDevolucionId).HasColumnName("linea_devolucion_id").IsRequired();
            abono.Property(a => a.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            abono.HasIndex(a => a.FacturaId).HasDatabaseName("ix_abono_devolucion_venta_factura");
        });

        builder.HasIndex(d => new { d.EmpresaId, d.Serie, d.Ejercicio, d.Numero }).IsUnique().HasDatabaseName("ux_devolucion_venta_numero");
        builder.HasIndex(d => new { d.EmpresaId, d.Fecha }).HasDatabaseName("ix_devolucion_venta_empresa_fecha");
        builder.HasIndex(d => new { d.EmpresaId, d.ClienteId }).HasDatabaseName("ix_devolucion_venta_empresa_cliente");
    }
}

internal sealed class RepositorioMotivosIncidencia : IRepositorioMotivosIncidencia
{
    private readonly FacturacionDbContext _contexto;

    public RepositorioMotivosIncidencia(FacturacionDbContext contexto) => _contexto = contexto;

    public void Agregar(MotivoIncidencia motivo) => _contexto.MotivosIncidencia.Add(motivo);

    public void Quitar(MotivoIncidencia motivo) => _contexto.MotivosIncidencia.Remove(motivo);

    public Task<MotivoIncidencia?> ObtenerAsync(Guid id, CancellationToken ct = default) => _contexto.MotivosIncidencia.SingleOrDefaultAsync(m => m.Id == id, ct);

    public async Task<IReadOnlyList<MotivoIncidencia>> ListarAsync(CancellationToken ct = default) =>
        await _contexto.MotivosIncidencia.AsNoTracking().OrderBy(m => m.Nombre).ToListAsync(ct).ConfigureAwait(false);

    public Task BloquearAltaAsync(Guid grupoId, CancellationToken ct = default) => _contexto.BloquearAsync(Turnos.De("motivo_incidencia", grupoId), ct);
}

internal sealed class RepositorioDevolucionesVenta : IRepositorioDevolucionesVenta, IConsultaDevolucionesVenta
{
    /// <summary>Cuántos artículos se nombran en la lista.</summary>
    private const int ArticulosEnLista = 2;

    private readonly FacturacionDbContext _contexto;

    public RepositorioDevolucionesVenta(FacturacionDbContext contexto) => _contexto = contexto;

    public void Agregar(DevolucionVenta devolucion) => _contexto.DevolucionesVenta.Add(devolucion);

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serie);
        var prefijo = serie.Prefijo;
        return NumeracionDocumentos.EnEntero(await _contexto.SiguienteNumeroAsync<DevolucionVenta>("devolucion_venta", empresaId, serie, d => d.EmpresaId == empresaId && d.Serie == prefijo, d => d.Ejercicio, d => d.Numero, ct)
            .ConfigureAwait(false));
    }

    Task<DevolucionVenta?> IRepositorioDevolucionesVenta.ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct) =>
        _contexto.DevolucionesVenta.AsSplitQuery().SingleOrDefaultAsync(d => d.EmpresaId == empresaId && d.Id == id, ct);

    public async Task<IReadOnlyList<DevolucionVenta>> ListarPorIdsAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        ids is not { Count: > 0 } ? [] : await _contexto.DevolucionesVenta.Where(d => d.EmpresaId == empresaId && ids.Contains(d.Id))
            .OrderBy(d => d.CreadoEn).ThenBy(d => d.Id).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<DevolucionVenta>> RecibidasDeFacturasAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default) =>
        await _contexto.DevolucionesVenta.Where(d => d.EmpresaId == empresaId && d.Estado != EstadoDevolucionVenta.PorRecibir && d.Estado != EstadoDevolucionVenta.Anulada
                && d.Lineas.Any(l => l.LineaFacturaId != null && l.FacturaId != null && facturaIds.Contains(l.FacturaId.Value)))
            .OrderBy(d => d.CreadoEn).ThenBy(d => d.Id).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<OrigenesPedidos?> OrigenesAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var lineas = await _contexto.DevolucionesVenta.AsNoTracking().Where(d => d.EmpresaId == empresaId && d.Id == id).SelectMany(d => d.Lineas).Select(l => new { l.AlbaranId, l.FacturaId })
            .ToListAsync(ct).ConfigureAwait(false);
        return lineas.Count == 0 ? null : new OrigenesPedidos(lineas.Select(l => l.AlbaranId).OfType<Guid>().Distinct().ToList(), lineas.Select(l => l.FacturaId).OfType<Guid>().Distinct().ToList());
    }

    public async Task<string?> PorAbonarAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, IReadOnlyCollection<Guid> albaranIds, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default)
    {
        var primera = await _contexto.DevolucionesVenta.AsNoTracking().Where(d => d.EmpresaId == empresaId && d.Estado == EstadoDevolucionVenta.PorAbonar
                && d.Lineas.Any(l => l.Cantidad > l.CantidadDescontada + l.CantidadAbonada && l.ProductoId != null && productoIds.Contains(l.ProductoId.Value)
                    && ((l.AlbaranId != null && albaranIds.Contains(l.AlbaranId.Value)) || (l.LineaFacturaId != null && l.FacturaId != null && facturaIds.Contains(l.FacturaId.Value)))))
            .OrderBy(d => d.Fecha).ThenBy(d => d.Numero).Select(d => new { d.Serie, d.Fecha, d.Numero }).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return primera is null ? null : DevolucionVenta.NumeroDe(primera.Serie, primera.Fecha, primera.Numero);
    }

    // ------------------------------------------------------------------------- Consultas

    public async Task<DevolucionVentaDto?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _contexto.DevolucionesVenta.AsNoTracking().AsSplitQuery().SingleOrDefaultAsync(d => d.EmpresaId == empresaId && d.Id == id, ct).ConfigureAwait(false) is not { } devolucion)
        {
            return null;
        }

        var vinculos = await VinculosAsync([devolucion], ct).ConfigureAwait(false);
        var abonos = vinculos.Facturas;
        return DevolucionVentaDto.Desde(devolucion) with
        {
            Albaranes = vinculos.DeAlbaranes(devolucion.AlbaranIds),
            Facturas = vinculos.DeFacturas(FacturasDe(devolucion)),
            Abonos = devolucion.Abonos.Select(a => abonos.GetValueOrDefault(a.FacturaId)).OfType<FacturaVinculada>().Distinct().OrderBy(f => f.Fecha).ThenBy(f => f.CreadoEn)
                .Select(f => new AbonoDeDevolucionDto(f.Documento.Id, f.Documento.Numero, f.Fecha, f.Total, f.Divisa)).ToList(),
        };
    }

    public async Task<ListaDevolucionesVenta> ListarAsync(Guid empresaId, FiltroDevolucionesVenta filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var consulta = _contexto.DevolucionesVenta.AsNoTracking().Where(d => d.EmpresaId == empresaId
            && (filtro.Desde == null || d.Fecha >= filtro.Desde)
            && (filtro.Hasta == null || d.Fecha <= filtro.Hasta)
            && (filtro.ClienteId == null || d.ClienteId == filtro.ClienteId || d.FacturarAId == filtro.ClienteId)
            && (filtro.Estado == null || d.Estado == filtro.Estado)
            && (filtro.MotivoId == null || d.MotivoId == filtro.MotivoId || d.Lineas.Any(l => l.MotivoId == filtro.MotivoId))
            && (filtro.AlbaranId == null || d.Lineas.Any(l => l.AlbaranId == filtro.AlbaranId)));
        if (filtro.FacturaId is { } factura)
        {
            consulta = consulta.Where(d => d.Lineas.Any(l => l.FacturaId == factura
                || _contexto.AlbaranesVenta.Any(a => a.Id == l.AlbaranId && a.Facturaciones.Any(f => f.FacturaId == factura))) || d.Abonos.Any(a => a.FacturaId == factura));
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{RepositorioPedidosVenta.Literal(filtro.Texto.Trim())}%";
            consulta = consulta.Where(d => EF.Functions.ILike(d.ClienteNombre, patron, "\\")
                || (d.FacturarANombre != null && EF.Functions.ILike(d.FacturarANombre, patron, "\\"))
                || (d.Referencia != null && EF.Functions.ILike(d.Referencia, patron, "\\"))
                || EF.Functions.ILike(d.Serie + d.Fecha.Year.ToString() + "/" + d.Numero.ToString().PadLeft(5, '0'), patron, "\\")
                || d.Lineas.Any(l => EF.Functions.ILike(l.Descripcion, patron, "\\") || (l.Lote != null && EF.Functions.ILike(l.Lote, patron, "\\"))
                    || (l.AlbaranNumero != null && EF.Functions.ILike(l.AlbaranNumero, patron, "\\")) || (l.FacturaNumero != null && EF.Functions.ILike(l.FacturaNumero, patron, "\\")))
                || d.Abonos.Any(a => EF.Functions.ILike(a.FacturaNumero, patron, "\\")));
        }

        var devoluciones = await consulta.OrderByDescending(d => d.Fecha).ThenByDescending(d => d.CreadoEn).ThenBy(d => d.Id)
            .Take(FiltroDevolucionesVenta.Maximo + 1).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        var hayMas = devoluciones.Count > FiltroDevolucionesVenta.Maximo;
        var suyas = hayMas ? devoluciones[..FiltroDevolucionesVenta.Maximo] : devoluciones;
        var vinculos = await VinculosAsync(suyas, ct).ConfigureAwait(false);
        return new ListaDevolucionesVenta(suyas.ConvertAll(d => new DevolucionVentaResumen(d.Id, d.NumeroCompleto, d.Fecha, d.FechaRecepcion, d.ClienteId, d.ClienteNombre, d.FacturarANombre, d.Estado,
            d.MotivoNombre, d.EsDeEnvases, d.Referencia, d.AlmacenNombre, d.TransportistaNombre, d.Lineas.Count, Articulos(d), d.Moneda.AEuros(d.Base), d.Moneda.AEuros(d.BasePorAbonar),
            vinculos.DeAlbaranes(d.AlbaranIds), vinculos.DeFacturas(FacturasDe(d)), vinculos.DeFacturas(d.Abonos.Select(a => a.FacturaId)), d.Divisa)), hayMas);
    }

    public async Task<IReadOnlyList<Guid>> FacturasDeAlbaranesAsync(Guid empresaId, IReadOnlyCollection<Guid> albaranIds, CancellationToken ct = default) =>
        await _contexto.AlbaranesVenta.AsNoTracking().Where(a => a.EmpresaId == empresaId && albaranIds.Contains(a.Id)).SelectMany(a => a.Facturaciones).Select(f => f.FacturaId).Distinct()
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> AlbaranesDeFacturasAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default) =>
        await _contexto.Facturas.AsNoTracking().Where(f => f.EmpresaId == empresaId && facturaIds.Contains(f.Id)).SelectMany(f => f.Lineas).Where(l => l.AlbaranId != null).Select(l => l.AlbaranId!.Value).Distinct()
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> CadenaDeFacturasAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(facturaIds);
        if (facturaIds.Count == 0)
        {
            return [];
        }

        // Hacia la que se sustituyó y hacia la que ocupa su lugar. Las que solo llevan lo que cambia no ocupan el lugar de ninguna. La que se hizo a cambio de tickets no
        // entregó nada: es de ellos.
        var buscadas = facturaIds.ToArray();
        return await _contexto.Database.SqlQuery<Guid>($"""
            WITH RECURSIVE cadena(id) AS (
                SELECT f.id FROM facturacion.factura f WHERE f.empresa_id = {empresaId} AND f.id = ANY({buscadas})
                UNION
                SELECT otra.id FROM cadena c CROSS JOIN LATERAL (
                    SELECT f.rectifica_factura_id AS id FROM facturacion.factura f
                    WHERE f.id = c.id AND f.empresa_id = {empresaId} AND f.rectifica_factura_id IS NOT NULL AND COALESCE(f.metodo_rectificacion, 'Sustitucion') = 'Sustitucion'
                    UNION ALL
                    SELECT f.id FROM facturacion.factura f
                    WHERE f.rectifica_factura_id = c.id AND f.empresa_id = {empresaId} AND COALESCE(f.metodo_rectificacion, 'Sustitucion') = 'Sustitucion'
                    UNION ALL
                    SELECT f.id FROM facturacion.factura f
                    WHERE f.canjeada_en_id = c.id AND f.empresa_id = {empresaId} AND COALESCE(f.metodo_rectificacion, 'Sustitucion') = 'Sustitucion') otra)
            SELECT c.id AS "Value" FROM cadena c JOIN facturacion.factura f ON f.id = c.id WHERE NOT f.es_canje
            """).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<OrigenesPedidos> EntregasDeClienteAsync(Guid empresaId, Guid clienteId, DateOnly? desde, string? texto, bool todo, CancellationToken ct = default)
    {
        var patron = string.IsNullOrWhiteSpace(texto) ? null : $"%{RepositorioPedidosVenta.Literal(texto.Trim())}%";
        var albaranes = await _contexto.AlbaranesVenta.AsNoTracking().Where(a => a.EmpresaId == empresaId && a.ClienteId == clienteId && a.Estado != EstadoAlbaranVenta.Anulado
                && (desde == null || a.Fecha >= desde) && a.Lineas.Any(l => todo || l.Cantidad > l.CantidadDevuelta)
                && (patron == null || EF.Functions.ILike(a.Serie == null ? a.Numero.ToString() : a.Serie + a.Fecha.Year.ToString() + "/" + a.Numero.ToString().PadLeft(5, '0'), patron, "\\")
                    || a.Lineas.Any(l => EF.Functions.ILike(l.Descripcion, patron, "\\") || (l.ReferenciaCliente != null && EF.Functions.ILike(l.ReferenciaCliente, patron, "\\")))
                    || a.Facturaciones.Any(f => _contexto.Facturas.Any(x => x.Id == f.FacturaId && EF.Functions.ILike(x.NumeroCompleto, patron, "\\")))))
            .OrderByDescending(a => a.Fecha).ThenByDescending(a => a.Numero).Take(FiltroDevolvible.Maximo).Select(a => a.Id).ToListAsync(ct).ConfigureAwait(false);
        var facturas = await _contexto.Facturas.AsNoTracking().Where(f => f.EmpresaId == empresaId && f.Estado != EstadoFactura.Anulada && f.TipoFactura != TipoFactura.Rectificativa && !f.EsCanje
                && (desde == null || f.FechaEmision >= desde)
                && f.Lineas.Any(l => l.AlbaranId == null && (todo || l.ProductoId != null) && l.Cantidad > 0m && (l.EntregadoAId == clienteId || (l.EntregadoAId == null
                    && (f.ClienteId == clienteId || (f.CanjeadaEnId != null && _contexto.Facturas.Any(c => c.Id == f.CanjeadaEnId && c.ClienteId == clienteId))))))
                && (patron == null || EF.Functions.ILike(f.NumeroCompleto, patron, "\\") || (f.CanjeadaEnNumero != null && EF.Functions.ILike(f.CanjeadaEnNumero, patron, "\\"))
                    || f.Lineas.Any(l => EF.Functions.ILike(l.Descripcion, patron, "\\") || (l.ReferenciaCliente != null && EF.Functions.ILike(l.ReferenciaCliente, patron, "\\")))))
            .OrderByDescending(f => f.FechaEmision).ThenByDescending(f => f.CreadoEn).Take(FiltroDevolvible.Maximo).Select(f => f.Id).ToListAsync(ct).ConfigureAwait(false);
        return new OrigenesPedidos(albaranes, facturas);
    }

    private static string Articulos(DevolucionVenta d)
    {
        var nombres = d.Lineas.Select(l => l.Descripcion).Distinct().ToList();
        return nombres.Count <= ArticulosEnLista ? string.Join(", ", nombres) : $"{string.Join(", ", nombres.Take(ArticulosEnLista))} y {nombres.Count - ArticulosEnLista} más";
    }

    private static IEnumerable<Guid> FacturasDe(DevolucionVenta d) => d.Lineas.Select(l => l.FacturaId).OfType<Guid>().Distinct();

    private Task<DocumentosVinculados> VinculosAsync(IReadOnlyList<DevolucionVenta> devoluciones, CancellationToken ct) =>
        DocumentosVinculados.LeerAsync(_contexto, devoluciones.SelectMany(d => d.AlbaranIds), devoluciones.SelectMany(d => FacturasDe(d).Concat(d.Abonos.Select(a => a.FacturaId))), ct);
}

internal sealed record FacturaVinculada(DocumentoVinculado Documento, DateOnly Fecha, DateTimeOffset CreadoEn, decimal Total, string Divisa);

/// <summary>Los albaranes y las facturas que nombran unos documentos, para enlazarlos.</summary>
internal sealed record DocumentosVinculados(IReadOnlyDictionary<Guid, DocumentoVinculado> Albaranes, IReadOnlyDictionary<Guid, FacturaVinculada> Facturas)
{
    public List<DocumentoVinculado> DeAlbaranes(IEnumerable<Guid> ids) => ids.Distinct().Select(id => Albaranes.GetValueOrDefault(id)).OfType<DocumentoVinculado>().ToList();

    public List<DocumentoVinculado> DeFacturas(IEnumerable<Guid> ids) => ids.Distinct().Select(id => Facturas.GetValueOrDefault(id)?.Documento).OfType<DocumentoVinculado>().ToList();

    public static async Task<DocumentosVinculados> LeerAsync(FacturacionDbContext contexto, IEnumerable<Guid> albaranIds, IEnumerable<Guid> facturaIds, CancellationToken ct)
    {
        var (deAlbaranes, deFacturas) = (albaranIds.Distinct().ToList(), facturaIds.Distinct().ToList());
        var albaranes = deAlbaranes.Count == 0 ? [] : (await contexto.AlbaranesVenta.AsNoTracking().Where(a => deAlbaranes.Contains(a.Id))
                .Select(a => new { a.Id, a.Serie, a.Fecha, a.Numero, a.Estado, a.Referencia }).ToListAsync(ct).ConfigureAwait(false))
            .ToDictionary(a => a.Id, a => new DocumentoVinculado(a.Id, AlbaranVenta.NumeroDe(a.Serie, a.Fecha, a.Numero), a.Estado.ToString(), a.Referencia));
        var facturas = deFacturas.Count == 0 ? [] : (await contexto.Facturas.AsNoTracking().Where(f => deFacturas.Contains(f.Id))
                .Select(f => new { f.Id, f.NumeroCompleto, f.Estado, f.FechaEmision, f.CreadoEn, f.Total, f.TotalDivisa, f.Divisa }).ToListAsync(ct).ConfigureAwait(false))
            .ToDictionary(f => f.Id, f => new FacturaVinculada(new DocumentoVinculado(f.Id, f.NumeroCompleto, f.Estado.ToString()), f.FechaEmision, f.CreadoEn, f.TotalDivisa ?? f.Total, f.Divisa));
        return new DocumentosVinculados(albaranes, facturas);
    }
}
