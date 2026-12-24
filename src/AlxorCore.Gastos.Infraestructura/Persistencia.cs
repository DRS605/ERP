using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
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
        builder.Property(g => g.FormaPagoId).HasColumnName("forma_pago_id");
        builder.Property(g => g.FechaVencimiento).HasColumnName("fecha_vencimiento").IsRequired();
        builder.Property(g => g.BaseImponible).HasColumnName("base_imponible").HasColumnType("numeric(14,2)").IsRequired();
        builder.Property(g => g.CodigoIva).HasColumnName("codigo_iva").HasMaxLength(AlxorCore.Nucleo.Comun.Impuesto.LongitudMaximaCodigo).IsRequired();
        builder.Property(g => g.PorcentajeIva).HasColumnName("porcentaje_iva").HasColumnType("numeric(5,2)").IsRequired();
        builder.Property(g => g.CuotaIva).HasColumnName("cuota_iva").HasColumnType("numeric(14,2)").IsRequired();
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
        builder.Ignore(g => g.EventosDominio);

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
            venc.HasIndex("gasto_id").HasDatabaseName("ix_vencimiento_gasto_gasto");
        });
        builder.Navigation(g => g.Vencimientos).HasField("_vencimientos").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class RepositorioGastos : IRepositorioGastos, IConsultaGastos, IConsultaFechasGasto
{
    private readonly GastosDbContext _contexto;

    public RepositorioGastos(GastosDbContext contexto) => _contexto = contexto;

    public Task<Gasto?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _contexto.Gastos.SingleOrDefaultAsync(g => g.Id == id, ct);

    public void Agregar(Gasto gasto) => _contexto.Gastos.Add(gasto);

    public void Eliminar(Gasto gasto) => _contexto.Gastos.Remove(gasto);

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, DocumentoExpedido documento, NumeracionSerie serie, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(serie);
        return NumeracionDocumentos.EnEntero(await _contexto.SiguienteNumeroAsync<Gasto>($"gasto_{documento}", empresaId, serie,
            g => g.EmpresaId == empresaId && g.DocumentoExpedido == documento && g.ExpedidoSerie == serie.Prefijo, g => g.ExpedidoEjercicio ?? 0, g => g.ExpedidoNumero ?? 0, ct).ConfigureAwait(false));
    }

    public async Task<GastoDto?> ObtenerAsync(Guid gastoId, CancellationToken ct = default)
    {
        var gasto = await _contexto.Gastos.SingleOrDefaultAsync(g => g.Id == gastoId, ct).ConfigureAwait(false);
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
                SELECT centro_coste_id, base_imponible, reparto_centros FROM gastos.gasto
                WHERE empresa_id = {empresaId} AND estado = {registrado}
                  AND ({desde}::date IS NULL OR fecha >= {desde}) AND ({hasta}::date IS NULL OR fecha <= {hasta})
            )
            SELECT x.centro AS "CentroCosteId", SUM(x.importe) AS "Base" FROM (
                SELECT centro_coste_id AS centro, base_imponible AS importe FROM g WHERE reparto_centros = '[]'::jsonb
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
                (g.ProveedorNif != null && EF.Functions.ILike(g.ProveedorNif, patron)));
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
