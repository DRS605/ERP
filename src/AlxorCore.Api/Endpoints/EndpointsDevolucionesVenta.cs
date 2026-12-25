using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Las devoluciones de los clientes: qué pueden devolver, la entrada en el almacén, el abono y por qué devuelven.</summary>
public static class EndpointsDevolucionesVenta
{
    /// <param name="Motivo">Por qué se cierra sin abono o se anula.</param>
    public sealed record PeticionMotivo(string? Motivo);

    /// <param name="Fecha">El día en que ha llegado. Null = hoy.</param>
    public sealed record PeticionRecibir(DateOnly? Fecha);

    /// <param name="Email">Null = el del cliente.</param>
    public sealed record PeticionEnviar(string? Email);

    /// <summary>Filtros de la lista.</summary>
    public sealed record PeticionLista(DateOnly? Desde, DateOnly? Hasta, Guid? ClienteId, EstadoDevolucionVenta? Estado, Guid? MotivoId, Guid? AlbaranId, Guid? FacturaId, string? Texto)
    {
        internal FiltroDevolucionesVenta Filtro() => new(Desde, Hasta, ClienteId, Estado, MotivoId, AlbaranId, FacturaId, Texto);

        internal string? Subtitulo()
        {
            var partes = new List<string?>
            {
                (Desde, Hasta) switch
                {
                    (null, null) => null,
                    ({ } d, null) => $"Desde el {d:dd/MM/yyyy}",
                    (null, { } h) => $"Hasta el {h:dd/MM/yyyy}",
                    ({ } d, { } h) => $"Del {d:dd/MM/yyyy} al {h:dd/MM/yyyy}",
                },
                Estado is { } e ? ImpresosDevoluciones.Estado(e) : null,
            }.OfType<string>().ToList();
            return partes.Count == 0 ? null : string.Join(" · ", partes);
        }
    }

    public static IEndpointRouteBuilder MapearDevolucionesVenta(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var devoluciones = rutas.MapGroup("/devoluciones-venta").WithTags("Ventas");

        devoluciones.MapGet("", async ([AsParameters] PeticionLista p, IContextoEmpresa c, IConsultaDevolucionesVenta consulta, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await consulta.ListarAsync(e, p.Filtro(), ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Las devoluciones de los clientes, las últimas primero.").RequierePermiso(Permisos.FacturaLeer);
        devoluciones.MapGet("/lista.pdf", async ([AsParameters] PeticionLista p, IContextoEmpresa c, IConsultaDevolucionesVenta consulta, GenerarPdfInforme pdf, CancellationToken ct) =>
                c.EmpresaId is { } e
                    ? Pdf(await pdf.EjecutarAsync(e, ImpresosDevoluciones.Lista(await consulta.ListarAsync(e, p.Filtro(), ct).ConfigureAwait(false), p.Subtitulo()), ct).ConfigureAwait(false))
                    : SinEmpresa())
            .WithSummary("La lista de devoluciones en PDF.").RequierePermiso(Permisos.FacturaLeer);
        devoluciones.MapGet("/lista.csv", async ([AsParameters] PeticionLista p, IContextoEmpresa c, IConsultaDevolucionesVenta consulta, CancellationToken ct) =>
                c.EmpresaId is { } e
                    ? EndpointsPreciosCompra.Csv(ImpresosDevoluciones.CsvLista(await consulta.ListarAsync(e, p.Filtro(), ct).ConfigureAwait(false)), "devoluciones-venta.csv")
                    : SinEmpresa())
            .WithSummary("La lista de devoluciones para hoja de cálculo.").RequierePermiso(Permisos.FacturaLeer).RequierePermiso(Permisos.DatosExportar);

        devoluciones.MapGet("/devolvible", async ([AsParameters] FiltroDevolvible f, IContextoEmpresa c, PreparacionDevoluciones caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.DevolvibleAsync(e, f, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Lo que se puede devolver de un albarán, de una factura, de un ticket o de todo lo que se ha llevado un cliente, con lo que ya ha devuelto.").RequierePermiso(Permisos.FacturaLeer);
        devoluciones.MapGet("/lotes", async (Guid? albaranId, Guid? facturaId, IContextoEmpresa c, PreparacionDevoluciones caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await caso.LotesAsync(e, albaranId, facturaId, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Con qué lotes salió cada línea de un albarán, de una factura o de un ticket, de los que el cliente aún tiene algo.").RequierePermiso(Permisos.FacturaLeer);

        devoluciones.MapPost("", async (DevolucionVentaComando d, IContextoEmpresa c, GestionDevoluciones caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var r = await caso.CrearAsync(e, d, ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/devoluciones-venta/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Hace una devolución. Si ya ha llegado, entra en el almacén y se descuenta de lo que quedara por facturar; si no, queda por recibir.").RequierePermiso(Permisos.FacturaEmitir);
        devoluciones.MapGet("/{id:guid}", (Guid id, IContextoEmpresa c, GestionDevoluciones caso, CancellationToken ct) => HacerAsync(c, e => caso.ObtenerAsync(e, id, ct)))
            .WithSummary("Una devolución con sus líneas, de qué documentos sale y con qué se ha abonado.").RequierePermiso(Permisos.FacturaLeer);
        devoluciones.MapPut("/{id:guid}", (Guid id, DevolucionVentaComando d, IContextoEmpresa c, GestionDevoluciones caso, CancellationToken ct) => HacerAsync(c, e => caso.ModificarAsync(e, id, d, ct)))
            .WithSummary("Cambia sus datos y, si aún no ha llegado, lo que lleva y dónde entrará.").RequierePermiso(Permisos.FacturaEmitir);
        devoluciones.MapPost("/{id:guid}/recibir", (Guid id, PeticionRecibir p, IContextoEmpresa c, GestionDevoluciones caso, CancellationToken ct) => HacerAsync(c, e => caso.RecibirAsync(e, id, p.Fecha, ct)))
            .WithSummary("La mercancía ha llegado: entra en el almacén.").RequierePermiso(Permisos.FacturaEmitir);
        devoluciones.MapPost("/{id:guid}/cerrar", (Guid id, PeticionMotivo p, IContextoEmpresa c, GestionDevoluciones caso, CancellationToken ct) => HacerAsync(c, e => caso.CerrarAsync(e, id, p.Motivo, ct)))
            .WithSummary("Cierra sin abono lo que faltaba por abonar.").RequierePermiso(Permisos.FacturaEmitir);
        devoluciones.MapPost("/{id:guid}/reabrir", (Guid id, IContextoEmpresa c, GestionDevoluciones caso, CancellationToken ct) => HacerAsync(c, e => caso.ReabrirAsync(e, id, ct)))
            .WithSummary("Deja otra vez por abonar una devolución cerrada sin abono.").RequierePermiso(Permisos.FacturaEmitir);
        devoluciones.MapPost("/{id:guid}/anular", (Guid id, PeticionMotivo p, IContextoEmpresa c, GestionDevoluciones caso, CancellationToken ct) => HacerAsync(c, e => caso.AnularAsync(e, id, p.Motivo, ct)))
            .WithSummary("Anula una devolución sin abonar: lo que había entrado vuelve a salir del almacén y lo descontado vuelve a quedar por facturar.").RequierePermiso(Permisos.FacturaEmitir);

        devoluciones.MapPost("/{id:guid}/abonar/prever", async (Guid id, AbonarDevolucionComando d, IContextoEmpresa c, AbonarDevolucion caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.PreverAsync(e, id, d, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Qué rectificativas saldrían al abonarla y por cuánto. No emite nada.").RequierePermiso(Permisos.FacturaEmitir);
        devoluciones.MapPost("/{id:guid}/abonar", async (Guid id, AbonarDevolucionComando d, IContextoEmpresa c, AbonarDevolucion caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EjecutarAsync(e, id, d, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Abona lo devuelto con una rectificativa por diferencias, o con varias si las facturas no se pueden corregir juntas.").RequierePermiso(Permisos.FacturaEmitir);

        devoluciones.MapGet("/{id:guid}/pdf", async (Guid id, string? idioma, string? diseno, IContextoEmpresa c, GenerarPdfDevolucionVenta caso, CancellationToken ct) =>
            {
                var pedido = DisenoPedido.Leer(diseno);
                return c.EmpresaId is not { } e ? SinEmpresa() : pedido.EsFallo ? ResultadosHttp.AProblema(pedido.Error) : Pdf(await caso.EjecutarAsync(e, id, idioma, pedido.Valor, ct).ConfigureAwait(false));
            })
            .WithSummary("El justificante de la devolución en PDF, en el idioma del cliente si no se dice otro.").RequierePermiso(Permisos.FacturaLeer);
        devoluciones.MapGet("/{id:guid}/destinatarios", async (Guid id, IContextoEmpresa c, DestinatariosDocumento caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EjecutarAsync(e, DocumentoCorreo.DevolucionVenta, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("A qué emails del cliente se puede enviar.").RequierePermiso(Permisos.FacturaLeer);
        devoluciones.MapPost("/{id:guid}/enviar", async (Guid id, PeticionEnviar? p, IContextoEmpresa c, EnviarDevolucionVentaPorEmail caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EjecutarAsync(e, id, p?.Email, ct).ConfigureAwait(false)).ASinContenido() : SinEmpresa())
            .WithSummary("Envía el justificante al cliente por correo.").RequierePermiso(Permisos.FacturaEmitir);

        var motivos = rutas.MapGroup("/motivos-incidencia").WithTags("Ventas");
        motivos.MapGet("", async (GestionMotivosIncidencia caso, CancellationToken ct) => Results.Ok(await caso.ListarAsync(ct).ConfigureAwait(false)))
            .WithSummary("Por qué devuelven y por qué reclaman los clientes.").RequierePermiso(Permisos.FacturaLeer);
        motivos.MapPost("", async (GuardarMotivoIncidencia d, GestionMotivosIncidencia caso, CancellationToken ct) =>
            {
                var alta = await caso.CrearAsync(d, ct).ConfigureAwait(false);
                return alta.EsCorrecto ? alta.ACreado($"/motivos-incidencia/{alta.Valor.Id}") : ResultadosHttp.AProblema(alta.Error);
            })
            .WithSummary("Da de alta un motivo.").RequierePermiso(Permisos.FacturaEmitir);
        motivos.MapPut("/{id:guid}", async (Guid id, GuardarMotivoIncidencia d, GestionMotivosIncidencia caso, CancellationToken ct) => (await caso.ActualizarAsync(id, d, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Modifica un motivo o lo da de baja.").RequierePermiso(Permisos.FacturaEmitir);
        motivos.MapDelete("/{id:guid}", async (Guid id, GestionMotivosIncidencia caso, CancellationToken ct) => (await caso.EliminarAsync(id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina un motivo que no está en ningún documento. Si lo está responde 409: se da de baja.").RequierePermiso(Permisos.FacturaEmitir);

        return rutas;
    }

    private static async Task<IResult> HacerAsync(IContextoEmpresa c, Func<Guid, Task<Resultado<DevolucionVentaDto>>> accion) =>
        c.EmpresaId is { } empresaId ? (await accion(empresaId).ConfigureAwait(false)).AOk() : SinEmpresa();

    private static IResult Pdf(Resultado<DocumentoPdf> documento) =>
        documento.EsCorrecto ? Results.File(documento.Valor.Contenido, "application/pdf", documento.Valor.NombreArchivo) : ResultadosHttp.AProblema(documento.Error);

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
