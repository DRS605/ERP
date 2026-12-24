using System.Text.Json;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using AlxorCore.Api.Comun;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Api.Endpoints;

/// <summary>Endpoints REST de las cartas de porte (documento de control del transporte de mercancías).</summary>
public static class EndpointsCartasPorte
{
    public static IEndpointRouteBuilder MapearCartasPorte(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var g = rutas.MapGroup("/cartas-porte").WithTags("Cartas de porte");

        g.MapGet("", ListarAsync)
            .WithSummary("Lista las cartas de porte de la empresa activa.")
            .RequierePermiso(Permisos.FacturaLeer);

        g.MapGet("/{id:guid}", ObtenerAsync)
            .WithSummary("Obtiene una carta de porte.")
            .RequierePermiso(Permisos.FacturaLeer);

        g.MapGet("/{id:guid}/pdf", PdfAsync)
            .WithSummary("Genera el PDF de la carta de porte.")
            .RequierePermiso(Permisos.FacturaLeer);

        g.MapGet("/albaranes", AlbaranesAsync)
            .WithSummary("Albaranes de venta desde una fecha (por defecto, los del último mes) con los que no se ha hecho carta de porte, y facturas que han entregado mercancía sin albarán.")
            .RequierePermiso(Permisos.FacturaLeer);

        g.MapGet("/propuesta", PropuestaAsync)
            .WithSummary("La carta de porte que sale de uno o varios albaranes (albaranId) y facturas sin albarán (facturaId), sin guardarla: un envío por documento, con su destinatario y su mercancía con bultos, peso, volumen, lotes y ADR.")
            .RequierePermiso(Permisos.FacturaLeer);

        g.MapPost("/calcular", CalcularAsync)
            .WithSummary("Bultos, peso, volumen y mercancía peligrosa de unas cantidades de artículos, como líneas de carta de porte.")
            .RequierePermiso(Permisos.FacturaLeer);

        g.MapPost("", CrearAsync)
            .WithSummary("Crea una carta de porte: cargador = empresa; destinatario = cliente o datos escritos; transportista, vehículo, remolque y conductor de su ficha o escritos. Con albaranId o facturaId, lo que no se indica sale de ellos. Para un reparto con varios destinatarios, uno en cada envío (envios).")
            .RequierePermiso(Permisos.FacturaCrear);

        g.MapPut("/{id:guid}", ActualizarAsync)
            .WithSummary("Corrige una carta de porte emitida (actualización parcial: lo que no se envía se conserva). Con el DeCA emitido, un cambio en lo que se lee en él necesita motivoCambio.")
            .RequierePermiso(Permisos.FacturaCrear);

        g.MapPost("/{id:guid}/anular", AnularAsync)
            .WithSummary("Anula una carta de porte con su motivo (conserva el número).")
            .RequierePermiso(Permisos.FacturaCrear);

        g.MapPost("/{id:guid}/deca", EmitirDecaAsync)
            .WithSummary("Emite el documento electrónico de control administrativo (DeCA) de la carta: su PDF con el código QR y la dirección para descargarlo.")
            .RequierePermiso(Permisos.FacturaCrear);

        g.MapGet("/{id:guid}/deca/{version:int}", VersionDecaAsync)
            .WithSummary("Uno de los ficheros del DeCA: el 1 es el emitido y los demás, uno por cada modificación.")
            .RequierePermiso(Permisos.FacturaLeer);

        g.MapGet("/{id:guid}/deca/qr", QrDecaAsync)
            .WithSummary("El código QR del DeCA en una imagen PNG.")
            .RequierePermiso(Permisos.FacturaLeer);

        g.MapPost("/{id:guid}/deca/enviar", EnviarDecaAsync)
            .WithSummary("Envía el DeCA por correo. Sin email, al de la ficha del transportista.")
            .RequierePermiso(Permisos.FacturaCrear);

        // Sin identificarse: quien lee el código QR descarga el PDF directamente (apartado tercero de la Resolución de 5 de junio de 2026).
        var publico = rutas.MapGroup(DireccionDeca.Ruta).WithTags("DeCA").AllowAnonymous().RequireRateLimiting(OpcionesSeguridad.PoliticaDescargas);
        string[] lectura = [HttpMethods.Get, HttpMethods.Head];
        publico.MapMethods("/{empresa}/{clave}", lectura, DescargarDecaAsync)
            .WithSummary("Descarga un DeCA con la dirección de su código QR.");
        publico.MapMethods("/prueba", lectura, (IGeneradorDeca generador) => Results.File(generador.Prueba(), "application/pdf", "prueba-DeCA.pdf"))
            .WithSummary("Un PDF de prueba, para comprobar que se llega a la dirección de descarga desde internet.");

        return rutas;
    }

    private static async Task<IResult> EmitirDecaAsync(Guid id, IContextoEmpresa contexto, EmitirDeca caso, CancellationToken ct) =>
        contexto.EmpresaId is { } empresaId
            ? (await caso.EjecutarAsync(empresaId, id, ct).ConfigureAwait(false)).AOk()
            : ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    private static async Task<IResult> VersionDecaAsync(Guid id, int version, DescargarDeca caso, CancellationToken ct) =>
        Fichero(await caso.VersionAsync(id, version, ct).ConfigureAwait(false));

    private static async Task<IResult> QrDecaAsync(Guid id, ObtenerCartaPorte obtener, IGeneradorDeca generador, CancellationToken ct)
    {
        var r = await obtener.EjecutarAsync(id, ct).ConfigureAwait(false);
        return r.EsFallo ? ResultadosHttp.AProblema(r.Error)
            : r.Valor.Deca is not { } deca ? ResultadosHttp.AProblema(Error.NoEncontrado("deca.no_encontrado", "Este DeCA no se ha emitido."))
            : Results.File(generador.CodigoQr(deca.Url), "image/png", $"QR-{Path.ChangeExtension(DescargarDeca.Nombre(r.Valor), ".png")}");
    }

    private static async Task<IResult> EnviarDecaAsync(Guid id, EnviarDocumentoPeticion? peticion, IContextoEmpresa contexto, EnviarDecaPorEmail caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is not { } empresaId)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EjecutarAsync(empresaId, id, peticion?.Email, ct).ConfigureAwait(false);
        return r.EsFallo ? ResultadosHttp.AProblema(r.Error) : Results.Ok(new { enviadoA = r.Valor });
    }

    private static async Task<IResult> DescargarDecaAsync(string empresa, string clave, HttpContext http, DescargarDeca caso, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers["X-Robots-Tag"] = "noindex";
        if (DireccionDeca.Empresa(empresa) is not { } empresaId)
        {
            return ResultadosHttp.AProblema(DescargarDeca.NoSePuede());
        }

        await http.RequestServices.FijarEmpresaAsync(empresaId, ct).ConfigureAwait(false);
        return Fichero(await caso.PublicaAsync(clave, ct).ConfigureAwait(false));
    }

    private static IResult Fichero(Resultado<DescargaDeca> r) =>
        r.EsCorrecto ? Results.File(r.Valor.Contenido, "application/pdf", r.Valor.Nombre) : ResultadosHttp.AProblema(r.Error);

    private static async Task<IResult> ListarAsync(IContextoEmpresa contexto, ListarCartasPorte caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> AlbaranesAsync([FromQuery] DateOnly? desde, IContextoEmpresa contexto, IConsultaCartasPorte consulta, IReloj reloj, CancellationToken ct) =>
        contexto.EmpresaId is { } empresaId
            ? Results.Ok(await consulta.EntregasSinCartaAsync(empresaId, desde ?? reloj.Hoy.AddMonths(-1), ct).ConfigureAwait(false))
            : ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    private static async Task<IResult> PropuestaAsync([FromQuery] Guid[]? albaranId, [FromQuery] Guid[]? facturaId, IContextoEmpresa contexto, ProponerCartaPorte caso, CancellationToken ct) =>
        contexto.EmpresaId is { } empresaId
            ? (await caso.EjecutarAsync(empresaId, albaranId ?? [], facturaId ?? [], ct).ConfigureAwait(false)).AOk()
            : ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    /// <summary>Lo que se va a transportar de cada artículo, en su unidad base.</summary>
    private sealed record PeticionCalculo(IReadOnlyList<LineaExpedicion>? Lineas);

    private static async Task<IResult> CalcularAsync(PeticionCalculo peticion, LineasCartaPorte lineas, CancellationToken ct) =>
        peticion.Lineas is { Count: > 500 } || peticion.Lineas?.Any(l => l.Cantidad is < 0 or >= 100_000_000m) == true
            ? ResultadosHttp.AProblema(Error.Validacion("cartaporte.calculo_no_valido", "Las cantidades no son válidas o hay más de 500 líneas."))
            : Results.Ok(await lineas.CalcularAsync(peticion.Lineas ?? [], ct).ConfigureAwait(false));

    private static async Task<IResult> ObtenerAsync(Guid id, ObtenerCartaPorte caso, CancellationToken ct) =>
        (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> CrearAsync(CrearCartaPorteComando comando, IContextoEmpresa contexto, CrearCartaPorte caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado($"/cartas-porte/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ActualizarAsync(Guid id, [FromBody] JsonElement cuerpo, ObtenerCartaPorte obtener, IOptions<JsonOptions> json,
        IContextoEmpresa contexto, ActualizarCartaPorte caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        // Actualización parcial: lo que la pantalla no envía (p. ej. las mercancías) no se borra.
        var actual = await obtener.EjecutarAsync(id, ct).ConfigureAwait(false);
        if (actual.EsFallo)
        {
            return ResultadosHttp.AProblema(actual.Error);
        }

        var fusion = ActualizacionParcial.Fusionar<CartaPorteDto, CrearCartaPorteComando>(actual.Valor, cuerpo, json.Value.SerializerOptions);
        if (fusion.EsFallo)
        {
            return ResultadosHttp.AProblema(fusion.Error);
        }

        // Sin decir los envíos, con uno solo valen sus datos en la propia carta; con varios no se sabría de cuál son.
        var comando = fusion.Valor;
        if (!cuerpo.EnumerateObject().Any(p => p.Name.Equals("envios", StringComparison.OrdinalIgnoreCase)))
        {
            if (actual.Valor.Envios.Count == 1)
            {
                comando = comando with { Envios = null };
            }
            else if (cuerpo.EnumerateObject().Any(p => DeUnEnvio.Contains(p.Name)))
            {
                return ResultadosHttp.AProblema(Error.Validacion("cartaporte.varios_envios", $"La carta tiene {actual.Valor.Envios.Count} envíos: indica en cada uno (envios) su destinatario, su destino y sus mercancías."));
            }
        }

        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, id, comando, ct).ConfigureAwait(false)).AOk();
    }

    /// <summary>Lo que es de cada envío.</summary>
    private static readonly HashSet<string> DeUnEnvio = new(StringComparer.OrdinalIgnoreCase)
    {
        "lineas", "destinatarioClienteId", "destinatarioNombre", "destinatarioNif", "destinatarioDomicilio", "lugarDestino", "albaranId", "facturaId", "referencia",
    };

    private static async Task<IResult> AnularAsync(Guid id, AnularCartaPorteComando comando, IContextoEmpresa contexto, AnularCartaPorte caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, id, comando, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> PdfAsync(Guid id, IContextoEmpresa contexto, GenerarPdfCartaPorte caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false);
        return r.EsCorrecto
            ? Results.File(r.Valor.Contenido, "application/pdf", r.Valor.NombreArchivo)
            : ResultadosHttp.AProblema(r.Error);
    }
}
