using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AlxorCore.Gastos.Infraestructura;

/// <summary>Composición del módulo Gastos.</summary>
public static class RegistroServicios
{
    public const string CadenaConexion = "AlxorCore";

    public static IServiceCollection AgregarModuloGastos(this IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        var conexion = configuracion.GetConnectionString(CadenaConexion)
            ?? throw new InvalidOperationException($"Falta la cadena de conexión «{CadenaConexion}».");

        servicios.AddScoped<InterceptorEmpresa>();
        servicios.AddDbContext<GastosDbContext>((sp, opciones) =>
            opciones
                .UseNpgsql(conexion, npgsql =>
                    npgsql.MigrationsHistoryTable("__historial_migraciones", GastosDbContext.Esquema))
                .AddInterceptors(sp.GetRequiredService<InterceptorEmpresa>()));

        servicios.AddScoped<IUnidadDeTrabajoGastos>(sp => sp.GetRequiredService<GastosDbContext>());
        servicios.AddScoped<RepositorioGastos>();
        servicios.AddScoped<INumerosUsados, NumerosDeGastos>();
        servicios.AddScoped<IRepositorioGastos>(sp => sp.GetRequiredService<RepositorioGastos>());
        servicios.AddScoped<IConsultaGastos>(sp => sp.GetRequiredService<RepositorioGastos>());
        servicios.AddScoped<IConsultaFechasGasto>(sp => sp.GetRequiredService<RepositorioGastos>());
        servicios.AddScoped<IRepositorioAdjuntosGasto, RepositorioAdjuntosGasto>();
        servicios.AddScoped<IConsultaFacturasCompra, ConsultaFacturasCompra>();

        // Bandeja de salida (outbox transaccional): atomicidad entre registrar gasto y encolar su
        // contabilización, con despacho y reintento.
        servicios.AddScoped<IRepositorioSalidaGastos, RepositorioSalidaGastos>();
        servicios.AddScoped<EncolarSalidaGastos>();
        servicios.AddScoped<DespacharSalidaGastos>();

        servicios.AddScoped<IConsultaConceptosLiquidados, ConsultaConceptosLiquidados>();
        servicios.AddScoped<IConsultaDuas, ConsultaDuas>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IPendientesDePeriodo, PendientesDeGastos>();
        servicios.AddScoped<IConsultaFacturasEnElCoste, ConsultaFacturasEnElCoste>();
        servicios.AddScoped<ConceptosEnFacturaCompra>();
        servicios.AddScoped<LineasDeFacturaCompra>();
        servicios.AddScoped<RectificacionDeFacturaCompra>();
        servicios.AddScoped<PreparacionDua>();
        servicios.AddScoped<PreparacionFacturaCompra>();
        servicios.AddScoped<RegistrarGasto>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IAplicadorResolucionAprobacion, AplicadorResolucionGastos>();
        servicios.AddScoped<ListarGastos>();
        servicios.AddScoped<BuscarGastos>();
        servicios.AddScoped<ObtenerGasto>();
        servicios.AddScoped<AnularGasto>();
        servicios.AddScoped<EliminarGasto>();
        servicios.AddScoped<ModificarGasto>();
        servicios.AddScoped<ContabilidadDeGastos>();
        servicios.AddScoped<CorregirGasto>();
        servicios.AddScoped<CalcularGasto>();
        servicios.AddScoped<AdjuntosDeGasto>();
        servicios.AddScoped<FirmaDocumentoGasto>();

        return servicios;
    }
}
