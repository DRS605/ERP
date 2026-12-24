using AlxorCore.Informes.Aplicacion;
using Microsoft.Extensions.DependencyInjection;

namespace AlxorCore.Informes.Infraestructura;

/// <summary>Composición del módulo Informes (solo casos de uso de lectura).</summary>
public static class RegistroServicios
{
    public static IServiceCollection AgregarModuloInformes(this IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        servicios.AddScoped<ObtenerDashboard>();
        servicios.AddScoped<GenerarLibroIva>();
        servicios.AddScoped<GenerarSii>();
        servicios.AddScoped<GenerarResumenesFiscales>();
        servicios.AddScoped<GenerarDeclaracionAnual>();
        servicios.AddScoped<GenerarRetencionesIrpf>();
        servicios.AddScoped<GenerarModelo349>();
        servicios.AddScoped<GenerarBeneficio>();
        servicios.AddScoped<GenerarCierreCaja>();
        servicios.AddScoped<GenerarVentasPorCliente>();
        servicios.AddScoped<GenerarVentasPorArticulo>();
        servicios.AddScoped<GenerarMargenPorCliente>();
        servicios.AddScoped<GenerarMargenPorComercial>();
        servicios.AddScoped<GenerarCuadroMandoComercial>();
        servicios.AddScoped<GenerarResumenPortal>();
        servicios.AddScoped<GenerarComprasPorProveedor>();
        servicios.AddScoped<InformesDeAlmacen>();
        servicios.AddScoped<GenerarRotacionStock>();
        servicios.AddScoped<GenerarComparativaMensual>();
        servicios.AddScoped<GenerarInformePorActividad>();
        servicios.AddScoped<GenerarExtractoTercero>();
        servicios.AddScoped<ConsultarActividadTerceros>();
        servicios.AddScoped<GenerarAgingCartera>();
        servicios.AddScoped<GenerarPeriodoMedio>();
        servicios.AddScoped<GenerarAnalisisAbc>();
        servicios.AddScoped<GenerarComparativaInteranual>();
        servicios.AddScoped<GenerarCarteraVencimientos>();
        servicios.AddScoped<GenerarCarteraPagos>();
        servicios.AddScoped<GenerarComisionesComerciales>();
        servicios.AddScoped<ConsultarSituacionTerceros>();
        servicios.AddScoped<ConsultarInformeRiesgoClientes>();
        servicios.AddScoped<ConsultarListadoTerceros>();
        servicios.AddScoped<ConsultarPreciosCompra>();
        servicios.AddScoped<ConsultarPreciosVenta>();
        servicios.AddScoped<ConsultarCambiosPrecio>();
        servicios.AddScoped<ConsultarCostesArticulo>();
        servicios.AddScoped<ConsultarMargenes>();
        servicios.AddScoped<ConsultarCargosAcreedor>();
        servicios.AddScoped<ConsultarDocumentosPendientes>();
        servicios.AddScoped<PrepararEtiquetasArticulos>();
        servicios.AddScoped<ConsultarCodigosBarras>();
        servicios.AddScoped<PrepararCatalogo>();
        servicios.AddScoped<GenerarTrazabilidadLote>();
        servicios.AddScoped<ConsultarExistencias>();

        return servicios;
    }
}
