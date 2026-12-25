using AlxorCore.Persistencia;
using AlxorCore.Terceros.Aplicacion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AlxorCore.Terceros.Infraestructura;

/// <summary>Composición del módulo Terceros.</summary>
public static class RegistroServicios
{
    public const string CadenaConexion = "AlxorCore";

    public static IServiceCollection AgregarModuloTerceros(this IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        var conexion = configuracion.GetConnectionString(CadenaConexion)
            ?? throw new InvalidOperationException($"Falta la cadena de conexión «{CadenaConexion}».");

        servicios.AddScoped<InterceptorEmpresa>();
        servicios.AddDbContext<TercerosDbContext>((sp, opciones) =>
            opciones
                .UseNpgsql(conexion, npgsql =>
                    npgsql.MigrationsHistoryTable("__historial_migraciones", TercerosDbContext.Esquema))
                .AddInterceptors(sp.GetRequiredService<InterceptorEmpresa>()));

        servicios.AddScoped<IUnidadDeTrabajoTerceros>(sp => sp.GetRequiredService<TercerosDbContext>());
        servicios.AddScoped<RepositorioClientes>();
        servicios.AddScoped<IRepositorioClientes>(sp => sp.GetRequiredService<RepositorioClientes>());
        servicios.AddScoped<IConsultaClientes>(sp => sp.GetRequiredService<RepositorioClientes>());
        servicios.AddScoped<IConsultaCreditoClientes>(sp => sp.GetRequiredService<RepositorioClientes>());
        servicios.AddScoped<ObtenerCreditoCliente>();
        servicios.AddScoped<CambiarLimiteRiesgoCliente>();
        servicios.AddScoped<EstablecerAvalesCliente>();

        servicios.AddScoped<CrearCliente>();
        servicios.AddScoped<ImportarClientes>();
        servicios.AddScoped<ImportarProveedores>();
        servicios.AddScoped<ActualizarCliente>();
        servicios.AddScoped<ListarClientes>();
        servicios.AddScoped<ListarFacturadosACliente>();
        servicios.AddScoped<BuscarClientes>();
        servicios.AddScoped<ObtenerCliente>();

        servicios.AddScoped<RepositorioProveedores>();
        servicios.AddScoped<IRepositorioProveedores>(sp => sp.GetRequiredService<RepositorioProveedores>());
        servicios.AddScoped<IConsultaProveedores>(sp => sp.GetRequiredService<RepositorioProveedores>());
        servicios.AddScoped<CrearProveedor>();
        servicios.AddScoped<ActualizarProveedor>();
        servicios.AddScoped<ListarProveedores>();
        servicios.AddScoped<BuscarProveedores>();
        servicios.AddScoped<ObtenerProveedor>();

        servicios.AddScoped<RepositorioSujetos>();
        servicios.AddScoped<IRepositorioSujetos>(sp => sp.GetRequiredService<RepositorioSujetos>());
        servicios.AddScoped<IConsultaSujetos>(sp => sp.GetRequiredService<RepositorioSujetos>());
        servicios.AddScoped<CrearSujeto>();
        servicios.AddScoped<ActualizarSujeto>();
        servicios.AddScoped<ResolverOCrearSujeto>();
        servicios.AddScoped<BuscarSujetos>();
        servicios.AddScoped<ObtenerSujeto>();
        servicios.AddScoped<VincularSujetoACliente>();
        servicios.AddScoped<VincularSujetoAProveedor>();
        servicios.AddScoped<IRolesSujeto, RepositorioRolesSujeto>();
        servicios.AddScoped<IdentidadTerceros>();
        servicios.AddScoped<ListarRolesSujeto>();

        servicios.AddScoped<IRepositorioMandatos, RepositorioMandatos>();
        servicios.AddScoped<MandatosSepa>();
        servicios.AddScoped<IConsultaMandatosSepa>(sp => sp.GetRequiredService<MandatosSepa>());

        servicios.AddScoped<IRepositorioCondicionesTercero, RepositorioCondicionesTercero>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IClientesDeVenta, AdaptadorClientesDeVenta>();
        servicios.AddScoped<TarifasDeClientes>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.ICondicionesTerceros, AdaptadorCondicionesTerceros>();
        servicios.AddScoped<ObtenerCondicionesTercero>();
        servicios.AddScoped<BajasTerceros>();
        servicios.AddScoped<GuardarCondicionesTercero>();

        servicios.AddScoped<RepositorioBloqueosTercero>();
        servicios.AddScoped<IRepositorioBloqueosTercero>(sp => sp.GetRequiredService<RepositorioBloqueosTercero>());
        servicios.AddScoped<IBloqueosTercero>(sp => sp.GetRequiredService<RepositorioBloqueosTercero>());
        servicios.AddScoped<CrearBloqueoTercero>();
        servicios.AddScoped<ListarBloqueosTercero>();
        servicios.AddScoped<LevantarBloqueoTercero>();
        servicios.AddScoped<ModificarBloqueoTercero>();
        servicios.AddScoped<ListarBloqueosVigentes>();
        servicios.AddScoped<ControlBloqueosTercero>();
        servicios.AddScoped<ProveedoresParaPedir>();

        servicios.AddScoped<RepositorioContactabilidad>();
        servicios.AddScoped<IRepositorioContactabilidad>(sp => sp.GetRequiredService<RepositorioContactabilidad>());
        servicios.AddScoped<IConsultaCuentasTerceros>(sp => sp.GetRequiredService<RepositorioContactabilidad>());
        servicios.AddScoped<IConsultaContactabilidad>(sp => sp.GetRequiredService<RepositorioContactabilidad>());
        servicios.AddScoped<DireccionesSujeto>();
        servicios.AddScoped<ContactosSujeto>();
        servicios.AddScoped<CuentasBancariasSujeto>();
        servicios.AddScoped<EmailsSujeto>();
        servicios.AddScoped<ContactabilidadSujeto>();
        servicios.AddScoped<DestinatariosTercero>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IDestinatariosCorreo>(sp => sp.GetRequiredService<DestinatariosTercero>());

        servicios.AddScoped<IRepositorioCategoriasTercero, RepositorioCategoriasTercero>();
        servicios.AddScoped<ListarCategoriasTercero>();
        servicios.AddScoped<CrearCategoriaTercero>();
        servicios.AddScoped<ActualizarCategoriaTercero>();
        servicios.AddScoped<EliminarCategoriaTercero>();
        servicios.AddScoped<ObtenerCategoriaTercero>();
        servicios.AddScoped<UsoCategoriaTercero>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IConsultaTiposTercero, ConsultaTiposTercero>();

        servicios.AddScoped<IRepositorioComerciales, RepositorioComerciales>();
        servicios.AddScoped<ListarComerciales>();
        servicios.AddScoped<ObtenerComercial>();
        servicios.AddScoped<FichaComerciales>();
        servicios.AddScoped<BajasComerciales>();
        servicios.AddScoped<ClientesComercial>();
        servicios.AddScoped<SiguienteCodigoComercial>();

        servicios.AddScoped<RepositorioAgricultores>();
        servicios.AddScoped<IRepositorioAgricultores>(sp => sp.GetRequiredService<RepositorioAgricultores>());
        servicios.AddScoped<IConsultaAgricultores>(sp => sp.GetRequiredService<RepositorioAgricultores>());
        servicios.AddScoped<CrearAgricultor>();
        servicios.AddScoped<ActualizarAgricultor>();
        servicios.AddScoped<ListarAgricultores>();
        servicios.AddScoped<BuscarAgricultores>();
        servicios.AddScoped<ObtenerAgricultor>();
        servicios.AddScoped<BajasAgricultores>();
        servicios.AddScoped<ProveedorAgricultor>();

        servicios.AddScoped<IRepositorioZonasReparto, RepositorioZonasReparto>();
        servicios.AddScoped<IRepositorioEntidadesBancarias, RepositorioEntidadesBancarias>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IEntidadesBancarias, ServicioEntidadesBancarias>();
        servicios.AddScoped<MaestroEntidadesBancarias>();
        servicios.AddScoped<ListarZonasReparto>();
        servicios.AddScoped<ObtenerZonaReparto>();
        servicios.AddScoped<CrearZonaReparto>();
        servicios.AddScoped<ActualizarZonaReparto>();
        servicios.AddScoped<EliminarZonaReparto>();

        servicios.AddScoped<IRepositorioTransportistas, RepositorioTransportistas>();
        servicios.AddScoped<ListarTransportistas>();
        servicios.AddScoped<ObtenerTransportista>();
        servicios.AddScoped<FichaTransportistas>();
        servicios.AddScoped<BajasTransportistas>();
        servicios.AddScoped<UsoTransportistas>();
        servicios.AddScoped<SiguienteCodigoTransportista>();
        servicios.AddScoped<PropuestaTransportista>();
        servicios.AddScoped<DetallesDeCargos>();

        return servicios;
    }
}
