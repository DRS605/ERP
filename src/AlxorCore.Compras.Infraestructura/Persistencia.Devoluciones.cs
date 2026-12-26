using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Compras.Infraestructura;

internal sealed class ConfiguracionDevolucionCompra : IEntityTypeConfiguration<DevolucionCompra>
{
    private const int LongitudMaximaNumero = 30;

    public void Configure(EntityTypeBuilder<DevolucionCompra> builder)
    {
        builder.ToTable("devolucion_compra");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(d => d.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(d => d.ProveedorId).HasColumnName("proveedor_id");
        builder.Property(d => d.ProveedorTexto).HasColumnName("proveedor_texto").HasMaxLength(PedidoCompra.LongitudMaximaTexto).IsRequired();
        builder.Property(d => d.ProveedorNif).HasColumnName("proveedor_nif").HasMaxLength(20);
        builder.Property(d => d.ProveedorDomicilio).HasColumnName("proveedor_domicilio").HasMaxLength(PedidoCompra.LongitudMaximaDomicilio);
        builder.Property(d => d.Serie).HasColumnName("serie").HasMaxLength(10).IsRequired();
        builder.Property(d => d.Ejercicio).HasColumnName("ejercicio").IsRequired();
        builder.Property(d => d.Numero).HasColumnName("numero").IsRequired();
        builder.Property(d => d.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(d => d.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(d => d.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(d => d.Compensacion).HasColumnName("compensacion").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(d => d.FechaSalida).HasColumnName("fecha_salida");
        builder.Property(d => d.Divisa).HasColumnName("divisa").HasMaxLength(3).HasDefaultValue(DivisasConocidas.Euro).IsRequired();
        builder.Property(d => d.Cambio).HasColumnName("cambio").HasColumnType("numeric(24,14)").HasDefaultValue(1m).IsRequired();
        builder.Property(d => d.Causa).HasColumnName("causa").HasMaxLength(30).HasConversion<string>().IsRequired();
        builder.Property(d => d.Explicacion).HasColumnName("explicacion").HasMaxLength(DevolucionCompra.LongitudMaximaExplicacion);
        builder.Property(d => d.Autorizacion).HasColumnName("autorizacion").HasMaxLength(DevolucionCompra.LongitudMaximaReferencia);
        builder.Property(d => d.Referencia).HasColumnName("referencia").HasMaxLength(DevolucionCompra.LongitudMaximaReferencia);
        builder.Property(d => d.AlmacenId).HasColumnName("almacen_id");
        builder.Property(d => d.AlmacenNombre).HasColumnName("almacen_nombre").HasMaxLength(PedidoCompra.LongitudMaximaTexto);
        builder.Property(d => d.TransportistaId).HasColumnName("transportista_id");
        builder.Property(d => d.TransportistaNombre).HasColumnName("transportista_nombre").HasMaxLength(PedidoCompra.LongitudMaximaTexto);
        builder.Property(d => d.Portes).HasColumnName("portes").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(d => d.Matricula).HasColumnName("matricula").HasMaxLength(DevolucionCompra.LongitudMaximaTexto);
        builder.Property(d => d.Bultos).HasColumnName("bultos");
        builder.Property(d => d.PesoKg).HasColumnName("peso_kg").HasColumnType("numeric(14,3)");
        builder.Property(d => d.Observaciones).HasColumnName("observaciones").HasMaxLength(DevolucionCompra.LongitudMaximaObservaciones);
        builder.Property(d => d.NotasInternas).HasColumnName("notas_internas").HasMaxLength(DevolucionCompra.LongitudMaximaObservaciones);
        builder.Property(d => d.MotivoCierre).HasColumnName("motivo_cierre").HasMaxLength(DevolucionCompra.LongitudMaximaExplicacion);
        builder.Property(d => d.CerradaEn).HasColumnName("cerrada_en");

        builder.OwnsMany(d => d.Lineas, l =>
        {
            l.ToTable("linea_devolucion_compra");
            l.WithOwner().HasForeignKey("devolucion_id");
            l.LineaDeCompra();
            l.Property(x => x.AlbaranId).HasColumnName("albaran_id");
            l.Property(x => x.LineaAlbaranId).HasColumnName("linea_albaran_id");
            l.Property(x => x.AlbaranNumero).HasColumnName("albaran_numero").HasMaxLength(LongitudMaximaNumero);
            l.Property(x => x.AlbaranFecha).HasColumnName("albaran_fecha");
            l.Property(x => x.AlbaranReferencia).HasColumnName("albaran_referencia").HasMaxLength(AlbaranCompra.LongitudMaximaTexto);
            l.Property(x => x.Lotes).HasColumnName("lotes").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
                .HasConversion(ConversionJson.Lista<LoteDevuelto>(), ConversionJson.ComparadorLista<LoteDevuelto>());
            l.Property(x => x.SinValorar).HasColumnName("sin_valorar").IsRequired();
            l.Property(x => x.Causa).HasColumnName("causa").HasMaxLength(30).HasConversion<string>();
            l.Property(x => x.CantidadDescontada).HasColumnName("cantidad_descontada").HasColumnType("numeric(14,3)").IsRequired();
            l.Property(x => x.CantidadAbonada).HasColumnName("cantidad_abonada").HasColumnType("numeric(14,3)").IsRequired();
            l.Property(x => x.CantidadRepuesta).HasColumnName("cantidad_repuesta").HasColumnType("numeric(14,3)").IsRequired();
            l.HasIndex(x => x.AlbaranId).HasDatabaseName("ix_linea_devolucion_compra_albaran");
        });

        builder.OwnsMany(d => d.Abonos, a =>
        {
            a.ToTable("abono_devolucion_compra");
            a.WithOwner().HasForeignKey("devolucion_id");
            a.HasKey(x => x.Id);
            a.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            a.Property(x => x.FacturaId).HasColumnName("factura_id").IsRequired();
            a.Property(x => x.FacturaNumero).HasColumnName("factura_numero").HasMaxLength(LongitudMaximaNumero).IsRequired();
            a.Property(x => x.LineaFacturaId).HasColumnName("linea_factura_id");
            a.Property(x => x.LineaId).HasColumnName("linea_id").IsRequired();
            a.Property(x => x.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            a.HasIndex(x => x.FacturaId).HasDatabaseName("ix_abono_devolucion_compra_factura");
        });

        builder.OwnsMany(d => d.Reposiciones, r =>
        {
            r.ToTable("reposicion_devolucion_compra");
            r.WithOwner().HasForeignKey("devolucion_id");
            r.HasKey(x => x.Id);
            r.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            r.Property(x => x.AlbaranId).HasColumnName("albaran_id").IsRequired();
            r.Property(x => x.AlbaranNumero).HasColumnName("albaran_numero").HasMaxLength(LongitudMaximaNumero).IsRequired();
            r.Property(x => x.LineaId).HasColumnName("linea_id").IsRequired();
            r.Property(x => x.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
        });

        builder.Ignore(d => d.NumeroCompleto);
        builder.Ignore(d => d.Moneda);
        builder.Ignore(d => d.AlbaranIds);
        builder.Ignore(d => d.EventosDominio);
        builder.HasIndex(d => new { d.EmpresaId, d.Serie, d.Ejercicio, d.Numero }).IsUnique().HasDatabaseName("ux_devolucion_compra_serie_numero");
        builder.HasIndex(d => new { d.EmpresaId, d.Fecha }).HasDatabaseName("ix_devolucion_compra_empresa_fecha");
        builder.HasIndex(d => new { d.EmpresaId, d.ProveedorId }).HasDatabaseName("ix_devolucion_compra_empresa_proveedor");
    }
}

internal sealed class RepositorioDevolucionesCompra : IRepositorioDevolucionesCompra
{
    private readonly ComprasDbContext _contexto;

    public RepositorioDevolucionesCompra(ComprasDbContext contexto) => _contexto = contexto;

    public void Agregar(DevolucionCompra devolucion) => _contexto.Devoluciones.Add(devolucion);

    public Task<DevolucionCompra?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _contexto.Devoluciones.AsSplitQuery().SingleOrDefaultAsync(d => d.Id == id && d.EmpresaId == empresaId, ct);

    public async Task<IReadOnlyDictionary<Guid, DevolucionApuntada>> ApuntadasAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return ids.Count == 0 ? new Dictionary<Guid, DevolucionApuntada>()
            : (await _contexto.Devoluciones.AsNoTracking().Where(d => d.EmpresaId == empresaId && ids.Contains(d.Id)).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false))
                .ToDictionary(d => d.Id, d => new DevolucionApuntada(d.NumeroCompleto, d.ProveedorId, d.ProveedorTexto, d.Autorizacion));
    }

    public async Task<IReadOnlyList<DevolucionCompra>> DeAlbaranesAsync(Guid empresaId, IReadOnlyCollection<Guid> albaranIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(albaranIds);
        return albaranIds.Count == 0 ? []
            : await _contexto.Devoluciones.Where(d => d.EmpresaId == empresaId && d.Lineas.Any(l => l.AlbaranId != null && albaranIds.Contains(l.AlbaranId.Value)))
                .OrderBy(d => d.Fecha).ThenBy(d => d.CreadoEn).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<DevolucionCompra>> DeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, CancellationToken ct = default) =>
        await _contexto.Devoluciones.Where(d => d.EmpresaId == empresaId && d.Lineas.Any(l => lineaIds.Contains(l.Id))).OrderBy(d => d.Fecha).ThenBy(d => d.CreadoEn).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<DevolucionCompra>> DeFacturaAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default) =>
        await _contexto.Devoluciones.Where(d => d.EmpresaId == empresaId && d.Abonos.Any(a => a.FacturaId == facturaId)).OrderBy(d => d.Fecha).ThenBy(d => d.CreadoEn).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<ListaDevolucionesCompra> BuscarAsync(Guid empresaId, FiltroDevolucionesCompra filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var consulta = _contexto.Devoluciones.AsNoTracking().Where(d => d.EmpresaId == empresaId
            && (filtro.Desde == null || d.Fecha >= filtro.Desde)
            && (filtro.Hasta == null || d.Fecha <= filtro.Hasta)
            && (filtro.ProveedorId == null || d.ProveedorId == filtro.ProveedorId)
            && (filtro.Estado == null || d.Estado == filtro.Estado)
            && (!filtro.Pendientes || d.Estado == EstadoDevolucionCompra.Preparada || d.Estado == EstadoDevolucionCompra.PorAbonar || d.Estado == EstadoDevolucionCompra.PorReponer));
        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{MapeoDeCompras.Literal(filtro.Texto.Trim())}%";
            var conEseLote = _contexto.Database.SqlQuery<Guid>($"""
                SELECT l.devolucion_id AS "Value" FROM compras.linea_devolucion_compra l JOIN compras.devolucion_compra d ON d.id = l.devolucion_id
                WHERE d.empresa_id = {empresaId} AND EXISTS (SELECT 1 FROM jsonb_array_elements(l.lotes) x WHERE x->>'codigo' ILIKE {patron})
                """);
            consulta = consulta.Where(d => EF.Functions.ILike(d.ProveedorTexto, patron, "\\")
                || EF.Functions.ILike(d.Serie + d.Ejercicio.ToString() + "/" + d.Numero.ToString().PadLeft(5, '0'), patron, "\\")
                || (d.Autorizacion != null && EF.Functions.ILike(d.Autorizacion, patron, "\\"))
                || (d.Referencia != null && EF.Functions.ILike(d.Referencia, patron, "\\"))
                || d.Lineas.Any(l => EF.Functions.ILike(l.Descripcion, patron, "\\") || (l.ReferenciaProveedor != null && EF.Functions.ILike(l.ReferenciaProveedor, patron, "\\"))
                    || (l.AlbaranNumero != null && EF.Functions.ILike(l.AlbaranNumero, patron, "\\")) || (l.AlbaranReferencia != null && EF.Functions.ILike(l.AlbaranReferencia, patron, "\\")))
                || d.Abonos.Any(a => EF.Functions.ILike(a.FacturaNumero, patron, "\\"))
                || conEseLote.Contains(d.Id));
        }

        var devoluciones = await consulta.OrderByDescending(d => d.Fecha).ThenByDescending(d => d.Ejercicio).ThenByDescending(d => d.Numero)
            .Take(FiltroDevolucionesCompra.Maximo + 1).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        return new ListaDevolucionesCompra(devoluciones.Take(FiltroDevolucionesCompra.Maximo).Select(DevolucionCompraResumen.De).ToList(), devoluciones.Count > FiltroDevolucionesCompra.Maximo);
    }

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serie);
        await _contexto.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        var prefijo = serie.Prefijo;
        return NumeracionDocumentos.EnEntero(await _contexto.SiguienteNumeroAsync<DevolucionCompra>("devolucion_compra", empresaId, serie, d => d.EmpresaId == empresaId && d.Serie == prefijo, d => d.Ejercicio, d => d.Numero, ct)
            .ConfigureAwait(false));
    }
}
