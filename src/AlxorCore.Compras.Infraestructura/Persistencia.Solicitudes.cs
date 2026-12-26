using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Compras.Infraestructura;

internal sealed class ConfiguracionSolicitud : IEntityTypeConfiguration<SolicitudCompra>
{
    public void Configure(EntityTypeBuilder<SolicitudCompra> builder)
    {
        builder.ToTable("solicitud_compra");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(s => s.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(s => s.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(s => s.Ejercicio).HasColumnName("ejercicio").IsRequired();
        builder.Property(s => s.Serie).HasColumnName("serie").HasMaxLength(10).IsRequired();
        builder.Property(s => s.Numero).HasColumnName("numero").IsRequired();
        builder.Ignore(s => s.NumeroCompleto);
        builder.Property(s => s.SolicitanteId).HasColumnName("solicitante_id");
        builder.Property(s => s.Solicitante).HasColumnName("solicitante").HasMaxLength(Autor.LongitudMaximaNombre).IsRequired();
        builder.Property(s => s.FechaNecesaria).HasColumnName("fecha_necesaria");
        builder.Property(s => s.Urgente).HasColumnName("urgente").HasDefaultValue(false).IsRequired();
        builder.Property(s => s.CentroCosteId).HasColumnName("centro_coste_id");
        builder.Property(s => s.AlmacenId).HasColumnName("almacen_id");
        builder.Property(s => s.AlmacenNombre).HasColumnName("almacen_nombre").HasMaxLength(PedidoCompra.LongitudMaximaTexto);
        builder.Property(s => s.Justificacion).HasColumnName("justificacion").HasMaxLength(SolicitudCompra.LongitudMaximaJustificacion);
        builder.Property(s => s.Notas).HasColumnName("notas").HasMaxLength(SolicitudCompra.LongitudMaximaNotas);
        builder.Property(s => s.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(s => s.DecididaPor).HasColumnName("decidida_por").HasMaxLength(Autor.LongitudMaximaNombre);
        builder.Property(s => s.DecididaEn).HasColumnName("decidida_en");
        builder.Property(s => s.MotivoDecision).HasColumnName("motivo_decision").HasMaxLength(SolicitudCompra.LongitudMaximaTexto);
        builder.Property(s => s.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Ignore(s => s.Total);
        builder.OwnsMany(s => s.Lineas, l =>
        {
            l.ToTable("linea_solicitud");
            l.WithOwner().HasForeignKey("solicitud_id");
            l.HasKey(x => x.Id);
            l.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            l.Property(x => x.Orden).HasColumnName("orden").IsRequired();
            l.Property(x => x.ProductoId).HasColumnName("producto_id");
            l.Property(x => x.Descripcion).HasColumnName("descripcion").HasMaxLength(SolicitudCompra.LongitudMaximaTexto).IsRequired();
            l.Property(x => x.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            l.Property(x => x.Unidad).HasColumnName("unidad").HasMaxLength(PedidoCompra.LongitudMaximaUnidad);
            l.Property(x => x.FactorUnidad).HasColumnName("factor_unidad").HasColumnType("numeric(18,6)").HasDefaultValue(1m).IsRequired();
            l.Property(x => x.PrecioEstimado).HasColumnName("precio_estimado").HasColumnType("numeric(18,6)");
            l.Property(x => x.ProveedorId).HasColumnName("proveedor_id");
            l.Property(x => x.ProveedorTexto).HasColumnName("proveedor_texto").HasMaxLength(SolicitudCompra.LongitudMaximaTexto);
            l.Property(x => x.FechaNecesaria).HasColumnName("fecha_necesaria");
            l.Property(x => x.CantidadCerrada).HasColumnName("cantidad_cerrada").HasColumnType("numeric(14,3)").HasDefaultValue(0m).IsRequired();
            l.Property(x => x.MotivoCerrada).HasColumnName("motivo_cerrada").HasMaxLength(SolicitudCompra.LongitudMaximaTexto);
            l.Ignore(x => x.Importe);
        });
        builder.HasIndex(s => new { s.EmpresaId, s.Estado }).HasDatabaseName("ix_solicitud_empresa_estado");
        builder.HasIndex(s => new { s.EmpresaId, s.Serie, s.Ejercicio, s.Numero }).IsUnique().HasDatabaseName("ux_solicitud_serie_numero");
        builder.Ignore(s => s.EventosDominio);
    }
}

internal sealed class RepositorioSolicitudes : IRepositorioSolicitudes
{
    // Media milésima: lo que se pierde al pasar de una unidad a otra no cuenta como pendiente.
    private const decimal Nada = 0.0005m;

    private readonly ComprasDbContext _contexto;

    public RepositorioSolicitudes(ComprasDbContext contexto) => _contexto = contexto;

    public Task<SolicitudCompra?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _contexto.Solicitudes.SingleOrDefaultAsync(s => s.Id == id && s.EmpresaId == empresaId, ct);

    public async Task<IReadOnlyList<SolicitudCompra>> DeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, CancellationToken ct = default) =>
        lineaIds.Count == 0 ? [] : await _contexto.Solicitudes.Where(s => s.EmpresaId == empresaId && s.Lineas.Any(l => lineaIds.Contains(l.Id))).OrderBy(s => s.Fecha).ThenBy(s => s.Numero).ToListAsync(ct).ConfigureAwait(false);

    public void Agregar(SolicitudCompra solicitud) => _contexto.Solicitudes.Add(solicitud);

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serie);
        await _contexto.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        var prefijo = serie.PrefijoONulo ?? SolicitudCompra.SeriePorDefecto;
        return NumeracionDocumentos.EnEntero(await _contexto.SiguienteNumeroAsync<SolicitudCompra>("solicitud_compra", empresaId, serie, s => s.EmpresaId == empresaId && s.Serie == prefijo, s => s.Ejercicio, s => s.Numero, ct)
            .ConfigureAwait(false));
    }

    public async Task<IReadOnlyList<PedidoDeLinea>> PedidosDeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, CancellationToken ct = default)
    {
        if (lineaIds.Count == 0)
        {
            return [];
        }

        var filas = await (from p in _contexto.Pedidos.AsNoTracking()
                           where p.EmpresaId == empresaId && p.Estado != EstadoPedido.Cancelado
                           from l in p.Lineas
                           where l.LineaSolicitudId != null && lineaIds.Contains(l.LineaSolicitudId.Value)
                           orderby p.Fecha, p.Numero
                           select new
                           {
                               Linea = l.LineaSolicitudId!.Value, p.Id, p.Serie, p.Ejercicio, p.Numero, p.Estado, p.ProveedorTexto, l.Cantidad, l.CantidadAnulada, l.CantidadRecibida, l.FactorUnidad,
                               Prevista = l.FechaPrevista ?? p.FechaPrevista,
                           }).ToListAsync(ct).ConfigureAwait(false);
        var serie = DocumentosDeSerie.De(TipoDocumento.PedidoCompra);
        return filas.Select(f => new PedidoDeLinea(f.Linea, f.Id, serie.Numero(f.Serie ?? string.Empty, f.Ejercicio, f.Numero), f.Estado.ToString(), f.ProveedorTexto,
            (f.Cantidad - f.CantidadAnulada) * f.FactorUnidad, f.CantidadRecibida * f.FactorUnidad, f.Prevista)).ToList();
    }

    public async Task<IReadOnlyList<SolicitudCompra>> ListarAsync(Guid empresaId, Guid? solicitanteId, CancellationToken ct = default) =>
        await _contexto.Solicitudes.AsNoTracking().Where(s => s.EmpresaId == empresaId && (solicitanteId == null || s.SolicitanteId == solicitanteId))
            .OrderByDescending(s => s.CreadoEn).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<SolicitudCompra>> BuscarAsync(Guid empresaId, FiltroSolicitudesCompra filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var consulta = _contexto.Solicitudes.AsNoTracking().Where(s => s.EmpresaId == empresaId
            && (filtro.Desde == null || s.Fecha >= filtro.Desde)
            && (filtro.Hasta == null || s.Fecha <= filtro.Hasta)
            && (filtro.SolicitanteId == null || s.SolicitanteId == filtro.SolicitanteId)
            && (filtro.CentroCosteId == null || s.CentroCosteId == filtro.CentroCosteId)
            && (!filtro.Urgentes || s.Urgente));
        consulta = filtro.Situacion is { } situacion ? EnSituacion(consulta, empresaId, situacion) : consulta;
        if (filtro.Pendientes)
        {
            var porPedir = ConPendiente(_contexto.Solicitudes, empresaId).Select(s => s.Id);
            consulta = consulta.Where(s => s.Estado == EstadoSolicitud.Borrador || s.Estado == EstadoSolicitud.PendienteAprobacion || porPedir.Contains(s.Id));
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{MapeoDeCompras.Literal(filtro.Texto.Trim())}%";
            consulta = consulta.Where(s => EF.Functions.ILike(s.Solicitante, patron, "\\")
                || EF.Functions.ILike(s.Serie + s.Ejercicio.ToString() + "/" + s.Numero.ToString().PadLeft(5, '0'), patron, "\\")
                || (s.Justificacion != null && EF.Functions.ILike(s.Justificacion, patron, "\\"))
                || s.Lineas.Any(l => EF.Functions.ILike(l.Descripcion, patron, "\\") || (l.ProveedorTexto != null && EF.Functions.ILike(l.ProveedorTexto, patron, "\\"))));
        }

        return await consulta.OrderByDescending(s => s.Fecha).ThenByDescending(s => s.Ejercicio).ThenByDescending(s => s.Numero).Take(FiltroSolicitudesCompra.Maximo + 1).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<SolicitudCompra>> PorPedirAsync(Guid empresaId, CancellationToken ct = default) =>
        await ConPendiente(_contexto.Solicitudes.AsNoTracking(), empresaId).OrderBy(s => s.Fecha).ThenBy(s => s.Numero).ToListAsync(ct).ConfigureAwait(false);

    private IQueryable<SolicitudCompra> EnSituacion(IQueryable<SolicitudCompra> consulta, Guid empresaId, SituacionSolicitud situacion)
    {
        EstadoSolicitud? estado = situacion switch
        {
            SituacionSolicitud.Borrador => EstadoSolicitud.Borrador,
            SituacionSolicitud.PendienteAprobacion => EstadoSolicitud.PendienteAprobacion,
            SituacionSolicitud.Rechazada => EstadoSolicitud.Rechazada,
            SituacionSolicitud.Anulada => EstadoSolicitud.Anulada,
            _ => null,
        };
        if (estado is { } suyo)
        {
            return consulta.Where(s => s.Estado == suyo);
        }

        var pendientes = ConPendiente(_contexto.Solicitudes, empresaId).Select(s => s.Id);
        var pedidas = Pedidas(empresaId);
        consulta = consulta.Where(s => s.Estado == EstadoSolicitud.Aprobada);
        consulta = situacion is SituacionSolicitud.PorPedir or SituacionSolicitud.PedidaParcial ? consulta.Where(s => pendientes.Contains(s.Id)) : consulta.Where(s => !pendientes.Contains(s.Id));
        return situacion is SituacionSolicitud.PedidaParcial or SituacionSolicitud.Pedida ? consulta.Where(s => s.Lineas.Any(l => pedidas.Any(p => p.LineaId == l.Id && p.EnStock > 0m)))
            : consulta.Where(s => !s.Lineas.Any(l => pedidas.Any(p => p.LineaId == l.Id && p.EnStock > 0m)));
    }

    /// <summary>Las aprobadas a las que les queda algo por pedir.</summary>
    private IQueryable<SolicitudCompra> ConPendiente(IQueryable<SolicitudCompra> consulta, Guid empresaId)
    {
        var pedidas = Pedidas(empresaId);
        return consulta.Where(s => s.EmpresaId == empresaId && s.Estado == EstadoSolicitud.Aprobada
            && s.Lineas.Any(l => l.Cantidad - l.CantidadCerrada - (pedidas.Where(p => p.LineaId == l.Id).Sum(p => p.EnStock) / l.FactorUnidad) > Nada));
    }

    private IQueryable<LineaYaPedida> Pedidas(Guid empresaId) =>
        from p in _contexto.Pedidos
        where p.EmpresaId == empresaId && p.Estado != EstadoPedido.Cancelado
        from l in p.Lineas
        where l.LineaSolicitudId != null
        select new LineaYaPedida { LineaId = l.LineaSolicitudId!.Value, EnStock = (l.Cantidad - l.CantidadAnulada) * l.FactorUnidad };

    private sealed class LineaYaPedida
    {
        public Guid LineaId { get; init; }

        public decimal EnStock { get; init; }
    }
}
