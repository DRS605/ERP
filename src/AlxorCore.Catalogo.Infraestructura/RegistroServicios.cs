using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AlxorCore.Catalogo.Infraestructura;

/// <summary>Composición del módulo Catálogo.</summary>
public static class RegistroServicios
{
    public const string CadenaConexion = "AlxorCore";

    public static IServiceCollection AgregarModuloCatalogo(this IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        var conexion = configuracion.GetConnectionString(CadenaConexion)
            ?? throw new InvalidOperationException($"Falta la cadena de conexión «{CadenaConexion}».");

        servicios.AddScoped<InterceptorEmpresa>();
        servicios.AddDbContext<CatalogoDbContext>((sp, opciones) =>
            opciones
                .UseNpgsql(conexion, npgsql =>
                    npgsql.MigrationsHistoryTable("__historial_migraciones", CatalogoDbContext.Esquema))
                .AddInterceptors(sp.GetRequiredService<InterceptorEmpresa>()));

        servicios.AddScoped<RecalculoDeCompuestos>();
        servicios.AddScoped<IUnidadDeTrabajoCatalogo, UnidadDeTrabajoCatalogo>();
        servicios.AddScoped<RepositorioProductos>();
        servicios.AddScoped<IRepositorioProductos>(sp => sp.GetRequiredService<RepositorioProductos>());
        servicios.AddScoped<IConsultaProductos>(sp => sp.GetRequiredService<RepositorioProductos>());
        servicios.AddScoped<IArticulosPlastico>(sp => sp.GetRequiredService<RepositorioProductos>());
        servicios.AddScoped<IFotosArticulos>(sp => sp.GetRequiredService<RepositorioProductos>());
        servicios.AddScoped<IConsultaArticulosValorables, ConsultaArticulosValorables>();
        servicios.AddScoped<RepositorioHistoricoPrecios>();
        servicios.AddScoped<IRepositorioHistoricoPrecios>(sp => sp.GetRequiredService<RepositorioHistoricoPrecios>());
        servicios.AddScoped<IConsultaHistoricoPrecios>(sp => sp.GetRequiredService<RepositorioHistoricoPrecios>());
        servicios.AddScoped<RepositorioTiposIva>();
        servicios.AddScoped<IRepositorioTiposIva>(sp => sp.GetRequiredService<RepositorioTiposIva>());
        servicios.AddScoped<IResolverIvaEmpresa>(sp => sp.GetRequiredService<RepositorioTiposIva>());
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IResolverIvaBasico>(sp => sp.GetRequiredService<RepositorioTiposIva>());
        servicios.AddScoped<ICatalogoIvaEmpresa, CatalogoIvaEmpresa>();
        servicios.AddScoped<ListarImpuestos>();
        servicios.AddScoped<ListarTiposIva>();
        servicios.AddScoped<AnadirTiposCanarias>();
        servicios.AddScoped<IIvaPorClase, IvaPorClase>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IConsultaUsoIva, ConsultaUsoIva>();
        servicios.AddScoped<CrearTipoIva>();
        servicios.AddScoped<ActualizarTipoIva>();
        servicios.AddScoped<IRepositorioTiposImpositivos, RepositorioTiposImpositivos>();
        servicios.AddScoped<ListarTiposImpositivos>();
        servicios.AddScoped<CrearTipoImpositivo>();
        servicios.AddScoped<ActualizarTipoImpositivo>();
        servicios.AddScoped<EliminarTipoImpositivo>();
        servicios.AddScoped<ResolverTipoImpositivo>();
        servicios.AddScoped<IRepositorioUnidadesMedida, RepositorioUnidadesMedida>();
        servicios.AddScoped<MaestroUnidades>();
        servicios.AddScoped<IRepositorioMarcas, RepositorioMarcas>();
        servicios.AddScoped<MaestroMarcas>();
        servicios.AddScoped<IRepositorioMercancias, RepositorioMercancias>();
        servicios.AddScoped<MaestroMercancias>();
        servicios.AddScoped<ImportarMercancias>();
        servicios.AddScoped<IRepositorioPeligrosas, RepositorioPeligrosas>();
        servicios.AddScoped<MaestroPeligrosas>();
        servicios.AddScoped<CalculoExpedicion>();
        servicios.AddScoped<ImportarPeligrosas>();
        servicios.AddScoped<LeerCodigoArticulo>();
        servicios.AddScoped<IRepositorioCaracteristicas, RepositorioCaracteristicas>();
        servicios.AddScoped<ListarCaracteristicas>();
        servicios.AddScoped<CrearCaracteristica>();
        servicios.AddScoped<ActualizarCaracteristica>();
        servicios.AddScoped<BajasCaracteristicas>();
        servicios.AddScoped<CaracteristicasDeArticulo>();
        servicios.AddScoped<LeerFiltrosCaracteristicas>();
        servicios.AddScoped<RepositorioFamilias>();
        servicios.AddScoped<IRepositorioFamilias>(sp => sp.GetRequiredService<RepositorioFamilias>());
        servicios.AddScoped<IConsultaFamilias>(sp => sp.GetRequiredService<RepositorioFamilias>());

        servicios.AddScoped<PreparadorArticulos>();
        servicios.AddScoped<CrearProducto>();
        servicios.AddScoped<EditorDeFichas>();
        servicios.AddScoped<ImportarProductos>();
        servicios.AddScoped<ModificarArticulos>();
        servicios.AddScoped<ActualizarProducto>();
        servicios.AddScoped<EstablecerNivelesStock>();
        servicios.AddScoped<IRepositorioProveedoresArticulo, RepositorioProveedoresArticulo>();
        servicios.AddScoped<ProveedoresDeArticulo>();
        servicios.AddScoped<CondicionesCompra>();
        servicios.AddScoped<PreciosDeCompra>();
        servicios.AddScoped<ConceptosPorArticulo>();
        servicios.AddScoped<TarifasDeCompra>();
        servicios.AddScoped<CalculoDeTarifa>();
        servicios.AddScoped<PreciosDeFicha>();
        servicios.AddScoped<ImportacionDeTarifa>();
        servicios.AddScoped<ListarProductos>();
        servicios.AddScoped<BuscarProductos>();
        servicios.AddScoped<ObtenerProducto>();
        servicios.AddScoped<DefinirComposicion>();
        servicios.AddScoped<ObtenerComposicion>();
        servicios.AddScoped<UsosDeComponente>();
        servicios.AddScoped<CrearVariante>();
        servicios.AddScoped<BajasArticulos>();
        servicios.AddScoped<ImagenesArticulo>();
        servicios.AddScoped<ListarVariantes>();
        servicios.AddScoped<ListarHistoricoPrecios>();
        servicios.AddScoped<RegistrarMovimientoStock>();
        servicios.AddScoped<ListarMovimientosStock>();
        servicios.AddScoped<CrearFamilia>();
        servicios.AddScoped<ActualizarFamilia>();
        servicios.AddScoped<BajasFamilias>();
        servicios.AddScoped<ArticulosDeFamilia>();
        servicios.AddScoped<ListarFamilias>();
        servicios.AddScoped<ListarArbolFamilias>();

        servicios.AddScoped<RepositorioCuentasArticulo>();
        servicios.AddScoped<IRepositorioCuentasArticulo>(sp => sp.GetRequiredService<RepositorioCuentasArticulo>());
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.ICuentasArticulo>(sp => sp.GetRequiredService<RepositorioCuentasArticulo>());
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.ICentrosArticulo>(sp => sp.GetRequiredService<RepositorioCuentasArticulo>());
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.ImputacionCentros>();
        servicios.AddScoped<CuentasDeArticulo>();

        servicios.AddScoped<IRepositorioTarifas, RepositorioTarifas>();
        servicios.AddScoped<MaestroTarifas>();
        servicios.AddScoped<PreciosDeTarifa>();
        servicios.AddScoped<CambiosDePrecio>();
        servicios.AddScoped<PreciosDeVenta>();
        servicios.AddScoped<PreciosEspeciales>();
        servicios.AddScoped<IRepositorioReferenciasCliente, RepositorioReferenciasCliente>();
        servicios.AddScoped<ReferenciasDeCliente>();
        servicios.AddScoped<ReferenciasParaVender>();

        return servicios;
    }
}
