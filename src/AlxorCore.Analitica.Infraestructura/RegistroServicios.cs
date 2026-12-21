using AlxorCore.Analitica.Aplicacion;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AlxorCore.Analitica.Infraestructura;

/// <summary>Composición del módulo Analítica (centros de coste).</summary>
public static class RegistroServicios
{
    public const string CadenaConexion = "AlxorCore";

    public static IServiceCollection AgregarModuloAnalitica(this IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        var conexion = configuracion.GetConnectionString(CadenaConexion)
            ?? throw new InvalidOperationException($"Falta la cadena de conexión «{CadenaConexion}».");

        servicios.AddScoped<InterceptorEmpresa>();
        servicios.AddDbContext<AnaliticaDbContext>((sp, opciones) =>
            opciones.UseNpgsql(conexion, npgsql =>
                    npgsql.MigrationsHistoryTable("__historial_migraciones", AnaliticaDbContext.Esquema))
                .AddInterceptors(sp.GetRequiredService<InterceptorEmpresa>()));

        servicios.AddScoped<IUnidadDeTrabajoAnalitica>(sp => sp.GetRequiredService<AnaliticaDbContext>());
        servicios.AddScoped<IRepositorioCentrosCoste, RepositorioCentrosCoste>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IConsultaCentrosCoste, ConsultaCentrosCoste>();
        servicios.AddScoped<IRepositorioObjetivosVenta, RepositorioObjetivosVenta>();
        servicios.AddScoped<IRepositorioPresupuestosCentro, RepositorioPresupuestosCentro>();

        servicios.AddScoped<ListarCentrosCoste>();
        servicios.AddScoped<CrearCentroCoste>();
        servicios.AddScoped<ActualizarCentroCoste>();
        servicios.AddScoped<ListarObjetivosVenta>();
        servicios.AddScoped<GuardarObjetivoVenta>();
        servicios.AddScoped<EliminarObjetivoVenta>();
        servicios.AddScoped<ListarPresupuestosCentro>();
        servicios.AddScoped<GuardarPresupuestoCentro>();
        servicios.AddScoped<EliminarPresupuestoCentro>();

        return servicios;
    }
}
