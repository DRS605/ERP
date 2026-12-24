using AlxorCore.Divisas.Aplicacion;
using AlxorCore.Divisas.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Divisas.Infraestructura;

/// <summary>Contexto de persistencia del módulo Divisas.</summary>
public sealed class DivisasDbContext : DbContextEmpresaBase, IUnidadDeTrabajoDivisas
{
    public DivisasDbContext(DbContextOptions<DivisasDbContext> opciones, IPublicadorEventos publicador, IContextoEmpresa contexto)
        : base(opciones, publicador, contexto)
    {
    }

    public const string Esquema = "divisas";

    public DbSet<TipoCambio> TiposCambio => Set<TipoCambio>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Esquema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(DivisasDbContext).Assembly);
        AplicarFiltroMultiempresa(modelBuilder);
    }
}

internal sealed class ConfiguracionTipoCambio : IEntityTypeConfiguration<TipoCambio>
{
    public void Configure(EntityTypeBuilder<TipoCambio> b)
    {
        b.ToTable("tipo_cambio");
        b.HasKey(t => t.Id);
        b.Property(t => t.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(t => t.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(t => t.Divisa).HasColumnName("divisa").HasMaxLength(3).IsRequired();
        b.Property(t => t.Fecha).HasColumnName("fecha").IsRequired();
        b.Property(t => t.TasaEur).HasColumnName("tasa_eur").HasColumnType("numeric(24,14)").IsRequired();
        b.Property(t => t.Origen).HasColumnName("origen").HasMaxLength(20).HasConversion<string>().HasDefaultValue(OrigenCambio.Manual).HasSentinel((OrigenCambio)0).IsRequired();
        b.Ignore(t => t.PorEuro);
        b.Property(t => t.CreadoEn).HasColumnName("creado_en").IsRequired();
        b.Property(t => t.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        b.HasIndex(t => new { t.EmpresaId, t.Divisa, t.Fecha }).IsUnique().HasDatabaseName("ux_tipo_cambio_empresa_divisa_fecha");
        b.Ignore(t => t.EventosDominio);
    }
}

internal sealed class RepositorioTiposCambio : IRepositorioTiposCambio, IConsultaTiposCambio
{
    private readonly DivisasDbContext _ctx;

    public RepositorioTiposCambio(DivisasDbContext ctx) => _ctx = ctx;

    public Task<TipoCambio?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default) =>
        _ctx.TiposCambio.SingleOrDefaultAsync(t => t.Id == id, ct);

    public Task<TipoCambio?> ObtenerPorDivisaFechaAsync(Guid empresaId, string divisa, DateOnly fecha, CancellationToken ct = default) =>
        _ctx.TiposCambio.SingleOrDefaultAsync(t => t.EmpresaId == empresaId && t.Divisa == divisa && t.Fecha == fecha, ct);

    public void Agregar(TipoCambio tipoCambio) => _ctx.TiposCambio.Add(tipoCambio);

    public void Eliminar(TipoCambio tipoCambio) => _ctx.TiposCambio.Remove(tipoCambio);

    public async Task<IReadOnlyList<TipoCambio>> DeFechasAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default) =>
        await _ctx.TiposCambio.Where(t => t.EmpresaId == empresaId && t.Fecha >= desde && t.Fecha <= hasta).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<TipoCambio>> ListarAsync(Guid empresaId, string? divisa = null, int? limite = null, CancellationToken ct = default)
    {
        var suyos = _ctx.TiposCambio.AsNoTracking().Where(t => t.EmpresaId == empresaId && (divisa == null || t.Divisa == divisa)).OrderByDescending(t => t.Fecha).ThenBy(t => t.Divisa);
        return await (limite is > 0 and var n ? suyos.Take(n) : suyos).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<string, (TipoCambio Ultimo, int Cambios)>> UltimosAsync(Guid empresaId, CancellationToken ct = default)
    {
        var porDivisa = await _ctx.TiposCambio.Where(t => t.EmpresaId == empresaId).GroupBy(t => t.Divisa)
            .Select(g => new { Divisa = g.Key, Fecha = g.Max(t => t.Fecha), Cambios = g.Count() }).ToListAsync(ct).ConfigureAwait(false);
        var fechas = porDivisa.Select(d => d.Fecha).Distinct().ToList();
        var candidatos = (await _ctx.TiposCambio.AsNoTracking().Where(t => t.EmpresaId == empresaId && fechas.Contains(t.Fecha)).ToListAsync(ct).ConfigureAwait(false)).ToDictionary(t => (t.Divisa, t.Fecha));
        return porDivisa.ToDictionary(d => d.Divisa, d => (candidatos[(d.Divisa, d.Fecha)], d.Cambios), StringComparer.Ordinal);
    }

    public async Task<CambioVigente?> VigenteAsync(Guid empresaId, string divisa, DateOnly fecha, CancellationToken ct = default)
    {
        var codigo = divisa.Trim().ToUpperInvariant();
        return await _ctx.TiposCambio
            .Where(t => t.EmpresaId == empresaId && t.Divisa == codigo && t.Fecha <= fecha)
            .OrderByDescending(t => t.Fecha)
            .Select(t => new CambioVigente(t.TasaEur, t.Fecha))
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
    }
}

/// <summary>Factoría en tiempo de diseño para migraciones.</summary>
public sealed class DivisasDbContextFactory : IDesignTimeDbContextFactory<DivisasDbContext>
{
    public DivisasDbContext CreateDbContext(string[] args)
    {
        var conexion = Environment.GetEnvironmentVariable("ALXOR_MIGRACIONES_CONEXION")
            ?? "Host=localhost;Port=5432;Database=alxor;Username=postgres;Password=postgres";
        var opciones = new DbContextOptionsBuilder<DivisasDbContext>().UseNpgsql(conexion).Options;
        return new DivisasDbContext(opciones, new PublicadorInactivo(), new ContextoVacio());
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
