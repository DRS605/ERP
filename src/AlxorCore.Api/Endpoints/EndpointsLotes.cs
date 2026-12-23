using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Identidad.Aplicacion.Puertos;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Los lotes: lista, ficha, bloqueos y cuarentenas, y su trazabilidad de principio a fin.</summary>
public static class EndpointsLotes
{
    public static IEndpointRouteBuilder MapearLotes(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var g = rutas.MapGroup("/inventario/lotes").WithTags("Inventario");

        g.MapGet("/", async ([AsParameters] Peticion p, IContextoEmpresa c, GestionLotes caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await caso.ListarAsync(e, p.Filtro(), ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Los lotes con lo que hay de cada uno, lo reservado, lo que vale y si se puede servir. Sin «agotados», solo los que tienen existencias.").RequierePermiso(Permisos.InventarioLeer);

        g.MapGet("/{id:guid}", ObtenerAsync)
            .WithSummary("Un lote: su ficha, dónde está, lo reservado, sus movimientos y las veces que se ha bloqueado.").RequierePermiso(Permisos.InventarioLeer);

        g.MapPut("/{id:guid}", async (Guid id, CorregirLoteComando comando, IContextoEmpresa c, GestionLotes caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.CorregirAsync(e, id, comando, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Corrige la caducidad y los demás datos de un lote.").RequierePermiso(Permisos.InventarioGestionar);

        g.MapPost("/bloquear", async (BloquearLotesComando comando, IContextoEmpresa c, GestionLotes caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Contar(await caso.BloquearAsync(e, comando, c.UsuarioId, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Pone en cuarentena, bloquea o retira varios lotes: dejan de servirse, reservarse y usarse para fabricar.").RequierePermiso(Permisos.InventarioGestionar);

        g.MapPost("/desbloquear", async (DesbloquearLotesComando comando, IContextoEmpresa c, GestionLotes caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Contar(await caso.DesbloquearAsync(e, comando, c.UsuarioId, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Vuelve a servir varios lotes bloqueados, con el resultado del análisis.").RequierePermiso(Permisos.InventarioGestionar);

        g.MapGet("/{id:guid}/trazabilidad", async (Guid id, IContextoEmpresa c, GenerarTrazabilidadLote caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EjecutarAsync(e, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("De quién vino el lote, de qué se hizo, en qué se ha usado, a qué clientes ha llegado y qué queda.").RequierePermiso(Permisos.InventarioLeer);

        g.MapGet("/{id:guid}/trazabilidad.pdf", async (Guid id, IContextoEmpresa c, GenerarTrazabilidadLote caso, GenerarPdfFicha pdf, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var datos = await caso.EjecutarAsync(e, id, ct).ConfigureAwait(false);
                if (datos.EsFallo)
                {
                    return ResultadosHttp.AProblema(datos.Error);
                }

                var documento = await pdf.EjecutarAsync(e, ImpresoTrazabilidadLote.Ficha(datos.Valor), ct).ConfigureAwait(false);
                return documento.EsCorrecto ? Results.File(documento.Valor.Contenido, "application/pdf", documento.Valor.NombreArchivo) : ResultadosHttp.AProblema(documento.Error);
            })
            .WithSummary("El informe de trazabilidad en PDF.").RequierePermiso(Permisos.InventarioLeer);

        g.MapGet("/{id:guid}/trazabilidad.csv", async (Guid id, IContextoEmpresa c, GenerarTrazabilidadLote caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var datos = await caso.EjecutarAsync(e, id, ct).ConfigureAwait(false);
                return datos.EsCorrecto
                    ? EndpointsPreciosCompra.Csv(ImpresoTrazabilidadLote.Csv(datos.Valor), $"trazabilidad-{GenerarPdfFicha.Slug(datos.Valor.Lote)}-{datos.Valor.Dia:yyyyMMdd}.csv")
                    : ResultadosHttp.AProblema(datos.Error);
            })
            .WithSummary("El informe de trazabilidad para hoja de cálculo.").RequierePermiso(Permisos.InventarioLeer).RequierePermiso(Permisos.DatosExportar);

        return rutas;
    }

    /// <summary>Filtros de la lista de lotes.</summary>
    public sealed record Peticion(string? Texto, Guid? ProductoId, Guid? AlmacenId, Guid? ProveedorId, DateOnly? CaducaDesde, DateOnly? CaducaHasta, bool? Agotados, bool? Bloqueados)
    {
        internal FiltroLotes Filtro() => new(Texto, ProductoId, AlmacenId, ProveedorId, CaducaDesde, CaducaHasta, Agotados ?? false, Bloqueados ?? false);
    }

    /// <summary>Cuántos lotes se han cambiado.</summary>
    public sealed record LotesCambiadosDto(int Lotes);

    private static async Task<IResult> ObtenerAsync(Guid id, IContextoEmpresa c, GestionLotes caso, IConsultaUsuarios usuarios, EndpointsReservas.Lector lector, CancellationToken ct)
    {
        if (c.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        var ficha = await caso.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (ficha.EsFallo)
        {
            return ResultadosHttp.AProblema(ficha.Error);
        }

        var quienes = ficha.Valor.Bloqueos.SelectMany(b => new[] { b.UsuarioId, b.LevantadoPor }).OfType<Guid>().Distinct().ToList();
        var nombres = quienes.Count == 0
            ? []
            : (await usuarios.ListarResumenesAsync(quienes, ct).ConfigureAwait(false)).ToDictionary(u => u.Id, u => string.IsNullOrWhiteSpace(u.Nombre) ? u.Email : u.Nombre);
        string? Nombre(Guid? quien) => quien is { } q ? nombres.GetValueOrDefault(q) : null;
        return Results.Ok(ficha.Valor with { Reservas = await lector.ConNombresAsync(ficha.Valor.Reservas, ct).ConfigureAwait(false), Bloqueos = ficha.Valor.Bloqueos.Select(b => b with { Usuario = Nombre(b.UsuarioId), LevantadoPorNombre = Nombre(b.LevantadoPor) }).ToList() });
    }

    private static IResult Contar(Resultado<int> r) => r.EsCorrecto ? Results.Ok(new LotesCambiadosDto(r.Valor)) : ResultadosHttp.AProblema(r.Error);

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
