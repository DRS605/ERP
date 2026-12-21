using AlxorCore.Analitica.Aplicacion;
using AlxorCore.Analitica.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Analitica.Infraestructura;

/// <summary>Contexto de persistencia del módulo Analítica (centros de coste).</summary>
public sealed class AnaliticaDbContext : DbContextEmpresaBase, IUnidadDeTrabajoAnalitica
{
    public AnaliticaDbContext(DbContextOptions<AnaliticaDbContext> opciones, IPublicadorEventos publicador, IContextoEmpresa contexto)
        : base(opciones, publicador, contexto)
    {
    }

    public const string Esquema = "analitica";

    public DbSet<CentroCoste> CentrosCoste => Set<CentroCoste>();

    public DbSet<ObjetivoVenta> ObjetivosVenta => Set<ObjetivoVenta>();
    public DbSet<PresupuestoCentro> PresupuestosCentro => Set<PresupuestoCentro>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Esquema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AnaliticaDbContext).Assembly);
        AplicarFiltroMultiempresa(modelBuilder);
    }
}

internal sealed class ConfiguracionCentroCoste : IEntityTypeConfiguration<CentroCoste>
{
    public void Configure(EntityTypeBuilder<CentroCoste> b)
    {
        b.ToTable("centro_coste");
        b.HasKey(c => c.Id);
        b.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(c => c.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(c => c.Codigo).HasColumnName("codigo").HasMaxLength(CentroCoste.LongitudMaximaCodigo).IsRequired();
        b.Property(c => c.Nombre).HasColumnName("nombre").HasMaxLength(CentroCoste.LongitudMaximaNombre).IsRequired();
        b.Property(c => c.Activo).HasColumnName("activo").IsRequired();
        b.Property(c => c.CreadoEn).HasColumnName("creado_en").IsRequired();
        b.Property(c => c.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();
        b.HasIndex(c => new { c.EmpresaId, c.Codigo }).IsUnique().HasDatabaseName("ux_centro_coste_empresa_codigo");
        b.Ignore(c => c.EventosDominio);
    }
}

internal sealed class ConfiguracionObjetivoVenta : IEntityTypeConfiguration<ObjetivoVenta>
{
    public void Configure(EntityTypeBuilder<ObjetivoVenta> b)
    {
        b.ToTable("objetivo_venta");
        b.HasKey(o => o.Id);
        b.Property(o => o.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(o => o.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(o => o.Ejercicio).HasColumnName("ejercicio").IsRequired();
        b.Property(o => o.Mes).HasColumnName("mes").IsRequired();
        b.Property(o => o.ComercialId).HasColumnName("comercial_id");
        b.Property(o => o.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();

        // Un objetivo por (empresa, ejercicio, mes, comercial). Como PostgreSQL trata los NULL como
        // distintos, se usan dos índices únicos FILTRADOS: uno para el objetivo global (comercial nulo)
        // y otro para los objetivos por comercial.
        b.HasIndex(o => new { o.EmpresaId, o.Ejercicio, o.Mes })
            .IsUnique().HasFilter("comercial_id IS NULL").HasDatabaseName("ux_objetivo_venta_global");
        b.HasIndex(o => new { o.EmpresaId, o.Ejercicio, o.Mes, o.ComercialId })
            .IsUnique().HasFilter("comercial_id IS NOT NULL").HasDatabaseName("ux_objetivo_venta_comercial");
        b.Ignore(o => o.EventosDominio);
    }
}

internal sealed class ConfiguracionPresupuestoCentro : IEntityTypeConfiguration<PresupuestoCentro>
{
    public void Configure(EntityTypeBuilder<PresupuestoCentro> b)
    {
        b.ToTable("presupuesto_centro");
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(p => p.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(p => p.CentroCosteId).HasColumnName("centro_coste_id").IsRequired();
        b.Property(p => p.Ejercicio).HasColumnName("ejercicio").IsRequired();
        b.Property(p => p.Mes).HasColumnName("mes").IsRequired();
        b.Property(p => p.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();
        b.HasIndex(p => new { p.EmpresaId, p.CentroCosteId, p.Ejercicio, p.Mes })
            .IsUnique().HasDatabaseName("ux_presupuesto_centro_clave");
        b.Ignore(p => p.EventosDominio);
    }
}

internal sealed class RepositorioPresupuestosCentro : IRepositorioPresupuestosCentro
{
    private readonly AnaliticaDbContext _ctx;

    public RepositorioPresupuestosCentro(AnaliticaDbContext ctx) => _ctx = ctx;

    public async Task<IReadOnlyList<PresupuestoCentro>> ListarAsync(Guid empresaId, int ejercicio, CancellationToken ct = default) =>
        await _ctx.PresupuestosCentro.Where(p => p.EmpresaId == empresaId && p.Ejercicio == ejercicio).ToListAsync(ct).ConfigureAwait(false);

    public Task<PresupuestoCentro?> ObtenerAsync(Guid empresaId, Guid centroCosteId, int ejercicio, int mes, CancellationToken ct = default) =>
        _ctx.PresupuestosCentro.SingleOrDefaultAsync(
            p => p.EmpresaId == empresaId && p.CentroCosteId == centroCosteId && p.Ejercicio == ejercicio && p.Mes == mes, ct);

    public Task<PresupuestoCentro?> ObtenerPorIdAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _ctx.PresupuestosCentro.SingleOrDefaultAsync(p => p.EmpresaId == empresaId && p.Id == id, ct);

    public void Agregar(PresupuestoCentro presupuesto) => _ctx.PresupuestosCentro.Add(presupuesto);

    public void Eliminar(PresupuestoCentro presupuesto) => _ctx.PresupuestosCentro.Remove(presupuesto);
}

internal sealed class RepositorioObjetivosVenta : IRepositorioObjetivosVenta
{
    private readonly AnaliticaDbContext _ctx;

    public RepositorioObjetivosVenta(AnaliticaDbContext ctx) => _ctx = ctx;

    public async Task<IReadOnlyList<ObjetivoVenta>> ListarAsync(Guid empresaId, int ejercicio, CancellationToken ct = default) =>
        await _ctx.ObjetivosVenta.Where(o => o.EmpresaId == empresaId && o.Ejercicio == ejercicio).ToListAsync(ct).ConfigureAwait(false);

    public Task<ObjetivoVenta?> ObtenerAsync(Guid empresaId, int ejercicio, int mes, Guid? comercialId, CancellationToken ct = default) =>
        _ctx.ObjetivosVenta.SingleOrDefaultAsync(
            o => o.EmpresaId == empresaId && o.Ejercicio == ejercicio && o.Mes == mes && o.ComercialId == comercialId, ct);

    public Task<ObjetivoVenta?> ObtenerPorIdAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _ctx.ObjetivosVenta.SingleOrDefaultAsync(o => o.EmpresaId == empresaId && o.Id == id, ct);

    public void Agregar(ObjetivoVenta objetivo) => _ctx.ObjetivosVenta.Add(objetivo);

    public void Eliminar(ObjetivoVenta objetivo) => _ctx.ObjetivosVenta.Remove(objetivo);
}

internal sealed class RepositorioCentrosCoste : IRepositorioCentrosCoste
{
    private readonly AnaliticaDbContext _ctx;

    public RepositorioCentrosCoste(AnaliticaDbContext ctx) => _ctx = ctx;

    public async Task<IReadOnlyList<CentroCoste>> ListarAsync(Guid empresaId, bool soloActivos, CancellationToken ct = default)
    {
        var consulta = _ctx.CentrosCoste.Where(c => c.EmpresaId == empresaId);
        if (soloActivos)
        {
            consulta = consulta.Where(c => c.Activo);
        }

        return await consulta.ToListAsync(ct).ConfigureAwait(false);
    }

    public Task<CentroCoste?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _ctx.CentrosCoste.SingleOrDefaultAsync(c => c.EmpresaId == empresaId && c.Id == id, ct);

    public Task<bool> ExisteCodigoAsync(Guid empresaId, string codigo, Guid? exceptoId, CancellationToken ct = default) =>
        _ctx.CentrosCoste.AnyAsync(c => c.EmpresaId == empresaId && c.Codigo == codigo && (exceptoId == null || c.Id != exceptoId), ct);

    public void Agregar(CentroCoste centro) => _ctx.CentrosCoste.Add(centro);
}

/// <summary>Los centros de coste para los demás módulos (puerto <see cref="IConsultaCentrosCoste"/>).</summary>
internal sealed class ConsultaCentrosCoste : IConsultaCentrosCoste
{
    private readonly AnaliticaDbContext _ctx;

    public ConsultaCentrosCoste(AnaliticaDbContext ctx) => _ctx = ctx;

    public async Task<IReadOnlyList<CentroCosteRef>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        await _ctx.CentrosCoste.AsNoTracking().Where(c => c.EmpresaId == empresaId).OrderBy(c => c.Codigo)
            .Select(c => new CentroCosteRef(c.Id, c.Codigo, c.Nombre, c.Activo)).ToListAsync(ct).ConfigureAwait(false);

    public Task<CentroCosteRef?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _ctx.CentrosCoste.AsNoTracking().Where(c => c.EmpresaId == empresaId && c.Id == id)
            .Select(c => new CentroCosteRef(c.Id, c.Codigo, c.Nombre, c.Activo)).SingleOrDefaultAsync(ct);
}

/// <summary>Factoría en tiempo de diseño para migraciones.</summary>
public sealed class AnaliticaDbContextFactory : IDesignTimeDbContextFactory<AnaliticaDbContext>
{
    public AnaliticaDbContext CreateDbContext(string[] args)
    {
        var conexion = Environment.GetEnvironmentVariable("ALXOR_MIGRACIONES_CONEXION")
            ?? "Host=localhost;Port=5432;Database=alxor;Username=postgres;Password=postgres";
        var opciones = new DbContextOptionsBuilder<AnaliticaDbContext>().UseNpgsql(conexion).Options;
        return new AnaliticaDbContext(opciones, new PublicadorInactivo(), new ContextoVacio());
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
