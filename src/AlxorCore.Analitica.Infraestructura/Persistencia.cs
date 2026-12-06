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
