using AlxorCore.Contabilidad.Aplicacion;
using AlxorCore.Contabilidad.Aplicacion.Plastico;
using AlxorCore.Persistencia;
using AlxorCore.Recepcion.Aplicacion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AlxorCore.Contabilidad.Infraestructura;

/// <summary>Registro de servicios del módulo Contabilidad (partida doble).</summary>
public static class RegistroServicios
{
    public const string CadenaConexion = "AlxorCore";

    public static IServiceCollection AgregarModuloContabilidad(this IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        var conexion = configuracion.GetConnectionString(CadenaConexion)
            ?? throw new InvalidOperationException($"Falta la cadena de conexión «{CadenaConexion}».");

        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IPendientesDePeriodo, PendientesDeContabilidad>();
        servicios.AddScoped<InterceptorEmpresa>();
        servicios.AddDbContext<ContabilidadDbContext>((sp, opciones) =>
            opciones.UseNpgsql(conexion, npgsql =>
                    npgsql.MigrationsHistoryTable("__historial_migraciones", ContabilidadDbContext.Esquema))
                .AddInterceptors(sp.GetRequiredService<InterceptorEmpresa>()));

        servicios.AddScoped<IUnidadDeTrabajoContabilidad>(sp => sp.GetRequiredService<ContabilidadDbContext>());
        servicios.AddScoped<IRepositorioCuentas, RepositorioCuentas>();
        servicios.AddScoped<IRepositorioAsientos, RepositorioAsientos>();
        servicios.AddScoped<IRepositorioConfigContabilidad, RepositorioConfigContabilidad>();
        servicios.AddScoped<IRepositorioDocumentosPendientes, RepositorioDocumentosPendientes>();
        servicios.AddScoped<IRepositorioReglasContabilizacion, RepositorioReglasContabilizacion>();

        servicios.AddScoped<ListarCuentas>();
        servicios.AddScoped<CrearAsiento>();
        servicios.AddScoped<RegistrarSaldosIniciales>();
        servicios.AddScoped<ListarDiario>();
        servicios.AddScoped<MayorCuenta>();
        servicios.AddScoped<ExtractoCuenta>();
        servicios.AddScoped<PuntearApuntes>();
        servicios.AddScoped<BalanceSumasYSaldos>();
        servicios.AddScoped<VerificarIntegridad>();
        servicios.AddScoped<IRepositorioPresupuesto, RepositorioPresupuesto>();
        servicios.AddScoped<ListarPresupuesto>();
        servicios.AddScoped<GuardarPresupuesto>();
        servicios.AddScoped<InformePresupuestoVsReal>();
        servicios.AddScoped<GenerarPerdidasGanancias>();
        servicios.AddScoped<GenerarBalanceSituacion>();
        servicios.AddScoped<GenerarCuentasAnuales>();
        servicios.AddScoped<GenerarEstadoFlujos>();
        servicios.AddScoped<GenerarEstadoCambiosPatrimonio>();
        servicios.AddScoped<CalcularRatiosFinancieros>();
        servicios.AddScoped<CompararEjercicios>();
        servicios.AddScoped<CerrarEjercicio>();

        // Inmovilizado y amortizaciones (contable + fiscal, impuesto diferido, baja y enajenación).
        servicios.AddScoped<IRepositorioInmovilizado, RepositorioInmovilizado>();
        servicios.AddScoped<CrearInmovilizado>();
        servicios.AddScoped<ListarInmovilizados>();
        servicios.AddScoped<ObtenerCuadroAmortizacion>();
        servicios.AddScoped<GenerarAmortizacion>();
        servicios.AddScoped<DarDeBajaInmovilizado>();
        servicios.AddScoped<EnajenarInmovilizado>();
        servicios.AddScoped<ObtenerModoContabilidad>();
        servicios.AddScoped<CambiarModoContabilidad>();
        servicios.AddScoped<ObtenerBloqueoContable>();
        servicios.AddScoped<EstablecerBloqueoContable>();

        // Subcuentas de tercero (código contable siguiente para clientes, proveedores y trabajadores).
        servicios.AddScoped<ObtenerSiguienteSubcuenta>();
        servicios.AddScoped<ObtenerSubcuentaTercero>();
        servicios.AddScoped<ListarSubcuentasTercero>();
        servicios.AddScoped<AsignarSubcuentaTercero>();
        servicios.AddScoped<CambiarLongitudSubcuenta>();
        servicios.AddScoped<GenerarAsientoCompra>();

        // Cola de contabilización: documentos pendientes + panel del contable.
        // El resolutor de cuentas aplica las reglas configuradas (familia / tipo de tercero /
        // combinación); si ninguna encaja usa la cuenta genérica de ingresos/gastos.
        servicios.AddScoped<IResolverCuentas, ResolverCuentasReglas>();
        servicios.AddScoped<ListarReglasContabilizacion>();
        servicios.AddScoped<GuardarReglaContabilizacion>();
        servicios.AddScoped<EliminarReglaContabilizacion>();
        servicios.AddScoped<PosterDocumento>();
        servicios.AddScoped<ProponerAsientoPendiente>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IConsultaPlanContable, ConsultaPlanContable>();
        servicios.AddScoped<EncolarDocumento>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IColaContabilizacion>(sp => sp.GetRequiredService<EncolarDocumento>());
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IReversionContable, ReversionDocumento>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.ICotejoContable, CotejoContable>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IPlanCuentasTesoreria, PlanCuentasTesoreria>();
        servicios.AddScoped<ObtenerAsientoDeDocumento>();
        servicios.AddScoped<ObtenerConfigContabilidad>();
        servicios.AddScoped<CambiarContabilizacionAutomatica>();
        servicios.AddScoped<CambiarContabilizarAlbaranes>();
        servicios.AddScoped<CambiarContabilizarTesoreria>();
        servicios.AddScoped<CambiarPermitirDescuadres>();
        servicios.AddScoped<CambiarRaicesTercero>();
        servicios.AddScoped<ListarPendientesContabilizar>();
        servicios.AddScoped<CambiarFechaRegistro>();
        servicios.AddScoped<CambiarCuentaResultadoPendiente>();
        servicios.AddScoped<ListarCuentasGasto>();
        servicios.AddScoped<ContabilizarPendientes>();
        servicios.AddScoped<IRepositorioRegularizaciones, RepositorioRegularizaciones>();
        servicios.AddScoped<RegularizarExistencias>();
        servicios.AddScoped<IRepositorioPlastico, RepositorioPlastico>();
        servicios.AddScoped<FuentesPlastico>();
        servicios.AddScoped<AsientosPlastico>();
        servicios.AddScoped<DeclararPlastico>();
        servicios.AddScoped<GestionApuntesPlastico>();

        // Sustituye al contabilizador por defecto (Recepción): ahora decide según el modo de la
        // empresa (Simple = solo gasto; Completo = gasto + asiento de partida doble).
        servicios.AddScoped<IContabilizador, ContabilizadorSegunModo>();

        return servicios;
    }
}
