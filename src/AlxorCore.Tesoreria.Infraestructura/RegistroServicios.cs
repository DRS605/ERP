using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Persistencia;
using AlxorCore.Tesoreria.Aplicacion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AlxorCore.Tesoreria.Infraestructura;

/// <summary>Composición del módulo Tesorería.</summary>
public static class RegistroServicios
{
    public const string CadenaConexion = "AlxorCore";

    public static IServiceCollection AgregarModuloTesoreria(this IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        var conexion = configuracion.GetConnectionString(CadenaConexion)
            ?? throw new InvalidOperationException($"Falta la cadena de conexión «{CadenaConexion}».");

        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IPendientesDePeriodo, PendientesDeCajas>();
        servicios.AddScoped<InterceptorEmpresa>();
        servicios.AddDbContext<TesoreriaDbContext>((sp, opciones) =>
            opciones
                .UseNpgsql(conexion, npgsql =>
                    npgsql.MigrationsHistoryTable("__historial_migraciones", TesoreriaDbContext.Esquema))
                .AddInterceptors(sp.GetRequiredService<InterceptorEmpresa>()));

        servicios.AddScoped<IUnidadDeTrabajoTesoreria, UnidadDeTrabajoTesoreria>();
        servicios.AddScoped<IRepositorioOperaciones, RepositorioOperaciones>();
        servicios.AddScoped<INumerosUsados, NumerosDeTesoreria>();
        servicios.AddScoped<LectorDocumentos>();
        servicios.AddScoped<OperacionesAutomaticas>();
        servicios.AddScoped<AsientosDeTesoreria>();
        servicios.AddScoped<GestionOperaciones>();
        servicios.AddScoped<ILectorCartera, LectorCartera>();
        servicios.AddScoped<ConsultarCartera>();
        servicios.AddScoped<RepositorioMovimientos>();
        servicios.AddScoped<IRepositorioMovimientos>(sp => sp.GetRequiredService<RepositorioMovimientos>());
        servicios.AddScoped<IConsultaTesoreria>(sp => sp.GetRequiredService<RepositorioMovimientos>());

        servicios.AddScoped<IRepositorioPrevisiones, RepositorioPrevisiones>();

        servicios.AddScoped<IRepositorioCajas, RepositorioCajas>();
        servicios.AddScoped<IUsosDeSerie, SeriesDeCajas>();
        servicios.AddScoped<GestionCajas>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.ICajasMostrador>(sp => sp.GetRequiredService<GestionCajas>());
        servicios.AddScoped<RegistrarCobro>();
        servicios.AddScoped<SaldosAFavor>();
        servicios.AddScoped<SaldosDeProveedor>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IAbonosDeProveedor>(sp => sp.GetRequiredService<SaldosDeProveedor>());
        servicios.AddScoped<DevolucionEnMostrador>();
        servicios.AddScoped<IvaDeImpagados>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.ICompensacionAbonos>(sp => sp.GetRequiredService<SaldosAFavor>());
        servicios.AddScoped<ListarDiferenciasCambio>();
        servicios.AddScoped<DeshacerMovimiento>();
        servicios.AddScoped<RegistrarPago>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IConsultaPagosDocumento, ConsultaPagosDocumento>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IReasignacionCobros, ReasignacionCobros>();
        servicios.AddScoped<IRepositorioCarteraInicial, RepositorioCarteraInicial>();
        servicios.AddScoped<CrearPartidaCartera>();
        servicios.AddScoped<ListarCarteraInicial>();
        servicios.AddScoped<RegistrarMovimientoCartera>();
        servicios.AddScoped<EliminarPartidaCartera>();
        servicios.AddScoped<IRepositorioFinanciacion, RepositorioFinanciacion>();
        servicios.AddScoped<CrearFinanciacion>();
        servicios.AddScoped<ListarFinanciaciones>();
        servicios.AddScoped<ObtenerCuadroAmortizacion>();
        servicios.AddScoped<RegistrarCuota>();
        servicios.AddScoped<CancelarFinanciacion>();
        servicios.AddScoped<ListarCuotasPendientes>();
        servicios.AddScoped<IRepositorioCuentasBancarias, RepositorioCuentasBancarias>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IConsultaCuentasPropias, ConsultaCuentasPropias>();
        servicios.AddScoped<GestionCuentasBancarias>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IPagosAutomaticos, PagosAutomaticos>();
        servicios.AddScoped<CalculoRiesgoClientes>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IConsultaRiesgo, ConsultaRiesgo>();
        servicios.AddScoped<ConsultarSaldo>();
        servicios.AddScoped<PagosDeFacturaCompra>();
        servicios.AddScoped<CrearPrevision>();
        servicios.AddScoped<ListarPrevisiones>();
        servicios.AddScoped<EliminarPrevision>();
        servicios.AddScoped<ProyectarTesoreria>();
        servicios.AddScoped<ConciliarExtracto>();
        servicios.AddScoped<IRepositorioRemesas, RepositorioRemesas>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IConsultaUsoMandatos, RepositorioRemesas>();
        servicios.AddScoped<CarteraRemesable>();
        servicios.AddScoped<GenerarRemesaAdeudos>();
        servicios.AddScoped<DeshacerRemesas>();
        servicios.AddScoped<GestionRemesas>();
        servicios.AddScoped<FacturasDeEntidad>();
        servicios.AddScoped<LiquidacionRemesas>();
        servicios.AddScoped<GenerarRemesaSepa>();
        servicios.AddScoped<OperacionesDeRemesa>();
        servicios.AddScoped<IRepositorioRemesasPago, RepositorioRemesasPago>();
        servicios.AddScoped<IRepositorioEfectos, RepositorioEfectos>();
        servicios.AddScoped<CoberturaDeEfectos>();
        servicios.AddScoped<GestionEfectos>();
        servicios.AddScoped<LiquidacionEfectos>();
        servicios.AddScoped<CarteraDePagos>();
        servicios.AddScoped<AprobacionDeRemesas>();
        servicios.AddScoped<FicherosDePago>();
        servicios.AddScoped<GestionRemesasPago>();
        servicios.AddScoped<GenerarRemesaPago>();
        servicios.AddScoped<LiquidacionRemesasPago>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IAplicadorResolucionAprobacion, AplicadorResolucionRemesasPago>();
        servicios.AddScoped<GenerarCuaderno19>();

        return servicios;
    }
}
