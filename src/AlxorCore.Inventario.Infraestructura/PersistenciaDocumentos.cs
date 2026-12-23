using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Inventario.Infraestructura;

internal sealed class ConfiguracionMotivoAlmacen : IEntityTypeConfiguration<MotivoAlmacen>
{
    public void Configure(EntityTypeBuilder<MotivoAlmacen> b)
    {
        b.ToTable("motivo_almacen");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.GrupoId).HasColumnName("grupo_id").IsRequired();
        b.Property(x => x.Codigo).HasColumnName("codigo").HasMaxLength(MotivoAlmacen.LongitudMaximaCodigo).IsRequired();
        b.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(MotivoAlmacen.LongitudMaximaNombre).IsRequired();
        b.Property(x => x.Clase).HasColumnName("clase").HasMaxLength(12).HasConversion<string>().IsRequired();
        b.Property(x => x.ParaEntradas).HasColumnName("para_entradas").IsRequired();
        b.Property(x => x.ParaSalidas).HasColumnName("para_salidas").IsRequired();
        b.Property(x => x.ParaRegularizaciones).HasColumnName("para_regularizaciones").IsRequired();
        b.Property(x => x.ParaConsumos).HasColumnName("para_consumos").IsRequired();
        b.Property(x => x.ParaTraspasos).HasColumnName("para_traspasos").IsRequired();
        b.Property(x => x.PideExplicacion).HasColumnName("pide_explicacion").IsRequired();
        b.Property(x => x.Activo).HasColumnName("activo").IsRequired();
        b.HasIndex(x => new { x.GrupoId, x.Codigo }).IsUnique().HasDatabaseName("ux_motivo_almacen_codigo");
        b.Ignore(x => x.EventosDominio);
    }
}

internal sealed class ConfiguracionDocumentoAlmacen : IEntityTypeConfiguration<DocumentoAlmacen>
{
    public void Configure(EntityTypeBuilder<DocumentoAlmacen> b)
    {
        b.ToTable("documento_almacen");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(x => x.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(x => x.Tipo).HasColumnName("tipo").HasMaxLength(16).HasConversion<string>().IsRequired();
        b.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(12).HasConversion<string>().IsRequired();
        b.Property(x => x.Ejercicio).HasColumnName("ejercicio");
        b.Property(x => x.Numero).HasColumnName("numero");
        b.Property(x => x.NumeroCompleto).HasColumnName("numero_completo").HasMaxLength(20);
        b.Property(x => x.AlmacenId).HasColumnName("almacen_id").IsRequired();
        b.Property(x => x.Fecha).HasColumnName("fecha").IsRequired();
        b.Property(x => x.MotivoId).HasColumnName("motivo_id").IsRequired();
        b.Property(x => x.Motivo).HasColumnName("motivo").HasMaxLength(MotivoAlmacen.LongitudMaximaNombre).IsRequired();
        b.Property(x => x.ProveedorId).HasColumnName("proveedor_id");
        b.Property(x => x.Referencia).HasColumnName("referencia").HasMaxLength(MovimientoInventario.LongitudMaximaReferencia);
        b.Property(x => x.Persona).HasColumnName("persona").HasMaxLength(DocumentoAlmacen.LongitudMaximaPersona);
        b.Property(x => x.CentroCosteId).HasColumnName("centro_coste_id");
        b.Property(x => x.ProyectoId).HasColumnName("proyecto_id");
        b.Property(x => x.Observaciones).HasColumnName("observaciones").HasMaxLength(DocumentoAlmacen.LongitudMaximaObservaciones);
        b.Property(x => x.AlmacenDestinoId).HasColumnName("almacen_destino_id");
        b.Property(x => x.RecepcionAparte).HasColumnName("recepcion_aparte").IsRequired();
        b.Property(x => x.AlmacenTransitoId).HasColumnName("almacen_transito_id");
        b.Property(x => x.TransportistaId).HasColumnName("transportista_id");
        b.Property(x => x.Matricula).HasColumnName("matricula").HasMaxLength(DocumentoAlmacen.LongitudMaximaMatricula);
        b.Property(x => x.Bultos).HasColumnName("bultos");
        b.Property(x => x.CreadoPor).HasColumnName("creado_por");
        b.Property(x => x.CreadoEn).HasColumnName("creado_en").IsRequired();
        b.Property(x => x.RegistradoPor).HasColumnName("registrado_por");
        b.Property(x => x.RegistradoEn).HasColumnName("registrado_en");
        b.Property(x => x.AnuladoPor).HasColumnName("anulado_por");
        b.Property(x => x.AnuladoEn).HasColumnName("anulado_en");
        b.Property(x => x.MotivoAnulacion).HasColumnName("motivo_anulacion").HasMaxLength(DocumentoAlmacen.LongitudMaximaMotivoAnulacion);
        b.HasIndex(x => new { x.EmpresaId, x.Tipo, x.Ejercicio, x.Numero }).IsUnique().HasFilter("numero IS NOT NULL").HasDatabaseName("ux_documento_almacen_numero");
        b.HasIndex(x => new { x.EmpresaId, x.Fecha }).HasDatabaseName("ix_documento_almacen_fecha");
        b.HasIndex(x => x.MotivoId).HasDatabaseName("ix_documento_almacen_motivo");
        b.HasOne<MotivoAlmacen>().WithMany().HasForeignKey(x => x.MotivoId).OnDelete(DeleteBehavior.Restrict);
        b.Ignore(x => x.Importe);
        b.Ignore(x => x.EventosDominio);

        b.OwnsMany(x => x.Lineas, l =>
        {
            l.ToTable("linea_documento_almacen");
            l.WithOwner().HasForeignKey(x => x.DocumentoId);
            l.HasKey(x => x.Id);
            l.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            l.Property(x => x.DocumentoId).HasColumnName("documento_id").IsRequired();
            l.Property(x => x.Orden).HasColumnName("orden").IsRequired();
            l.Property(x => x.ProductoId).HasColumnName("producto_id").IsRequired();
            l.Property(x => x.Articulo).HasColumnName("articulo").HasMaxLength(LineaDocumentoAlmacen.LongitudMaximaArticulo).IsRequired();
            l.Property(x => x.CodigoArticulo).HasColumnName("codigo_articulo").HasMaxLength(LineaDocumentoAlmacen.LongitudMaximaCodigo);
            l.Property(x => x.Unidad).HasColumnName("unidad").HasMaxLength(LineaDocumentoAlmacen.LongitudMaximaUnidad);
            l.Property(x => x.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            l.Property(x => x.Habia).HasColumnName("habia").HasColumnType("numeric(14,3)");
            l.Property(x => x.UbicacionId).HasColumnName("ubicacion_id");
            l.Property(x => x.Lote).HasColumnName("lote").HasMaxLength(Lote.LongitudMaximaCodigo);
            l.Property(x => x.Caducidad).HasColumnName("caducidad");
            l.Property(x => x.FechaFabricacion).HasColumnName("fecha_fabricacion");
            l.Property(x => x.LoteProveedor).HasColumnName("lote_proveedor").HasMaxLength(Lote.LongitudMaximaCodigo);
            l.Property(x => x.CosteUnitario).HasColumnName("coste_unitario").HasColumnType("numeric(14,4)");
            l.Property(x => x.CosteEstimado).HasColumnName("coste_estimado").IsRequired();
            l.Property(x => x.Exacta).HasColumnName("exacta").IsRequired();
            l.Property(x => x.CentroCosteId).HasColumnName("centro_coste_id");
            l.Property(x => x.Observaciones).HasColumnName("observaciones").HasMaxLength(LineaDocumentoAlmacen.LongitudMaximaObservaciones);
            l.Property(x => x.UbicacionDestinoId).HasColumnName("ubicacion_destino_id");
            l.Property(x => x.Recibida).HasColumnName("recibida").HasColumnType("numeric(14,3)").IsRequired();
            l.Property(x => x.Perdida).HasColumnName("perdida").HasColumnType("numeric(14,3)").IsRequired();
            l.Property(x => x.Devuelta).HasColumnName("devuelta").HasColumnType("numeric(14,3)").IsRequired();
            l.Ignore(x => x.EnCamino);
            l.HasIndex(x => x.DocumentoId).HasDatabaseName("ix_linea_documento_almacen_documento");
            l.HasIndex(x => x.ProductoId).HasDatabaseName("ix_linea_documento_almacen_producto");
        });

        b.OwnsMany(x => x.Recepciones, r =>
        {
            r.ToTable("recepcion_traspaso");
            r.WithOwner().HasForeignKey(x => x.DocumentoId);
            r.HasKey(x => x.Id);
            r.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            r.Property(x => x.DocumentoId).HasColumnName("documento_id").IsRequired();
            r.Property(x => x.Orden).HasColumnName("orden").IsRequired();
            r.Property(x => x.Fecha).HasColumnName("fecha").IsRequired();
            r.Property(x => x.Persona).HasColumnName("persona").HasMaxLength(DocumentoAlmacen.LongitudMaximaPersona);
            r.Property(x => x.Observaciones).HasColumnName("observaciones").HasMaxLength(DocumentoAlmacen.LongitudMaximaObservaciones);
            r.Property(x => x.MotivoBaja).HasColumnName("motivo_baja").HasMaxLength(MotivoAlmacen.LongitudMaximaNombre);
            r.Property(x => x.UsuarioId).HasColumnName("usuario_id");
            r.Property(x => x.CreadoEn).HasColumnName("creado_en").IsRequired();
            r.HasIndex(x => x.DocumentoId).HasDatabaseName("ix_recepcion_traspaso_documento");
            r.OwnsMany(x => x.Lineas, l =>
            {
                l.ToTable("linea_recepcion_traspaso");
                l.WithOwner().HasForeignKey(x => x.RecepcionId);
                l.HasKey(x => x.Id);
                l.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
                l.Property(x => x.RecepcionId).HasColumnName("recepcion_id").IsRequired();
                l.Property(x => x.LineaId).HasColumnName("linea_id").IsRequired();
                l.Property(x => x.Recibida).HasColumnName("recibida").HasColumnType("numeric(14,3)").IsRequired();
                l.Property(x => x.UbicacionId).HasColumnName("ubicacion_id");
                l.Property(x => x.Perdida).HasColumnName("perdida").HasColumnType("numeric(14,3)").IsRequired();
                l.Property(x => x.Devuelta).HasColumnName("devuelta").HasColumnType("numeric(14,3)").IsRequired();
                l.HasIndex(x => x.RecepcionId).HasDatabaseName("ix_linea_recepcion_traspaso_recepcion");
            });
        });
    }
}

internal sealed class RepositorioMotivosAlmacen : IRepositorioMotivosAlmacen
{
    private readonly InventarioDbContext _ctx;
    public RepositorioMotivosAlmacen(InventarioDbContext ctx) => _ctx = ctx;

    public void Agregar(MotivoAlmacen motivo) => _ctx.MotivosAlmacen.Add(motivo);

    public void Quitar(MotivoAlmacen motivo) => _ctx.MotivosAlmacen.Remove(motivo);

    public Task<MotivoAlmacen?> ObtenerAsync(Guid id, CancellationToken ct = default) => _ctx.MotivosAlmacen.SingleOrDefaultAsync(m => m.Id == id, ct);

    public async Task<IReadOnlyList<MotivoAlmacen>> ListarAsync(CancellationToken ct = default) =>
        await _ctx.MotivosAlmacen.AsNoTracking().OrderBy(m => m.Nombre).ToListAsync(ct).ConfigureAwait(false);

    public Task BloquearAltaAsync(Guid grupoId, CancellationToken ct = default) => _ctx.BloquearAsync("motivo_almacen:" + grupoId.ToString("N"), ct);
}

internal sealed class RepositorioDocumentosAlmacen : IRepositorioDocumentosAlmacen
{
    private readonly InventarioDbContext _ctx;
    public RepositorioDocumentosAlmacen(InventarioDbContext ctx) => _ctx = ctx;

    public void Agregar(DocumentoAlmacen documento) => _ctx.DocumentosAlmacen.Add(documento);

    public void Quitar(DocumentoAlmacen documento) => _ctx.DocumentosAlmacen.Remove(documento);

    public Task<DocumentoAlmacen?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _ctx.DocumentosAlmacen.SingleOrDefaultAsync(d => d.EmpresaId == empresaId && d.Id == id, ct);

    public Task BloquearAsync(Guid id, CancellationToken ct = default) => _ctx.BloquearAsync("documento_almacen:" + id.ToString("N"), ct);

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, TipoDocumentoAlmacen tipo, int ejercicio, CancellationToken ct = default)
    {
        await _ctx.BloquearAsync($"documento_almacen:{empresaId:N}:{tipo}:{ejercicio}", ct).ConfigureAwait(false);
        return 1 + (await _ctx.DocumentosAlmacen.Where(d => d.EmpresaId == empresaId && d.Tipo == tipo && d.Ejercicio == ejercicio).MaxAsync(d => d.Numero, ct).ConfigureAwait(false) ?? 0);
    }

    public async Task<(IReadOnlyList<DocumentoAlmacen> Documentos, bool HayMas)> BuscarAsync(Guid empresaId, FiltroDocumentosAlmacen filtro, int maximo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var documentos = _ctx.DocumentosAlmacen.AsNoTracking().Where(d => d.EmpresaId == empresaId
            && (filtro.Tipo == null || d.Tipo == filtro.Tipo)
            && (filtro.Estado == null || d.Estado == filtro.Estado)
            && (!filtro.SinTraspasos || d.Tipo != TipoDocumentoAlmacen.Traspaso)
            && (filtro.AlmacenId == null || d.AlmacenId == filtro.AlmacenId || d.AlmacenDestinoId == filtro.AlmacenId)
            && (filtro.MotivoId == null || d.MotivoId == filtro.MotivoId)
            && (filtro.ProveedorId == null || d.ProveedorId == filtro.ProveedorId)
            && (filtro.ProductoId == null || d.Lineas.Any(l => l.ProductoId == filtro.ProductoId))
            && (filtro.Desde == null || d.Fecha >= filtro.Desde)
            && (filtro.Hasta == null || d.Fecha <= filtro.Hasta));
        if (Patron(filtro.Texto) is { } patron)
        {
            documentos = documentos.Where(d => EF.Functions.ILike(d.Motivo, patron, "\\")
                || (d.NumeroCompleto != null && EF.Functions.ILike(d.NumeroCompleto, patron, "\\"))
                || (d.Referencia != null && EF.Functions.ILike(d.Referencia, patron, "\\"))
                || (d.Persona != null && EF.Functions.ILike(d.Persona, patron, "\\"))
                || (d.Observaciones != null && EF.Functions.ILike(d.Observaciones, patron, "\\"))
                || d.Lineas.Any(l => EF.Functions.ILike(l.Articulo, patron, "\\")
                    || (l.CodigoArticulo != null && EF.Functions.ILike(l.CodigoArticulo, patron, "\\"))
                    || (l.Lote != null && EF.Functions.ILike(l.Lote, patron, "\\"))));
        }

        var elegidos = await documentos.OrderByDescending(d => d.Fecha).ThenByDescending(d => d.CreadoEn).Take(maximo + 1).ToListAsync(ct).ConfigureAwait(false);
        return (elegidos.Count > maximo ? elegidos[..maximo] : elegidos, elegidos.Count > maximo);
    }

    public async Task<(IReadOnlyList<FilaMovimiento> Movimientos, bool HayMas)> MovimientosAsync(Guid empresaId, FiltroMovimientos filtro, int maximo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var movimientos = _ctx.Movimientos.AsNoTracking().Where(m => m.EmpresaId == empresaId
            && (filtro.Desde == null || m.Fecha >= filtro.Desde)
            && (filtro.Hasta == null || m.Fecha <= filtro.Hasta)
            && (filtro.AlmacenId == null || m.AlmacenId == filtro.AlmacenId)
            && (filtro.ProductoId == null || m.ProductoId == filtro.ProductoId)
            && (filtro.Tipo == null || m.Tipo == filtro.Tipo)
            && (filtro.UsuarioId == null || m.UsuarioId == filtro.UsuarioId));
        if (Patron(filtro.Texto) is { } patron)
        {
            var articulos = filtro.ArticulosDelTexto.ToList();
            movimientos = movimientos.Where(m => articulos.Contains(m.ProductoId)
                || (m.Motivo != null && EF.Functions.ILike(m.Motivo, patron, "\\"))
                || (m.Referencia != null && EF.Functions.ILike(m.Referencia, patron, "\\"))
                || (m.Lote != null && EF.Functions.ILike(m.Lote, patron, "\\")));
        }

        var filas = await (
                from m in movimientos.OrderByDescending(m => m.Fecha).ThenByDescending(m => m.CreadoEn).Take(maximo + 1)
                join a in _ctx.Almacenes.AsNoTracking() on m.AlmacenId equals a.Id into almacenes
                from a in almacenes.DefaultIfEmpty()
                join u in _ctx.Ubicaciones.AsNoTracking() on m.UbicacionId equals u.Id into ubicaciones
                from u in ubicaciones.DefaultIfEmpty()
                orderby m.Fecha descending, m.CreadoEn descending
                select new
                {
                    Movimiento = m,
                    Almacen = a == null ? null : a.Nombre,
                    Ubicacion = u == null ? null : u.Codigo,
                    Anulado = _ctx.Movimientos.Any(x => x.AnulaMovimientoId == m.Id),
                })
            .ToListAsync(ct).ConfigureAwait(false);
        var elegidas = filas.Select(f => new FilaMovimiento(f.Movimiento, f.Almacen ?? "(almacén)", f.Ubicacion, f.Anulado)).ToList();
        return (elegidas.Count > maximo ? elegidas[..maximo] : elegidas, elegidas.Count > maximo);
    }

    /// <summary>El texto en cualquier parte, tal cual: sus %, _ y \ son letras.</summary>
    private static string? Patron(string? texto) => string.IsNullOrWhiteSpace(texto) ? null
        : $"%{texto.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
}
