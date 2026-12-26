using System.Text.Json;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Compras.Infraestructura;

/// <summary>Lo que se guarda igual en el pedido y en el albarán.</summary>
internal static class MapeoDeCompras
{
    /// <summary>Las columnas de un concepto adicional.</summary>
    public static void ConceptoDeCompra<TDocumento>(this OwnedNavigationBuilder<TDocumento, ConceptoDeCompra> c)
        where TDocumento : class
    {
        c.HasKey(x => x.Id);
        c.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        c.Property(x => x.Orden).HasColumnName("orden").IsRequired();
        c.Property(x => x.Concepto).HasColumnName("concepto").HasMaxLength(DatosCargo.LongitudConcepto).IsRequired();
        c.Property(x => x.Valor).HasColumnName("valor").HasColumnType("numeric(14,4)").IsRequired();
        c.Property(x => x.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(Impuesto.LongitudMaximaCodigo).IsRequired();
        c.Property(x => x.Calculo).HasColumnName("calculo").HasConversion<string>().HasMaxLength(20).IsRequired();
        c.Property(x => x.EsAbono).HasColumnName("es_abono").IsRequired();
        c.Property(x => x.Destino).HasColumnName("destino").HasConversion<string>().HasMaxLength(20).IsRequired();
        c.Property(x => x.Reparto).HasColumnName("reparto").HasConversion<string>().HasMaxLength(20).IsRequired();
        c.Property(x => x.Base).HasColumnName("base").HasConversion<string>().HasMaxLength(20).IsRequired();
        c.Property(x => x.PorDefecto).HasColumnName("por_defecto").IsRequired();
        c.Property(x => x.CuentaContable).HasColumnName("cuenta_contable").HasMaxLength(DetalleCargo.LongitudMaximaCuenta);
        c.Property(x => x.AcreedorId).HasColumnName("acreedor_id");
        c.Property(x => x.AcreedorNombre).HasColumnName("acreedor_nombre").HasMaxLength(AcreedorCargo.LongitudMaximaNombre);
        c.Property(x => x.EnCoste).HasColumnName("en_coste").IsRequired();
        c.Property(x => x.LineaId).HasColumnName("linea_id");
    }

    /// <summary>Las columnas de una línea de compra: el artículo, la cantidad en su unidad y el precio.</summary>
    public static void LineaDeCompra<TDocumento, TLinea>(this OwnedNavigationBuilder<TDocumento, TLinea> l)
        where TDocumento : class
        where TLinea : LineaDeCompra
    {
        l.HasKey(x => x.Id);
        l.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        l.Property(x => x.Orden).HasColumnName("orden").IsRequired();
        l.Property(x => x.ProductoId).HasColumnName("producto_id");
        l.Property(x => x.Descripcion).HasColumnName("descripcion").HasMaxLength(PedidoCompra.LongitudMaximaTexto).IsRequired();
        l.Property(x => x.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
        l.Property(x => x.Unidad).HasColumnName("unidad").HasMaxLength(PedidoCompra.LongitudMaximaUnidad);
        l.Property(x => x.FactorUnidad).HasColumnName("factor_unidad").HasColumnType("numeric(18,6)").HasDefaultValue(1m).IsRequired();
        l.Property(x => x.PrecioUnitario).HasColumnName("precio_unitario").HasColumnType("numeric(18,6)").IsRequired();
        l.Property(x => x.Descuento).HasColumnName("descuento").HasColumnType("numeric(5,2)").IsRequired();
        l.Property(x => x.Descuento2).HasColumnName("descuento2").HasColumnType("numeric(5,2)").IsRequired();
        l.Property(x => x.ReferenciaProveedor).HasColumnName("referencia_proveedor").HasMaxLength(PedidoCompra.LongitudMaximaReferencia);
        l.Property(x => x.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(20);
        l.Property(x => x.AlmacenId).HasColumnName("almacen_id");
        l.Property(x => x.AlmacenNombre).HasColumnName("almacen_nombre").HasMaxLength(PedidoCompra.LongitudMaximaTexto);
        l.OwnsOne(x => x.Medidas, m =>
        {
            m.Property(x => x.KilosPorUnidad).HasColumnName("kilos_por_unidad").HasColumnType("numeric(18,6)");
            m.Property(x => x.UnidadesPorBulto).HasColumnName("unidades_por_bulto").HasColumnType("numeric(18,6)");
            m.Property(x => x.UnidadesPorPale).HasColumnName("unidades_por_pale").HasColumnType("numeric(18,6)");
        });
        l.Property(x => x.Conceptos).HasColumnName("conceptos").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(ConversionJson.Lista<CargoDeLinea>(), ConversionJson.ComparadorLista<CargoDeLinea>());
    }

    /// <summary>El texto tal cual, sin que sus «%» y «_» hagan de comodín.</summary>
    public static string Literal(string texto) =>
        texto.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}

internal sealed class ConfiguracionAlbaran : IEntityTypeConfiguration<AlbaranCompra>
{
    public void Configure(EntityTypeBuilder<AlbaranCompra> builder)
    {
        builder.ToTable("albaran_compra");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(a => a.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(a => a.ProveedorId).HasColumnName("proveedor_id");
        builder.Property(a => a.ProveedorTexto).HasColumnName("proveedor_texto").HasMaxLength(PedidoCompra.LongitudMaximaTexto).IsRequired();
        builder.Property(a => a.ProveedorNif).HasColumnName("proveedor_nif").HasMaxLength(20);
        builder.Property(a => a.ProveedorDomicilio).HasColumnName("proveedor_domicilio").HasMaxLength(PedidoCompra.LongitudMaximaDomicilio);
        builder.Property(a => a.Serie).HasColumnName("serie").HasMaxLength(10);
        builder.Property(a => a.Ejercicio).HasColumnName("ejercicio").IsRequired();
        builder.Property(a => a.Numero).HasColumnName("numero").IsRequired();
        builder.Ignore(a => a.NumeroCompleto);
        builder.Property(a => a.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(a => a.Referencia).HasColumnName("referencia").HasMaxLength(AlbaranCompra.LongitudMaximaTexto);
        builder.Property(a => a.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(a => a.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(a => a.MotivoCierre).HasColumnName("motivo_cierre").HasMaxLength(AlbaranCompra.LongitudMaximaMotivo);
        builder.Property(a => a.CerradoEn).HasColumnName("cerrado_en");
        builder.Property(a => a.ContableId).HasColumnName("contable_id").IsRequired();
        builder.Property(a => a.DevolucionId).HasColumnName("devolucion_id");
        builder.Property(a => a.DevolucionNumero).HasColumnName("devolucion_numero").HasMaxLength(30);
        builder.EnSuMoneda();

        builder.Property(a => a.AlmacenId).HasColumnName("almacen_id");
        builder.Property(a => a.AlmacenNombre).HasColumnName("almacen_nombre").HasMaxLength(PedidoCompra.LongitudMaximaTexto);
        builder.Property(a => a.Incoterm).HasColumnName("incoterm").HasMaxLength(3);
        builder.Property(a => a.TransportistaId).HasColumnName("transportista_id");
        builder.Property(a => a.TransportistaNombre).HasColumnName("transportista_nombre").HasMaxLength(PedidoCompra.LongitudMaximaTexto);
        builder.Property(a => a.Portes).HasColumnName("portes").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(a => a.Matricula).HasColumnName("matricula").HasMaxLength(AlbaranCompra.LongitudMaximaTexto);
        builder.Property(a => a.Conductor).HasColumnName("conductor").HasMaxLength(AlbaranCompra.LongitudMaximaTexto);
        builder.Property(a => a.FechaSalida).HasColumnName("fecha_salida");
        builder.Property(a => a.FechaLlegada).HasColumnName("fecha_llegada");
        builder.Property(a => a.Bultos).HasColumnName("bultos");
        builder.Property(a => a.PesoKg).HasColumnName("peso_kg").HasColumnType("numeric(14,3)");
        builder.Property(a => a.Internacional).HasColumnName("transporte_internacional").HasColumnType("jsonb").HasConversion(ConversionJson.Objeto<TransporteInternacional>());
        builder.Property(a => a.CentroCosteId).HasColumnName("centro_coste_id");
        builder.Property(a => a.FormaPagoId).HasColumnName("forma_pago_id");
        builder.Property(a => a.FormaPagoNombre).HasColumnName("forma_pago_nombre").HasMaxLength(PedidoCompra.LongitudMaximaTexto);
        builder.Property(a => a.Observaciones).HasColumnName("observaciones").HasMaxLength(AlbaranCompra.LongitudMaximaObservaciones);
        builder.Property(a => a.NotasInternas).HasColumnName("notas_internas").HasMaxLength(AlbaranCompra.LongitudMaximaObservaciones);

        builder.OwnsMany(a => a.Lineas, l =>
        {
            l.ToTable("linea_albaran");
            l.WithOwner().HasForeignKey("albaran_id");
            l.LineaDeCompra();
            l.Property(x => x.PedidoId).HasColumnName("pedido_id");
            l.Property(x => x.LineaPedidoId).HasColumnName("linea_pedido_id");
            l.Property(x => x.SinValorar).HasColumnName("sin_valorar").IsRequired();
            l.Property(x => x.CantidadFacturada).HasColumnName("cantidad_facturada").HasColumnType("numeric(14,3)").IsRequired();
            l.Property(x => x.CantidadDevuelta).HasColumnName("cantidad_devuelta").HasColumnType("numeric(14,3)").HasDefaultValue(0m).IsRequired();
            l.Property(x => x.CosteRepuesto).HasColumnName("coste_repuesto").HasColumnType("numeric(18,6)");
            l.Property(x => x.PaisOrigen).HasColumnName("pais_origen").HasMaxLength(2);
            l.Property(x => x.Lotes).HasColumnName("lotes").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
                .HasConversion(ConversionJson.Lista<LoteAlbaran>(), ConversionJson.ComparadorLista<LoteAlbaran>());
            l.Property(x => x.Plastico).HasColumnName("plastico").HasColumnType("jsonb")
                .HasConversion(ConversionJson.Objeto<PlasticoRecibido>());
            l.HasIndex(x => x.PedidoId).HasDatabaseName("ix_linea_albaran_pedido");
        });

        builder.OwnsMany(a => a.Conceptos, c =>
        {
            c.ToTable("concepto_albaran_compra");
            c.WithOwner().HasForeignKey("albaran_id");
            c.ConceptoDeCompra();
        });

        // Lo que cada factura de compra (gasto) facturó de cada línea y de cada concepto adicional (para deshacerlo si se anula).
        builder.OwnsMany(a => a.Facturaciones, f =>
        {
            f.ToTable("facturacion_albaran_compra");
            f.WithOwner().HasForeignKey("albaran_id");
            f.HasKey(x => x.Id);
            f.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            f.Property(x => x.Orden).HasColumnName("orden").IsRequired();
            f.Property(x => x.GastoId).HasColumnName("gasto_id").IsRequired();
            f.Property(x => x.LineaId).HasColumnName("linea_id");
            f.Property(x => x.ConceptoId).HasColumnName("concepto_id");
            f.Property(x => x.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
            f.Property(x => x.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)");
            f.Property(x => x.Anticipada).HasColumnName("anticipada").IsRequired();
            f.HasIndex(x => x.GastoId).HasDatabaseName("ix_facturacion_albaran_compra_gasto");
        });
        builder.Property(a => a.AjustesDeCoste).HasColumnName("ajustes_coste").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(ConversionJson.Lista<AjusteDeCoste>(), ConversionJson.ComparadorLista<AjusteDeCoste>());
        builder.Ignore(a => a.PedidoIds);
        builder.Ignore(a => a.GastoIds);
        builder.Ignore(a => a.ConceptosAparte);

        builder.HasIndex(a => new { a.EmpresaId, a.Serie, a.Ejercicio, a.Numero }).IsUnique().AreNullsDistinct(false).HasDatabaseName("ux_albaran_compra_serie_numero");
        builder.HasIndex(a => new { a.EmpresaId, a.Fecha }).HasDatabaseName("ix_albaran_compra_empresa_fecha");
        builder.HasIndex(a => new { a.EmpresaId, a.ProveedorId }).HasDatabaseName("ix_albaran_compra_empresa_proveedor");
        builder.Ignore(a => a.EventosDominio);
    }
}

internal sealed class RepositorioAlbaranes : IRepositorioAlbaranes
{
    private readonly ComprasDbContext _contexto;
    private readonly IRepositorioPedidos _pedidos;

    public RepositorioAlbaranes(ComprasDbContext contexto, IRepositorioPedidos pedidos)
    {
        _contexto = contexto;
        _pedidos = pedidos;
    }

    public void Agregar(AlbaranCompra albaran) => _contexto.Albaranes.Add(albaran);

    public Task<AlbaranCompra?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _contexto.Albaranes.AsSplitQuery().SingleOrDefaultAsync(a => a.Id == id && a.EmpresaId == empresaId, ct);

    public async Task<IReadOnlyList<AlbaranCompra>> DePedidosAsync(Guid empresaId, IReadOnlyCollection<Guid> pedidoIds, CancellationToken ct = default) =>
        await _contexto.Albaranes.Where(a => a.EmpresaId == empresaId && a.Estado != EstadoAlbaranCompra.Anulado && a.Lineas.Any(l => l.PedidoId != null && pedidoIds.Contains(l.PedidoId.Value)))
            .OrderBy(a => a.Fecha).ThenBy(a => a.CreadoEn).ThenBy(a => a.Numero).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<AlbaranCompra>> DeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, IReadOnlyCollection<Guid> conceptoIds, CancellationToken ct = default) =>
        await _contexto.Albaranes.Where(a => a.EmpresaId == empresaId && (a.Lineas.Any(l => lineaIds.Contains(l.Id)) || a.Conceptos.Any(c => conceptoIds.Contains(c.Id)))).OrderBy(a => a.Fecha).ThenBy(a => a.Numero)
            .AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<AlbaranCompra>> ListarPorGastoAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default) =>
        await _contexto.Albaranes.Where(a => a.EmpresaId == empresaId && a.Facturaciones.Any(f => f.GastoId == gastoId)).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<AlbaranCompra>> ParaCosteAsync(Guid empresaId, Guid gastoId, IReadOnlyCollection<Guid> albaranIds, IReadOnlyCollection<Guid> pedidoIds, CancellationToken ct = default)
    {
        var ajuste = JsonSerializer.Serialize(new[] { new { facturaId = gastoId } });
        var ajustados = _contexto.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM compras.albaran_compra WHERE empresa_id = {empresaId} AND ajustes_coste @> {ajuste}::jsonb");
        return await _contexto.Albaranes.Where(a => a.EmpresaId == empresaId && a.Estado != EstadoAlbaranCompra.Anulado
                && (albaranIds.Contains(a.Id) || ajustados.Contains(a.Id) || a.Lineas.Any(l => l.PedidoId != null && pedidoIds.Contains(l.PedidoId.Value))))
            .AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AlbaranDto>> ListarPorPedidoAsync(Guid empresaId, Guid pedidoId, CancellationToken ct = default) =>
        (await _contexto.Albaranes.AsNoTracking().Where(a => a.EmpresaId == empresaId && a.Lineas.Any(l => l.PedidoId == pedidoId))
            .OrderBy(a => a.CreadoEn).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false))
        .Select(a => AlbaranDto.Desde(a) is var dto ? dto with { PedidoId = pedidoId, Lineas = dto.Lineas.Where(l => l.PedidoId == pedidoId).ToList() } : null!).ToList();

    public async Task<IReadOnlyList<AlbaranCompra>> PendientesAsync(Guid empresaId, Guid? proveedorId, CancellationToken ct = default) =>
        await ConAlgoPendiente(_contexto.Albaranes.AsNoTracking().Where(a => a.EmpresaId == empresaId && (proveedorId == null || a.ProveedorId == proveedorId)))
            .OrderBy(a => a.Fecha).ThenBy(a => a.CreadoEn).ThenBy(a => a.Numero).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);

    private static IQueryable<AlbaranCompra> ConAlgoPendiente(IQueryable<AlbaranCompra> albaranes) =>
        albaranes.Where(a => a.Estado == EstadoAlbaranCompra.PendienteValorar || a.Estado == EstadoAlbaranCompra.PendienteFacturar || a.Estado == EstadoAlbaranCompra.FacturadoParcial);

    public async Task<ListaAlbaranesCompra> BuscarAsync(Guid empresaId, FiltroAlbaranesCompra filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var consulta = _contexto.Albaranes.AsNoTracking().Where(a => a.EmpresaId == empresaId
            && (filtro.Desde == null || a.Fecha >= filtro.Desde)
            && (filtro.Hasta == null || a.Fecha <= filtro.Hasta)
            && (filtro.ProveedorId == null || a.ProveedorId == filtro.ProveedorId)
            && (filtro.Estado == null || a.Estado == filtro.Estado)
            && (filtro.AlmacenId == null || a.Lineas.Any(l => (l.AlmacenId ?? a.AlmacenId) == filtro.AlmacenId)));
        if (filtro.PorFacturar)
        {
            consulta = ConAlgoPendiente(consulta);
        }

        var albaranes = await ConTexto(consulta, empresaId, filtro.Texto).OrderByDescending(a => a.Fecha).ThenByDescending(a => a.Ejercicio).ThenByDescending(a => a.Numero)
            .Take(FiltroAlbaranesCompra.Maximo + 1).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        var suyos = albaranes.Take(FiltroAlbaranesCompra.Maximo).ToList();
        var numeros = await _pedidos.NumerosAsync(empresaId, suyos.SelectMany(a => a.PedidoIds).Distinct().ToList(), ct).ConfigureAwait(false);
        return new ListaAlbaranesCompra(suyos.ConvertAll(a => AlbaranCompraResumen.De(a, numeros)), albaranes.Count > FiltroAlbaranesCompra.Maximo);
    }

    /// <summary>Los que llevan el texto en su número, en el del proveedor, en el de su pedido, en un artículo, en un lote, en un contenedor o en el conocimiento de embarque.</summary>
    private IQueryable<AlbaranCompra> ConTexto(IQueryable<AlbaranCompra> albaranes, Guid empresaId, string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return albaranes;
        }

        var patron = $"%{MapeoDeCompras.Literal(texto.Trim())}%";
        var conEseLote = _contexto.Database.SqlQuery<Guid>($"""
            SELECT l.albaran_id AS "Value" FROM compras.linea_albaran l JOIN compras.albaran_compra a ON a.id = l.albaran_id
            WHERE a.empresa_id = {empresaId} AND EXISTS (SELECT 1 FROM jsonb_array_elements(l.lotes) x WHERE x->>'codigo' ILIKE {patron} OR x->>'loteProveedor' ILIKE {patron})
            UNION SELECT a.id FROM compras.albaran_compra a
            WHERE a.empresa_id = {empresaId} AND (a.transporte_internacional->>'contenedor' ILIKE {patron} OR a.transporte_internacional->>'conocimiento' ILIKE {patron})
            """);
        return albaranes.Where(a => EF.Functions.ILike(a.ProveedorTexto, patron, "\\")
            || (a.Referencia != null && EF.Functions.ILike(a.Referencia, patron, "\\"))
            || EF.Functions.ILike(a.Serie == null ? a.Numero.ToString() : a.Serie + a.Ejercicio.ToString() + "/" + a.Numero.ToString().PadLeft(5, '0'), patron, "\\")
            || a.Lineas.Any(l => EF.Functions.ILike(l.Descripcion, patron, "\\") || (l.ReferenciaProveedor != null && EF.Functions.ILike(l.ReferenciaProveedor, patron, "\\")))
            || conEseLote.Contains(a.Id)
            || _contexto.Pedidos.Any(p => a.Lineas.Any(l => l.PedidoId == p.Id)
                && EF.Functions.ILike(p.Serie == null ? p.Numero.ToString() : p.Serie + p.Ejercicio.ToString() + "/" + p.Numero.ToString().PadLeft(5, '0'), patron, "\\")));
    }

    public async Task<IReadOnlyList<AlbaranCompra>> PorDevolverAsync(Guid empresaId, FiltroPorDevolver filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var consulta = _contexto.Albaranes.AsNoTracking().Where(a => a.EmpresaId == empresaId && a.Estado != EstadoAlbaranCompra.Anulado
            && (filtro.ProveedorId == null || a.ProveedorId == filtro.ProveedorId)
            && (filtro.FacturaId == null || a.Facturaciones.Any(f => f.GastoId == filtro.FacturaId)));
        if (filtro.AlbaranIds is { Count: > 0 } ids)
        {
            consulta = consulta.Where(a => ids.Contains(a.Id));
        }

        return await ConTexto(consulta, empresaId, filtro.Texto).OrderByDescending(a => a.Fecha).ThenByDescending(a => a.Ejercicio).ThenByDescending(a => a.Numero)
            .Take(FiltroPorDevolver.Maximo).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<string?> OtroConReferenciaAsync(Guid empresaId, Guid proveedorId, string referencia, Guid salvo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        var suya = MapeoDeCompras.Literal(referencia.Trim());
        var otro = await _contexto.Albaranes.AsNoTracking()
            .Where(a => a.EmpresaId == empresaId && a.ProveedorId == proveedorId && a.Id != salvo && a.Estado != EstadoAlbaranCompra.Anulado && a.Referencia != null && EF.Functions.ILike(a.Referencia, suya, "\\"))
            .OrderByDescending(a => a.Fecha).ThenByDescending(a => a.Numero).Select(a => new { a.Serie, a.Ejercicio, a.Numero }).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return otro is null ? null : PedidoCompra.NumeroDe(otro.Serie, otro.Ejercicio, otro.Numero);
    }

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serie);
        await _contexto.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        var prefijo = serie.PrefijoONulo;
        return NumeracionDocumentos.EnEntero(await _contexto.SiguienteNumeroAsync<AlbaranCompra>("albaran_compra", empresaId, serie, a => a.EmpresaId == empresaId && a.Serie == prefijo, a => a.Ejercicio, a => a.Numero, ct)
            .ConfigureAwait(false));
    }
}
