using AlxorCore.Organizacion.Aplicacion;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Infraestructura.Numeracion;
using AlxorCore.Organizacion.Infraestructura.Persistencia;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AlxorCore.Organizacion.Infraestructura;

/// <summary>Composición del módulo Organización.</summary>
public static class RegistroServicios
{
    public const string CadenaConexion = "AlxorCore";

    public static IServiceCollection AgregarModuloOrganizacion(this IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        var conexion = configuracion.GetConnectionString(CadenaConexion)
            ?? throw new InvalidOperationException($"Falta la cadena de conexión «{CadenaConexion}».");

        servicios.AddScoped<InterceptorEmpresa>();

        servicios.AddDbContext<OrganizacionDbContext>((sp, opciones) =>
            opciones
                .UseNpgsql(conexion, npgsql =>
                    npgsql.MigrationsHistoryTable("__historial_migraciones", OrganizacionDbContext.Esquema))
                .AddInterceptors(sp.GetRequiredService<InterceptorEmpresa>()));

        servicios.AddScoped<IUnidadDeTrabajoOrganizacion>(sp => sp.GetRequiredService<OrganizacionDbContext>());
        servicios.AddScoped<RepositorioEmpresas>();
        servicios.AddScoped<IRepositorioEmpresas>(sp => sp.GetRequiredService<RepositorioEmpresas>());
        servicios.AddScoped<IConsultaEmpresas>(sp => sp.GetRequiredService<RepositorioEmpresas>());
        servicios.AddScoped<IRepositorioGrupos, RepositorioGrupos>();
        servicios.AddScoped<IRepositorioActividades, RepositorioActividades>();
        servicios.AddScoped<RepositorioVisibilidad>();
        servicios.AddScoped<IRepositorioVisibilidad>(sp => sp.GetRequiredService<RepositorioVisibilidad>());
        servicios.AddScoped<IConsultaVisibilidad>(sp => sp.GetRequiredService<RepositorioVisibilidad>());
        servicios.AddScoped<IRepositorioMembresias, RepositorioMembresias>();
        servicios.AddScoped<IRepositorioSeries, RepositorioSeries>();
        servicios.AddScoped<RepositorioAsignacionesSerie>();
        servicios.AddScoped<IRepositorioAsignacionesSerie>(sp => sp.GetRequiredService<RepositorioAsignacionesSerie>());
        servicios.AddScoped<IResolverSerie>(sp => sp.GetRequiredService<RepositorioAsignacionesSerie>());
        servicios.AddScoped<RepositorioFormasPago>();
        servicios.AddScoped<IRepositorioFormasPago>(sp => sp.GetRequiredService<RepositorioFormasPago>());
        servicios.AddScoped<IConsultaFormasPago>(sp => sp.GetRequiredService<RepositorioFormasPago>());
        servicios.AddScoped<IConsultasOrganizacion, ConsultasOrganizacion>();
        servicios.AddScoped<IServicioNumeracion, ServicioNumeracion>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IConfiguracionEmpresa, ConfiguracionEmpresaOrganizacion>();
        servicios.AddScoped<IRepositorioParametrosCodificacion, RepositorioParametrosCodificacion>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IFormatoCodigos, AdaptadorFormatoCodigos>();
        servicios.AddScoped<GestionParametrosCodificacion>();
        servicios.AddScoped<IRepositorioAjustes, RepositorioAjustes>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IAjustes, AdaptadorAjustes>();
        servicios.AddScoped<GestionAjustes>();
        servicios.AddScoped<IRepositorioBloqueosDocumento, RepositorioBloqueosDocumento>();
        servicios.AddScoped<IControlBloqueoDocumentos, AdaptadorControlBloqueoDocumentos>();
        servicios.AddScoped<GestionBloqueosDocumento>();
        servicios.AddScoped<IRepositorioVistasInforme, RepositorioVistasInforme>();
        servicios.AddScoped<GestionVistasInforme>();
        servicios.AddScoped<IRepositorioAvisos, RepositorioAvisos>();
        servicios.AddScoped<GestionAvisos>();

        servicios.AddScoped<CrearActividad>();
        servicios.AddScoped<ListarActividades>();
        servicios.AddScoped<ActualizarActividad>();
        servicios.AddScoped<FijarVisibilidadUsuario>();
        servicios.AddScoped<ConsultarVisibilidadUsuario>();
        servicios.AddScoped<CrearEmpresa>();
        servicios.AddScoped<ActualizarDatosCobro>();
        servicios.AddScoped<ActualizarPlantillaDocumento>();
        servicios.AddScoped<ActualizarMetodoValoracion>();
        servicios.AddScoped<ActualizarControlRiesgo>();
        servicios.AddScoped<ActualizarModalidadFacturacion>();
        servicios.AddScoped<ActualizarExigirDobleFactor>();
        servicios.AddScoped<CambiarPlan>();
        servicios.AddScoped<IRepositorioModulos, RepositorioModulos>();
        servicios.AddScoped<ListarModulos>();
        servicios.AddScoped<ModulosActivos>();
        servicios.AddScoped<EstablecerModulo>();
        servicios.AddScoped<IRepositorioRolesPersonalizados, RepositorioRolesPersonalizados>();
        servicios.AddScoped<ResolverRol>();
        servicios.AddScoped<ListarRoles>();
        servicios.AddScoped<CrearRol>();
        servicios.AddScoped<ActualizarRol>();
        servicios.AddScoped<EliminarRol>();
        servicios.AddScoped<IRepositorioInstalaciones, RepositorioInstalaciones>();
        servicios.AddScoped<ListarInstalaciones>();
        servicios.AddScoped<ResumenPlataforma>();
        servicios.AddScoped<CrearInstalacion>();
        servicios.AddScoped<ActualizarInstalacion>();
        servicios.AddScoped<CambiarEstadoInstalacion>();
        servicios.AddScoped<VerificarLicencia>();
        servicios.AddScoped<ListarMisEmpresas>();
        servicios.AddScoped<ObtenerEmpresa>();
        servicios.AddScoped<SeleccionarEmpresa>();
        servicios.AddScoped<CrearSerie>();
        servicios.AddScoped<ListarSeries>();
        servicios.AddScoped<AsignarSerie>();
        servicios.AddScoped<EliminarAsignacionSerie>();
        servicios.AddScoped<ListarAsignacionesSerie>();
        servicios.AddScoped<ListarFormasPago>();
        servicios.AddScoped<GuardarFormaPago>();
        servicios.AddScoped<EliminarFormaPago>();
        servicios.AddScoped<ListarMembresias>();
        servicios.AddScoped<AgregarMembresia>();
        servicios.AddScoped<CambiarRolMembresia>();
        servicios.AddScoped<RevocarMembresia>();

        return servicios;
    }
}
