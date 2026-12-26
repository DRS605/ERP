using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Api.Endpoints;

/// <summary>Presupuestos sin respuesta, líneas de pedido sin servir y albaranes sin facturar, con filtros, agrupaciones, impreso y hoja de cálculo.</summary>
public static class EndpointsDocumentosPendientes
{
    public static IEndpointRouteBuilder MapearDocumentosPendientes(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var grupo = rutas.MapGroup("/informes/documentos-pendientes").WithTags("Informes");

        RutasPendientes.Mapear<Lector, Filtro, PresupuestoPendiente, SituacionPresupuestoPendiente>(grupo, "presupuestos",
            (lector, q, situacion, ct) => lector.LeerAsync(q, (caso, e, g, f) => caso.PresupuestosAsync(e, g, f, situacion, ct)), NombrePendientes.De,
            ImpresoDocumentosPendientes.Presupuestos, ImpresoDocumentosPendientes.CsvPresupuestos,
            "Presupuestos sin respuesta o aceptados en parte, con los días que faltan para que caduquen y los que han pasado desde el envío.");
        RutasPendientes.Mapear<Lector, Filtro, PedidoPendiente, SituacionPedidoPendiente>(grupo, "pedidos",
            (lector, q, situacion, ct) => lector.LeerAsync(q, (caso, e, g, f) => caso.PedidosAsync(e, g, f, situacion, ct)), NombrePendientes.De,
            ImpresoDocumentosPendientes.Pedidos, ImpresoDocumentosPendientes.CsvPedidos,
            "Líneas de los pedidos confirmados pendientes de servir, con las existencias que cubren cada una según el orden de entrega de todos los pedidos.");
        RutasPendientes.Mapear<Lector, Filtro, AlbaranPendiente, SituacionAlbaranPendiente>(grupo, "albaranes",
            (lector, q, situacion, ct) => lector.LeerAsync(q, (caso, e, g, f) => caso.AlbaranesAsync(e, g, f, situacion, ct)), NombrePendientes.De,
            ImpresoDocumentosPendientes.Albaranes, ImpresoDocumentosPendientes.CsvAlbaranes,
            "Albaranes pendientes de facturar, con el importe que falta y el plazo legal para emitir la factura.");
        return rutas;
    }

    internal sealed record Filtro(DateOnly? Desde, DateOnly? Hasta, Guid? Cliente, Guid? Comercial, Guid? Zona, Guid? Almacen, string? Texto, AgrupacionPendientes? Agrupar);

    internal sealed class Lector(IContextoEmpresa contexto, ConsultarDocumentosPendientes caso, IConsultaClientes clientes, IRepositorioComerciales comerciales, IRepositorioZonasReparto zonas,
        IConsultaAlmacenes almacenes) : ILectorPendientes<Filtro>
    {
        public Guid EmpresaId => contexto.EmpresaId!.Value;

        public async Task<Resultado<InformePendientes<T>>> LeerAsync<T>(Filtro q, Func<ConsultarDocumentosPendientes, Guid, Guid, FiltroPendientes, Task<Resultado<InformePendientes<T>>>> consulta) =>
            contexto is { EmpresaId: { } empresaId, GrupoId: { } grupoId }
                ? await consulta(caso, empresaId, grupoId, new FiltroPendientes(q.Desde, q.Hasta, q.Cliente, q.Comercial, q.Zona, q.Almacen, q.Texto, q.Agrupar)).ConfigureAwait(false)
                : Resultado.Fallo<InformePendientes<T>>(RutasPendientes.SinEmpresa);

        public async Task<string> DescribirAsync(Filtro q, string? situacion, CancellationToken ct)
        {
            var grupoId = contexto.GrupoId!.Value;
            return RutasPendientes.Juntar(
                situacion,
                RutasPendientes.Fecha("Desde", q.Desde),
                RutasPendientes.Fecha("Hasta", q.Hasta),
                q.Cliente is { } cliente ? $"Cliente: {(await clientes.ObtenerAsync(cliente, ct).ConfigureAwait(false))?.Nombre}" : null,
                q.Comercial is { } comercial ? $"Comercial: {(await comerciales.ListarAsync(grupoId, false, ct).ConfigureAwait(false)).FirstOrDefault(c => c.Id == comercial)?.Nombre}" : null,
                q.Zona is { } zona ? $"Zona: {(await zonas.ListarAsync(grupoId, false, ct).ConfigureAwait(false)).FirstOrDefault(z => z.Id == zona)?.Nombre}" : null,
                q.Almacen is { } almacen ? $"Almacén: {await almacenes.NombreAsync(almacen, ct).ConfigureAwait(false)}" : null,
                RutasPendientes.Texto(q.Texto));
        }
    }
}
