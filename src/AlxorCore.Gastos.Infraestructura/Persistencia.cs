using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Gastos.Infraestructura;

/// <summary>Contexto de persistencia del módulo Gastos.</summary>
public sealed class GastosDbContext : DbContextEmpresaBase, IUnidadDeTrabajoGastos
{
    public GastosDbContext(DbContextOptions<GastosDbContext> opciones, IPublicadorEventos publicador, IContextoEmpresa contexto)
        : base(opciones, publicador, contexto)
    {
    }

    public const string Esquema = "gastos";

    public DbSet<Gasto> Gastos => Set<Gasto>();

    public DbSet<AdjuntoGasto> Adjuntos => Set<AdjuntoGasto>();

    public DbSet<MensajeSalida> MensajesSalida => Set<MensajeSalida>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Esquema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(GastosDbContext).Assembly);
        AplicarFiltroMultiempresa(modelBuilder);
    }
}

internal sealed class ConfiguracionGasto : IEntityTypeConfiguration<Gasto>
{
    public void Configure(EntityTypeBuilder<Gasto> builder)
    {
        builder.ToTable("gasto");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).HasColumnName("id");
        builder.Property(g => g.EmpresaId).HasColumnName("empresa_id").IsRequired();
        builder.Property(g => g.ProveedorId).HasColumnName("proveedor_id");
        builder.Property(g => g.ProveedorTexto).HasColumnName("proveedor_texto").HasMaxLength(200);
        builder.Property(g => g.ActividadNegocioId).HasColumnName("actividad_negocio_id");
        builder.Property(g => g.CentroCosteId).HasColumnName("centro_coste_id");
        builder.Property(g => g.RepartoCentros).HasColumnName("reparto_centros").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(AlxorCore.Persistencia.ConversionJson.Lista<AlxorCore.Nucleo.Aplicacion.ImporteCentro>(),
                AlxorCore.Persistencia.ConversionJson.ComparadorLista<AlxorCore.Nucleo.Aplicacion.ImporteCentro>());
        builder.Property(g => g.RepartoContable).HasColumnName("reparto_contable").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(AlxorCore.Persistencia.ConversionJson.Lista<AlxorCore.Nucleo.Aplicacion.LineaContabilizable>(),
                AlxorCore.Persistencia.ConversionJson.ComparadorLista<AlxorCore.Nucleo.Aplicacion.LineaContabilizable>());
        builder.Property(g => g.Concepto).HasColumnName("concepto").HasMaxLength(Gasto.LongitudMaximaConcepto).IsRequired();
        builder.Property(g => g.Fecha).HasColumnName("fecha").IsRequired();
        builder.Property(g => g.FechaFactura).HasColumnName("fecha_factura").IsRequired();
        builder.Property(g => g.FechaOperacion).HasColumnName("fecha_operacion");
        builder.Property(g => g.Serie).HasColumnName("serie").HasMaxLength(10).IsRequired();
        builder.Property(g => g.Ejercicio).HasColumnName("ejercicio").IsRequired();
        builder.Property(g => g.Numero).HasColumnName("numero").IsRequired();
        builder.Ignore(g => g.NumeroCompleto);
        builder.EnSuMoneda();
        builder.Property(g => g.ContableId).HasColumnName("contable_id").IsRequired();
        builder.Property(g => g.NotasInternas).HasColumnName("notas_internas").HasMaxLength(Gasto.LongitudMaximaNotas);
        builder.Property(g => g.RegistradoPor).HasColumnName("registrado_por").HasMaxLength(200);
        builder.Property(g => g.MotivoAnulacion).HasColumnName("motivo_anulacion").HasMaxLength(Gasto.LongitudMaximaMotivo);
        builder.Property(g => g.AnuladoPor).HasColumnName("anulado_por").HasMaxLength(Autor.LongitudMaximaNombre);
        builder.Property(g => g.AnuladoEn).HasColumnName("anulado_en");
        builder.Property(g => g.Desglose).HasColumnName("desglose").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(ConversionJson.Lista<DesgloseGasto>(), ConversionJson.ComparadorLista<DesgloseGasto>());
        builder.Property(g => g.Dua).HasColumnName("dua").HasColumnType("jsonb").HasConversion(ConversionJson.Objeto<DatosDua>());
        builder.Property(g => g.Importacion).HasColumnName("importacion").IsRequired().HasDefaultValue(false);
        builder.Property(g => g.Rectificacion).HasColumnName("rectificacion").HasColumnType("jsonb").HasConversion(ConversionJson.Objeto<RectificacionCompra>());
        builder.Ignore(g => g.TotalDocumento);
        builder.Ignore(g => g.TotalDocumentoDivisa);
        builder.Property(g => g.FormaPagoId).HasColumnName("forma_pago_id");
        builder.Property(g => g.FechaVencimiento).HasColumnName("fecha_vencimiento").IsRequired();
        builder.Property(g => g.BaseImponible).HasColumnName("base_imponible").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(g => g.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(AlxorCore.Nucleo.Comun.Impuesto.LongitudMaximaCodigo).IsRequired();
        builder.Property(g => g.PorcentajeIva).HasColumnName("porcentaje_iva").HasColumnType("numeric(5,2)").IsRequired();
        builder.Property(g => g.CuotaIva).HasColumnName("cuota_iva").HasColumnType("numeric(14,2)").IsRequired();
        foreach (var (propiedad, columna) in new[]
                 {
                     (nameof(Gasto.CuotaAutoliquidada), "cuota_autoliquidada"), (nameof(Gasto.CuotaRecargo), "cuota_recargo"), (nameof(Gasto.NoDeducible), "no_deducible"), (nameof(Gasto.Suplidos), "suplidos"),
                 })
        {
            builder.Property<decimal>(propiedad).HasColumnName(columna).HasColumnType("numeric(14,2)").IsRequired().HasDefaultValue(0m);
        }

        builder.Property(g => g.Igic).HasColumnName("igic").IsRequired().HasDefaultValue(false);
        builder.Property(g => g.TotalDivisa).HasColumnName("total_divisa").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(g => g.PorcentajeIrpf).HasColumnName("porcentaje_irpf").HasColumnType("numeric(5,2)").IsRequired();
        builder.Property(g => g.RetencionIrpf).HasColumnName("retencion_irpf").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(g => g.NumeroFacturaProveedor).HasColumnName("numero_factura_proveedor").HasMaxLength(Gasto.LongitudMaximaNumeroFactura);
        builder.Property(g => g.ProveedorNif).HasColumnName("proveedor_nif").HasMaxLength(Gasto.LongitudMaximaNif);
        builder.Property(g => g.ClaveRetencion).HasColumnName("clave_retencion").HasMaxLength(3);
        builder.Property(g => g.DocumentoExpedido).HasColumnName("documento_expedido").HasMaxLength(30).HasConversion<string>();
        builder.Property(g => g.ExpedidoSerie).HasColumnName("expedido_serie").HasMaxLength(10);
        builder.Property(g => g.ExpedidoEjercicio).HasColumnName("expedido_ejercicio");
        builder.Property(g => g.ExpedidoNumero).HasColumnName("expedido_numero");
        builder.Property(g => g.LugarOperacion).HasColumnName("lugar_operacion").HasMaxLength(Gasto.LongitudMaximaLugar);
        builder.Property(g => g.FirmadoEn).HasColumnName("firmado_en");
        builder.Property(g => g.Total).HasColumnName("total").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(g => g.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        builder.Property(g => g.CreadoEn).HasColumnName("creado_en").IsRequired();
        builder.Property(g => g.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        builder.HasIndex(g => new { g.EmpresaId, g.Fecha }).HasDatabaseName("ix_gasto_empresa_fecha");
        builder.HasIndex(g => new { g.EmpresaId, g.DocumentoExpedido, g.ExpedidoSerie, g.ExpedidoEjercicio, g.ExpedidoNumero }).IsUnique()
            .HasFilter("documento_expedido IS NOT NULL").HasDatabaseName("ux_gasto_documento_expedido");
        builder.HasIndex(g => new { g.EmpresaId, g.Serie, g.Ejercicio, g.Numero }).IsUnique().HasDatabaseName("ux_gasto_registro");
        builder.HasIndex(g => new { g.EmpresaId, g.NumeroFacturaProveedor }).HasDatabaseName("ix_gasto_numero_factura");
        builder.Ignore(g => g.EventosDominio);

        // Las líneas solo se leen con la factura entera: los listados y los informes tienen bastante con el desglose.
        builder.HasMany(g => g.Lineas).WithOne().HasForeignKey("gasto_id").IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(g => g.Lineas).HasField("_lineas").UsePropertyAccessMode(PropertyAccessMode.Field);

        // Vencimientos (plazos de pago): tabla propia, se cargan y guardan con el gasto.
        builder.OwnsMany(g => g.Vencimientos, venc =>
        {
            venc.ToTable("vencimiento_gasto");
            venc.WithOwner().HasForeignKey("gasto_id");
            venc.HasKey(v => v.Id);
            venc.Property(v => v.Id).HasColumnName("id").ValueGeneratedNever();
            venc.Property(v => v.EmpresaId).HasColumnName("empresa_id").IsRequired();
            venc.Property(v => v.Numero).HasColumnName("numero").IsRequired();
            venc.Property(v => v.Fecha).HasColumnName("fecha").IsRequired();
            venc.Property(v => v.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();
            venc.Property(v => v.ImporteDivisa).HasColumnName("importe_divisa").HasColumnType("numeric(14,2)");
            venc.HasIndex("gasto_id").HasDatabaseName("ix_vencimiento_gasto_gasto");
        });
        builder.Navigation(g => g.Vencimientos).HasField("_vencimientos").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ConfiguracionLineaGasto : IEntityTypeConfiguration<LineaGasto>
{
    public void Configure(EntityTypeBuilder<LineaGasto> linea)
    {
        linea.ToTable("linea_gasto");
        linea.HasKey(l => l.Id);
        linea.Property(l => l.Id).HasColumnName("id").ValueGeneratedNever();
        linea.Property<Guid>("gasto_id");
        linea.Property(l => l.Orden).HasColumnName("orden").IsRequired();
        linea.Property(l => l.ProductoId).HasColumnName("producto_id");
        linea.Property(l => l.Descripcion).HasColumnName("descripcion").HasMaxLength(LineaGasto.LongitudMaximaDescripcion).IsRequired();
        linea.Property(l => l.ReferenciaProveedor).HasColumnName("referencia_proveedor").HasMaxLength(LineaGasto.LongitudMaximaReferencia);
        linea.Property(l => l.Cantidad).HasColumnName("cantidad").HasColumnType("numeric(14,3)").IsRequired();
        linea.Property(l => l.Unidad).HasColumnName("unidad").HasMaxLength(LineaGasto.LongitudMaximaUnidad);
        linea.Property(l => l.PrecioUnitario).HasColumnName("precio_unitario").HasColumnType("numeric(16,6)").IsRequired();
        linea.Property(l => l.Descuento).HasColumnName("descuento").HasColumnType("numeric(5,2)").IsRequired();
        linea.Property(l => l.Descuento2).HasColumnName("descuento2").HasColumnType("numeric(5,2)").IsRequired();
        linea.Property(l => l.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();
        linea.Property(l => l.Base).HasColumnName("base").HasColumnType("numeric(14,2)").IsRequired();
        linea.Property(l => l.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(AlxorCore.Nucleo.Comun.Impuesto.LongitudMaximaCodigo).IsRequired();
        linea.Property(l => l.PorcentajeIva).HasColumnName("porcentaje_iva").HasColumnType("numeric(5,2)").IsRequired();
        linea.Property(l => l.PorcentajeRecargo).HasColumnName("porcentaje_recargo").HasColumnType("numeric(5,2)").IsRequired();
        linea.Property(l => l.Operacion).HasColumnName("operacion").HasMaxLength(30).HasConversion<string>().IsRequired();
        linea.Property(l => l.PorcentajeDeducible).HasColumnName("porcentaje_deducible").HasColumnType("numeric(5,2)").IsRequired();
        linea.Property(l => l.NoDeducible).HasColumnName("no_deducible").HasColumnType("numeric(14,2)").IsRequired();
        linea.Property(l => l.Cuenta).HasColumnName("cuenta").HasMaxLength(LineaGasto.LongitudMaximaCuenta);
        linea.Property(l => l.CentroCosteId).HasColumnName("centro_coste_id");
        linea.Property(l => l.Suplido).HasColumnName("suplido").IsRequired();
        linea.Property(l => l.Servicio).HasColumnName("servicio").HasDefaultValue(false).IsRequired();
        linea.Property(l => l.AlbaranId).HasColumnName("albaran_id");
        linea.Property(l => l.LineaAlbaranId).HasColumnName("linea_albaran_id");
        linea.Property(l => l.PedidoId).HasColumnName("pedido_id");
        linea.Property(l => l.LineaPedidoId).HasColumnName("linea_pedido_id");
        linea.Property(l => l.ConceptoId).HasColumnName("concepto_id");
        linea.Property(l => l.OrigenDocumento).HasColumnName("origen_documento").HasMaxLength(LineaGasto.LongitudMaximaDocumento);
        linea.Property(l => l.BaseReconocida).HasColumnName("base_reconocida").HasColumnType("numeric(14,2)").IsRequired();
        linea.Property(l => l.Liquida).HasColumnName("liquida").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(ConversionJson.Lista<ConceptoLiquidado>(), ConversionJson.ComparadorLista<ConceptoLiquidado>());
        linea.Property(l => l.Imputa).HasColumnName("imputa_coste").HasColumnType("jsonb").HasConversion(ConversionJson.Objeto<ImputacionCoste>());
        linea.Property(l => l.RectificaFacturaId).HasColumnName("rectifica_factura_id");
        linea.Property(l => l.RectificaLineaId).HasColumnName("rectifica_linea_id");
        linea.Ignore(l => l.Rectifica);
        linea.Ignore(l => l.Origen);
        linea.Ignore(l => l.Coste);
        linea.HasIndex("gasto_id").HasDatabaseName("ix_linea_gasto_gasto");
        linea.HasIndex(l => l.ProductoId).HasDatabaseName("ix_linea_gasto_producto");
        linea.HasIndex(l => l.AlbaranId).HasDatabaseName("ix_linea_gasto_albaran");
        linea.HasIndex(l => l.PedidoId).HasDatabaseName("ix_linea_gasto_pedido");
        linea.HasIndex(l => l.RectificaFacturaId).HasDatabaseName("ix_linea_gasto_rectificada").HasFilter("rectifica_factura_id IS NOT NULL");
    }
}

internal sealed class RepositorioGastos : IRepositorioGastos, IConsultaGastos, IConsultaFechasGasto
{
    private readonly GastosDbContext _contexto;

    public RepositorioGastos(GastosDbContext contexto) => _contexto = contexto;

    public Task<Gasto?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Gastos.Include(g => g.Lineas).AsSplitQuery().SingleOrDefaultAsync(g => g.Id == id, ct);

    public void Agregar(Gasto gasto) => _contexto.Gastos.Add(gasto);

    public void Eliminar(Gasto gasto) => _contexto.Gastos.Remove(gasto);

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, DocumentoExpedido documento, NumeracionSerie serie, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serie);
        return NumeracionDocumentos.EnEntero(await _contexto.SiguienteNumeroAsync<Gasto>($"gasto_{documento}", empresaId, serie,
            g => g.EmpresaId == empresaId && g.DocumentoExpedido == documento && g.ExpedidoSerie == serie.Prefijo, g => g.ExpedidoEjercicio ?? 0, g => g.ExpedidoNumero ?? 0, ct).ConfigureAwait(false));
    }

    public async Task<int> SiguienteRegistroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serie);
        return NumeracionDocumentos.EnEntero(await _contexto.SiguienteNumeroAsync<Gasto>("factura_compra", empresaId, serie,
            g => g.EmpresaId == empresaId && g.Serie == serie.Prefijo, g => g.Ejercicio, g => g.Numero, ct).ConfigureAwait(false));
    }

    public Task<bool> HayPosterioresAsync(Gasto gasto, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(gasto);
        return _contexto.Gastos.AnyAsync(g => g.EmpresaId == gasto.EmpresaId && g.Serie == gasto.Serie && g.Ejercicio == gasto.Ejercicio && g.Numero > gasto.Numero, ct);
    }

    public async Task<FacturaRepetida?> RepetidaAsync(Guid empresaId, Guid? proveedorId, string? nif, string numero, int anio, Guid? excepto, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(numero);
        var suNumero = Literal(numero);
        // El NIF español puede estar escrito con el prefijo del país o sin él.
        var suNif = Nif.Compactar(nif);
        string[] suyos = suNif.Length == 0 ? [] : suNif.Length == 11 && suNif.StartsWith("ES", StringComparison.Ordinal) ? [suNif, suNif[2..]] : [suNif, "ES" + suNif];
        var otra = await _contexto.Gastos.AsNoTracking()
            .Where(g => g.EmpresaId == empresaId && g.Id != excepto && g.Estado != EstadoGasto.Anulado && g.DocumentoExpedido == null && g.FechaFactura.Year == anio
                && g.NumeroFacturaProveedor != null && EF.Functions.ILike(g.NumeroFacturaProveedor.Replace(" ", ""), suNumero, "\\")
                && ((proveedorId != null && g.ProveedorId == proveedorId) || (g.ProveedorNif != null && suyos.Contains(g.ProveedorNif))))
            .OrderBy(g => g.CreadoEn).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return otra is null ? null : new FacturaRepetida(otra.Id, otra.NumeroCompleto, otra.Fecha, otra.Total);
    }

    private sealed record FilaRectificativa(Guid Id, Guid RectificadaId, decimal Total);

    public async Task<IReadOnlyList<RectificativaDeFactura>> RectificativasDeAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(facturaIds);
        var ids = facturaIds.ToArray();
        var filas = await _contexto.Database.SqlQuery<FilaRectificativa>($"""
            SELECT g.id AS "Id", (f ->> 'facturaId')::uuid AS "RectificadaId", COALESCE((f ->> 'cambiaTotal')::numeric, 0) AS "Total"
            FROM gastos.gasto g CROSS JOIN LATERAL jsonb_array_elements(g.rectificacion -> 'facturas') f
            WHERE g.empresa_id = {empresaId} AND g.rectificacion IS NOT NULL AND (f ->> 'facturaId')::uuid = ANY({ids})
            """).ToListAsync(ct).ConfigureAwait(false);
        var suyas = filas.Select(f => f.Id).Distinct().ToList();
        var gastos = suyas.Count == 0 ? [] : await _contexto.Gastos.AsNoTracking().Where(g => suyas.Contains(g.Id)).ToDictionaryAsync(g => g.Id, ct).ConfigureAwait(false);
        return filas.Select(f => (Fila: f, Gasto: gastos[f.Id])).OrderBy(x => x.Gasto.Fecha).ThenBy(x => x.Gasto.CreadoEn)
            .Select(x => new RectificativaDeFactura(x.Gasto.Id, x.Gasto.NumeroCompleto, x.Gasto.NumeroFacturaProveedor, x.Gasto.FechaFactura, x.Gasto.Rectificacion!.Metodo, x.Gasto.Rectificacion.Causa, x.Gasto.Rectificacion.Clave,
                x.Gasto.Estado.ToString(), x.Fila.RectificadaId, x.Fila.Total)).ToList();
    }

    public async Task<Gasto?> DuaConNumeroAsync(Guid empresaId, string numero, DateOnly? admitida, Guid? excepto, CancellationToken ct = default) =>
        (await _contexto.Gastos.AsNoTracking()
            .Where(g => g.EmpresaId == empresaId && g.Id != excepto && g.Estado != EstadoGasto.Anulado && g.Dua != null && g.NumeroFacturaProveedor == numero && (admitida == null || g.FechaFactura == admitida))
            .ToListAsync(ct).ConfigureAwait(false))
        .OrderBy(g => g.Dua!.Clase == ClaseDua.Rectificacion).ThenBy(g => g.CreadoEn).FirstOrDefault();

    public async Task<IReadOnlyList<FacturaQueLiquida>> LiquidanAsync(Guid empresaId, Guid documentoId, CancellationToken ct = default) =>
        (await new ConsultaConceptosLiquidados(_contexto).ListarAsync(empresaId, null, [documentoId], ct).ConfigureAwait(false)).Select(l => l.Factura).Distinct().OrderBy(f => f.Numero, StringComparer.Ordinal).ToList();

    // Sin espacios, y con lo que en una búsqueda haría de comodín tomado como lo que es.
    private static string Literal(string texto) => texto.Replace(" ", string.Empty, StringComparison.Ordinal).Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

    public async Task<GastoDto?> ObtenerAsync(Guid gastoId, CancellationToken ct = default)
    {
        var gasto = await _contexto.Gastos.Include(g => g.Lineas).AsSplitQuery().SingleOrDefaultAsync(g => g.Id == gastoId, ct).ConfigureAwait(false);
        return gasto is null ? null : GastoDto.Desde(gasto);
    }

    public async Task<IReadOnlyList<GastoDto>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var gastos = await _contexto.Gastos
            .Where(g => g.EmpresaId == empresaId)
            .OrderByDescending(g => g.Fecha)
            .ToListAsync(ct).ConfigureAwait(false);
        return gastos.Select(GastoDto.Desde).ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, DateOnly>> FechasAsync(Guid empresaId, IReadOnlyCollection<Guid> gastoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(gastoIds);
        var ids = gastoIds.ToList();
        return ids.Count == 0 ? new Dictionary<Guid, DateOnly>()
            : await _contexto.Gastos.AsNoTracking().Where(g => g.EmpresaId == empresaId && ids.Contains(g.Id) && g.Estado != EstadoGasto.Anulado)
                .Select(g => new { g.Id, g.Fecha }).ToDictionaryAsync(g => g.Id, g => g.Fecha, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TotalCentroGasto>> TotalesPorCentroAsync(Guid empresaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default)
    {
        // Mismo criterio que EstadosGasto.Computa: solo los registrados. Un gasto va entero a su centro o, si está repartido
        // por artículos, cada parte al suyo.
        var registrado = nameof(EstadoGasto.Registrado);
        return await _contexto.Database.SqlQuery<TotalCentroGasto>($"""
            WITH g AS (
                SELECT centro_coste_id, base_imponible + no_deducible AS coste, reparto_centros FROM gastos.gasto
                WHERE empresa_id = {empresaId} AND estado = {registrado}
                  AND ({desde}::date IS NULL OR fecha >= {desde}) AND ({hasta}::date IS NULL OR fecha <= {hasta})
            )
            SELECT x.centro AS "CentroCosteId", SUM(x.importe) AS "Base" FROM (
                SELECT centro_coste_id AS centro, coste AS importe FROM g WHERE reparto_centros = '[]'::jsonb
                UNION ALL
                SELECT (p ->> 'centroCosteId')::uuid, (p ->> 'base')::numeric FROM g CROSS JOIN LATERAL jsonb_array_elements(g.reparto_centros) p
            ) x GROUP BY x.centro
            """).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<PaginaResultado<GastoDto>> BuscarAsync(Guid empresaId, FiltroGastos filtro, Paginacion paginacion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(paginacion);

        var consulta = _contexto.Gastos.Where(g => g.EmpresaId == empresaId);

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{filtro.Texto.Trim()}%";
            consulta = consulta.Where(g =>
                EF.Functions.ILike(g.Concepto, patron) ||
                (g.ProveedorTexto != null && EF.Functions.ILike(g.ProveedorTexto, patron)) ||
                (g.NumeroFacturaProveedor != null && EF.Functions.ILike(g.NumeroFacturaProveedor, patron)) ||
                (g.ProveedorNif != null && EF.Functions.ILike(g.ProveedorNif, patron)) ||
                EF.Functions.ILike(g.Serie + g.Ejercicio.ToString() + "/" + g.Numero.ToString().PadLeft(5, '0'), patron));
        }

        if (!string.IsNullOrWhiteSpace(filtro.Estado) && Enum.TryParse<EstadoGasto>(filtro.Estado, ignoreCase: true, out var estado))
        {
            consulta = consulta.Where(g => g.Estado == estado);
        }

        if (filtro.Desde is DateOnly desde)
        {
            consulta = consulta.Where(g => g.Fecha >= desde);
        }

        if (filtro.Hasta is DateOnly hasta)
        {
            consulta = consulta.Where(g => g.Fecha <= hasta);
        }

        if (filtro.ImporteMin is decimal min)
        {
            consulta = consulta.Where(g => g.Total >= min);
        }

        if (filtro.ImporteMax is decimal max)
        {
            consulta = consulta.Where(g => g.Total <= max);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Documento))
        {
            if (Enum.TryParse<DocumentoExpedido>(filtro.Documento, ignoreCase: true, out var documento))
            {
                consulta = consulta.Where(g => g.DocumentoExpedido == documento);
            }
            else if (string.Equals(filtro.Documento, "Expedido", StringComparison.OrdinalIgnoreCase))
            {
                consulta = consulta.Where(g => g.DocumentoExpedido != null);
            }
        }

        if (filtro.SinFirmar == true)
        {
            consulta = consulta.Where(g => g.DocumentoExpedido != null && g.FirmadoEn == null && g.Estado != EstadoGasto.Anulado);
        }

        if (filtro.ProveedorId is Guid proveedorId)
        {
            consulta = consulta.Where(g => g.ProveedorId == proveedorId);
        }

        var total = await consulta.CountAsync(ct).ConfigureAwait(false);
        var gastos = await consulta
            .OrderByDescending(g => g.Fecha)
            .Skip(paginacion.Saltar).Take(paginacion.TamanoPagina)
            .ToListAsync(ct).ConfigureAwait(false);
        return PaginaResultado<GastoDto>.Crear(gastos.Select(GastoDto.Desde).ToList(), total, paginacion);
    }
}

/// <summary>Factoría en tiempo de diseño para migraciones.</summary>
public sealed class GastosDbContextFactory : IDesignTimeDbContextFactory<GastosDbContext>
{
    public GastosDbContext CreateDbContext(string[] args)
    {
        var conexion = Environment.GetEnvironmentVariable("ALXOR_MIGRACIONES_CONEXION")
            ?? "Host=localhost;Port=5432;Database=alxor;Username=postgres;Password=postgres";
        var opciones = new DbContextOptionsBuilder<GastosDbContext>().UseNpgsql(conexion).Options;
        return new GastosDbContext(opciones, new PublicadorInactivo(), new ContextoVacio());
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
