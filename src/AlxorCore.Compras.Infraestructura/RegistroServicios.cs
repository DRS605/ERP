using AlxorCore.Compras.Aplicacion;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AlxorCore.Compras.Infraestructura;

/// <summary>Registro de servicios del módulo Compras (solicitud → pedido → albarán → factura).</summary>
public static class RegistroServicios
{
    public const string CadenaConexion = "AlxorCore";

    public static IServiceCollection AgregarModuloCompras(this IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        var conexion = configuracion.GetConnectionString(CadenaConexion)
            ?? throw new InvalidOperationException($"Falta la cadena de conexión «{CadenaConexion}».");

        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IPendientesDePeriodo, PendientesDeCompras>();
        servicios.AddScoped<InterceptorEmpresa>();
        servicios.AddDbContext<ComprasDbContext>((sp, opciones) =>
            opciones.UseNpgsql(conexion, npgsql =>
                    npgsql.MigrationsHistoryTable("__historial_migraciones", ComprasDbContext.Esquema))
                .AddInterceptors(sp.GetRequiredService<InterceptorEmpresa>()));

        servicios.AddScoped<IUnidadDeTrabajoCompras>(sp => sp.GetRequiredService<ComprasDbContext>());
        servicios.AddScoped<IRepositorioSolicitudes, RepositorioSolicitudes>();
        servicios.AddScoped<IRepositorioPeticionesOferta, RepositorioPeticionesOferta>();
        servicios.AddScoped<IRepositorioAdjuntosCompra, RepositorioAdjuntosCompra>();
        servicios.AddScoped<IRepositorioPedidos, RepositorioPedidos>();
        servicios.AddScoped<INumerosUsados, NumerosDeCompras>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IOrigenGasto, OrigenGastoCompras>();
        servicios.AddScoped<IRepositorioAlbaranes, RepositorioAlbaranes>();
        servicios.AddScoped<IRepositorioDevolucionesCompra, RepositorioDevolucionesCompra>();
        servicios.AddScoped<IConsultaRecepciones, ConsultaRecepciones>();
        servicios.AddScoped<IRepositorioConceptosPorDefecto, RepositorioConceptosPorDefecto>();
        servicios.AddScoped<IConsultaConceptosDeTerceros, ConsultaConceptosDeTerceros>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IComprasPlastico, ComprasPlastico>();
        servicios.AddScoped<IRepositorioSalidaCompras, RepositorioSalidaCompras>();
        servicios.AddScoped<EncolarSalidaCompras>();
        servicios.AddScoped<DespacharSalidaCompras>();
        // Entrada automática al inventario al recibir albarán (requiere el módulo Inventario registrado).
        servicios.AddScoped<IEntradaInventarioCompras, EntradaInventarioCompras>();
        servicios.AddScoped<ISalidaInventarioCompras, SalidaInventarioCompras>();

        servicios.AddScoped<PrepararSolicitud>();
        servicios.AddScoped<LineasSolicitadas>();
        servicios.AddScoped<PedirSolicitudes>();
        servicios.AddScoped<DecidirSolicitud>();
        servicios.AddScoped<ConsultarSolicitudes>();
        servicios.AddScoped<ConsultarPeticionesOferta>();
        servicios.AddScoped<PrepararPeticionOferta>();
        servicios.AddScoped<SeguirPeticionOferta>();
        servicios.AddScoped<LineasAdjudicadas>();
        servicios.AddScoped<AdjudicarPeticionOferta>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.MonedasDeDocumento>();
        servicios.AddScoped<CabecerasDePedido>();
        servicios.AddScoped<LineasDePedido>();
        servicios.AddScoped<ConceptosDeCompra>();
        servicios.AddScoped<ConceptosDeLaEmpresa>();
        servicios.AddScoped<GestionConceptosPorDefecto>();
        servicios.AddScoped<PreverPedidoCompra>();
        servicios.AddScoped<CrearPedido>();
        servicios.AddScoped<ModificarPedidoCompra>();
        servicios.AddScoped<EmpezarPedidoCompra>();
        servicios.AddScoped<SeguimientoPedidos>();
        servicios.AddScoped<SugerirArticulosDeProveedor>();
        servicios.AddScoped<SugerirProveedoresDeArticulo>();
        servicios.AddScoped<ConsultarPrecioCompra>();
        servicios.AddScoped<PreciosAlRecibirPedido>();
        servicios.AddScoped<SituacionArticulos>();
        servicios.AddScoped<CalcularReposicion>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IMovimientosPrevistos, ConsultaPedidosPorLlegar>();
        servicios.AddScoped<GenerarEncargosCompra>();
        servicios.AddScoped<DecidirPedido>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IAplicadorResolucionAprobacion, AplicadorResolucionPedidos>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IAplicadorResolucionAprobacion, AplicadorResolucionSolicitudes>();
        servicios.AddScoped<ListarPedidos>();
        servicios.AddScoped<ObtenerPedido>();
        servicios.AddScoped<ObtenerAlbaranCompra>();
        servicios.AddScoped<ReglasDeAlbaranCompra>();
        servicios.AddScoped<PreparacionAlbaranCompra>();
        servicios.AddScoped<ContabilidadAlbaranesCompra>();
        servicios.AddScoped<AlmacenDeAlbaranesCompra>();
        servicios.AddScoped<CrearAlbaranCompra>();
        servicios.AddScoped<GestionAlbaranesCompra>();
        servicios.AddScoped<LiberarGastoDeCompras>();
        servicios.AddScoped<EmpezarAlbaranCompra>();
        servicios.AddScoped<PreverAlbaranCompra>();
        servicios.AddScoped<RecibirMercancia>();
        servicios.AddScoped<ConsultarPorRecibir>();
        servicios.AddScoped<ListarAlbaranesPedido>();
        servicios.AddScoped<IvaDePedido>();
        servicios.AddScoped<ProponerFacturaPedido>();
        servicios.AddScoped<FacturarPedido>();
        servicios.AddScoped<OrigenesDeFacturaCompra>();
        servicios.AddScoped<ImputacionesDeFactura>();
        servicios.AddScoped<ValoracionDesdeFactura>();
        servicios.AddScoped<CosteDeAlbaranes>();
        servicios.AddScoped<RegistrarFacturaCompra>();
        servicios.AddScoped<CorregirFacturaCompra>();
        servicios.AddScoped<PreverFacturaCompra>();
        servicios.AddScoped<ObtenerFacturaCompra>();
        servicios.AddScoped<ConceptosParaFactura>();
        servicios.AddScoped<PrepararLineasDeFactura>();
        servicios.AddScoped<EmpezarFacturaCompra>();
        servicios.AddScoped<ArticulosDeRecibida>();
        servicios.AddScoped<ProponerRecibida>();
        servicios.AddScoped<RegistrarRecibida>();
        servicios.AddScoped<EmpezarDua>();
        servicios.AddScoped<ConsultarPendienteCompras>();
        servicios.AddScoped<DevueltoDeAlbaranes>();
        servicios.AddScoped<PreparacionDevolucionCompra>();
        servicios.AddScoped<ConsultarPorDevolver>();
        servicios.AddScoped<ObtenerDevolucionCompra>();
        servicios.AddScoped<GestionDevolucionesCompra>();
        servicios.AddScoped<AdjuntosDeCompra>();
        servicios.AddScoped<AbonosDeDevolucion>();
        servicios.AddScoped<ReponerDevolucionCompra>();

        return servicios;
    }
}
