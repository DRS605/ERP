using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Identidad.Aplicacion.Puertos;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Api.Endpoints;

/// <summary>Los recuentos de inventario: abrir, contar, revisar las diferencias y regularizar.</summary>
public static class EndpointsRecuentos
{
    public static IEndpointRouteBuilder MapearRecuentos(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var g = rutas.MapGroup("/inventario/recuentos").WithTags("Inventario");

        g.MapGet("", async (Guid? almacenId, EstadoRecuento? estado, DateOnly? desde, DateOnly? hasta, IContextoEmpresa c, GestionRecuentos caso, Lector lector, CancellationToken ct) =>
                c.EmpresaId is { } e
                    ? Results.Ok(await lector.ConNombresAsync(await caso.ListarAsync(e, new FiltroRecuentos(almacenId, estado, desde, hasta), ct).ConfigureAwait(false), ct).ConfigureAwait(false))
                    : SinEmpresa())
            .WithSummary("Los recuentos, los últimos primero, sin sus líneas.").RequierePermiso(Permisos.InventarioLeer);
        g.MapPost("/calcular", async (AbrirRecuento p, IContextoEmpresa c, GestionRecuentos caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.CalcularAsync(e, p, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Cuántas líneas y artículos saldrían, sin abrir nada.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapPost("", (AbrirRecuento p, IContextoEmpresa c, GestionRecuentos caso, Lector lector, CancellationToken ct) => HacerAsync(c, lector, e => caso.AbrirAsync(e, p, c.UsuarioId, ct), ct))
            .WithSummary("Abre un recuento: la foto de lo que dice el programa que hay en un almacén, o en lo que se elija de él.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapGet("/{id:guid}", (Guid id, IContextoEmpresa c, GestionRecuentos caso, Lector lector, CancellationToken ct) => HacerAsync(c, lector, e => caso.ObtenerAsync(e, id, ct), ct))
            .WithSummary("Un recuento con sus líneas. A ciegas, sin lo que dice el programa hasta que se da por contado.").RequierePermiso(Permisos.InventarioLeer);
        g.MapPut("/{id:guid}/conteo", (Guid id, RegistrarConteoComando p, IContextoEmpresa c, GestionRecuentos caso, Lector lector, CancellationToken ct) =>
                HacerAsync(c, lector, e => caso.RegistrarConteoAsync(e, id, p, c.UsuarioId, ct), ct))
            .WithSummary("Anota lo contado en las líneas que se manden; las demás no se tocan. Con cantidad nula se borra lo anotado.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapPost("/{id:guid}/lineas", (Guid id, AnadirLineaRecuento p, IContextoEmpresa c, GestionRecuentos caso, Lector lector, CancellationToken ct) =>
                HacerAsync(c, lector, e => caso.AnadirAsync(e, id, p, c.UsuarioId, ct), ct))
            .WithSummary("Añade algo que ha aparecido al contar y no estaba en la hoja.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapDelete("/{id:guid}/lineas/{lineaId:guid}", (Guid id, Guid lineaId, IContextoEmpresa c, GestionRecuentos caso, Lector lector, CancellationToken ct) =>
                HacerAsync(c, lector, e => caso.QuitarAsync(e, id, lineaId, ct), ct))
            .WithSummary("Quita una línea que se añadió al contar.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapPost("/{id:guid}/contado", (Guid id, IContextoEmpresa c, GestionRecuentos caso, Lector lector, CancellationToken ct) => HacerAsync(c, lector, e => caso.DarPorContadoAsync(e, id, ct), ct))
            .WithSummary("Da el recuento por contado: se ven las diferencias antes de regularizar.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapPost("/{id:guid}/reabrir", (Guid id, VolverAContarRecuento? p, IContextoEmpresa c, GestionRecuentos caso, Lector lector, CancellationToken ct) =>
                HacerAsync(c, lector, e => caso.VolverAContarAsync(e, id, p, ct), ct))
            .WithSummary("Vuelve a abrirlo para seguir contando y, si se dan líneas, para contarlas otra vez (se guarda lo que se contó antes).").RequierePermiso(Permisos.InventarioGestionar);
        g.MapPost("/{id:guid}/aplicar", (Guid id, AplicarRecuento? p, IContextoEmpresa c, GestionRecuentos caso, Lector lector, CancellationToken ct) =>
                HacerAsync(c, lector, e => caso.AplicarAsync(e, id, p, c.UsuarioId, ct), ct))
            .WithSummary("Regulariza: suma las diferencias a lo que hay ahora, con su documento. Lo que no se ha contado no cambia, salvo con «sinContarACero».").RequierePermiso(Permisos.InventarioGestionar);
        g.MapPost("/{id:guid}/anular", (Guid id, IContextoEmpresa c, GestionRecuentos caso, Lector lector, CancellationToken ct) => HacerAsync(c, lector, e => caso.AnularAsync(e, id, ct), ct))
            .WithSummary("Descarta un recuento sin tocar nada. Uno ya regularizado se deshace anulando su regularización.").RequierePermiso(Permisos.InventarioGestionar);
        g.MapGet("/{id:guid}/hoja.pdf", (Guid id, bool? teorico, bool? pendientes, IContextoEmpresa c, GestionRecuentos caso, Lector lector, GenerarPdfFicha pdf, CancellationToken ct) =>
                ImprimirAsync(c, lector, pdf, e => caso.ObtenerAsync(e, id, ct), r => ImpresosRecuento.Hoja(r, teorico == true, pendientes == true), ct))
            .WithSummary("La hoja para contar, en el orden del recorrido.").RequierePermiso(Permisos.InventarioLeer);
        g.MapGet("/{id:guid}/diferencias.pdf", (Guid id, IContextoEmpresa c, GestionRecuentos caso, Lector lector, GenerarPdfFicha pdf, IReloj reloj, CancellationToken ct) =>
                ImprimirAsync(c, lector, pdf, e => caso.ObtenerAsync(e, id, ct), r => ImpresosRecuento.Diferencias(r, reloj), ct))
            .WithSummary("Lo que no cuadra, con lo que vale.").RequierePermiso(Permisos.InventarioLeer);
        g.MapGet("/{id:guid}/lineas.csv", async (Guid id, IContextoEmpresa c, GestionRecuentos caso, Lector lector, IReloj reloj, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var recuento = await caso.ObtenerAsync(e, id, ct).ConfigureAwait(false);
                return recuento.EsFallo
                    ? ResultadosHttp.AProblema(recuento.Error)
                    : EndpointsPreciosCompra.Csv(ImpresosRecuento.Csv(await lector.ConNombresAsync(recuento.Valor, ct).ConfigureAwait(false), reloj), $"recuento-{recuento.Valor.Numero.Replace('/', '-')}.csv");
            })
            .WithSummary("Todas las líneas para hoja de cálculo.").RequierePermiso(Permisos.InventarioLeer).RequierePermiso(Permisos.DatosExportar);

        return rutas;
    }

    private static async Task<IResult> HacerAsync(IContextoEmpresa c, Lector lector, Func<Guid, Task<Resultado<RecuentoDto>>> accion, CancellationToken ct)
    {
        if (c.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        var hecho = await accion(empresaId).ConfigureAwait(false);
        return hecho.EsFallo ? ResultadosHttp.AProblema(hecho.Error) : Results.Ok(await lector.ConNombresAsync(hecho.Valor, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ImprimirAsync(IContextoEmpresa c, Lector lector, GenerarPdfFicha pdf, Func<Guid, Task<Resultado<RecuentoDto>>> leer, Func<RecuentoDto, FichaPdf> impreso, CancellationToken ct)
    {
        if (c.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        var recuento = await leer(empresaId).ConfigureAwait(false);
        if (recuento.EsFallo)
        {
            return ResultadosHttp.AProblema(recuento.Error);
        }

        var documento = await pdf.EjecutarAsync(empresaId, impreso(await lector.ConNombresAsync(recuento.Valor, ct).ConfigureAwait(false)), ct).ConfigureAwait(false);
        return documento.EsCorrecto ? Results.File(documento.Valor.Contenido, "application/pdf", documento.Valor.NombreArchivo) : ResultadosHttp.AProblema(documento.Error);
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    /// <summary>Quién abrió, contó y regularizó cada recuento.</summary>
    internal sealed class Lector(IConsultaUsuarios usuarios)
    {
        public async Task<RecuentoDto> ConNombresAsync(RecuentoDto r, CancellationToken ct)
        {
            var quien = await UsuariosAsync((r.Detalle ?? []).Select(l => l.ContadoPor).Concat([r.CreadoPor, r.AplicadoPor]), ct).ConfigureAwait(false);
            return Con(r, quien) with { Detalle = r.Detalle?.Select(l => l with { ContadoPorNombre = quien(l.ContadoPor) }).ToList() };
        }

        public async Task<IReadOnlyList<RecuentoDto>> ConNombresAsync(IReadOnlyList<RecuentoDto> lista, CancellationToken ct)
        {
            var quien = await UsuariosAsync(lista.SelectMany(r => new[] { r.CreadoPor, r.AplicadoPor }), ct).ConfigureAwait(false);
            return lista.Select(r => Con(r, quien)).ToList();
        }

        private static RecuentoDto Con(RecuentoDto r, Func<Guid?, string?> quien) => r with { CreadoPorNombre = quien(r.CreadoPor), AplicadoPorNombre = quien(r.AplicadoPor) };

        private async Task<Func<Guid?, string?>> UsuariosAsync(IEnumerable<Guid?> ids, CancellationToken ct)
        {
            var quienes = ids.OfType<Guid>().Distinct().ToList();
            var nombres = quienes.Count == 0
                ? []
                : (await usuarios.ListarResumenesAsync(quienes, ct).ConfigureAwait(false)).ToDictionary(u => u.Id, u => string.IsNullOrWhiteSpace(u.Nombre) ? u.Email : u.Nombre);
            return id => id is { } quien ? nombres.GetValueOrDefault(quien) : null;
        }
    }
}
