using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Organizacion.Infraestructura.Persistencia;

/// <summary>
/// Contexto de persistencia del módulo Organización. <see cref="SerieNumeracion"/> es dato
/// multiempresa (filtrado por empresa); <see cref="Empresa"/> y <see cref="Membresia"/> son las
/// tablas que definen el tenant y su acceso, por lo que no se filtran por empresa.
/// </summary>
public sealed class OrganizacionDbContext : DbContextEmpresaBase, AlxorCore.Organizacion.Aplicacion.Puertos.IUnidadDeTrabajoOrganizacion
{
    public OrganizacionDbContext(
        DbContextOptions<OrganizacionDbContext> opciones,
        IPublicadorEventos publicadorEventos,
        IContextoEmpresa contextoEmpresa)
        : base(opciones, publicadorEventos, contextoEmpresa)
    {
    }

    public const string Esquema = "organizacion";

    public DbSet<Grupo> Grupos => Set<Grupo>();

    public DbSet<Empresa> Empresas => Set<Empresa>();

    public DbSet<Membresia> Membresias => Set<Membresia>();

    public DbSet<SerieNumeracion> Series => Set<SerieNumeracion>();

    public DbSet<AsignacionSerie> AsignacionesSerie => Set<AsignacionSerie>();

    public DbSet<FormaPago> FormasPago => Set<FormaPago>();

    public DbSet<ActividadNegocio> Actividades => Set<ActividadNegocio>();

    public DbSet<VisibilidadActividad> Visibilidades => Set<VisibilidadActividad>();

    /// <summary>Instalaciones vendidas (panel de la plataforma). Dato global, no por empresa.</summary>
    public DbSet<Instalacion> Instalaciones => Set<Instalacion>();

    public DbSet<ModuloEmpresa> ModulosEmpresa => Set<ModuloEmpresa>();

    public DbSet<RolPersonalizado> RolesPersonalizados => Set<RolPersonalizado>();

    public DbSet<ParametroCodificacion> ParametrosCodificacion => Set<ParametroCodificacion>();

    public DbSet<Ajuste> Ajustes => Set<Ajuste>();

    public DbSet<BloqueoDocumento> BloqueosDocumento => Set<BloqueoDocumento>();

    public DbSet<VistaInforme> VistasInforme => Set<VistaInforme>();

    public DbSet<Aviso> Avisos => Set<Aviso>();

    public DbSet<DisenoImpreso> Disenos => Set<DisenoImpreso>();

    public DbSet<VersionDiseno> VersionesDiseno => Set<VersionDiseno>();

    public DbSet<AsignacionDiseno> AsignacionesDiseno => Set<AsignacionDiseno>();

    public DbSet<ImagenImpreso> ImagenesImpreso => Set<ImagenImpreso>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Esquema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OrganizacionDbContext).Assembly);
        AplicarFiltroMultiempresa(modelBuilder);
    }
}
