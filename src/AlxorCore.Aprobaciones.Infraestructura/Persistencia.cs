using AlxorCore.Aprobaciones.Aplicacion;
using AlxorCore.Aprobaciones.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AlxorCore.Aprobaciones.Infraestructura;

/// <summary>Contexto de persistencia del módulo Aprobaciones.</summary>
public sealed class AprobacionesDbContext : DbContextEmpresaBase, IUnidadDeTrabajoAprobaciones
{
    public AprobacionesDbContext(DbContextOptions<AprobacionesDbContext> opciones, IPublicadorEventos publicador, IContextoEmpresa contexto)
        : base(opciones, publicador, contexto)
    {
    }

    public const string Esquema = "aprobaciones";

    public DbSet<ReglaAprobacion> Reglas => Set<ReglaAprobacion>();

    public DbSet<SolicitudAprobacion> Solicitudes => Set<SolicitudAprobacion>();

    public DbSet<SustitucionAprobador> Sustituciones => Set<SustitucionAprobador>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Esquema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AprobacionesDbContext).Assembly);
        AplicarFiltroMultiempresa(modelBuilder);
    }
}

internal sealed class ConfiguracionRegla : IEntityTypeConfiguration<ReglaAprobacion>
{
    public void Configure(EntityTypeBuilder<ReglaAprobacion> b)
    {
        b.ToTable("regla_aprobacion");
        b.HasKey(r => r.Id);
        b.Property(r => r.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(r => r.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(r => r.TipoDocumento).HasColumnName("tipo_documento").HasMaxLength(ReglaAprobacion.LongitudMaximaTipo).IsRequired();
        b.Property(r => r.CentroCosteId).HasColumnName("centro_coste_id");
        b.Property(r => r.Niveles).HasColumnName("niveles").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(ConversionJson.Lista<NivelAprobacion>(), ConversionJson.ComparadorLista<NivelAprobacion>());
        b.Property(r => r.UmbralImporte).HasColumnName("umbral_importe").HasColumnType("numeric(14,2)").IsRequired();
        b.Property(r => r.Activa).HasColumnName("activa").IsRequired();
        b.Property(r => r.CreadoEn).HasColumnName("creado_en").IsRequired();
        b.Property(r => r.ActualizadoEn).HasColumnName("actualizado_en").IsRequired();

        b.HasIndex(r => new { r.EmpresaId, r.TipoDocumento, r.CentroCosteId }).IsUnique().AreNullsDistinct(false).HasDatabaseName("ux_regla_aprobacion_empresa_tipo_centro");
        b.Ignore(r => r.EventosDominio);
    }
}

internal sealed class ConfiguracionSolicitud : IEntityTypeConfiguration<SolicitudAprobacion>
{
    public void Configure(EntityTypeBuilder<SolicitudAprobacion> b)
    {
        b.ToTable("solicitud_aprobacion");
        b.HasKey(s => s.Id);
        b.Property(s => s.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(s => s.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(s => s.TipoDocumento).HasColumnName("tipo_documento").HasMaxLength(ReglaAprobacion.LongitudMaximaTipo).IsRequired();
        b.Property(s => s.DocumentoId).HasColumnName("documento_id").IsRequired();
        b.Property(s => s.Referencia).HasColumnName("referencia").HasMaxLength(SolicitudAprobacion.LongitudMaximaReferencia).IsRequired();
        b.Property(s => s.Importe).HasColumnName("importe").HasColumnType("numeric(14,2)").IsRequired();
        b.Property(s => s.CentroCosteId).HasColumnName("centro_coste_id");
        b.Property(s => s.Pasos).HasColumnName("pasos").HasColumnType("jsonb").IsRequired().HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(ConversionJson.Lista<PasoAprobacion>(), ConversionJson.ComparadorLista<PasoAprobacion>());
        b.Property(s => s.SolicitanteNombre).HasColumnName("solicitante_nombre").HasMaxLength(Autor.LongitudMaximaNombre);
        b.Property(s => s.Incidencia).HasColumnName("incidencia").HasMaxLength(SolicitudAprobacion.LongitudMaximaIncidencia);
        b.Property(s => s.SolicitanteUsuarioId).HasColumnName("solicitante_usuario_id").IsRequired();
        b.Property(s => s.Estado).HasColumnName("estado").HasMaxLength(20).HasConversion<string>().IsRequired();
        b.Property(s => s.AprobadorUsuarioId).HasColumnName("aprobador_usuario_id");
        b.Property(s => s.Motivo).HasColumnName("motivo").HasMaxLength(SolicitudAprobacion.LongitudMaximaMotivo);
        b.Property(s => s.CreadoEn).HasColumnName("creado_en").IsRequired();
        b.Property(s => s.ResueltaEn).HasColumnName("resuelta_en");

        b.HasIndex(s => new { s.EmpresaId, s.Estado, s.CreadoEn }).HasDatabaseName("ix_solicitud_aprobacion_empresa_estado");
        b.HasIndex(s => new { s.EmpresaId, s.DocumentoId }).HasDatabaseName("ix_solicitud_aprobacion_documento");
        b.Ignore(s => s.PasoActual);
        b.Ignore(s => s.EventosDominio);
    }
}

internal sealed class ConfiguracionSustitucion : IEntityTypeConfiguration<SustitucionAprobador>
{
    public void Configure(EntityTypeBuilder<SustitucionAprobador> b)
    {
        b.ToTable("sustitucion_aprobador");
        b.HasKey(s => s.Id);
        b.Property(s => s.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(s => s.EmpresaId).HasColumnName("empresa_id").IsRequired();
        b.Property(s => s.UsuarioId).HasColumnName("usuario_id").IsRequired();
        b.Property(s => s.SustitutoId).HasColumnName("sustituto_id").IsRequired();
        b.Property(s => s.Desde).HasColumnName("desde").IsRequired();
        b.Property(s => s.Hasta).HasColumnName("hasta").IsRequired();
        b.Property(s => s.CreadoEn).HasColumnName("creado_en").IsRequired();
        b.HasIndex(s => new { s.EmpresaId, s.Hasta }).HasDatabaseName("ix_sustitucion_aprobador_empresa_hasta");
        b.Ignore(s => s.EventosDominio);
    }
}

internal sealed class RepositorioReglas : IRepositorioReglas
{
    private readonly AprobacionesDbContext _ctx;

    public RepositorioReglas(AprobacionesDbContext ctx) => _ctx = ctx;

    public Task<ReglaAprobacion?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _ctx.Reglas.SingleOrDefaultAsync(r => r.EmpresaId == empresaId && r.Id == id, ct);

    public async Task<IReadOnlyList<ReglaAprobacion>> DeTipoAsync(Guid empresaId, string tipoDocumento, CancellationToken ct = default) =>
        await _ctx.Reglas.Where(r => r.EmpresaId == empresaId && r.TipoDocumento == tipoDocumento).ToListAsync(ct).ConfigureAwait(false);

    public void Agregar(ReglaAprobacion regla) => _ctx.Reglas.Add(regla);

    public void Eliminar(ReglaAprobacion regla) => _ctx.Reglas.Remove(regla);

    public async Task<IReadOnlyList<ReglaAprobacion>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        await _ctx.Reglas.Where(r => r.EmpresaId == empresaId).OrderBy(r => r.TipoDocumento).ToListAsync(ct).ConfigureAwait(false);
}

internal sealed class RepositorioSolicitudes : IRepositorioSolicitudes
{
    private readonly AprobacionesDbContext _ctx;
    private readonly IReloj _reloj;

    public RepositorioSolicitudes(AprobacionesDbContext ctx, IReloj reloj)
    {
        _ctx = ctx;
        _reloj = reloj;
    }

    public Task<SolicitudAprobacion?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _ctx.Solicitudes.SingleOrDefaultAsync(s => s.EmpresaId == empresaId && s.Id == id, ct);

    public void Agregar(SolicitudAprobacion solicitud) => _ctx.Solicitudes.Add(solicitud);

    public async Task<IReadOnlyList<SolicitudAprobacion>> ListarAsync(Guid empresaId, FiltroSolicitudes filtro, Guid? solicitante, int maximo, CancellationToken ct = default)
    {
        var consulta = _ctx.Solicitudes.Where(s => s.EmpresaId == empresaId);
        if (Enum.TryParse<EstadoAprobacion>(filtro.Estado, ignoreCase: true, out var estado))
        {
            consulta = consulta.Where(s => s.Estado == estado);
        }

        if (TiposAprobacion.Normalizar(filtro.Tipo) is { } tipo)
        {
            consulta = consulta.Where(s => s.TipoDocumento == tipo);
        }

        if (solicitante is { } quien)
        {
            consulta = consulta.Where(s => s.SolicitanteUsuarioId == quien);
        }

        if (filtro.Desde is { } desde)
        {
            var inicio = _reloj.Zona.Inicio(desde).ToUniversalTime();
            consulta = consulta.Where(s => s.CreadoEn >= inicio);
        }

        if (filtro.Hasta is { } hasta)
        {
            var fin = _reloj.Zona.Fin(hasta).ToUniversalTime();
            consulta = consulta.Where(s => s.CreadoEn < fin);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = $"%{filtro.Texto.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
            consulta = consulta.Where(s => EF.Functions.ILike(s.Referencia, patron, "\\") || (s.SolicitanteNombre != null && EF.Functions.ILike(s.SolicitanteNombre, patron, "\\")));
        }

        return await consulta.OrderByDescending(s => s.CreadoEn).Take(maximo).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<SolicitudAprobacion>> PendientesDeAsync(Guid empresaId, string tipoDocumento, Guid documentoId, CancellationToken ct = default) =>
        await _ctx.Solicitudes.Where(s => s.EmpresaId == empresaId && s.TipoDocumento == tipoDocumento && s.DocumentoId == documentoId && s.Estado == EstadoAprobacion.Pendiente)
            .ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<SolicitudAprobacion>> DeDocumentoAsync(Guid empresaId, string tipoDocumento, Guid documentoId, CancellationToken ct = default) =>
        await _ctx.Solicitudes.Where(s => s.EmpresaId == empresaId && s.TipoDocumento == tipoDocumento && s.DocumentoId == documentoId).OrderBy(s => s.CreadoEn).ToListAsync(ct).ConfigureAwait(false);
}

internal sealed class RepositorioSustituciones : IRepositorioSustituciones
{
    private readonly AprobacionesDbContext _ctx;

    public RepositorioSustituciones(AprobacionesDbContext ctx) => _ctx = ctx;

    public Task<SustitucionAprobador?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _ctx.Sustituciones.SingleOrDefaultAsync(s => s.EmpresaId == empresaId && s.Id == id, ct);

    public async Task<IReadOnlyList<SustitucionAprobador>> DesdeAsync(Guid empresaId, DateOnly dia, CancellationToken ct = default) =>
        await _ctx.Sustituciones.Where(s => s.EmpresaId == empresaId && s.Hasta >= dia).OrderBy(s => s.Desde).ToListAsync(ct).ConfigureAwait(false);

    public void Agregar(SustitucionAprobador sustitucion) => _ctx.Sustituciones.Add(sustitucion);

    public void Eliminar(SustitucionAprobador sustitucion) => _ctx.Sustituciones.Remove(sustitucion);
}

/// <summary>Factoría en tiempo de diseño para migraciones.</summary>
public sealed class AprobacionesDbContextFactory : IDesignTimeDbContextFactory<AprobacionesDbContext>
{
    public AprobacionesDbContext CreateDbContext(string[] args)
    {
        var conexion = Environment.GetEnvironmentVariable("ALXOR_MIGRACIONES_CONEXION")
            ?? "Host=localhost;Port=5432;Database=alxor;Username=postgres;Password=postgres";
        var opciones = new DbContextOptionsBuilder<AprobacionesDbContext>().UseNpgsql(conexion).Options;
        return new AprobacionesDbContext(opciones, new PublicadorInactivo(), new ContextoVacio());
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
