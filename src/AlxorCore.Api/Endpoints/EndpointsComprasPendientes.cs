using AlxorCore.Api.Comun;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Api.Endpoints;

/// <summary>Líneas de pedido de compra por recibir, albaranes por facturar y devoluciones por compensar, con filtros, agrupaciones, impreso y hoja de cálculo.</summary>
public static class EndpointsComprasPendientes
{
    public static IEndpointRouteBuilder MapearComprasPendientes(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var grupo = rutas.MapGroup("/informes/compras-pendientes").WithTags("Informes");

        RutasPendientes.Mapear<Lector, Filtro, LineaPorRecibir, SituacionLineaPorRecibir>(grupo, "pedidos",
            (lector, q, situacion, ct) => lector.LeerAsync(q, (caso, e, f) => caso.PedidosAsync(e, f, situacion, ct)), NombrePendientes.De,
            ImpresoComprasPendientes.Pedidos, ImpresoComprasPendientes.CsvPedidos,
            "Líneas de los pedidos de compra pendientes de recibir, con su fecha prevista y los días de retraso. También lo facturado antes de recibirse.", "pedidos-compra");
        RutasPendientes.Mapear<Lector, Filtro, AlbaranPorFacturar, SituacionAlbaranPorFacturar>(grupo, "albaranes",
            (lector, q, situacion, ct) => lector.LeerAsync(q, (caso, e, f) => caso.AlbaranesAsync(e, f, situacion, ct)), NombrePendientes.De,
            ImpresoComprasPendientes.Albaranes, ImpresoComprasPendientes.CsvAlbaranes,
            "Albaranes de compra pendientes de facturar, con el importe que falta, el plazo legal del proveedor para emitir la factura y si están contabilizados.", "albaranes-compra");
        RutasPendientes.Mapear<Lector, Filtro, DevolucionSinCompensar, SituacionDevolucionPendiente>(grupo, "devoluciones",
            (lector, q, situacion, ct) => lector.LeerAsync(q, (caso, e, f) => caso.DevolucionesAsync(e, f, situacion, ct)), NombrePendientes.De,
            ImpresoComprasPendientes.Devoluciones, ImpresoComprasPendientes.CsvDevoluciones,
            "Devoluciones a proveedor pendientes de salir, de abonar o de reponer.", "devoluciones-compra");

        grupo.MapGet("/cotejo", async (IContextoEmpresa contexto, ConsultarComprasPendientes caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? Results.Ok(await caso.CotejarAsync(empresaId, ct).ConfigureAwait(false)) : ResultadosHttp.AProblema(RutasPendientes.SinEmpresa))
            .WithSummary("Saldo de la cuenta de facturas pendientes de recibir (4009) frente a los albaranes por facturar. Null si la empresa no contabiliza los albaranes.")
            .Produces<CotejoDeAlbaranes>()
            .RequierePermiso(Permisos.InformeLeer);
        return rutas;
    }

    internal sealed record Filtro(DateOnly? Desde, DateOnly? Hasta, Guid? Proveedor, Guid? Comprador, Guid? Almacen, string? Texto, AgrupacionPendientes? Agrupar);

    internal sealed class Lector(IContextoEmpresa contexto, ConsultarComprasPendientes caso, IConsultaProveedores proveedores, IUsuariosDeEmpresa usuarios, IConsultaAlmacenes almacenes) : ILectorPendientes<Filtro>
    {
        public Guid EmpresaId => contexto.EmpresaId!.Value;

        public async Task<Resultado<InformePendientes<T>>> LeerAsync<T>(Filtro q, Func<ConsultarComprasPendientes, Guid, FiltroComprasPendientes, Task<Resultado<InformePendientes<T>>>> consulta) =>
            contexto.EmpresaId is { } empresaId
                ? await consulta(caso, empresaId, new FiltroComprasPendientes(q.Desde, q.Hasta, q.Proveedor, q.Comprador, q.Almacen, q.Texto, q.Agrupar)).ConfigureAwait(false)
                : Resultado.Fallo<InformePendientes<T>>(RutasPendientes.SinEmpresa);

        public async Task<string> DescribirAsync(Filtro q, string? situacion, CancellationToken ct) => RutasPendientes.Juntar(
            situacion,
            RutasPendientes.Fecha("Desde", q.Desde),
            RutasPendientes.Fecha("Hasta", q.Hasta),
            q.Proveedor is { } proveedor ? $"Proveedor: {(await proveedores.ObtenerAsync(proveedor, ct).ConfigureAwait(false))?.Nombre}" : null,
            q.Comprador is { } comprador ? $"Comprador: {(await usuarios.NombresAsync([comprador], ct).ConfigureAwait(false)).GetValueOrDefault(comprador)}" : null,
            q.Almacen is { } almacen ? $"Almacén: {await almacenes.NombreAsync(almacen, ct).ConfigureAwait(false)}" : null,
            RutasPendientes.Texto(q.Texto));
    }
}
