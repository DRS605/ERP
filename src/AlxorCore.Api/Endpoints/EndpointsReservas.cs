using System.Security.Claims;
using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Identidad.Aplicacion.Puertos;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Api.Endpoints;

/// <summary>Las existencias de todos los artículos, lo que hay disponible, lo que va a entrar y a salir, y las reservas.</summary>
public static class EndpointsReservas
{
    public sealed record PeticionExistencias(DetalleExistencias? Detalle, CualesExistencias? Cuales, Guid? AlmacenId, Guid? FamiliaId, string? Texto)
    {
        internal FiltroExistencias Filtro() => new(Detalle ?? DetalleExistencias.Articulo, Cuales ?? CualesExistencias.ConExistencias, AlmacenId, FamiliaId, Texto);
    }

    public sealed record PeticionReservas(string? Estado, Guid? ProductoId, Guid? AlmacenId, Guid? ClienteId, bool? DePedido, string? Texto)
    {
        internal FiltroReservas Filtro() => new(Estado, ProductoId, AlmacenId, ClienteId, DePedido, Texto);
    }

    public sealed record PeticionLiberar(IReadOnlyList<Guid> Ids);

    /// <param name="Pedidos">A cuántos pedidos se les ha reservado algo.</param>
    public sealed record RepartoReservas(int Pedidos);

    public static IEndpointRouteBuilder MapearReservas(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var g = rutas.MapGroup("/inventario").WithTags("Inventario");

        g.MapGet("/existencias", ([AsParameters] PeticionExistencias p, Lector lector, CancellationToken ct) => lector.ExistenciasAsync(p.Filtro(), e => Task.FromResult(Results.Ok(e)), ct))
            .WithSummary("Las existencias de todos los artículos: por artículo, por almacén o por ubicación y lote, con lo reservado, lo disponible, lo que va a entrar y a salir y su valor.").RequierePermiso(Permisos.InventarioLeer);
        g.MapGet("/existencias/lista.pdf", ([AsParameters] PeticionExistencias p, Lector lector, IContextoEmpresa c, GenerarPdfInforme pdf, CancellationToken ct) =>
                lector.ExistenciasAsync(p.Filtro(), async e => Pdf(await pdf.EjecutarAsync(c.EmpresaId!.Value, ImpresosExistencias.Existencias(e), ct).ConfigureAwait(false)), ct))
            .WithSummary("Las existencias en PDF.").RequierePermiso(Permisos.InventarioLeer);
        g.MapGet("/existencias/lista.csv", ([AsParameters] PeticionExistencias p, Lector lector, CancellationToken ct) =>
                lector.ExistenciasAsync(p.Filtro(), e => Task.FromResult(EndpointsPreciosCompra.Csv(ImpresosExistencias.Csv(e), "existencias.csv")), ct))
            .WithSummary("Las existencias para hoja de cálculo.").RequierePermiso(Permisos.InventarioLeer).RequierePermiso(Permisos.DatosExportar);
        g.MapGet("/disponibilidad/{productoId:guid}", async (Guid productoId, IContextoEmpresa c, ConsultarDisponibilidad caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await caso.EjecutarAsync(e, productoId, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Disponibilidad de un artículo (físico − reservado) por almacén.").RequierePermiso(Permisos.InventarioLeer);
        g.MapGet("/prevision/{productoId:guid}", async (Guid productoId, IContextoEmpresa c, ConsultarExistencias caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await caso.PrevisionAsync(e, productoId, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Los pedidos, las órdenes de fabricación y los traspasos abiertos que moverán un artículo, y cómo irá quedando.").RequierePermiso(Permisos.InventarioLeer);

        var reservas = g.MapGroup("/reservas");
        reservas.MapGet("", async ([AsParameters] PeticionReservas p, IContextoEmpresa c, Lector lector, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await lector.ReservasAsync(e, p.Filtro(), ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Las reservas, las últimas primero. «estado»: Pendiente (las que siguen abiertas), Activa, Vencida, Servida o Liberada.").RequierePermiso(Permisos.InventarioLeer);
        reservas.MapGet("/lista.pdf", async ([AsParameters] PeticionReservas p, IContextoEmpresa c, Lector lector, GenerarPdfInforme pdf, IReloj reloj, CancellationToken ct) =>
                c.EmpresaId is { } e
                    ? Pdf(await pdf.EjecutarAsync(e, ImpresosExistencias.Reservas(await lector.ReservasAsync(e, p.Filtro(), ct).ConfigureAwait(false), reloj), ct).ConfigureAwait(false))
                    : SinEmpresa())
            .WithSummary("Las reservas en PDF.").RequierePermiso(Permisos.InventarioLeer);
        reservas.MapGet("/lista.csv", async ([AsParameters] PeticionReservas p, IContextoEmpresa c, Lector lector, IReloj reloj, CancellationToken ct) =>
                c.EmpresaId is { } e
                    ? EndpointsPreciosCompra.Csv(ImpresosExistencias.CsvReservas(await lector.ReservasAsync(e, p.Filtro(), ct).ConfigureAwait(false), reloj), "reservas.csv")
                    : SinEmpresa())
            .WithSummary("Las reservas para hoja de cálculo.").RequierePermiso(Permisos.InventarioLeer).RequierePermiso(Permisos.DatosExportar);
        reservas.MapPost("", async (ReservarComando cmd, IContextoEmpresa c, Lector lector, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await lector.ReservarAsync(e, cmd, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Reserva existencias de un artículo en un almacén, si las hay disponibles; con lote o ubicación, justo de ahí.").RequierePermiso(Permisos.InventarioGestionar);
        reservas.MapPut("/{id:guid}", async (Guid id, CambiarReserva cmd, IContextoEmpresa c, Lector lector, CancellationToken ct) =>
                c.EmpresaId is { } e ? Hecho(await lector.CambiarAsync(e, id, cmd, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Cambia de dónde es una reserva, cuánta y hasta cuándo. A la de un pedido se le puede dar un lote; con «dejarResto», lo que se quita sigue reservado aparte.").RequierePermiso(Permisos.InventarioGestionar);
        reservas.MapPost("/{id:guid}/liberar", async (Guid id, IContextoEmpresa c, GestionReservas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Hecho(await caso.LiberarAsync(e, id, c.UsuarioId, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Libera (cancela) una reserva; el stock vuelve a estar disponible.").RequierePermiso(Permisos.InventarioGestionar);
        reservas.MapPost("/liberar", async (PeticionLiberar p, IContextoEmpresa c, GestionReservas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Hecho(await caso.LiberarAsync(e, p.Ids ?? [], c.UsuarioId, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Libera varias reservas: todas o ninguna.").RequierePermiso(Permisos.InventarioGestionar);
        reservas.MapPost("/{id:guid}/servir", async (Guid id, ServirReserva? datos, IContextoEmpresa c, GestionReservas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.ServirAsync(e, id, datos, c.UsuarioId, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Entrega toda o parte de una reserva hecha a mano, con su salida de almacén. La de un pedido sale con su albarán.").RequierePermiso(Permisos.InventarioGestionar);
        reservas.MapPost("/pedidos", async (IContextoEmpresa c, IDemandaVentas demanda, IAsignacionVentas asignacion, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var pedidos = (await demanda.PendientePorProductoAsync(e, ct).ConfigureAwait(false)).Where(d => d.Cantidad > 0m).Select(d => d.ProductoId).Distinct().ToList();
                return Results.Ok(new RepartoReservas(await asignacion.AsignarEntradaAsync(e, pedidos, ct).ConfigureAwait(false)));
            })
            .WithSummary("Reserva lo que hay disponible a los pedidos de clientes que esperan mercancía, los más antiguos primero.").RequierePermiso(Permisos.InventarioGestionar);
        return rutas;
    }

    private static IResult Pdf(Resultado<DocumentoPdf> documento) =>
        documento.EsCorrecto ? Results.File(documento.Valor.Contenido, "application/pdf", documento.Valor.NombreArchivo) : ResultadosHttp.AProblema(documento.Error);

    private static IResult Hecho(Resultado r) => r.EsCorrecto ? Results.Ok() : ResultadosHttp.AProblema(r.Error);

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    /// <summary>Lo que las existencias y las reservas tienen de otros módulos: qué artículos puede ver el usuario, para qué cliente son y quién las hizo.</summary>
    internal sealed class Lector(IContextoEmpresa contexto, IHttpContextAccessor http, IConsultaVisibilidad visibilidad, ConsultarExistencias existencias, ListarReservas reservas, GestionReservas gestion,
        IConsultaClientes clientes, IConsultaUsuarios usuarios)
    {
        public async Task<IResult> ExistenciasAsync(FiltroExistencias filtro, Func<ExistenciasDto, Task<IResult>> como, CancellationToken ct)
        {
            if (contexto is not { EmpresaId: { } empresaId, GrupoId: { } grupoId })
            {
                return SinEmpresa();
            }

            var actividades = await EndpointsCatalogo.ActividadesArticulosAsync(http.HttpContext?.User ?? new ClaimsPrincipal(), visibilidad, ct).ConfigureAwait(false);
            return await como(await existencias.EjecutarAsync(empresaId, grupoId, filtro, actividades, ct).ConfigureAwait(false)).ConfigureAwait(false);
        }

        public async Task<ListaReservasDto> ReservasAsync(Guid empresaId, FiltroReservas filtro, CancellationToken ct)
        {
            var lista = await reservas.EjecutarAsync(empresaId, filtro, ct).ConfigureAwait(false);
            return lista with { Reservas = await ConNombresAsync(lista.Reservas, ct).ConfigureAwait(false) };
        }

        /// <summary>Les pone el nombre del cliente, de quién las hizo y de quién las cerró.</summary>
        public async Task<IReadOnlyList<ReservaStockDto>> ConNombresAsync(IReadOnlyList<ReservaStockDto> lista, CancellationToken ct)
        {
            var quienes = lista.SelectMany(r => (Guid?[])[r.UsuarioId, r.ResueltaPor]).OfType<Guid>().Distinct().ToList();
            var personas = quienes.Count == 0
                ? []
                : (await usuarios.ListarResumenesAsync(quienes, ct).ConfigureAwait(false)).ToDictionary(u => u.Id, u => string.IsNullOrWhiteSpace(u.Nombre) ? u.Email : u.Nombre);
            var nombres = contexto.GrupoId is { } grupo && lista.Any(r => r.ClienteId is not null)
                ? (await clientes.ListarAsync(grupo, true, ct: ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Nombre)
                : [];
            string? Quien(Guid? id) => id is { } u ? personas.GetValueOrDefault(u) : null;
            return lista.Select(r => r with { Cliente = r.ClienteId is { } c ? nombres.GetValueOrDefault(c) : null, Usuario = Quien(r.UsuarioId), ResueltaPorNombre = Quien(r.ResueltaPor) }).ToList();
        }

        public async Task<Resultado<ReservaStockDto>> ReservarAsync(Guid empresaId, ReservarComando cmd, CancellationToken ct) =>
            await ClienteAsync(cmd.ClienteId, ct).ConfigureAwait(false) is { } error
                ? Resultado.Fallo<ReservaStockDto>(error)
                : await gestion.ReservarAsync(empresaId, cmd, contexto.UsuarioId, ct).ConfigureAwait(false);

        public async Task<Resultado> CambiarAsync(Guid empresaId, Guid id, CambiarReserva cmd, CancellationToken ct) =>
            await ClienteAsync(cmd.ClienteId, ct).ConfigureAwait(false) is { } error ? Resultado.Fallo(error) : await gestion.CambiarAsync(empresaId, id, cmd, contexto.UsuarioId, ct).ConfigureAwait(false);

        private async Task<Error?> ClienteAsync(Guid? id, CancellationToken ct) =>
            id is { } c && await clientes.ObtenerAsync(c, ct).ConfigureAwait(false) is null ? Error.Validacion("reserva.cliente", "No existe ese cliente.") : null;
    }
}
