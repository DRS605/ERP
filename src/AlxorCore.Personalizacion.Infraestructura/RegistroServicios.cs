using AlxorCore.Persistencia;
using AlxorCore.Personalizacion.Aplicacion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AlxorCore.Personalizacion.Infraestructura;

/// <summary>Composición del módulo Personalización (campos personalizados por cliente, sin tocar código).</summary>
public static class RegistroServicios
{
    public const string CadenaConexion = "AlxorCore";

    public static IServiceCollection AgregarModuloPersonalizacion(this IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        var conexion = configuracion.GetConnectionString(CadenaConexion)
            ?? throw new InvalidOperationException($"Falta la cadena de conexión «{CadenaConexion}».");

        servicios.AddScoped<InterceptorEmpresa>();
        servicios.AddDbContext<PersonalizacionDbContext>((sp, opciones) =>
            opciones.UseNpgsql(conexion, npgsql =>
                    npgsql.MigrationsHistoryTable("__historial_migraciones", PersonalizacionDbContext.Esquema))
                .AddInterceptors(sp.GetRequiredService<InterceptorEmpresa>()));

        servicios.AddScoped<IUnidadDeTrabajoPersonalizacion>(sp => sp.GetRequiredService<PersonalizacionDbContext>());
        servicios.AddScoped<IRepositorioPersonalizacion, RepositorioPersonalizacion>();

        servicios.AddScoped<ListarCampos>();
        servicios.AddScoped<CrearCampo>();
        servicios.AddScoped<ActualizarCampo>();
        servicios.AddScoped<CambiarEstadoCampo>();
        servicios.AddScoped<EliminarCampo>();
        servicios.AddScoped<ObtenerValores>();
        servicios.AddScoped<GuardarValores>();
        servicios.AddScoped<ListarCamposEstandar>();
        servicios.AddScoped<EstablecerObligatorioEstandar>();
        servicios.AddScoped<ValidarCamposEstandar>();

        return servicios;
    }
}
