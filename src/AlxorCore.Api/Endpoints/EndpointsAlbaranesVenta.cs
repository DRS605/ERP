using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Los albaranes de venta: su lista, su ficha, lo que se puede hacer con ellos y la factura de uno o varios.</summary>
public static class EndpointsAlbaranesVenta
{
    public sealed record PeticionMotivo(string? Motivo);

    /// <summary>Filtros de la lista.</summary>
    public sealed record PeticionLista(DateOnly? Desde, DateOnly? Hasta, Guid? ClienteId, EstadoAlbaranVenta? Estado, bool? Pendientes, Guid? PedidoId, Guid? AlmacenId, Guid? ComercialId,
        Guid? TransportistaId, string? Texto)
    {
        internal FiltroAlbaranesVenta Filtro() => new(Desde, Hasta, ClienteId, Estado, Pendientes == true, PedidoId, AlmacenId, ComercialId, TransportistaId, Texto);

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
                Pendientes == true ? "Sin facturar" : Estado is { } e ? ImpresosAlbaranes.Estado(e.ToString()) : null,
            }.OfType<string>().ToList();
            return partes.Count == 0 ? null : string.Join(" · ", partes);
        }
    }

    public static IEndpointRouteBuilder MapearAlbaranesVenta(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var albaranes = rutas.MapGroup("/albaranes-venta").WithTags("Ventas");

        albaranes.MapGet("", async ([AsParameters] PeticionLista p, IContextoEmpresa c, ListarAlbaranesVenta caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await caso.BuscarAsync(e, p.Filtro(), ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Los albaranes de venta, los últimos primero. Con «pendientes», solo los que tienen algo por facturar.").RequierePermiso(Permisos.FacturaLeer);
        albaranes.MapGet("/lista.pdf", async ([AsParameters] PeticionLista p, IContextoEmpresa c, ListarAlbaranesVenta caso, GenerarPdfInforme pdf, CancellationToken ct) =>
                c.EmpresaId is { } e
                    ? Pdf(await pdf.EjecutarAsync(e, ImpresosAlbaranes.Lista(await caso.BuscarAsync(e, p.Filtro(), ct).ConfigureAwait(false), p.Subtitulo()), ct).ConfigureAwait(false))
                    : SinEmpresa())
            .WithSummary("La lista de albaranes en PDF.").RequierePermiso(Permisos.FacturaLeer);
        albaranes.MapGet("/lista.csv", async ([AsParameters] PeticionLista p, IContextoEmpresa c, ListarAlbaranesVenta caso, CancellationToken ct) =>
                c.EmpresaId is { } e
                    ? EndpointsPreciosCompra.Csv(ImpresosAlbaranes.CsvLista(await caso.BuscarAsync(e, p.Filtro(), ct).ConfigureAwait(false)), "albaranes-venta.csv")
                    : SinEmpresa())
            .WithSummary("La lista de albaranes para hoja de cálculo.").RequierePermiso(Permisos.FacturaLeer).RequierePermiso(Permisos.DatosExportar);

        albaranes.MapPost("", async (CrearAlbaranVentaComando d, IContextoEmpresa c, CrearAlbaranVenta caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var r = await caso.EjecutarAsync(e, d, ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/albaranes-venta/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Hace un albarán con artículos, con lo pendiente de uno o varios pedidos, con lo de un presupuesto o con todo a la vez. La mercancía sale del almacén.").RequierePermiso(Permisos.FacturaEmitir);
        albaranes.MapGet("/nuevo", async (Guid clienteId, IContextoEmpresa c, EmpezarAlbaran caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EjecutarAsync(e, clienteId, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Con qué se empieza un albarán de un cliente: lo habitual en él, sus pedidos con algo por servir y sus presupuestos abiertos.").RequierePermiso(Permisos.FacturaLeer);

        albaranes.MapPost("/facturar", async (FacturarAlbaranesComando d, IContextoEmpresa c, FacturarAlbaranesVenta caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var r = await caso.EjecutarAsync(e, d, ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/facturas/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Factura uno o varios albaranes del mismo cliente en una sola factura: todo lo pendiente o, con «lineas», lo que se diga de cada una.").RequierePermiso(Permisos.FacturaEmitir);

        albaranes.MapPost("/facturacion/propuesta", async (PrepararFacturacionComando d, IContextoEmpresa c, PrepararFacturacion caso, CancellationToken ct) =>
                c.EmpresaId is { } e && c.GrupoId is { } g ? (await caso.EjecutarAsync(e, g, d, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Prepara las facturas de los albaranes pendientes, como pide la ficha de cada cliente, con lo que sumará cada una. No emite nada.").RequierePermiso(Permisos.FacturaEmitir);
        albaranes.MapPost("/facturacion", async (IReadOnlyList<FacturarAlbaranesComando> facturas, IContextoEmpresa c, FacturarEnBloque caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EjecutarAsync(e, facturas, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Emite varias facturas de albaranes, cada una por su cuenta, y dice cómo ha ido cada una, en el mismo orden.").RequierePermiso(Permisos.FacturaEmitir);

        albaranes.MapPost("/entregas/propuesta", async (PrepararEntregasComando d, IContextoEmpresa c, PrepararEntregas caso, CancellationToken ct) =>
                c.EmpresaId is { } e && c.GrupoId is { } g ? (await caso.EjecutarAsync(e, g, d, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Prepara los albaranes de los pedidos pendientes de servir, repartiendo lo que hay en el almacén por orden de entrega. No guarda nada.").RequierePermiso(Permisos.FacturaEmitir);
        albaranes.MapPost("/entregas", async (IReadOnlyList<CrearAlbaranVentaComando> albaranesPedidos, IContextoEmpresa c, EntregarEnBloque caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EjecutarAsync(e, albaranesPedidos, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Hace varios albaranes, cada uno por su cuenta, y dice cómo ha ido cada uno, en el mismo orden.").RequierePermiso(Permisos.FacturaEmitir);

        albaranes.MapGet("/{id:guid}", (Guid id, IContextoEmpresa c, ObtenerAlbaranVenta caso, CancellationToken ct) => HacerAsync(c, e => caso.EjecutarAsync(e, id, ct)))
            .WithSummary("Un albarán con sus líneas, sus totales con IVA, los lotes que salieron, sus pedidos y sus facturas.").RequierePermiso(Permisos.FacturaLeer);
        albaranes.MapPut("/{id:guid}", (Guid id, ModificarAlbaranVentaComando d, IContextoEmpresa c, GestionAlbaranesVenta caso, CancellationToken ct) => HacerAsync(c, e => caso.ModificarAsync(e, id, d, ct)))
            .WithSummary("Cambia los datos de cabecera (enteros) y, si se indican, las líneas, el día o el almacén: solo se mueve la diferencia. No se puede si ya está facturado, cerrado o anulado.").RequierePermiso(Permisos.FacturaEmitir);
        albaranes.MapPost("/{id:guid}/anular", (Guid id, PeticionMotivo p, IContextoEmpresa c, GestionAlbaranesVenta caso, CancellationToken ct) => HacerAsync(c, e => caso.AnularAsync(e, id, p.Motivo, ct)))
            .WithSummary("Anula un albarán sin facturar: la mercancía vuelve a su almacén y a su lote, y el pedido vuelve a tenerla pendiente de servir.").RequierePermiso(Permisos.FacturaEmitir);
        albaranes.MapPost("/{id:guid}/cerrar", (Guid id, PeticionMotivo p, IContextoEmpresa c, GestionAlbaranesVenta caso, CancellationToken ct) => HacerAsync(c, e => caso.CerrarAsync(e, id, p.Motivo, ct)))
            .WithSummary("Cierra lo que queda por facturar de un albarán: no se va a cobrar.").RequierePermiso(Permisos.FacturaEmitir);
        albaranes.MapPost("/{id:guid}/reabrir", (Guid id, IContextoEmpresa c, GestionAlbaranesVenta caso, CancellationToken ct) => HacerAsync(c, e => caso.ReabrirAsync(e, id, ct)))
            .WithSummary("Vuelve a dejar pendiente de facturar un albarán cerrado sin factura.").RequierePermiso(Permisos.FacturaEmitir);

        return rutas;
    }

    private static async Task<IResult> HacerAsync(IContextoEmpresa c, Func<Guid, Task<Resultado<AlbaranVentaDto>>> accion) =>
        c.EmpresaId is { } empresaId ? (await accion(empresaId).ConfigureAwait(false)).AOk() : SinEmpresa();

    private static IResult Pdf(Resultado<DocumentoPdf> documento) =>
        documento.EsCorrecto ? Results.File(documento.Valor.Contenido, "application/pdf", documento.Valor.NombreArchivo) : ResultadosHttp.AProblema(documento.Error);

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
