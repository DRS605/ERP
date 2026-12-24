using System.Security.Claims;
using AlxorCore.Api.Comun;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Tesoreria.Aplicacion;

namespace AlxorCore.Api.Endpoints;

/// <summary>La venta en el mostrador: qué se ofrece, cuánto suma, cobrar con ticket o factura, y los tickets que se dejan a medias.</summary>
public static class EndpointsMostrador
{
    /// <summary>Lo que se enseña de lo último que se ha vendido.</summary>
    private const int Ultimas = 30;

    /// <param name="Metodos">Con lo que se puede cobrar.</param>
    /// <param name="MaximoTicket">Por encima de este importe hay que hacer una factura.</param>
    public sealed record OpcionesMostrador(IReadOnlyList<string> Metodos, int CobrosMaximos, decimal MaximoTicket);

    public static IEndpointRouteBuilder MapearMostrador(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var grupo = rutas.MapGroup("/tickets").WithTags("TPV / Tickets");

        grupo.MapPost("", EmitirAsync)
            .WithSummary("Vende en el mostrador: emite un ticket (factura simplificada) o una factura completa, y apunta con qué se ha pagado.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPost("/prever", async (EmitirTicketComando comando, IContextoEmpresa c, EmitirTicket caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.PreverAsync(e, comando, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Cuánto suma lo que se está vendiendo, con el precio de cada línea y lo que queda. No guarda nada.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapGet("/opciones", () => new OpcionesMostrador(CobroMostrador.Habituales, VentaMostrador.CobrosMaximos, Factura.TicketImporteMaximo))
            .WithSummary("Con qué se puede cobrar en el mostrador y hasta cuánto puede sumar un ticket.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapGet("/articulos", async (string? texto, Guid? familiaId, Guid? clienteId, Guid? almacenId, IContextoEmpresa c, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, ArticulosMostrador caso,
                CancellationToken ct) => c is { EmpresaId: { } e, GrupoId: { } g }
                ? Results.Ok(await caso.BuscarAsync(e, g, texto, familiaId, clienteId, almacenId, await EndpointsCatalogo.ActividadesArticulosAsync(usuario, visibilidad, ct).ConfigureAwait(false), ct).ConfigureAwait(false))
                : SinEmpresa())
            .WithSummary("Los artículos que se ofrecen, con su precio con IVA y lo que hay. Sin texto ni familia, los que más se venden.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapGet("/ultimos", async (string? texto, IContextoEmpresa c, IConsultaMostrador consulta, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await consulta.UltimasAsync(e, Ultimas, texto, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Lo último que se ha vendido en el mostrador, para volver a imprimirlo, devolverlo o cambiarlo por una factura. Con texto, lo que lo lleva en su número o en su cliente.")
            .RequierePermiso(Permisos.FacturaEmitir);

        grupo.MapGet("/canjeables", async ([AsParameters] FiltroTicketsCanjeables f, IContextoEmpresa c, IConsultaTicketsCanjeables consulta, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await consulta.ListarAsync(e, f, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Los tickets que se pueden cambiar por una factura completa, y las rectificativas de los que ya la tienen.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPost("/canje/prever", async (CanjearTicketsComando comando, IContextoEmpresa c, CanjearTickets caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.PreverAsync(e, comando, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("La factura que saldría a cambio de esos tickets. No guarda nada.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPost("/canje", async (CanjearTicketsComando comando, IContextoEmpresa c, CanjearTickets caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var hecha = await caso.EjecutarAsync(e, comando, ct).ConfigureAwait(false);
                return hecha.EsCorrecto ? hecha.ACreado($"/facturas/{hecha.Valor.Id}") : ResultadosHttp.AProblema(hecha.Error);
            })
            .WithSummary("Cambia uno o varios tickets por una factura completa a nombre de quien la pide. No es otra venta: los cobros y el IVA siguen siendo los de los tickets.")
            .RequierePermiso(Permisos.FacturaEmitir);

        grupo.MapPost("/devolucion/prever", async (DevolucionMostradorComando comando, IContextoEmpresa c, DevolucionEnMostrador caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.PreverAsync(e, comando, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Cuánto hay que devolverle al cliente por lo que trae. No guarda nada.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPost("/devolucion", async (DevolucionMostradorComando comando, IContextoEmpresa c, IPermisosUsuario permisos, DevolucionEnMostrador caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                return !string.IsNullOrWhiteSpace(comando.Metodo) && !permisos.Tiene(Permisos.CobroRegistrar)
                    ? ResultadosHttp.AProblema(Error.Prohibido("ticket.sin_permiso_de_cobro", "No tienes permiso para devolver dinero: pídeselo a quien lleva los usuarios."))
                    : (await caso.EjecutarAsync(e, comando, ct).ConfigureAwait(false)).AOk();
            })
            .WithSummary("Devuelve algo en el mostrador: entra en el almacén, se abona en su ticket y se le da el dinero al cliente.").RequierePermiso(Permisos.FacturaEmitir);

        grupo.MapGet("/aparcados", async (IContextoEmpresa c, TicketsAparcados caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await caso.ListarAsync(e, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Los tickets que se han dejado a medias en cualquier puesto de la empresa.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPost("/aparcados", async (AparcarTicketComando comando, IContextoEmpresa c, TicketsAparcados caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var guardado = await caso.AparcarAsync(e, comando, ct).ConfigureAwait(false);
                return guardado.EsCorrecto ? guardado.ACreado($"/tickets/aparcados/{guardado.Valor.Id}") : ResultadosHttp.AProblema(guardado.Error);
            })
            .WithSummary("Deja un ticket a medias para atender a otro cliente. No lleva número ni saca nada del almacén.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPost("/aparcados/{id:guid}/recuperar", async (Guid id, IContextoEmpresa c, TicketsAparcados caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.RecuperarAsync(e, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Sigue con un ticket a medias: lo devuelve y deja de estar guardado.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapDelete("/aparcados/{id:guid}", async (Guid id, IContextoEmpresa c, TicketsAparcados caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.BorrarAsync(e, id, ct).ConfigureAwait(false)).ASinContenido() : SinEmpresa())
            .WithSummary("Borra un ticket a medias.").RequierePermiso(Permisos.FacturaEmitir);
        return rutas;
    }

    private static async Task<IResult> EmitirAsync(EmitirTicketComando comando, IContextoEmpresa contexto, IPermisosUsuario permisos, EmitirTicket caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (contexto.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        if (comando.Cobros is { Count: > 0 } && !permisos.Tiene(Permisos.CobroRegistrar))
        {
            return ResultadosHttp.AProblema(Error.Prohibido("ticket.sin_permiso_de_cobro", "No tienes permiso para cobrar: pídeselo a quien lleva los usuarios."));
        }

        var resultado = await caso.EjecutarAsync(empresaId, comando, ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? resultado.ACreado($"/facturas/{resultado.Valor.Id}") : ResultadosHttp.AProblema(resultado.Error);
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
