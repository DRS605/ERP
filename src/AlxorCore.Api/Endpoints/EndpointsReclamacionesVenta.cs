using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Las reclamaciones de los clientes: de qué se quejan, quién lo lleva, qué se les contesta y con qué se les compensa.</summary>
public static class EndpointsReclamacionesVenta
{
    /// <param name="Motivo">Por qué se cierra sin compensar o se anula.</param>
    public sealed record PeticionMotivo(string? Motivo);

    /// <param name="Texto">Lo que se ha hecho o se ha hablado.</param>
    public sealed record PeticionApunte(string? Texto);

    /// <param name="Contenido">En Base64, con o sin el prefijo <c>data:</c>.</param>
    public sealed record PeticionAdjunto(string? Nombre, string? Contenido);

    /// <param name="Email">Null = el de quien reclamó o el del cliente.</param>
    public sealed record PeticionEnviar(string? Email);

    /// <summary>Filtros de la lista.</summary>
    public sealed record PeticionLista(DateOnly? Desde, DateOnly? Hasta, Guid? ClienteId, EstadoReclamacionVenta? Estado, Guid? MotivoId, Guid? ResponsableId, Guid? AlbaranId, Guid? FacturaId, bool? Pendientes,
        bool? Vencidas, string? Texto)
    {
        internal FiltroReclamacionesVenta Filtro() => new(Desde, Hasta, ClienteId, Estado, MotivoId, ResponsableId, AlbaranId, FacturaId, Pendientes ?? false, Vencidas ?? false, Texto);

        internal string? Subtitulo() => Juntar(Dias(Desde, Hasta), Estado is { } e ? ImpresosReclamaciones.Estado(e) : null, Pendientes is true ? "Con importes o cantidades pendientes" : null, Vencidas is true ? "Fuera de plazo" : null);
    }

    /// <summary>Qué reclamaciones se suman y por qué se juntan.</summary>
    public sealed record PeticionResumen(AgrupacionReclamaciones? Por, DateOnly? Desde, DateOnly? Hasta)
    {
        internal AgrupacionReclamaciones Agrupa => Por ?? AgrupacionReclamaciones.Motivo;
    }

    public static IEndpointRouteBuilder MapearReclamacionesVenta(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var grupo = rutas.MapGroup("/reclamaciones-venta").WithTags("Ventas");

        grupo.MapGet("", async ([AsParameters] PeticionLista p, IContextoEmpresa c, GestionReclamaciones caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await caso.ListarAsync(e, p.Filtro(), ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Las reclamaciones de los clientes, las últimas primero.").RequierePermiso(Permisos.FacturaLeer);
        grupo.MapGet("/lista.pdf", async ([AsParameters] PeticionLista p, IContextoEmpresa c, GestionReclamaciones caso, GenerarPdfInforme pdf, CancellationToken ct) =>
                c.EmpresaId is { } e
                    ? Pdf(await pdf.EjecutarAsync(e, ImpresosReclamaciones.Lista(await caso.ListarAsync(e, p.Filtro(), ct).ConfigureAwait(false), p.Subtitulo()), ct).ConfigureAwait(false))
                    : SinEmpresa())
            .WithSummary("La lista de reclamaciones en PDF.").RequierePermiso(Permisos.FacturaLeer);
        grupo.MapGet("/lista.csv", async ([AsParameters] PeticionLista p, IContextoEmpresa c, GestionReclamaciones caso, CancellationToken ct) =>
                c.EmpresaId is { } e
                    ? EndpointsPreciosCompra.Csv(ImpresosReclamaciones.CsvLista(await caso.ListarAsync(e, p.Filtro(), ct).ConfigureAwait(false)), "reclamaciones.csv")
                    : SinEmpresa())
            .WithSummary("La lista de reclamaciones para hoja de cálculo.").RequierePermiso(Permisos.FacturaLeer).RequierePermiso(Permisos.DatosExportar);

        grupo.MapGet("/resumen", async ([AsParameters] PeticionResumen p, IContextoEmpresa c, GestionReclamaciones caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await caso.ResumirAsync(e, p.Agrupa, p.Desde, p.Hasta, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Cuántas hay, cuánto se reclama, cuánto se reconoce y cuánto se tarda en contestar, por motivo, cliente, artículo, responsable o mes.").RequierePermiso(Permisos.FacturaLeer);
        grupo.MapGet("/resumen.pdf", async ([AsParameters] PeticionResumen p, IContextoEmpresa c, GestionReclamaciones caso, GenerarPdfInforme pdf, CancellationToken ct) =>
                c.EmpresaId is { } e
                    ? Pdf(await pdf.EjecutarAsync(e, ImpresosReclamaciones.Resumen(await caso.ResumirAsync(e, p.Agrupa, p.Desde, p.Hasta, ct).ConfigureAwait(false), p.Agrupa, Dias(p.Desde, p.Hasta)), ct)
                        .ConfigureAwait(false))
                    : SinEmpresa())
            .WithSummary("El resumen en PDF.").RequierePermiso(Permisos.FacturaLeer);
        grupo.MapGet("/resumen.csv", async ([AsParameters] PeticionResumen p, IContextoEmpresa c, GestionReclamaciones caso, CancellationToken ct) =>
                c.EmpresaId is { } e
                    ? EndpointsPreciosCompra.Csv(ImpresosReclamaciones.CsvResumen(await caso.ResumirAsync(e, p.Agrupa, p.Desde, p.Hasta, ct).ConfigureAwait(false), p.Agrupa), "resumen-reclamaciones.csv")
                    : SinEmpresa())
            .WithSummary("El resumen para hoja de cálculo.").RequierePermiso(Permisos.FacturaLeer).RequierePermiso(Permisos.DatosExportar);

        grupo.MapGet("/reclamable", async ([AsParameters] FiltroDevolvible f, IContextoEmpresa c, GestionReclamaciones caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.ReclamableAsync(e, f, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Lo que se puede reclamar de un albarán, de una factura, de un ticket o de todo lo que se ha llevado un cliente, con lo que ya ha reclamado.").RequierePermiso(Permisos.FacturaLeer);
        grupo.MapGet("/opciones", async (IContextoEmpresa c, GestionReclamaciones caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await caso.OpcionesAsync(e, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Los días que se da la empresa para contestar y quién puede llevar una reclamación: sus usuarios.").RequierePermiso(Permisos.FacturaLeer);

        grupo.MapPost("", async (ReclamacionVentaComando d, IContextoEmpresa c, GestionReclamaciones caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var r = await caso.CrearAsync(e, d, ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/reclamaciones-venta/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Apunta una reclamación, de unas líneas en concreto o en general, y avisa a quien la va a llevar.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapGet("/{id:guid}", (Guid id, IContextoEmpresa c, GestionReclamaciones caso, CancellationToken ct) => HacerAsync(c, e => caso.ObtenerAsync(e, id, ct)))
            .WithSummary("Una reclamación con lo que reclama, el seguimiento, las fotos y con qué se ha compensado.").RequierePermiso(Permisos.FacturaLeer);
        grupo.MapPut("/{id:guid}", (Guid id, ReclamacionVentaComando d, IContextoEmpresa c, GestionReclamaciones caso, CancellationToken ct) => HacerAsync(c, e => caso.ModificarAsync(e, id, d, ct)))
            .WithSummary("Cambia sus datos y, si aún no se le ha contestado, lo que reclama.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPost("/{id:guid}/apuntes", (Guid id, PeticionApunte p, IContextoEmpresa c, GestionReclamaciones caso, CancellationToken ct) => HacerAsync(c, e => caso.AnotarAsync(e, id, p.Texto, ct)))
            .WithSummary("Añade algo al seguimiento.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPost("/{id:guid}/estudiar", (Guid id, IContextoEmpresa c, GestionReclamaciones caso, CancellationToken ct) => HacerAsync(c, e => caso.EstudiarAsync(e, id, ct)))
            .WithSummary("Se empieza a comprobar.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPost("/{id:guid}/resolver", (Guid id, ResolverReclamacionComando d, IContextoEmpresa c, GestionReclamaciones caso, CancellationToken ct) => HacerAsync(c, e => caso.ResolverAsync(e, id, d, ct)))
            .WithSummary("Se le contesta, y se dice qué se le reconoce de cada línea: un abono, reponérselo o quitárselo.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPost("/{id:guid}/cerrar", (Guid id, PeticionMotivo p, IContextoEmpresa c, GestionReclamaciones caso, CancellationToken ct) => HacerAsync(c, e => caso.CerrarAsync(e, id, p.Motivo, ct)))
            .WithSummary("Cierra sin compensar lo que faltaba.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPost("/{id:guid}/reabrir", (Guid id, IContextoEmpresa c, GestionReclamaciones caso, CancellationToken ct) => HacerAsync(c, e => caso.ReabrirAsync(e, id, ct)))
            .WithSummary("Vuelve sobre una reclamación ya contestada.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPost("/{id:guid}/anular", (Guid id, PeticionMotivo p, IContextoEmpresa c, GestionReclamaciones caso, CancellationToken ct) => HacerAsync(c, e => caso.AnularAsync(e, id, p.Motivo, ct)))
            .WithSummary("Anula una reclamación sin compensar: se apuntó por error o el cliente la retira.").RequierePermiso(Permisos.FacturaEmitir);

        grupo.MapPost("/{id:guid}/abonar/prever", async (Guid id, AbonarReclamacionComando d, IContextoEmpresa c, CompensarReclamacion caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.PreverAbonoAsync(e, id, d, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Con qué rectificativas y en qué albaranes se le abonaría, y por cuánto. No hace nada.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPost("/{id:guid}/abonar", async (Guid id, AbonarReclamacionComando d, IContextoEmpresa c, CompensarReclamacion caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.AbonarAsync(e, id, d, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Le abona lo que se le reconoció: con una rectificativa si ya se le ha facturado y, si no, en su albarán.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPost("/{id:guid}/reponer", async (Guid id, ReponerReclamacionComando d, IContextoEmpresa c, CompensarReclamacion caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.ReponerAsync(e, id, d, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Le vuelve a mandar lo que se le reconoció, con un albarán que no se factura.").RequierePermiso(Permisos.FacturaEmitir);

        grupo.MapPost("/{id:guid}/adjuntos", (Guid id, PeticionAdjunto p, IContextoEmpresa c, GestionReclamaciones caso, CancellationToken ct) =>
                HacerAsync(c, e => caso.AdjuntarAsync(e, id, p.Nombre, p.Contenido, ct)))
            .WithSummary("Añade una foto (JPG, PNG o WebP) o un PDF, de hasta 5 MB.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapGet("/{id:guid}/adjuntos/{adjuntoId:guid}", async (Guid id, Guid adjuntoId, IContextoEmpresa c, GestionReclamaciones caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var adjunto = await caso.AdjuntoAsync(e, id, adjuntoId, ct).ConfigureAwait(false);
                return adjunto.EsCorrecto ? Results.File(adjunto.Valor.Contenido, adjunto.Valor.Tipo, adjunto.Valor.Nombre) : ResultadosHttp.AProblema(adjunto.Error);
            })
            .WithSummary("El contenido de una foto o un documento.").RequierePermiso(Permisos.FacturaLeer);
        grupo.MapDelete("/{id:guid}/adjuntos/{adjuntoId:guid}", (Guid id, Guid adjuntoId, IContextoEmpresa c, GestionReclamaciones caso, CancellationToken ct) =>
                HacerAsync(c, e => caso.QuitarAdjuntoAsync(e, id, adjuntoId, ct)))
            .WithSummary("Quita una foto o un documento.").RequierePermiso(Permisos.FacturaEmitir);

        grupo.MapGet("/{id:guid}/pdf", async (Guid id, string? idioma, bool? interna, IContextoEmpresa c, GenerarPdfReclamacion caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Pdf(await caso.EjecutarAsync(e, id, idioma, interna ?? false, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("El acuse de recibo o la respuesta en PDF, en el idioma del cliente si no se dice otro. La interna lleva además las notas y el seguimiento.").RequierePermiso(Permisos.FacturaLeer);
        grupo.MapGet("/{id:guid}/destinatarios", async (Guid id, IContextoEmpresa c, DestinatariosDocumento caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EjecutarAsync(e, DocumentoCorreo.Reclamacion, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("A qué emails se le puede contestar.").RequierePermiso(Permisos.FacturaLeer);
        grupo.MapPost("/{id:guid}/enviar", async (Guid id, PeticionEnviar? p, IContextoEmpresa c, EnviarReclamacionPorEmail caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EjecutarAsync(e, id, p?.Email, ct).ConfigureAwait(false)).ASinContenido() : SinEmpresa())
            .WithSummary("Envía al cliente el acuse de recibo o la respuesta por correo, y lo deja dicho en el seguimiento.").RequierePermiso(Permisos.FacturaEmitir);

        return rutas;
    }

    private static string? Dias(DateOnly? desde, DateOnly? hasta) => (desde, hasta) switch
    {
        (null, null) => null,
        ({ } d, null) => $"Desde el {d:dd/MM/yyyy}",
        (null, { } h) => $"Hasta el {h:dd/MM/yyyy}",
        ({ } d, { } h) => $"Del {d:dd/MM/yyyy} al {h:dd/MM/yyyy}",
    };

    private static string? Juntar(params string?[] partes) => partes.OfType<string>().ToList() is { Count: > 0 } estas ? string.Join(" · ", estas) : null;

    private static async Task<IResult> HacerAsync(IContextoEmpresa c, Func<Guid, Task<Resultado<ReclamacionVentaDto>>> accion) =>
        c.EmpresaId is { } empresaId ? (await accion(empresaId).ConfigureAwait(false)).AOk() : SinEmpresa();

    private static IResult Pdf(Resultado<DocumentoPdf> documento) =>
        documento.EsCorrecto ? Results.File(documento.Valor.Contenido, "application/pdf", documento.Valor.NombreArchivo) : ResultadosHttp.AProblema(documento.Error);

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
