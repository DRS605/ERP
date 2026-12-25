using System.Text;
using AlxorCore.Api.Comun;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Api.Endpoints;

/// <summary>La remisión de los registros de facturación a la AEAT (VERI*FACTU).</summary>
public static class EndpointsVerifactu
{
    private const int MaximoRegistros = 500;
    private const int MaximoEnvios = 200;

    /// <param name="HayMas">Hay más de los que se devuelven: conviene acotar la búsqueda.</param>
    public sealed record ListaRegistros(IReadOnlyList<RegistroListadoDto> Registros, bool HayMas);

    public sealed record ListaEnvios(IReadOnlyList<EnvioVerifactuDto> Envios, bool HayMas);

    public sealed record RegistroCreado(Guid Id);

    public static IEndpointRouteBuilder MapearVerifactu(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var verifactu = rutas.MapGroup("/verifactu").WithTags("VERI*FACTU");

        verifactu.MapGet("", async (IContextoEmpresa c, GestionVerifactu caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.SituacionAsync(e, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Cómo remite la empresa sus registros de facturación a la AEAT y cómo va la remisión.").RequierePermiso(Permisos.FacturaLeer);
        verifactu.MapGet("/aviso", async (IContextoEmpresa c, GestionVerifactu caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : await caso.AvisoAsync(e, ct).ConfigureAwait(false) is { } aviso ? Results.Ok(aviso) : Results.NoContent())
            .WithSummary("Los registros sin remitir por una incidencia, los que hay que corregir y el certificado que caduca. Sin contenido si no hay nada.").RequierePermiso(Permisos.FacturaLeer);
        verifactu.MapPut("/configuracion", async (ConfigurarVerifactuComando comando, IContextoEmpresa c, GestionVerifactu caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.ConfigurarAsync(e, comando, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Fija el entorno (pruebas o producción), el representante, el responsable y el fin de la remisión al acabar el año.").RequierePermiso(Permisos.EmpresaAjustes);
        verifactu.MapPost("/certificado", async (CargarCertificadoComando comando, IContextoEmpresa c, System.Security.Claims.ClaimsPrincipal usuario, GestionVerifactu caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa()
                : usuario.ObtenerUsuarioId() is not { } quien ? ResultadosHttp.AProblema(Error.NoAutenticado("sesion.sin_usuario", "La sesión no es de un usuario."))
                : (await caso.CargarCertificadoAsync(e, quien, comando, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Carga el certificado electrónico (.pfx o .p12) con el que se remite. Se guarda cifrado y no se devuelve.").RequierePermiso(Permisos.EmpresaAjustes);
        verifactu.MapDelete("/certificado", async (IContextoEmpresa c, GestionVerifactu caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.QuitarCertificadoAsync(e, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Quita el certificado, si la empresa no está remitiendo.").RequierePermiso(Permisos.EmpresaAjustes);

        verifactu.MapGet("/registros", async (DateOnly? desde, DateOnly? hasta, string? situacion, string? texto, Guid? envioId, IContextoEmpresa c, IConsultaVerifactu consulta, CancellationToken ct) =>
            {
                if (c.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                var lista = await consulta.ListarAsync(new FiltroRegistros(desde, hasta, situacion, texto, envioId), envioId is null ? MaximoRegistros + 1 : Facturacion.Dominio.ConfiguracionVerifactu.MaximoRegistros, ct).ConfigureAwait(false);
                return Results.Ok(envioId is null ? new ListaRegistros(lista.Take(MaximoRegistros).ToList(), lista.Count > MaximoRegistros) : new ListaRegistros(lista, false));
            })
            .WithSummary("Los registros de facturación, del último al primero, por fecha de la factura, situación («Pendiente», «Aceptado», «AceptadoConErrores», «Rechazado», «NoRemitido» o «PorCorregir»), texto o envío.")
            .RequierePermiso(Permisos.FacturaLeer);
        verifactu.MapGet("/facturas/{id:guid}", async (Guid id, IContextoEmpresa c, IConsultaVerifactu consulta, CancellationToken ct) =>
                c.EmpresaId is null ? SinEmpresa() : Results.Ok(await consulta.DeFacturaAsync(id, ct).ConfigureAwait(false)))
            .WithSummary("Los registros de una factura, del último al primero.").RequierePermiso(Permisos.FacturaLeer);
        verifactu.MapGet("/registros/{id:guid}", async (Guid id, IContextoEmpresa c, GestionVerifactu caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.RegistroAsync(e, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Un registro con lo que declara y lo que declararía hoy, y si se puede corregir.").RequierePermiso(Permisos.FacturaLeer);
        verifactu.MapGet("/registros/{id:guid}/xml", async (Guid id, IContextoEmpresa c, GestionVerifactu caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var r = await caso.FicheroAsync(e, id, ct).ConfigureAwait(false);
                return r.EsFallo ? ResultadosHttp.AProblema(r.Error)
                    : Results.File(Encoding.UTF8.GetBytes($"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n{r.Valor.Xml}"), "application/xml", r.Valor.Nombre);
            })
            .WithSummary("El fichero de un registro, como se remite.").RequierePermiso(Permisos.FacturaLeer);
        verifactu.MapPost("/registros/{id:guid}/subsanar", async (Guid id, CorreccionRegistro correccion, IContextoEmpresa c, GestionVerifactu caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var r = await caso.CorregirAsync(e, id, correccion, ct).ConfigureAwait(false);
                return r.EsFallo ? ResultadosHttp.AProblema(r.Error) : Results.Created($"/verifactu/registros/{r.Valor}", new RegistroCreado(r.Valor));
            })
            .WithSummary("Genera otro registro que corrige este, con los cambios que se indiquen, y lo deja pendiente de remitir.").RequierePermiso(Permisos.FacturaEmitir);
        verifactu.MapPost("/registros/{id:guid}/revisado", async (Guid id, IContextoEmpresa c, IPermisosUsuario usuario, GestionVerifactu caso, CancellationToken ct) =>
                c.EmpresaId is null ? SinEmpresa() : (await caso.DarPorRevisadoAsync(id, usuario.NombreUsuario, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Da por revisados los errores con los que se aceptó un registro: no requiere otro.").RequierePermiso(Permisos.FacturaEmitir);

        verifactu.MapGet("/envios", async (DateOnly? desde, DateOnly? hasta, IContextoEmpresa c, IReloj reloj, IConsultaVerifactu consulta, CancellationToken ct) =>
            {
                if (c.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                var lista = await consulta.EnviosAsync(desde is { } d ? reloj.Zona.Inicio(d) : null, hasta is { } h ? reloj.Zona.Fin(h) : null, MaximoEnvios + 1, ct).ConfigureAwait(false);
                return Results.Ok(new ListaEnvios(lista.Take(MaximoEnvios).ToList(), lista.Count > MaximoEnvios));
            })
            .WithSummary("Los envíos a la AEAT, del último al primero, con el resultado de cada uno.").RequierePermiso(Permisos.FacturaLeer);
        verifactu.MapGet("/envios/{id:guid}/respuesta", async (Guid id, IContextoEmpresa c, IConsultaVerifactu consulta, CancellationToken ct) =>
                c.EmpresaId is null ? SinEmpresa()
                : await consulta.EnvioAsync(id, ct).ConfigureAwait(false) is { Respuesta: { } respuesta } envio
                    ? Results.File(Encoding.UTF8.GetBytes(respuesta), "application/xml", $"respuesta-aeat-{envio.IniciadoEn:yyyyMMdd-HHmmss}.xml")
                    : ResultadosHttp.AProblema(Error.NoEncontrado("verifactu.sin_respuesta", "El envío no tiene respuesta de la AEAT.")))
            .WithSummary("La respuesta de la AEAT a un envío, tal como llegó.").RequierePermiso(Permisos.FacturaLeer);
        verifactu.MapPost("/envios", async (IContextoEmpresa c, RemitirRegistros caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EjecutarAsync(e, aPeticion: true, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Remite ahora los registros pendientes, si ya ha pasado la espera que pide la AEAT.").RequierePermiso(Permisos.FacturaEmitir);
        verifactu.MapPost("/cadena", async (IContextoEmpresa c, GestionVerifactu caso, CancellationToken ct) =>
                c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.ComprobarCadenaAsync(ct).ConfigureAwait(false)))
            .WithSummary("Comprueba que ningún registro ha cambiado desde que se generó y que no falta ninguno.").RequierePermiso(Permisos.FacturaLeer);
        return rutas;
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
