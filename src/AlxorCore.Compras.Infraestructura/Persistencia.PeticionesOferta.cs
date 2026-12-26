using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Compras.Infraestructura;

internal sealed class ConfiguracionPeticionOferta : IEntityTypeConfiguration<PeticionOferta>
{
    public void Configure(EntityTypeBuilder<PeticionOferta> builder)
    {
        builder.ToTable("peticion_oferta");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(p => p.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(p => p.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(p => p.Ejercicio).HasColumnName("ejercicio").IsRequired();
        builder.Property(p => p.Serie).HasColumnName("serie").HasMaxLength(10).IsRequired();
        builder.Property(p => p.Numero).HasColumnName("numero").IsRequired();
        builder.Ignore(p => p.NumeroCompleto);
        builder.Property(p => p.Asunto).HasColumnName("asunto").HasMaxLength(PeticionOferta.LongitudMaximaTexto);
        builder.Property(p => p.FechaLimite).HasColumnName("fecha_limite");
        builder.Property(p => p.FechaNecesaria).HasColumnName("fecha_necesaria");
        builder.Property(p => p.AlmacenId).HasColumnName("almacen_id");
        builder.Property(p => p.AlmacenNombre).HasColumnName("almacen_nombre").HasMaxLength(PedidoCompra.LongitudMaximaTexto);
        builder.Property(p => p.DireccionEntrega).HasColumnName("direccion_entrega").HasMaxLength(PedidoCompra.LongitudMaximaDireccionEntrega);
        builder.Property(p => p.CentroCosteId).HasColumnName("centro_coste_id");
        builder.Property(p => p.CompradorId).HasColumnName("comprador_id");
        builder.Property(p => p.CompradorNombre).HasColumnName("comprador_nombre").HasMaxLength(Autor.LongitudMaximaNombre);
        builder.Property(p => p.Observaciones).HasColumnName("observaciones").HasMaxLength(PedidoCompra.LongitudMaximaObservaciones);
        builder.Property(p => p.NotasInternas).HasColumnName("notas_internas").HasMaxLength(PedidoCompra.LongitudMaximaObservaciones);
        builder.Property(p => p.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(p => p.Motivo).HasColumnName("motivo").HasMaxLength(PeticionOferta.LongitudMaximaTexto);
        builder.Property(p => p.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(p => p.ModificadoEn).HasColumnName("modificado_en").IsRequired();
        builder.OwnsMany(p => p.Lineas, l =>
        {
            l.ToTable("linea_peticion");
            l.WithOwner().HasForeignKey("peticion_id");
            l.HasKey(x => x.Id);
            l.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            l.Property(x => x.Orden).HasColumnName("orden").IsRequired();
            l.Property(x => x.ProductoId).HasColumnName("producto_id");
            l.Property(x => x.Descripcion).HasColumnName("descripcion").HasMaxLength(PeticionOferta.LongitudMaximaTexto).IsRequired();
            l.Property(x => x.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            l.Property(x => x.Unidad).HasColumnName("unidad").HasMaxLength(PedidoCompra.LongitudMaximaUnidad);
            l.Property(x => x.FactorUnidad).HasColumnName("factor_unidad").HasColumnType("numeric(18,6)").HasDefaultValue(1m).IsRequired();
            l.Property(x => x.PrecioReferencia).HasColumnName("precio_referencia").HasColumnType("numeric(18,6)");
            l.Property(x => x.FechaNecesaria).HasColumnName("fecha_necesaria");
            l.Property(x => x.Especificaciones).HasColumnName("especificaciones").HasMaxLength(PeticionOferta.LongitudMaximaEspecificaciones);
            l.Property(x => x.LineaSolicitudId).HasColumnName("linea_solicitud_id");
            l.HasIndex(x => x.LineaSolicitudId).HasDatabaseName("ix_linea_peticion_solicitud").HasFilter("linea_solicitud_id IS NOT NULL");
        });
        builder.OwnsMany(p => p.Ofertas, o =>
        {
            o.ToTable("oferta_proveedor");
            o.WithOwner().HasForeignKey("peticion_id");
            o.HasKey(x => x.Id);
            o.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            o.Property(x => x.Orden).HasColumnName("orden").IsRequired();
            o.Property(x => x.ProveedorId).HasColumnName("proveedor_id");
            o.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(PeticionOferta.LongitudMaximaTexto).IsRequired();
            o.Property(x => x.Email).HasColumnName("email").HasMaxLength(PedidoCompra.LongitudMaximaDestinatarios);
            o.Property(x => x.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
            o.Property(x => x.EnviadaEn).HasColumnName("enviada_en");
            o.Property(x => x.EnviadaPor).HasColumnName("enviada_por").HasMaxLength(20).HasConversion<string>();
            o.Property(x => x.EnviadaA).HasColumnName("enviada_a").HasMaxLength(PedidoCompra.LongitudMaximaDestinatarios);
            o.Property(x => x.Fecha).HasColumnName("fecha");
            o.Property(x => x.Referencia).HasColumnName("referencia").HasMaxLength(PeticionOferta.LongitudMaximaReferencia);
            o.Property(x => x.ValidaHasta).HasColumnName("valida_hasta");
            o.Property(x => x.PlazoDias).HasColumnName("plazo_dias");
            o.Property(x => x.Divisa).HasColumnName("divisa").HasMaxLength(3).IsRequired();
            o.Property(x => x.Cambio).HasColumnName("cambio").HasColumnType("numeric(24,14)").IsRequired();
            o.Property(x => x.CambioPactado).HasColumnName("cambio_pactado").IsRequired();
            o.Property(x => x.FormaPagoId).HasColumnName("forma_pago_id");
            o.Property(x => x.FormaPagoNombre).HasColumnName("forma_pago_nombre").HasMaxLength(PedidoCompra.LongitudMaximaTexto);
            o.Property(x => x.Incoterm).HasColumnName("incoterm").HasMaxLength(3);
            o.Property(x => x.Portes).HasColumnName("portes").HasColumnType("numeric(14,2)").IsRequired();
            o.Property(x => x.Observaciones).HasColumnName("observaciones").HasMaxLength(PedidoCompra.LongitudMaximaObservaciones);
            o.Property(x => x.MotivoDeclinada).HasColumnName("motivo_declinada").HasMaxLength(PeticionOferta.LongitudMaximaTexto);
            o.Ignore(x => x.Moneda);
            o.HasIndex(x => x.ProveedorId).HasDatabaseName("ix_oferta_proveedor_proveedor");
            o.OwnsMany(x => x.Precios, p =>
            {
                p.ToTable("precio_oferta");
                p.WithOwner().HasForeignKey("oferta_id");
                p.HasKey(x => x.Id);
                p.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
                p.Property(x => x.LineaId).HasColumnName("linea_id").IsRequired();
                p.Property(x => x.Precio).HasColumnName("precio").HasColumnType("numeric(18,6)").IsRequired();
                p.Property(x => x.Descuento).HasColumnName("descuento").HasColumnType("numeric(5,2)").IsRequired();
                p.Property(x => x.Descuento2).HasColumnName("descuento2").HasColumnType("numeric(5,2)").IsRequired();
                p.Property(x => x.PlazoDias).HasColumnName("plazo_dias");
                p.Property(x => x.CantidadMinima).HasColumnName("cantidad_minima").HasColumnType("numeric(14,3)");
                p.Property(x => x.Observaciones).HasColumnName("observaciones").HasMaxLength(PeticionOferta.LongitudMaximaTexto);
                p.Ignore(x => x.Neto);
            });
        });
        builder.HasIndex(p => new { p.EmpresaId, p.Estado }).HasDatabaseName("ix_peticion_oferta_empresa_estado");
        builder.HasIndex(p => new { p.EmpresaId, p.Serie, p.Ejercicio, p.Numero }).IsUnique().HasDatabaseName("ux_peticion_oferta_serie_numero");
        builder.Ignore(p => p.EventosDominio);
    }
}

internal sealed class ConfiguracionAdjuntoDeOferta : IEntityTypeConfiguration<AdjuntoDeOferta>
{
    public void Configure(EntityTypeBuilder<AdjuntoDeOferta> builder)
    {
        builder.ToTable("adjunto_oferta");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(a => a.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(a => a.PeticionId).HasColumnName("peticion_id").IsRequired();
        builder.Property(a => a.OfertaId).HasColumnName("oferta_id").IsRequired();
        builder.Property(a => a.Nombre).HasColumnName("nombre").HasMaxLength(AdjuntoDeOferta.LongitudMaximaNombre).IsRequired();
        builder.Property(a => a.Tipo).HasColumnName("tipo").HasMaxLength(50).IsRequired();
        builder.Property(a => a.Tamano).HasColumnName("tamano").IsRequired();
        builder.Property(a => a.Contenido).HasColumnName("contenido").HasColumnType("bytea").IsRequired();
        builder.Property(a => a.Usuario).HasColumnName("usuario").HasMaxLength(Autor.LongitudMaximaNombre).IsRequired();
        builder.Property(a => a.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.HasOne<PeticionOferta>().WithMany().HasForeignKey(a => a.PeticionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(a => a.PeticionId).HasDatabaseName("ix_adjunto_oferta_peticion");
        builder.Ignore(a => a.EventosDominio);
    }
}

internal sealed class RepositorioPeticionesOferta : IRepositorioPeticionesOferta
{
    // Media milésima: lo que se pierde al pasar de una unidad a otra no cuenta como pendiente.
    private const decimal Nada = 0.0005m;

    private readonly ComprasDbContext _contexto;

    public RepositorioPeticionesOferta(ComprasDbContext contexto) => _contexto = contexto;

    public Task<PeticionOferta?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _contexto.PeticionesOferta.AsSplitQuery().SingleOrDefaultAsync(p => p.Id == id && p.EmpresaId == empresaId, ct);

    public Task<PeticionOferta?> DeOfertaAsync(Guid empresaId, Guid ofertaId, CancellationToken ct = default) =>
        _contexto.PeticionesOferta.AsSplitQuery().SingleOrDefaultAsync(p => p.EmpresaId == empresaId && p.Ofertas.Any(o => o.Id == ofertaId), ct);

    public async Task<IReadOnlyList<PeticionOferta>> DeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, CancellationToken ct = default) =>
        lineaIds.Count == 0 ? []
            : await _contexto.PeticionesOferta.AsSplitQuery().Where(p => p.EmpresaId == empresaId && p.Lineas.Any(l => lineaIds.Contains(l.Id))).OrderBy(p => p.Fecha).ThenBy(p => p.Numero).ToListAsync(ct).ConfigureAwait(false);

    public void Agregar(PeticionOferta peticion) => _contexto.PeticionesOferta.Add(peticion);

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serie);
        await _contexto.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        var prefijo = serie.PrefijoONulo ?? PeticionOferta.SeriePorDefecto;
        return NumeracionDocumentos.EnEntero(await _contexto.SiguienteNumeroAsync<PeticionOferta>("peticion_oferta", empresaId, serie, p => p.EmpresaId == empresaId && p.Serie == prefijo, p => p.Ejercicio, p => p.Numero, ct)
            .ConfigureAwait(false));
    }

    public async Task<IReadOnlyList<PedidoDePeticion>> PedidosDeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, CancellationToken ct = default)
    {
        if (lineaIds.Count == 0)
        {
            return [];
        }

        var filas = await (from p in _contexto.Pedidos.AsNoTracking()
                           where p.EmpresaId == empresaId && p.Estado != EstadoPedido.Cancelado
                           from l in p.Lineas
                           where l.LineaPeticionId != null && lineaIds.Contains(l.LineaPeticionId.Value)
                           orderby p.Fecha, p.Numero
                           select new
                           {
                               Linea = l.LineaPeticionId!.Value, l.OfertaId, p.Id, p.Serie, p.Ejercicio, p.Numero, p.Estado, p.ProveedorTexto, l.Cantidad, l.CantidadAnulada, l.FactorUnidad,
                           }).ToListAsync(ct).ConfigureAwait(false);
        var serie = DocumentosDeSerie.De(TipoDocumento.PedidoCompra);
        return filas.Select(f => new PedidoDePeticion(f.Linea, f.OfertaId, f.Id, serie.Numero(f.Serie ?? string.Empty, f.Ejercicio, f.Numero), f.Estado.ToString(), f.ProveedorTexto,
            (f.Cantidad - f.CantidadAnulada) * f.FactorUnidad)).ToList();
    }

    public async Task<IReadOnlyList<PeticionDeSolicitud>> DeSolicitudesAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaSolicitudIds, CancellationToken ct = default)
    {
        if (lineaSolicitudIds.Count == 0)
        {
            return [];
        }

        var filas = await (from p in _contexto.PeticionesOferta.AsNoTracking()
                           where p.EmpresaId == empresaId && p.Estado == EstadoPeticion.Abierta
                           from l in p.Lineas
                           where l.LineaSolicitudId != null && lineaSolicitudIds.Contains(l.LineaSolicitudId.Value)
                           orderby p.Fecha, p.Numero
                           select new { Linea = l.LineaSolicitudId!.Value, p.Id, p.Serie, p.Ejercicio, p.Numero, p.Fecha }).ToListAsync(ct).ConfigureAwait(false);
        var serie = DocumentosDeSerie.De(TipoDocumento.PeticionOferta);
        return filas.Select(f => new PeticionDeSolicitud(f.Linea, f.Id, serie.Numero(f.Serie, f.Ejercicio, f.Numero), f.Fecha)).ToList();
    }

    public async Task<IReadOnlyList<PeticionOferta>> BuscarAsync(Guid empresaId, FiltroPeticionesOferta filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var pedidas = Pedidas(empresaId);
        var consulta = _contexto.PeticionesOferta.AsNoTracking().AsSplitQuery().Where(p => p.EmpresaId == empresaId
            && (filtro.Desde == null || p.Fecha >= filtro.Desde)
            && (filtro.Hasta == null || p.Fecha <= filtro.Hasta)
            && (filtro.ProveedorId == null || p.Ofertas.Any(o => o.ProveedorId == filtro.ProveedorId)));
        consulta = filtro.Situacion is { } situacion ? EnSituacion(consulta, pedidas, situacion) : consulta;
        if (filtro.Pendientes)
        {
            consulta = ConPendiente(consulta.Where(p => p.Estado == EstadoPeticion.Abierta), pedidas);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{MapeoDeCompras.Literal(filtro.Texto.Trim())}%";
            consulta = consulta.Where(p => (p.Asunto != null && EF.Functions.ILike(p.Asunto, patron, "\\"))
                || EF.Functions.ILike(p.Serie + p.Ejercicio.ToString() + "/" + p.Numero.ToString().PadLeft(5, '0'), patron, "\\")
                || p.Lineas.Any(l => EF.Functions.ILike(l.Descripcion, patron, "\\"))
                || p.Ofertas.Any(o => EF.Functions.ILike(o.Nombre, patron, "\\") || (o.Referencia != null && EF.Functions.ILike(o.Referencia, patron, "\\"))));
        }

        return await consulta.OrderByDescending(p => p.Fecha).ThenByDescending(p => p.Ejercicio).ThenByDescending(p => p.Numero).ThenBy(p => p.Id).Take(FiltroPeticionesOferta.Maximo + 1).ToListAsync(ct).ConfigureAwait(false);
    }

    public void Agregar(AdjuntoDeOferta adjunto) => _contexto.AdjuntosDeOferta.Add(adjunto);

    public void Quitar(AdjuntoDeOferta adjunto) => _contexto.AdjuntosDeOferta.Remove(adjunto);

    public Task<AdjuntoDeOferta?> AdjuntoAsync(Guid empresaId, Guid peticionId, Guid adjuntoId, CancellationToken ct = default) =>
        _contexto.AdjuntosDeOferta.SingleOrDefaultAsync(a => a.EmpresaId == empresaId && a.PeticionId == peticionId && a.Id == adjuntoId, ct);

    public async Task<IReadOnlyList<AdjuntoOfertaDto>> AdjuntosAsync(Guid empresaId, Guid peticionId, CancellationToken ct = default) =>
        await _contexto.AdjuntosDeOferta.AsNoTracking().Where(a => a.EmpresaId == empresaId && a.PeticionId == peticionId).OrderBy(a => a.CreadoEn).ThenBy(a => a.Id)
            .Select(a => new AdjuntoOfertaDto(a.Id, a.OfertaId, a.Nombre, a.Tipo, a.Tamano, a.Usuario, a.CreadoEn)).ToListAsync(ct).ConfigureAwait(false);

    // Como PeticionOferta.Situacion.
    private static IQueryable<PeticionOferta> EnSituacion(IQueryable<PeticionOferta> consulta, IQueryable<LineaAdjudicada> pedidas, SituacionPeticion situacion)
    {
        if (situacion is SituacionPeticion.Anulada)
        {
            return consulta.Where(p => p.Estado == EstadoPeticion.Anulada);
        }

        if (situacion is SituacionPeticion.AdjudicadaParcial)
        {
            return ConPendiente(ConPedidos(consulta.Where(p => p.Estado == EstadoPeticion.Abierta), pedidas), pedidas);
        }

        if (situacion is SituacionPeticion.Adjudicada)
        {
            return ConPedidos(consulta.Where(p => p.Estado != EstadoPeticion.Anulada), pedidas).Where(p => p.Estado == EstadoPeticion.Cerrada
                || !p.Lineas.Any(l => l.Cantidad - (pedidas.Where(x => x.LineaId == l.Id).Sum(x => x.EnStock) / l.FactorUnidad) > Nada));
        }

        var sinPedidos = consulta.Where(p => !p.Lineas.Any(l => pedidas.Any(x => x.LineaId == l.Id && x.EnStock > 0m)));
        if (situacion is SituacionPeticion.Cerrada)
        {
            return sinPedidos.Where(p => p.Estado == EstadoPeticion.Cerrada);
        }

        var abiertas = sinPedidos.Where(p => p.Estado == EstadoPeticion.Abierta);
        return situacion switch
        {
            SituacionPeticion.Borrador => abiertas.Where(p => !p.Ofertas.Any(o => o.Estado != EstadoOferta.SinEnviar)),
            SituacionPeticion.Respondida => abiertas.Where(p => p.Ofertas.Any() && !p.Ofertas.Any(o => o.Estado == EstadoOferta.SinEnviar || o.Estado == EstadoOferta.Enviada)),
            _ => abiertas.Where(p => p.Ofertas.Any(o => o.Estado != EstadoOferta.SinEnviar) && p.Ofertas.Any(o => o.Estado == EstadoOferta.SinEnviar || o.Estado == EstadoOferta.Enviada)),
        };
    }

    private static IQueryable<PeticionOferta> ConPedidos(IQueryable<PeticionOferta> consulta, IQueryable<LineaAdjudicada> pedidas) =>
        consulta.Where(p => p.Lineas.Any(l => pedidas.Any(x => x.LineaId == l.Id && x.EnStock > 0m)));

    private static IQueryable<PeticionOferta> ConPendiente(IQueryable<PeticionOferta> consulta, IQueryable<LineaAdjudicada> pedidas) =>
        consulta.Where(p => p.Lineas.Any(l => l.Cantidad - (pedidas.Where(x => x.LineaId == l.Id).Sum(x => x.EnStock) / l.FactorUnidad) > Nada));

    private IQueryable<LineaAdjudicada> Pedidas(Guid empresaId) =>
        from p in _contexto.Pedidos
        where p.EmpresaId == empresaId && p.Estado != EstadoPedido.Cancelado
        from l in p.Lineas
        where l.LineaPeticionId != null
        select new LineaAdjudicada { LineaId = l.LineaPeticionId!.Value, EnStock = (l.Cantidad - l.CantidadAnulada) * l.FactorUnidad };

    private sealed class LineaAdjudicada
    {
        public Guid LineaId { get; init; }

        public decimal EnStock { get; init; }
    }
}
