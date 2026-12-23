using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Identidad.Aplicacion.Puertos;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Api.Endpoints;

/// <summary>Los documentos de almacén (entradas, salidas, regularizaciones, consumos y traspasos), sus motivos y todos los movimientos de existencias.</summary>
public static class EndpointsDocumentosAlmacen
{
    public sealed record PeticionAnular(string? Motivo);

    /// <summary>Filtros de la lista de documentos.</summary>
    public sealed record PeticionLista(TipoDocumentoAlmacen? Tipo, EstadoDocumentoAlmacen? Estado, Guid? AlmacenId, Guid? MotivoId, Guid? ProductoId, Guid? ProveedorId, DateOnly? Desde, DateOnly? Hasta, string? Texto, bool? SinTraspasos)
    {
        internal FiltroDocumentosAlmacen Filtro() => new(Tipo, Estado, AlmacenId, MotivoId, ProductoId, ProveedorId, Desde, Hasta, Texto, SinTraspasos == true);

        internal string? Subtitulo() => Periodo(Desde, Hasta);
    }

    /// <summary>Filtros de la lista de movimientos.</summary>
    public sealed record PeticionMovimientos(DateOnly? Desde, DateOnly? Hasta, Guid? AlmacenId, Guid? ProductoId, TipoMovimientoInventario? Tipo, Guid? UsuarioId, string? Texto)
    {
        internal FiltroMovimientos Filtro() => new(Desde, Hasta, AlmacenId, ProductoId, Tipo, UsuarioId, Texto);

        internal string? Subtitulo() => Periodo(Desde, Hasta);
    }

    public static IEndpointRouteBuilder MapearDocumentosAlmacen(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var inventario = rutas.MapGroup("/inventario").WithTags("Inventario");
        var documentos = inventario.MapGroup("/documentos");

        documentos.MapGet("", async ([AsParameters] PeticionLista p, IContextoEmpresa c, Lector lector, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await lector.ListarAsync(e, p.Filtro(), ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Entradas, salidas, regularizaciones, consumos y traspasos, los últimos primero. Con «almacenId», también los traspasos que van a él.").RequierePermiso(Permisos.InventarioLeer);
        documentos.MapGet("/lista.pdf", async ([AsParameters] PeticionLista p, IContextoEmpresa c, Lector lector, GenerarPdfInforme pdf, CancellationToken ct) =>
                c.EmpresaId is { } e
                    ? Pdf(await pdf.EjecutarAsync(e, ImpresosAlmacen.Lista(await lector.ListarAsync(e, p.Filtro(), ct).ConfigureAwait(false), p.Subtitulo()), ct).ConfigureAwait(false))
                    : SinEmpresa())
            .WithSummary("La lista de documentos en PDF.").RequierePermiso(Permisos.InventarioLeer);
        documentos.MapGet("/lista.csv", async ([AsParameters] PeticionLista p, IContextoEmpresa c, Lector lector, CancellationToken ct) =>
                c.EmpresaId is { } e
                    ? EndpointsPreciosCompra.Csv(ImpresosAlmacen.CsvLista(await lector.ListarAsync(e, p.Filtro(), ct).ConfigureAwait(false)), "documentos-almacen.csv")
                    : SinEmpresa())
            .WithSummary("La lista de documentos para hoja de cálculo.").RequierePermiso(Permisos.InventarioLeer).RequierePermiso(Permisos.DatosExportar);
        documentos.MapGet("/propuesta", async (Guid? almacenId, Guid? loteId, IContextoEmpresa c, GestionDocumentosAlmacen caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.ProponerBajaAsync(e, almacenId, loteId, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Lo que habría que dar de baja en cada almacén: lo caducado o, con «loteId», lo que queda de ese lote.").RequierePermiso(Permisos.InventarioLeer);

        documentos.MapPost("", (GuardarDocumentoAlmacen d, IContextoEmpresa c, Lector lector, CancellationToken ct) =>
                HacerAsync(c, lector, e => lector.GuardarAsync(e, null, d, ct), true, ct))
            .WithSummary("Guarda un documento en borrador o, con «registrar», lo registra: toma número y mueve la mercancía, todo o nada.").RequierePermiso(Permisos.InventarioGestionar);
        documentos.MapGet("/{id:guid}", (Guid id, IContextoEmpresa c, GestionDocumentosAlmacen caso, Lector lector, CancellationToken ct) =>
                HacerAsync(c, lector, e => caso.ObtenerAsync(e, id, ct), false, ct))
            .WithSummary("Un documento de almacén con sus líneas.").RequierePermiso(Permisos.InventarioLeer);
        documentos.MapPut("/{id:guid}", (Guid id, GuardarDocumentoAlmacen d, IContextoEmpresa c, Lector lector, CancellationToken ct) =>
                HacerAsync(c, lector, e => lector.GuardarAsync(e, id, d, ct), false, ct))
            .WithSummary("Cambia un borrador, con todas sus líneas, y si se pide lo registra.").RequierePermiso(Permisos.InventarioGestionar);
        documentos.MapDelete("/{id:guid}", async (Guid id, IContextoEmpresa c, GestionDocumentosAlmacen caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EliminarAsync(e, id, ct).ConfigureAwait(false)).ASinContenido() : SinEmpresa())
            .WithSummary("Elimina un borrador. Lo registrado se anula.").RequierePermiso(Permisos.InventarioGestionar);
        documentos.MapPost("/{id:guid}/registrar", (Guid id, IContextoEmpresa c, GestionDocumentosAlmacen caso, Lector lector, CancellationToken ct) =>
                HacerAsync(c, lector, e => caso.RegistrarAsync(e, id, c.UsuarioId, ct), false, ct))
            .WithSummary("Registra un borrador tal como está.").RequierePermiso(Permisos.InventarioGestionar);
        documentos.MapPost("/{id:guid}/recibir", (Guid id, RecibirTraspaso p, IContextoEmpresa c, GestionDocumentosAlmacen caso, Lector lector, CancellationToken ct) =>
                HacerAsync(c, lector, e => caso.RecibirAsync(e, id, p, c.UsuarioId, ct), false, ct))
            .WithSummary("Recibe lo que ha llegado de un traspaso en camino (sin líneas, todo) y dice qué pasa con lo que falta: sigue en camino, se da de baja o vuelve al origen.")
            .RequierePermiso(Permisos.InventarioGestionar);
        documentos.MapPost("/{id:guid}/anular", (Guid id, PeticionAnular p, IContextoEmpresa c, GestionDocumentosAlmacen caso, Lector lector, CancellationToken ct) =>
                HacerAsync(c, lector, e => caso.AnularAsync(e, id, p.Motivo, c.UsuarioId, ct), false, ct))
            .WithSummary("Anula un documento registrado: lo que movió vuelve a su sitio y a su lote.").RequierePermiso(Permisos.InventarioGestionar);
        documentos.MapGet("/{id:guid}/pdf", async (Guid id, IContextoEmpresa c, GestionDocumentosAlmacen caso, Lector lector, GenerarPdfFicha pdf, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var documento = await caso.ObtenerAsync(e, id, ct).ConfigureAwait(false);
                return documento.EsFallo
                    ? ResultadosHttp.AProblema(documento.Error)
                    : Pdf(await pdf.EjecutarAsync(e, ImpresosAlmacen.Documento(await lector.ConNombresAsync(documento.Valor, ct).ConfigureAwait(false)), ct).ConfigureAwait(false));
            })
            .WithSummary("El documento impreso, con sitio para firmar.").RequierePermiso(Permisos.InventarioLeer);

        inventario.MapGet("/movimientos", async ([AsParameters] PeticionMovimientos p, IContextoEmpresa c, Lector lector, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await lector.MovimientosAsync(e, p.Filtro(), ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Todos los movimientos de existencias, vengan de donde vengan, los últimos primero.").RequierePermiso(Permisos.InventarioLeer);
        inventario.MapGet("/movimientos.pdf", async ([AsParameters] PeticionMovimientos p, IContextoEmpresa c, Lector lector, GenerarPdfInforme pdf, CancellationToken ct) =>
                c.EmpresaId is { } e
                    ? Pdf(await pdf.EjecutarAsync(e, ImpresosAlmacen.Movimientos(await lector.MovimientosAsync(e, p.Filtro(), ct).ConfigureAwait(false), p.Subtitulo()), ct).ConfigureAwait(false))
                    : SinEmpresa())
            .WithSummary("Los movimientos en PDF.").RequierePermiso(Permisos.InventarioLeer);
        inventario.MapGet("/movimientos.csv", async ([AsParameters] PeticionMovimientos p, IContextoEmpresa c, Lector lector, CancellationToken ct) =>
                c.EmpresaId is { } e
                    ? EndpointsPreciosCompra.Csv(ImpresosAlmacen.CsvMovimientos(await lector.MovimientosAsync(e, p.Filtro(), ct).ConfigureAwait(false)), "movimientos-almacen.csv")
                    : SinEmpresa())
            .WithSummary("Los movimientos para hoja de cálculo.").RequierePermiso(Permisos.InventarioLeer).RequierePermiso(Permisos.DatosExportar);

        var motivos = inventario.MapGroup("/motivos");
        motivos.MapGet("", async (GestionMotivosAlmacen caso, CancellationToken ct) => Results.Ok(await caso.ListarAsync(ct).ConfigureAwait(false)))
            .WithSummary("Los motivos de los documentos de almacén.").RequierePermiso(Permisos.InventarioLeer);
        motivos.MapGet("/{id:guid}", async (Guid id, GestionMotivosAlmacen caso, CancellationToken ct) => (await caso.ObtenerAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Un motivo.").RequierePermiso(Permisos.InventarioLeer);
        motivos.MapPost("", async (GuardarMotivoAlmacen d, GestionMotivosAlmacen caso, CancellationToken ct) =>
            {
                var alta = await caso.CrearAsync(d, ct).ConfigureAwait(false);
                return alta.ACreado($"/inventario/motivos/{(alta.EsCorrecto ? alta.Valor.Id : Guid.Empty)}");
            })
            .WithSummary("Da de alta un motivo.").RequierePermiso(Permisos.InventarioGestionar);
        motivos.MapPut("/{id:guid}", async (Guid id, GuardarMotivoAlmacen d, GestionMotivosAlmacen caso, CancellationToken ct) => (await caso.ActualizarAsync(id, d, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Modifica un motivo o lo da de baja.").RequierePermiso(Permisos.InventarioGestionar);
        motivos.MapDelete("/{id:guid}", async (Guid id, GestionMotivosAlmacen caso, CancellationToken ct) => (await caso.EliminarAsync(id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina un motivo que no está en ningún documento. Si lo está responde 409: se da de baja.").RequierePermiso(Permisos.InventarioGestionar);

        return rutas;
    }

    private static async Task<IResult> HacerAsync(IContextoEmpresa c, Lector lector, Func<Guid, Task<Resultado<DocumentoAlmacenDto>>> accion, bool alta, CancellationToken ct)
    {
        if (c.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        var hecho = await accion(empresaId).ConfigureAwait(false);
        if (hecho.EsFallo)
        {
            return ResultadosHttp.AProblema(hecho.Error);
        }

        var documento = await lector.ConNombresAsync(hecho.Valor, ct).ConfigureAwait(false);
        return alta ? Results.Created($"/inventario/documentos/{documento.Id}", documento) : Results.Ok(documento);
    }

    private static IResult Pdf(Resultado<DocumentoPdf> documento) =>
        documento.EsCorrecto ? Results.File(documento.Valor.Contenido, "application/pdf", documento.Valor.NombreArchivo) : ResultadosHttp.AProblema(documento.Error);

    private static string? Periodo(DateOnly? desde, DateOnly? hasta) => (desde, hasta) switch
    {
        (null, null) => null,
        ({ } d, null) => $"Desde el {d:dd/MM/yyyy}",
        (null, { } h) => $"Hasta el {h:dd/MM/yyyy}",
        ({ } d, { } h) => $"Del {d:dd/MM/yyyy} al {h:dd/MM/yyyy}",
    };

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    /// <summary>Lo que un documento de almacén tiene de otros módulos: quién lo hizo, de qué proveedor es y qué transportista lo lleva.</summary>
    internal sealed class Lector(IContextoEmpresa contexto, GestionDocumentosAlmacen documentos, IConsultaUsuarios usuarios, IConsultaProveedores proveedores, IRepositorioTransportistas transportistas,
        IRepositorioRecuentos recuentos)
    {
        public async Task<Resultado<DocumentoAlmacenDto>> GuardarAsync(Guid empresaId, Guid? id, GuardarDocumentoAlmacen d, CancellationToken ct) =>
            d.TransportistaId is { } t && t != Guid.Empty && await transportistas.ObtenerPorIdAsync(t, ct).ConfigureAwait(false) is null
                ? Resultado.Fallo<DocumentoAlmacenDto>(Error.Validacion("documento_almacen.transportista", "No existe ese transportista."))
                : await documentos.GuardarAsync(empresaId, id, d, contexto.UsuarioId, ct).ConfigureAwait(false);

        public async Task<DocumentoAlmacenDto> ConNombresAsync(DocumentoAlmacenDto d, CancellationToken ct)
        {
            var quien = await UsuariosAsync(d.Recepciones.Select(r => r.UsuarioId).Concat([d.CreadoPor, d.RegistradoPor, d.AnuladoPor]), ct).ConfigureAwait(false);
            return d with
            {
                RecuentoId = d.Tipo == nameof(TipoDocumentoAlmacen.Regularizacion) && contexto.EmpresaId is { } empresa ? await recuentos.DeRegularizacionAsync(empresa, d.Id, ct).ConfigureAwait(false) : null,
                Proveedor = d.ProveedorId is { } p ? (await proveedores.ObtenerAsync(p, ct).ConfigureAwait(false))?.Nombre : null,
                CreadoPorNombre = quien(d.CreadoPor),
                RegistradoPorNombre = quien(d.RegistradoPor),
                AnuladoPorNombre = quien(d.AnuladoPor),
                Transportista = d.TransportistaId is { } t ? (await transportistas.ObtenerPorIdAsync(t, ct).ConfigureAwait(false))?.Nombre : null,
                Recepciones = d.Recepciones.Select(r => r with { Usuario = quien(r.UsuarioId) }).ToList(),
            };
        }

        public async Task<ListaDocumentosAlmacenDto> ListarAsync(Guid empresaId, FiltroDocumentosAlmacen filtro, CancellationToken ct)
        {
            var lista = await documentos.ListarAsync(empresaId, filtro, ct).ConfigureAwait(false);
            var quien = await UsuariosAsync(lista.Documentos.Select(d => d.UsuarioId), ct).ConfigureAwait(false);
            var nombres = contexto.GrupoId is { } grupo && lista.Documentos.Any(d => d.ProveedorId is not null)
                ? (await proveedores.ListarAsync(grupo, true, ct: ct).ConfigureAwait(false)).ToDictionary(p => p.Id, p => p.Nombre)
                : [];
            return lista with
            {
                Documentos = lista.Documentos.Select(d => d with { Usuario = quien(d.UsuarioId), Proveedor = d.ProveedorId is { } p ? nombres.GetValueOrDefault(p) : null }).ToList(),
            };
        }

        public async Task<ListaMovimientosDto> MovimientosAsync(Guid empresaId, FiltroMovimientos filtro, CancellationToken ct)
        {
            var lista = await documentos.MovimientosAsync(empresaId, filtro, ct).ConfigureAwait(false);
            var quien = await UsuariosAsync(lista.Movimientos.Select(m => m.UsuarioId), ct).ConfigureAwait(false);
            return lista with { Movimientos = lista.Movimientos.Select(m => m with { Usuario = quien(m.UsuarioId) }).ToList() };
        }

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
