using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AlxorCore.Inventario.Infraestructura;

/// <summary>Registro de servicios del módulo Inventario (multi-almacén, ubicaciones, movimientos).</summary>
public static class RegistroServicios
{
    public const string CadenaConexion = "AlxorCore";

    public static IServiceCollection AgregarModuloInventario(this IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        var conexion = configuracion.GetConnectionString(CadenaConexion)
            ?? throw new InvalidOperationException($"Falta la cadena de conexión «{CadenaConexion}».");

        servicios.AddScoped<InterceptorEmpresa>();
        servicios.AddDbContext<InventarioDbContext>((sp, opciones) =>
            opciones.UseNpgsql(conexion, npgsql =>
                    npgsql.MigrationsHistoryTable("__historial_migraciones", InventarioDbContext.Esquema))
                .AddInterceptors(sp.GetRequiredService<InterceptorEmpresa>()));

        servicios.AddScoped<IUnidadDeTrabajoInventario>(sp => sp.GetRequiredService<InventarioDbContext>());
        servicios.AddScoped<IRepositorioAlmacenes, RepositorioAlmacenes>();
        servicios.AddScoped<IRepositorioExistencias, RepositorioExistencias>();
        servicios.AddScoped<IRepositorioReservas, RepositorioReservas>();
        servicios.AddScoped<IConsultaHuecos, ConsultaHuecos>();
        servicios.AddScoped<IRepositorioMovimientos, RepositorioMovimientos>();
        servicios.AddScoped<IRepositorioUbicacionesDefecto, RepositorioUbicacionesDefecto>();
        servicios.AddScoped<IRepositorioNivelesStock, RepositorioNivelesStock>();
        servicios.AddScoped<IRepositorioLotes, RepositorioLotes>();
        servicios.AddScoped<IRepositorioFincas, RepositorioFincas>();
        servicios.AddScoped<IRepositorioPartidas, RepositorioPartidas>();
        servicios.AddScoped<IRepositorioClasificaciones, RepositorioClasificaciones>();
        servicios.AddScoped<IRepositorioRecuentos, RepositorioRecuentos>();

        // Libro único de existencias: entradas y salidas con las reglas de lote de cada artículo, almacén por defecto y los puertos de Catálogo que lo
        // usan (stock de la ficha del artículo y descuento por ventas).
        servicios.AddScoped<AlmacenPorDefecto>();
        servicios.AddScoped<LugaresStock>();
        servicios.AddScoped<StockPorLotes>();
        servicios.AddScoped<UbicacionHabitual>();
        servicios.AddScoped<EntradasStock>();
        servicios.AddScoped<CorreccionEntradas>();
        servicios.AddScoped<SalidasStock>();
        servicios.AddScoped<DevolucionesDeClientes>();
        servicios.AddScoped<DevolucionesAProveedor>();
        servicios.AddScoped<AlxorCore.Catalogo.Aplicacion.ILibroExistencias, LibroExistencias>();
        servicios.AddScoped<AlxorCore.Catalogo.Aplicacion.IStockVentas, StockVentasInventario>();

        servicios.AddScoped<GestionAlmacenes>();
        servicios.AddScoped<GestionUbicaciones>();
        servicios.AddScoped<GestionRecuentos>();
        servicios.AddScoped<PlanificacionPicking>();
        servicios.AddScoped<MovimientosInventario>();
        servicios.AddScoped<IRepositorioConsumos, RepositorioConsumos>();
        servicios.AddScoped<IConsultaArticulosInventario, ConsultaArticulosInventario>();
        servicios.AddScoped<IRepositorioSalidaInventario, RepositorioSalidaInventario>();
        servicios.AddScoped<EncolarSalidaInventario>();
        servicios.AddScoped<DespacharSalidaInventario>();
        servicios.AddScoped<ConsumoInterno>();
        servicios.AddScoped<IRepositorioMotivosAlmacen, RepositorioMotivosAlmacen>();
        servicios.AddScoped<IRepositorioDocumentosAlmacen, RepositorioDocumentosAlmacen>();
        servicios.AddScoped<GestionMotivosAlmacen>();
        servicios.AddScoped<MovimientosDeDocumento>();
        servicios.AddScoped<RegistroTraspasos>();
        servicios.AddScoped<RegistroAlmacen>();
        servicios.AddScoped<GestionDocumentosAlmacen>();
        servicios.AddScoped<ExistenciasNegativas>();
        servicios.AddScoped<ConsultasInventario>();
        servicios.AddScoped<GestionReservas>();
        servicios.AddScoped<ListarReservas>();
        servicios.AddScoped<ConsultarDisponibilidad>();
        servicios.AddScoped<ServicioReservasStock>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IReservasStock>(sp => sp.GetRequiredService<ServicioReservasStock>());
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IStockParaEntregar, ConsultaStockParaEntregar>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IStockParaReponer, ConsultaStockParaReponer>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IMovimientosPrevistos, ConsultaStockParaReponer>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IFabricacionPlastico, FabricacionPlasticoInventario>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IConsultaAlmacenes, ConsultaAlmacenes>();
        servicios.AddScoped<UbicacionesPorDefecto>();
        servicios.AddScoped<NivelesDeStock>();
        servicios.AddScoped<TrazabilidadLote>();
        servicios.AddScoped<GestionLotes>();
        servicios.AddScoped<GestionFincas>();
        servicios.AddScoped<GestionPartidas>();
        servicios.AddScoped<ClasificarPartida>();
        servicios.AddScoped<IConsultaComposicion, ConsultaComposicionCatalogo>();
        servicios.AddScoped<MontajeArticulo>();
        servicios.AddScoped<ValoracionArticulos>();
        servicios.AddScoped<ILibroAlmacen, LibroAlmacen>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IValoracionArticulos>(sp => sp.GetRequiredService<ValoracionArticulos>());
        servicios.AddScoped<IInformeValoracion>(sp => sp.GetRequiredService<ValoracionArticulos>());
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IValoracionExistencias>(sp => sp.GetRequiredService<ValoracionArticulos>());

        return servicios;
    }
}
