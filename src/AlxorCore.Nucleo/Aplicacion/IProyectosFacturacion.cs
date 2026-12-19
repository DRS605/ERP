using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Datos de un proyecto necesarios para facturarlo: cliente, costes por tipo y si ya está facturado.</summary>
public sealed record ProyectoFacturableDto(
    Guid? ClienteId, string Nombre, string Estado, bool YaFacturado,
    decimal CosteManoObra, decimal CosteMateriales, decimal CosteGastos);

/// <summary>
/// Puerto para facturar un proyecto desde Facturación sin acoplarse al módulo Proyectos: este expone los
/// datos facturables y recibe el enlace de la factura emitida (para calcular el margen). Lo implementa
/// Proyectos.
/// </summary>
public interface IProyectosFacturacion
{
    Task<ProyectoFacturableDto?> ObtenerFacturableAsync(Guid empresaId, Guid proyectoId, CancellationToken ct = default);

    /// <summary>Enlaza la factura emitida al proyecto y registra el ingreso (base facturada).</summary>
    Task<Resultado> MarcarFacturadoAsync(Guid empresaId, Guid proyectoId, Guid facturaId, decimal importeBase, CancellationToken ct = default);

    /// <summary>
    /// La factura se anuló: el proyecto que se facturó con ella vuelve a quedar sin facturar (se puede
    /// facturar de nuevo y su margen deja de contar ese ingreso). Sin proyecto con esa factura, no hace nada.
    /// </summary>
    Task LiberarFacturaAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default);
}
