using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>Composición del módulo Facturación.</summary>
public static class RegistroServicios
{
    public const string CadenaConexion = "AlxorCore";

    public static IServiceCollection AgregarModuloFacturacion(this IServiceCollection servicios, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        var conexion = configuracion.GetConnectionString(CadenaConexion)
            ?? throw new InvalidOperationException($"Falta la cadena de conexión «{CadenaConexion}».");

        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IPendientesDePeriodo, PendientesDeVentas>();
        servicios.AddScoped<InterceptorEmpresa>();
        servicios.AddDbContext<FacturacionDbContext>((sp, opciones) =>
            opciones
                .UseNpgsql(conexion, npgsql =>
                    npgsql.MigrationsHistoryTable("__historial_migraciones", FacturacionDbContext.Esquema))
                .AddInterceptors(sp.GetRequiredService<InterceptorEmpresa>()));

        servicios.AddScoped<IUnidadDeTrabajoFacturacion>(sp => sp.GetRequiredService<FacturacionDbContext>());
        servicios.AddScoped<RepositorioFacturas>();
        servicios.AddScoped<IRepositorioFacturas>(sp => sp.GetRequiredService<RepositorioFacturas>());
        servicios.AddScoped<IConsultaFacturas>(sp => sp.GetRequiredService<RepositorioFacturas>());
        servicios.AddScoped<IConsultaSugerenciasVenta>(sp => sp.GetRequiredService<RepositorioFacturas>());
        servicios.AddScoped<IRepositorioRegistros, RepositorioRegistros>();
        servicios.AddScoped<RegistradorFacturas>();
        servicios.AddScoped<RepositorioVerifactu>();
        servicios.AddScoped<IRepositorioVerifactu>(sp => sp.GetRequiredService<RepositorioVerifactu>());
        servicios.AddScoped<IConsultaVerifactu>(sp => sp.GetRequiredService<RepositorioVerifactu>());
        servicios.AddScoped<GestionVerifactu>();
        servicios.AddScoped<AlxorCore.Organizacion.Aplicacion.CasosDeUso.IReglasModalidadFacturacion>(sp => sp.GetRequiredService<GestionVerifactu>());
        servicios.AddScoped<RemitirRegistros>();
        servicios.AddSingleton<IServicioAeat, ClienteAeat>();
        servicios.AddSingleton(sp => sp.GetRequiredService<IConfiguration>().GetSection(OpcionesVerifactu.Seccion).Get<OpcionesVerifactu>() ?? new OpcionesVerifactu());
        servicios.AddScoped<SugerirArticulosDeCliente>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IDemandaVentas, ConsultaDemandaVentas>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IMovimientosPrevistos, ConsultaDemandaVentas>();
        servicios.AddScoped<IConsultaEmbudoVentas, ConsultaEmbudoVentas>();
        servicios.AddScoped<IConsultaDocumentosCliente, ConsultaDocumentosCliente>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IAsignacionVentas, AsignacionVentas>();

        // Bandeja de salida (outbox transaccional): atomicidad entre emitir factura y encolar su
        // contabilización, con despacho y reintento.
        servicios.AddScoped<IRepositorioSalida, RepositorioSalida>();
        servicios.AddScoped<EncolarSalida>();
        servicios.AddScoped<DespacharSalida>();

        servicios.AddScoped<IRepositorioCargosDefecto, RepositorioCargosDefecto>();
        servicios.AddScoped<GestionCargosDefecto>();
        servicios.AddScoped<IRepositorioSolicitudFactura, RepositorioSolicitudFactura>();
        servicios.AddScoped<LineasDeVenta>();
        servicios.AddScoped<CargosDeVenta>();
        servicios.AddScoped<PreverCargos>();
        servicios.AddScoped<PlasticoEnVentas>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IVentasPlastico, VentasPlastico>();
        servicios.AddScoped<CuentasDeCobro>();
        servicios.AddScoped<NumeracionFacturas>();
        servicios.AddScoped<INumerosUsados, NumerosDeVentas>();
        servicios.AddScoped<IUsosDeSerie, NumerosDeVentas>();
        servicios.AddScoped<EmitirFactura>();
        servicios.AddScoped<CalculoPendienteFacturar>();
        servicios.AddScoped<ControlRiesgoVenta>();
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IAplicadorResolucionAprobacion, AplicadorResolucionFacturas>();
        servicios.AddScoped<ConsultaFacturaPorAprobar>();
        servicios.AddScoped<NuevaFactura>();
        servicios.AddScoped<EmitirTicket>();
        servicios.AddScoped<IRepositorioTicketsAparcados, RepositorioTicketsAparcados>();
        servicios.AddScoped<TicketsAparcados>();
        servicios.AddScoped<ArticulosMostrador>();
        servicios.AddScoped<IConsultaMostrador, ConsultaMostrador>();
        servicios.AddScoped<CanjearTickets>();
        servicios.AddScoped<IConsultaTicketsCanjeables, ConsultaTicketsCanjeables>();
        servicios.AddScoped<EmitirRectificativa>();
        servicios.AddScoped<RecuperarIvaImpagado>();
        servicios.AddScoped<SeguimientoDeImpagos>();
        servicios.AddScoped<AnularFactura>();
        servicios.AddScoped<ListarFacturas>();
        servicios.AddScoped<BuscarFacturas>();
        servicios.AddScoped<ObtenerFactura>();
        servicios.AddScoped<GestionFacturas>();
        servicios.AddScoped<IConsultaListaFacturas, ConsultaListaFacturas>();
        servicios.AddScoped<IConsultaCargosAcreedor, ConsultaCargosAcreedor>();

        // Facturación automática periódica.
        servicios.AddScoped<IRepositorioFacturasRecurrentes, RepositorioFacturasRecurrentes>();
        servicios.AddScoped<CalculoPeriodicas>();
        servicios.AddScoped<EdicionPeriodicas>();
        servicios.AddScoped<GestionPeriodicas>();
        servicios.AddScoped<EmitirFacturaRecurrente>();
        servicios.AddScoped<EmitirFacturasRecurrentesVencidas>();
        servicios.AddScoped<SeguimientoPeriodicas>();

        servicios.AddScoped<RepositorioPresupuestos>();
        servicios.AddScoped<IRepositorioPresupuestos>(sp => sp.GetRequiredService<RepositorioPresupuestos>());
        servicios.AddScoped<IConsultaPresupuestos>(sp => sp.GetRequiredService<RepositorioPresupuestos>());
        servicios.AddScoped<EdicionPresupuestos>();
        servicios.AddScoped<ListarPresupuestos>();
        servicios.AddScoped<ObtenerPresupuesto>();
        servicios.AddScoped<AceptarPresupuesto>();
        servicios.AddScoped<DecidirPresupuesto>();

        // Ciclo de venta: pedido de venta y albarán de entrega.
        servicios.AddScoped<RepositorioPedidosVenta>();
        servicios.AddScoped<IRepositorioPedidosVenta>(sp => sp.GetRequiredService<RepositorioPedidosVenta>());
        servicios.AddScoped<IConsultaPedidosVenta>(sp => sp.GetRequiredService<RepositorioPedidosVenta>());
        servicios.AddScoped<RepositorioAlbaranesVenta>();
        servicios.AddScoped<IRepositorioAlbaranesVenta>(sp => sp.GetRequiredService<RepositorioAlbaranesVenta>());
        servicios.AddScoped<IConsultaAlbaranesVenta>(sp => sp.GetRequiredService<RepositorioAlbaranesVenta>());
        servicios.AddScoped<IConsultaDestinosVenta, ConsultaDestinosVenta>();
        servicios.AddScoped<IConsultaTrazaVentas, ConsultaTrazaVentas>();
        servicios.AddScoped<ObtenerTrazaVenta>();
        servicios.AddScoped<CrearPedidoVenta>();
        servicios.AddScoped<DecidirPedidoVenta>();
        servicios.AddScoped<ListarPedidosVenta>();
        servicios.AddScoped<CarteraDePedidos>();
        servicios.AddScoped<ObtenerPedidoVenta>();
        servicios.AddScoped<CabecerasDeVenta>();
        servicios.AddScoped<TraduccionDocumentos>();
        servicios.AddScoped<PagadoresDeVenta>();
        servicios.AddScoped<MonedasDeVenta>();
        servicios.AddScoped<EdicionPedidosVenta>();
        servicios.AddScoped<PreparacionPedidos>();
        servicios.AddScoped<PresupuestosEnPedidos>();
        servicios.AddScoped<PreparacionAlbaranes>();
        servicios.AddScoped<CrearAlbaranVenta>();
        servicios.AddScoped<EmpezarAlbaran>();
        servicios.AddScoped<ListarAlbaranesVenta>();
        servicios.AddScoped<ObtenerAlbaranVenta>();
        servicios.AddScoped<TotalesDeVenta>();
        servicios.AddScoped<ContabilidadAlbaranes>();
        servicios.AddScoped<GestionAlbaranesVenta>();
        servicios.AddScoped<FacturarAlbaranesVenta>();
        servicios.AddScoped<PrepararFacturacion>();
        servicios.AddScoped<CalcularFacturasDeAlbaranes>();
        servicios.AddScoped<FacturarEnBloque>();
        servicios.AddScoped<PrepararEntregas>();
        servicios.AddScoped<EntregarEnBloque>();
        servicios.AddScoped<FacturarPedidoVenta>();
        servicios.AddScoped<FacturarProyecto>();

        // Devoluciones de los clientes.
        servicios.AddScoped<IRepositorioMotivosIncidencia, RepositorioMotivosIncidencia>();
        servicios.AddScoped<GestionMotivosIncidencia>();
        servicios.AddScoped<RepositorioDevolucionesVenta>();
        servicios.AddScoped<IRepositorioDevolucionesVenta>(sp => sp.GetRequiredService<RepositorioDevolucionesVenta>());
        servicios.AddScoped<IConsultaDevolucionesVenta>(sp => sp.GetRequiredService<RepositorioDevolucionesVenta>());
        servicios.AddScoped<OrigenesDeDevolucion>();
        servicios.AddScoped<DevolucionesDeAlbaran>();
        servicios.AddScoped<PreparacionDevoluciones>();
        servicios.AddScoped<GestionDevoluciones>();
        servicios.AddScoped<EmitirAbonoDevolucion>();
        servicios.AddScoped<AbonarDevolucion>();

        // Reclamaciones de los clientes.
        servicios.AddScoped<RepositorioReclamacionesVenta>();
        servicios.AddScoped<IRepositorioReclamacionesVenta>(sp => sp.GetRequiredService<RepositorioReclamacionesVenta>());
        servicios.AddScoped<IConsultaReclamacionesVenta>(sp => sp.GetRequiredService<RepositorioReclamacionesVenta>());
        servicios.AddScoped<CompensacionesDeReclamacion>();
        servicios.AddScoped<GestionReclamaciones>();
        servicios.AddScoped<EmitirAbonoReclamacion>();
        servicios.AddScoped<CompensarReclamacion>();

        // Carta de porte (documento de control del transporte).
        servicios.AddScoped<RepositorioCartasPorte>();
        servicios.AddScoped<IRepositorioCartasPorte>(sp => sp.GetRequiredService<RepositorioCartasPorte>());
        servicios.AddScoped<IConsultaCartasPorte>(sp => sp.GetRequiredService<RepositorioCartasPorte>());
        servicios.AddScoped<ResolutorCartaPorte>();
        servicios.AddScoped<LineasCartaPorte>();
        servicios.AddScoped<CartaDesdeDocumentos>();
        servicios.AddScoped<CrearCartaPorte>();
        servicios.AddScoped<ProponerCartaPorte>();
        servicios.AddScoped<ActualizarCartaPorte>();
        servicios.AddScoped<AnularCartaPorte>();
        servicios.AddScoped<ListarCartasPorte>();
        servicios.AddScoped<ObtenerCartaPorte>();
        servicios.AddScoped<FicherosDeca>();
        servicios.AddScoped<EmitirDeca>();
        servicios.AddScoped<DescargarDeca>();

        // Liquidaciones de comisiones de comerciales y agentes (la factura del agente es un gasto).
        servicios.AddScoped<RepositorioLiquidacionesComisiones>();
        servicios.AddScoped<IRepositorioLiquidacionesComisiones>(sp => sp.GetRequiredService<RepositorioLiquidacionesComisiones>());
        servicios.AddScoped<AlxorCore.Nucleo.Aplicacion.IOrigenGasto, OrigenGastoComisiones>();

        return servicios;
    }
}
