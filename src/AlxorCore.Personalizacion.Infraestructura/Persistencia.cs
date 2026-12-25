using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Persistencia;
using AlxorCore.Personalizacion.Aplicacion;
using AlxorCore.Personalizacion.Dominio;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Personalizacion.Infraestructura;

/// <summary>Contexto de persistencia del módulo Personalización (campos personalizados y sus valores).</summary>
public sealed class PersonalizacionDbContext : DbContextEmpresaBase, IUnidadDeTrabajoPersonalizacion
{
    public PersonalizacionDbContext(DbContextOptions<PersonalizacionDbContext> opciones, IPublicadorEventos publicador, IContextoEmpresa contexto)
        : base(opciones, publicador, contexto)
    {
    }

    public const string Esquema = "personalizacion";

    public DbSet<CampoPersonalizado> Campos => Set<CampoPersonalizado>();

    public DbSet<ValorCampoPersonalizado> Valores => Set<ValorCampoPersonalizado>();

    public DbSet<ReglaCampoEstandar> ReglasEstandar => Set<ReglaCampoEstandar>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Esquema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PersonalizacionDbContext).Assembly);
        AplicarFiltroMultiempresa(modelBuilder);
    }
}

internal sealed class ConfiguracionCampoPersonalizado : IEntityTypeConfiguration<CampoPersonalizado>
{
    public void Configure(EntityTypeBuilder<CampoPersonalizado> b)
    {
        b.ToTable("campo_personalizado");
        b.HasKey(c => c.Id);
        b.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(c => c.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(c => c.Entidad).HasColumnName("entidad").HasMaxLength(40).IsRequired();
        b.Property(c => c.Clave).HasColumnName("clave").HasMaxLength(50).IsRequired();
        b.Property(c => c.Etiqueta).HasColumnName("etiqueta").HasMaxLength(100).IsRequired();
        b.Property(c => c.Tipo).HasColumnName("tipo").HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(c => c.Obligatorio).HasColumnName("obligatorio").IsRequired();
        b.Property(c => c.Orden).HasColumnName("orden").IsRequired();
        b.Property(c => c.Opciones).HasColumnName("opciones");
        b.Property(c => c.Activo).HasColumnName("activo").IsRequired();
        b.Property(c => c.CreadoEn).HasColumnName("creado_en").IsRequired();
        b.Property(c => c.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        b.HasIndex(c => new { c.EmpresaId, c.Entidad, c.Clave }).IsUnique().HasDatabaseName("ux_campo_personalizado_empresa_entidad_clave");
        b.Ignore(c => c.EventosDominio);
    }
}

internal sealed class ConfiguracionValorCampoPersonalizado : IEntityTypeConfiguration<ValorCampoPersonalizado>
{
    public void Configure(EntityTypeBuilder<ValorCampoPersonalizado> b)
    {
        b.ToTable("valor_campo_personalizado");
        b.HasKey(v => v.Id);
        b.Property(v => v.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(v => v.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(v => v.CampoId).HasColumnName("campo_id").IsRequired();
        b.Property(v => v.EntidadId).HasColumnName("entidad_id").IsRequired();
        b.Property(v => v.Valor).HasColumnName("valor");
        b.Property(v => v.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        b.HasIndex(v => new { v.EmpresaId, v.CampoId, v.EntidadId }).IsUnique().HasDatabaseName("ux_valor_campo_empresa_campo_entidad");
        b.HasIndex(v => new { v.EmpresaId, v.EntidadId }).HasDatabaseName("ix_valor_campo_empresa_entidad");

        // Al borrar la definición de un campo, se borran sus valores (sin huérfanos).
        b.HasOne<CampoPersonalizado>().WithMany().HasForeignKey(v => v.CampoId).OnDelete(DeleteBehavior.Cascade);

        b.Ignore(v => v.EventosDominio);
    }
}

internal sealed class ConfiguracionReglaCampoEstandar : IEntityTypeConfiguration<ReglaCampoEstandar>
{
    public void Configure(EntityTypeBuilder<ReglaCampoEstandar> b)
    {
        b.ToTable("regla_campo_estandar");
        b.HasKey(r => r.Id);
        b.Property(r => r.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(r => r.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(r => r.Entidad).HasColumnName("entidad").HasMaxLength(40).IsRequired();
        b.Property(r => r.Clave).HasColumnName("clave").HasMaxLength(60).IsRequired();
        b.Property(r => r.Obligatorio).HasColumnName("obligatorio").IsRequired();
        b.Property(r => r.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        b.HasIndex(r => new { r.EmpresaId, r.Entidad, r.Clave }).IsUnique().HasDatabaseName("ux_regla_campo_estandar_empresa_entidad_clave");
        b.Ignore(r => r.EventosDominio);
    }
}

internal sealed class RepositorioPersonalizacion : IRepositorioPersonalizacion
{
    private readonly PersonalizacionDbContext _ctx;

    public RepositorioPersonalizacion(PersonalizacionDbContext ctx) => _ctx = ctx;

    public async Task<IReadOnlyList<CampoPersonalizado>> ListarCamposAsync(Guid empresaId, string? entidad, bool soloActivos, CancellationToken ct = default)
    {
        var consulta = _ctx.Campos.Where(c => c.EmpresaId == empresaId);
        if (!string.IsNullOrWhiteSpace(entidad))
        {
            consulta = consulta.Where(c => c.Entidad == entidad);
        }

        if (soloActivos)
        {
            consulta = consulta.Where(c => c.Activo);
        }

        return await consulta.ToListAsync(ct).ConfigureAwait(false);
    }

    public Task<CampoPersonalizado?> ObtenerCampoAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _ctx.Campos.SingleOrDefaultAsync(c => c.EmpresaId == empresaId && c.Id == id, ct);

    public Task<bool> ExisteClaveAsync(Guid empresaId, string entidad, string clave, Guid? exceptoId, CancellationToken ct = default) =>
        _ctx.Campos.AnyAsync(c => c.EmpresaId == empresaId && c.Entidad == entidad && c.Clave == clave && (exceptoId == null || c.Id != exceptoId), ct);

    public void AgregarCampo(CampoPersonalizado campo) => _ctx.Campos.Add(campo);

    public void EliminarCampo(CampoPersonalizado campo) => _ctx.Campos.Remove(campo);

    public async Task<IReadOnlyList<ValorCampoPersonalizado>> ListarValoresAsync(Guid empresaId, Guid entidadId, CancellationToken ct = default) =>
        await _ctx.Valores.Where(v => v.EmpresaId == empresaId && v.EntidadId == entidadId).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<ValorCampoPersonalizado>> ListarValoresAsync(Guid empresaId, IReadOnlyCollection<Guid> entidades, CancellationToken ct = default) =>
        await _ctx.Valores.AsNoTracking().Where(v => v.EmpresaId == empresaId && entidades.Contains(v.EntidadId)).ToListAsync(ct).ConfigureAwait(false);

    public void AgregarValor(ValorCampoPersonalizado valor) => _ctx.Valores.Add(valor);

    public async Task<IReadOnlyList<ReglaCampoEstandar>> ListarReglasEstandarAsync(Guid empresaId, string? entidad, CancellationToken ct = default)
    {
        var consulta = _ctx.ReglasEstandar.Where(r => r.EmpresaId == empresaId);
        if (!string.IsNullOrWhiteSpace(entidad))
        {
            consulta = consulta.Where(r => r.Entidad == entidad);
        }

        return await consulta.ToListAsync(ct).ConfigureAwait(false);
    }

    public Task<ReglaCampoEstandar?> ObtenerReglaEstandarAsync(Guid empresaId, string entidad, string clave, CancellationToken ct = default) =>
        _ctx.ReglasEstandar.SingleOrDefaultAsync(r => r.EmpresaId == empresaId && r.Entidad == entidad && r.Clave == clave, ct);

    public void AgregarReglaEstandar(ReglaCampoEstandar regla) => _ctx.ReglasEstandar.Add(regla);
}

/// <summary>Factoría en tiempo de diseño para migraciones.</summary>
public sealed class PersonalizacionDbContextFactory : IDesignTimeDbContextFactory<PersonalizacionDbContext>
{
    public PersonalizacionDbContext CreateDbContext(string[] args)
    {
        var conexion = Environment.GetEnvironmentVariable("ALXOR_MIGRACIONES_CONEXION")
            ?? "Host=localhost;Port=5432;Database=alxor;Username=postgres;Password=postgres";
        var opciones = new DbContextOptionsBuilder<PersonalizacionDbContext>().UseNpgsql(conexion).Options;
        return new PersonalizacionDbContext(opciones, new PublicadorInactivo(), new ContextoVacio());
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
