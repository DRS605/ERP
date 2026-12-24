using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Facturacion.Infraestructura;

internal sealed class ConfiguracionReclamacionVenta : IEntityTypeConfiguration<ReclamacionVenta>
{
    public void Configure(EntityTypeBuilder<ReclamacionVenta> builder)
    {
        builder.ToTable("reclamacion_venta");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(r => r.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(r => r.Serie).HasColumnName("serie").HasMaxLength(10).IsRequired();
        builder.Property(r => r.Ejercicio).HasColumnName("ejercicio").IsRequired();
        builder.Property(r => r.Numero).HasColumnName("numero").IsRequired();
        builder.Property(r => r.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(r => r.ContestarAntesDe).HasColumnName("contestar_antes_de");
        builder.Property(r => r.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(r => r.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(r => r.ClienteId).HasColumnName("cliente_id");
        builder.Property(r => r.ClienteNombre).HasColumnName("cliente_nombre").HasMaxLength(200).IsRequired();
        builder.Property(r => r.FacturarAId).HasColumnName("facturar_a_id");
        builder.Property(r => r.FacturarANombre).HasColumnName("facturar_a_nombre").HasMaxLength(200);
        builder.Property(r => r.Divisa).HasColumnName("divisa").HasMaxLength(3).IsRequired();
        builder.Property(r => r.Cambio).HasColumnName("cambio").HasColumnType("numeric(24,14)").IsRequired();
        builder.Property(r => r.MotivoId).HasColumnName("motivo_id").IsRequired();
        builder.Property(r => r.MotivoNombre).HasColumnName("motivo_nombre").HasMaxLength(MotivoIncidencia.LongitudMaximaNombre).IsRequired();
        builder.Property(r => r.Descripcion).HasColumnName("descripcion").HasMaxLength(ReclamacionVenta.LongitudMaximaDescripcion).IsRequired();
        builder.Property(r => r.Canal).HasColumnName("canal").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(r => r.Contacto).HasColumnName("contacto").HasMaxLength(ReclamacionVenta.LongitudMaximaContacto);
        builder.Property(r => r.Referencia).HasColumnName("referencia").HasMaxLength(ReclamacionVenta.LongitudMaximaReferencia);
        builder.Property(r => r.ResponsableId).HasColumnName("responsable_id");
        builder.Property(r => r.ResponsableNombre).HasColumnName("responsable_nombre").HasMaxLength(Autor.LongitudMaximaNombre);
        builder.Property(r => r.NotasInternas).HasColumnName("notas_internas").HasMaxLength(ReclamacionVenta.LongitudMaximaNotas);
        builder.Property(r => r.Resolucion).HasColumnName("resolucion").HasMaxLength(20).HasConversion<string>();
        builder.Property(r => r.Respuesta).HasColumnName("respuesta").HasMaxLength(ReclamacionVenta.LongitudMaximaRespuesta);
        builder.Property(r => r.FechaResolucion).HasColumnName("fecha_resolucion");
        builder.Property(r => r.ResueltaPor).HasColumnName("resuelta_por").HasMaxLength(Autor.LongitudMaximaNombre);
        builder.Property(r => r.MotivoCierre).HasColumnName("motivo_cierre").HasMaxLength(ReclamacionVenta.LongitudMaximaMotivoCierre);
        builder.Property(r => r.CerradaEn).HasColumnName("cerrada_en");
        builder.Property(r => r.NumeroAdjuntos).HasColumnName("numero_adjuntos").IsRequired();
        builder.Ignore(r => r.NumeroCompleto);
        builder.Ignore(r => r.Moneda);
        builder.Ignore(r => r.Reclamado);
        builder.Ignore(r => r.Reconocido);
        builder.Ignore(r => r.PorCompensar);
        builder.Ignore(r => r.SinResolver);
        builder.Ignore(r => r.EventosDominio);

        builder.OwnsMany(r => r.Lineas, linea =>
        {
            linea.ToTable("linea_reclamacion_venta");
            linea.WithOwner().HasForeignKey("reclamacion_venta_id");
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
            linea.Property(l => l.ReferenciaCliente).HasColumnName("referencia_cliente").HasMaxLength(InstantaneaDeLinea.LongitudMaximaReferenciaCliente);
            linea.Property(l => l.Mercancia).HasColumnName("mercancia").IsRequired();
            linea.Property(l => l.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            linea.Property(l => l.Vendida).HasColumnName("vendida").HasColumnType("numeric(14,3)").IsRequired();
            linea.Property(l => l.PrecioUnitario).HasColumnName("precio_unitario").HasColumnType("numeric(18,6)");
            linea.Property(l => l.PorcentajeDescuento).HasColumnName("descuento").HasColumnType("numeric(5,2)").IsRequired();
            linea.Property(l => l.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(Impuesto.LongitudMaximaCodigo).IsRequired();
            linea.Property(l => l.Lote).HasColumnName("lote").HasMaxLength(LineaAlbaranVenta.LongitudMaximaLote);
            linea.Property(l => l.ImporteReclamado).HasColumnName("importe_reclamado").HasColumnType("numeric(18,2)").IsRequired();
            linea.Property(l => l.MotivoId).HasColumnName("motivo_id");
            linea.Property(l => l.MotivoNombre).HasColumnName("motivo_nombre").HasMaxLength(MotivoIncidencia.LongitudMaximaNombre);
            linea.Property(l => l.Compensacion).HasColumnName("compensacion").HasMaxLength(20).HasConversion<string>();
            linea.Property(l => l.CantidadReconocida).HasColumnName("cantidad_reconocida").HasColumnType("numeric(14,3)").IsRequired();
            linea.Property(l => l.ImporteReconocido).HasColumnName("importe_reconocido").HasColumnType("numeric(18,2)").IsRequired();
            linea.Property(l => l.CantidadCompensada).HasColumnName("cantidad_compensada").HasColumnType("numeric(14,3)").IsRequired();
            linea.Property(l => l.ImporteCompensado).HasColumnName("importe_compensado").HasColumnType("numeric(18,2)").IsRequired();
            linea.Ignore(l => l.BaseVendida);
            linea.Ignore(l => l.CantidadPendiente);
            linea.Ignore(l => l.ImportePendiente);
            linea.Ignore(l => l.FaltaCompensar);
            linea.HasIndex(l => l.AlbaranId).HasDatabaseName("ix_linea_reclamacion_venta_albaran").HasFilter("albaran_id IS NOT NULL");
            linea.HasIndex(l => l.FacturaId).HasDatabaseName("ix_linea_reclamacion_venta_factura").HasFilter("factura_id IS NOT NULL");
        });

        builder.OwnsMany(r => r.Compensaciones, compensacion =>
        {
            compensacion.ToTable("compensacion_reclamacion_venta");
            compensacion.WithOwner().HasForeignKey("reclamacion_venta_id");
            compensacion.HasKey(c => c.Id);
            compensacion.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
            compensacion.Property(c => c.Documento).HasColumnName("documento").HasMaxLength(20).HasConversion<string>().IsRequired();
            compensacion.Property(c => c.DocumentoId).HasColumnName("documento_id").IsRequired();
            compensacion.Property(c => c.Numero).HasColumnName("numero").HasMaxLength(30).IsRequired();
            compensacion.Property(c => c.Fecha).HasColumnName("fecha").IsRequired();
            compensacion.Property(c => c.LineaReclamacionId).HasColumnName("linea_reclamacion_id").IsRequired();
            compensacion.Property(c => c.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            compensacion.Property(c => c.Importe).HasColumnName("importe").HasColumnType("numeric(18,2)").IsRequired();
            compensacion.HasIndex(c => c.DocumentoId).HasDatabaseName("ix_compensacion_reclamacion_venta_documento");
        });

        builder.OwnsMany(r => r.Apuntes, apunte =>
        {
            apunte.ToTable("apunte_reclamacion_venta");
            apunte.WithOwner().HasForeignKey("reclamacion_venta_id");
            apunte.HasKey(a => a.Id);
            apunte.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
            apunte.Property(a => a.Orden).HasColumnName("orden").IsRequired();
            apunte.Property(a => a.En).HasColumnName("en").IsRequired();
            apunte.Property(a => a.UsuarioId).HasColumnName("usuario_id");
            apunte.Property(a => a.Usuario).HasColumnName("usuario").HasMaxLength(Autor.LongitudMaximaNombre).IsRequired();
            apunte.Property(a => a.Texto).HasColumnName("texto").HasMaxLength(ApunteReclamacion.LongitudMaxima).IsRequired();
            apunte.Property(a => a.Automatico).HasColumnName("automatico").IsRequired();
        });

        builder.HasIndex(r => new { r.EmpresaId, r.Serie, r.Ejercicio, r.Numero }).IsUnique().HasDatabaseName("ux_reclamacion_venta_numero");
        builder.HasIndex(r => new { r.EmpresaId, r.Fecha }).HasDatabaseName("ix_reclamacion_venta_empresa_fecha");
        builder.HasIndex(r => new { r.EmpresaId, r.ClienteId }).HasDatabaseName("ix_reclamacion_venta_empresa_cliente");
    }
}

internal sealed class ConfiguracionAdjuntoReclamacion : IEntityTypeConfiguration<AdjuntoReclamacion>
{
    public void Configure(EntityTypeBuilder<AdjuntoReclamacion> builder)
    {
        builder.ToTable("adjunto_reclamacion_venta");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(a => a.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(a => a.ReclamacionId).HasColumnName("reclamacion_venta_id").IsRequired();
        builder.Property(a => a.Nombre).HasColumnName("nombre").HasMaxLength(AdjuntoReclamacion.LongitudMaximaNombre).IsRequired();
        builder.Property(a => a.Tipo).HasColumnName("tipo").HasMaxLength(30).IsRequired();
        builder.Property(a => a.Contenido).HasColumnName("contenido").HasColumnType("bytea").IsRequired();
        builder.Property(a => a.Tamano).HasColumnName("tamano").IsRequired();
        builder.Property(a => a.Usuario).HasColumnName("usuario").HasMaxLength(Autor.LongitudMaximaNombre).IsRequired();
        builder.Property(a => a.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.HasOne<ReclamacionVenta>().WithMany().HasForeignKey(a => a.ReclamacionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(a => a.ReclamacionId).HasDatabaseName("ix_adjunto_reclamacion_venta_reclamacion");
        builder.Ignore(a => a.EventosDominio);
    }
}

internal sealed class RepositorioReclamacionesVenta : IRepositorioReclamacionesVenta, IConsultaReclamacionesVenta
{
    /// <summary>Cuántos artículos se nombran en la lista.</summary>
    private const int ArticulosEnLista = 2;

    private readonly FacturacionDbContext _contexto;

    public RepositorioReclamacionesVenta(FacturacionDbContext contexto) => _contexto = contexto;

    public void Agregar(ReclamacionVenta reclamacion) => _contexto.ReclamacionesVenta.Add(reclamacion);

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serie);
        var prefijo = serie.Prefijo;
        return NumeracionDocumentos.EnEntero(await _contexto.SiguienteNumeroAsync<ReclamacionVenta>("reclamacion_venta", empresaId, serie, r => r.EmpresaId == empresaId && r.Serie == prefijo, r => r.Ejercicio, r => r.Numero, ct)
            .ConfigureAwait(false));
    }

    Task<ReclamacionVenta?> IRepositorioReclamacionesVenta.ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct) =>
        _contexto.ReclamacionesVenta.AsSplitQuery().SingleOrDefaultAsync(r => r.EmpresaId == empresaId && r.Id == id, ct);

    public Task BloquearAsync(Guid id, CancellationToken ct = default) => _contexto.BloquearAsync(Turnos.De("reclamacion", id), ct);

    public async Task<OrigenesPedidos?> OrigenesAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _contexto.ReclamacionesVenta.AsNoTracking().Where(r => r.EmpresaId == empresaId && r.Id == id).Select(r => new { Lineas = r.Lineas.Select(l => new { l.AlbaranId, l.FacturaId }).ToList() })
            .SingleOrDefaultAsync(ct).ConfigureAwait(false) is not { Lineas: var lineas })
        {
            return null;
        }

        return new OrigenesPedidos(lineas.Select(l => l.AlbaranId).OfType<Guid>().Distinct().ToList(), lineas.Select(l => l.FacturaId).OfType<Guid>().Distinct().ToList());
    }

    public async Task<IReadOnlyList<Guid>> CompensadasConAsync(Guid empresaId, Guid documentoId, CancellationToken ct = default) =>
        await _contexto.ReclamacionesVenta.AsNoTracking().Where(r => r.EmpresaId == empresaId && r.Compensaciones.Any(c => c.DocumentoId == documentoId)).Select(r => r.Id).ToListAsync(ct).ConfigureAwait(false);

    public void AgregarAdjunto(AdjuntoReclamacion adjunto) => _contexto.AdjuntosReclamacion.Add(adjunto);

    public void QuitarAdjunto(AdjuntoReclamacion adjunto) => _contexto.AdjuntosReclamacion.Remove(adjunto);

    public Task<AdjuntoReclamacion?> ObtenerAdjuntoAsync(Guid empresaId, Guid reclamacionId, Guid adjuntoId, CancellationToken ct = default) =>
        _contexto.AdjuntosReclamacion.SingleOrDefaultAsync(a => a.EmpresaId == empresaId && a.ReclamacionId == reclamacionId && a.Id == adjuntoId, ct);

    // ------------------------------------------------------------------------- Consultas

    public async Task<ReclamacionVentaDto?> ObtenerAsync(Guid empresaId, Guid id, DateOnly hoy, CancellationToken ct = default)
    {
        if (await _contexto.ReclamacionesVenta.AsNoTracking().AsSplitQuery().SingleOrDefaultAsync(r => r.EmpresaId == empresaId && r.Id == id, ct).ConfigureAwait(false) is not { } reclamacion)
        {
            return null;
        }

        var vinculos = await VinculosAsync([reclamacion], ct).ConfigureAwait(false);
        return ReclamacionVentaDto.Desde(reclamacion) with
        {
            Vencida = reclamacion.Vencida(hoy),
            EsFalta = await _contexto.MotivosIncidencia.AsNoTracking().AnyAsync(m => m.Id == reclamacion.MotivoId && m.EsFalta, ct).ConfigureAwait(false),
            Albaranes = vinculos.Documentos.DeAlbaranes(AlbaranesDe(reclamacion)),
            Facturas = vinculos.Documentos.DeFacturas(FacturasDe(reclamacion, vinculos.Facturadas)),
            Adjuntos = await _contexto.AdjuntosReclamacion.AsNoTracking().Where(a => a.ReclamacionId == id).OrderBy(a => a.CreadoEn).ThenBy(a => a.Id)
                .Select(a => new AdjuntoReclamacionDto(a.Id, a.Nombre, a.Tipo, a.Tamano, a.Usuario, a.CreadoEn)).ToListAsync(ct).ConfigureAwait(false),
        };
    }

    public async Task<ListaReclamacionesVenta> ListarAsync(Guid empresaId, FiltroReclamacionesVenta filtro, DateOnly hoy, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var consulta = _contexto.ReclamacionesVenta.AsNoTracking().Where(r => r.EmpresaId == empresaId
            && (filtro.Desde == null || r.Fecha >= filtro.Desde)
            && (filtro.Hasta == null || r.Fecha <= filtro.Hasta)
            && (filtro.ClienteId == null || r.ClienteId == filtro.ClienteId || r.FacturarAId == filtro.ClienteId)
            && (filtro.Estado == null || r.Estado == filtro.Estado)
            && (filtro.MotivoId == null || r.MotivoId == filtro.MotivoId || r.Lineas.Any(l => l.MotivoId == filtro.MotivoId))
            && (filtro.AlbaranId == null || r.Lineas.Any(l => l.AlbaranId == filtro.AlbaranId) || r.Compensaciones.Any(c => c.DocumentoId == filtro.AlbaranId)));
        if (filtro.ResponsableId is { } responsable)
        {
            consulta = responsable == Guid.Empty ? consulta.Where(r => r.ResponsableId == null) : consulta.Where(r => r.ResponsableId == responsable);
        }

        if (filtro.Pendientes)
        {
            consulta = consulta.Where(r => r.Estado == EstadoReclamacionVenta.Abierta || r.Estado == EstadoReclamacionVenta.EnEstudio || r.Estado == EstadoReclamacionVenta.PorCompensar);
        }

        if (filtro.Vencidas)
        {
            consulta = consulta.Where(r => (r.Estado == EstadoReclamacionVenta.Abierta || r.Estado == EstadoReclamacionVenta.EnEstudio) && r.ContestarAntesDe < hoy);
        }

        if (filtro.FacturaId is { } factura)
        {
            consulta = consulta.Where(r => r.Lineas.Any(l => l.FacturaId == factura
                || _contexto.AlbaranesVenta.Any(a => a.Id == l.AlbaranId && a.Facturaciones.Any(f => f.FacturaId == factura))) || r.Compensaciones.Any(c => c.DocumentoId == factura));
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{RepositorioPedidosVenta.Literal(filtro.Texto.Trim())}%";
            consulta = consulta.Where(r => EF.Functions.ILike(r.ClienteNombre, patron, "\\")
                || (r.FacturarANombre != null && EF.Functions.ILike(r.FacturarANombre, patron, "\\"))
                || (r.Referencia != null && EF.Functions.ILike(r.Referencia, patron, "\\"))
                || EF.Functions.ILike(r.Descripcion, patron, "\\")
                || (r.Respuesta != null && EF.Functions.ILike(r.Respuesta, patron, "\\"))
                || EF.Functions.ILike(r.Serie + r.Ejercicio.ToString() + "/" + r.Numero.ToString().PadLeft(5, '0'), patron, "\\")
                || r.Lineas.Any(l => EF.Functions.ILike(l.Descripcion, patron, "\\") || (l.Lote != null && EF.Functions.ILike(l.Lote, patron, "\\"))
                    || (l.AlbaranNumero != null && EF.Functions.ILike(l.AlbaranNumero, patron, "\\")) || (l.FacturaNumero != null && EF.Functions.ILike(l.FacturaNumero, patron, "\\")))
                || r.Compensaciones.Any(c => EF.Functions.ILike(c.Numero, patron, "\\")));
        }

        var reclamaciones = await consulta.OrderByDescending(r => r.Fecha).ThenByDescending(r => r.CreadoEn).ThenBy(r => r.Id)
            .Take(FiltroReclamacionesVenta.Maximo + 1).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        var hayMas = reclamaciones.Count > FiltroReclamacionesVenta.Maximo;
        var suyas = hayMas ? reclamaciones[..FiltroReclamacionesVenta.Maximo] : reclamaciones;
        var vinculos = await VinculosAsync(suyas, ct).ConfigureAwait(false);
        return new ListaReclamacionesVenta(suyas.ConvertAll(r => new ReclamacionVentaResumen(r.Id, r.NumeroCompleto, r.Fecha, r.ContestarAntesDe, r.Vencida(hoy), r.ClienteId, r.ClienteNombre, r.FacturarANombre,
            r.Estado, r.Resolucion, r.MotivoNombre, r.Canal, r.ResponsableNombre, r.Referencia, r.Descripcion, Articulos(r), r.Moneda.AEuros(r.Reclamado), r.Moneda.AEuros(r.Reconocido), r.Moneda.AEuros(r.PorCompensar),
            r.FechaResolucion, Dias(r, hoy), vinculos.Documentos.DeAlbaranes(AlbaranesDe(r)), vinculos.Documentos.DeFacturas(FacturasDe(r, vinculos.Facturadas)), ReclamacionVentaDto.Desde(r).Compensaciones, r.Divisa)), hayMas);
    }

    public async Task<ResumenReclamaciones> ResumirAsync(Guid empresaId, AgrupacionReclamaciones por, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default)
    {
        var suyas = await _contexto.ReclamacionesVenta.AsNoTracking().Where(r => r.EmpresaId == empresaId && r.Estado != EstadoReclamacionVenta.Anulada
                && (desde == null || r.Fecha >= desde) && (hasta == null || r.Fecha <= hasta)).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        var partes = suyas.SelectMany(r => Partes(r, por).Select(p => (p.Clave, p.Id, p.Nombre, Reclamacion: r, Reclamado: r.Moneda.AEuros(p.Reclamado), Reconocido: r.Moneda.AEuros(p.Reconocido))));
        var grupos = partes.GroupBy(p => p.Clave, StringComparer.Ordinal).Select(g => (g.Key,
            Grupo: Sumar(g.First().Id, g.OrderByDescending(p => p.Reclamacion.Fecha).First().Nombre, g.Select(p => p.Reclamacion).Distinct().ToList(), g.Sum(p => p.Reclamado), g.Sum(p => p.Reconocido))));
        return new ResumenReclamaciones(
            (por is AgrupacionReclamaciones.Mes ? grupos.OrderByDescending(g => g.Key, StringComparer.Ordinal)
                : grupos.OrderByDescending(g => g.Grupo.Total).ThenByDescending(g => g.Grupo.Reclamado).ThenBy(g => g.Grupo.Nombre, StringComparer.Ordinal)).Select(g => g.Grupo).ToList(),
            Sumar(null, "Total", suyas, suyas.Sum(r => r.Moneda.AEuros(r.Reclamado)), suyas.Sum(r => r.Moneda.AEuros(r.Reconocido))));
    }

    /// <summary>En qué filas del resumen cuenta una reclamación, y con cuánto en cada una.</summary>
    private static IEnumerable<(string Clave, Guid? Id, string Nombre, decimal Reclamado, decimal Reconocido)> Partes(ReclamacionVenta r, AgrupacionReclamaciones por)
    {
        (string, Guid?, string, decimal, decimal) Entera(string clave, Guid? id, string nombre) => (clave, id, nombre, r.Reclamado, r.Reconocido);
        return por switch
        {
            AgrupacionReclamaciones.Cliente => [Entera(r.ClienteId?.ToString() ?? "", r.ClienteId, r.ClienteId is null ? "Sin cliente" : r.ClienteNombre)],
            AgrupacionReclamaciones.Responsable => [Entera(r.ResponsableId?.ToString() ?? "", null, r.ResponsableNombre ?? "Sin responsable")],
            AgrupacionReclamaciones.Mes => [Entera($"{r.Fecha:yyyy-MM}", null, $"{Meses[r.Fecha.Month - 1]} de {r.Fecha.Year}")],
            AgrupacionReclamaciones.Articulo when r.Lineas.Count == 0 => [Entera("", null, "Ninguno en concreto")],
            AgrupacionReclamaciones.Articulo => r.Lineas.Select(l => (l.ProductoId?.ToString() ?? l.Descripcion, l.ProductoId, l.Descripcion, l.ImporteReclamado, l.ImporteReconocido)),
            _ when r.Lineas.Count == 0 => [Entera(r.MotivoId.ToString(), null, r.MotivoNombre)],
            _ => r.Lineas.Select(l => ((l.MotivoId ?? r.MotivoId).ToString(), (Guid?)null, l.MotivoNombre ?? r.MotivoNombre, l.ImporteReclamado, l.ImporteReconocido)),
        };
    }

    private static readonly string[] Meses = ["Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio", "Julio", "Agosto", "Septiembre", "Octubre", "Noviembre", "Diciembre"];

    private static GrupoReclamaciones Sumar(Guid? id, string nombre, IReadOnlyCollection<ReclamacionVenta> suyas, decimal reclamado, decimal reconocido)
    {
        var dias = suyas.Where(r => r.FechaResolucion is not null).Select(r => (decimal)(r.FechaResolucion!.Value.DayNumber - r.Fecha.DayNumber)).ToList();
        return new GrupoReclamaciones(id, nombre, suyas.Count, suyas.Count(r => r.SinResolver), suyas.Count(r => r.Resolucion is ResolucionReclamacion.Aceptada or ResolucionReclamacion.EnParte),
            suyas.Count(r => r.Resolucion is ResolucionReclamacion.Rechazada), reclamado, reconocido, dias.Count == 0 ? null : Math.Round(dias.Average(), 1, MidpointRounding.AwayFromZero));
    }

    public async Task<IReadOnlyList<(Guid LineaId, DocumentoVinculado Reclamacion)>> DeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineaIds);
        if (lineaIds.Count == 0)
        {
            return [];
        }

        var suyas = await _contexto.ReclamacionesVenta.AsNoTracking().Where(r => r.EmpresaId == empresaId && r.Estado != EstadoReclamacionVenta.Anulada)
            .SelectMany(r => r.Lineas, (r, l) => new { r.Id, r.Serie, r.Ejercicio, r.Numero, r.Estado, l.LineaAlbaranId, l.LineaFacturaId })
            .Where(x => (x.LineaAlbaranId != null && lineaIds.Contains(x.LineaAlbaranId.Value)) || (x.LineaFacturaId != null && lineaIds.Contains(x.LineaFacturaId.Value)))
            .ToListAsync(ct).ConfigureAwait(false);
        return suyas.OrderBy(x => x.Ejercicio).ThenBy(x => x.Numero)
            .Select(x => ((x.LineaAlbaranId ?? x.LineaFacturaId)!.Value, new DocumentoVinculado(x.Id, ReclamacionVenta.NumeroDe(x.Serie, x.Ejercicio, x.Numero), x.Estado.ToString()))).Distinct().ToList();
    }

    public async Task<FicheroAdjunto?> AdjuntoAsync(Guid empresaId, Guid reclamacionId, Guid adjuntoId, CancellationToken ct = default) =>
        await _contexto.AdjuntosReclamacion.AsNoTracking().Where(a => a.EmpresaId == empresaId && a.ReclamacionId == reclamacionId && a.Id == adjuntoId)
            .Select(a => new FicheroAdjunto(a.Nombre, a.Tipo, a.Contenido)).SingleOrDefaultAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<FicheroAdjunto>> FotosAsync(Guid empresaId, Guid reclamacionId, CancellationToken ct = default) =>
        await _contexto.AdjuntosReclamacion.AsNoTracking().Where(a => a.EmpresaId == empresaId && a.ReclamacionId == reclamacionId && a.Tipo.StartsWith("image/")).OrderBy(a => a.CreadoEn).ThenBy(a => a.Id)
            .Select(a => new FicheroAdjunto(a.Nombre, a.Tipo, a.Contenido)).ToListAsync(ct).ConfigureAwait(false);

    private static int? Dias(ReclamacionVenta r, DateOnly hoy) =>
        r.FechaResolucion is null && r.Estado is EstadoReclamacionVenta.Anulada ? null : Math.Max(0, (r.FechaResolucion ?? hoy).DayNumber - r.Fecha.DayNumber);

    private static string Articulos(ReclamacionVenta r)
    {
        var nombres = r.Lineas.Select(l => l.Descripcion).Distinct().ToList();
        return nombres.Count <= ArticulosEnLista ? string.Join(", ", nombres) : $"{string.Join(", ", nombres.Take(ArticulosEnLista))} y {nombres.Count - ArticulosEnLista} más";
    }

    private static IEnumerable<Guid> AlbaranesDe(ReclamacionVenta r) => r.Lineas.Select(l => l.AlbaranId).OfType<Guid>();

    /// <summary>Las facturas en las que va lo que reclama, aunque se hicieran después.</summary>
    /// <param name="facturadas">Las de cada línea de albarán.</param>
    private static IEnumerable<Guid> FacturasDe(ReclamacionVenta r, ILookup<Guid, Guid> facturadas) =>
        r.Lineas.SelectMany(l => l.LineaAlbaranId is { } linea ? facturadas[linea] : l.FacturaId is { } factura ? [factura] : []);

    private async Task<(DocumentosVinculados Documentos, ILookup<Guid, Guid> Facturadas)> VinculosAsync(IReadOnlyList<ReclamacionVenta> reclamaciones, CancellationToken ct)
    {
        var albaranes = reclamaciones.SelectMany(AlbaranesDe).Distinct().ToList();
        var facturadas = (albaranes.Count == 0 ? [] : await _contexto.AlbaranesVenta.AsNoTracking().Where(a => albaranes.Contains(a.Id)).SelectMany(a => a.Facturaciones)
            .Select(f => new { f.LineaAlbaranId, f.FacturaId }).ToListAsync(ct).ConfigureAwait(false)).ToLookup(f => f.LineaAlbaranId, f => f.FacturaId);
        return (await DocumentosVinculados.LeerAsync(_contexto, albaranes, reclamaciones.SelectMany(r => FacturasDe(r, facturadas)), ct).ConfigureAwait(false), facturadas);
    }
}
