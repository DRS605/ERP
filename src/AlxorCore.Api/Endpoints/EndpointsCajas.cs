using System.Text.Json;
using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

namespace AlxorCore.Api.Endpoints;

/// <summary>Las cajas del mostrador: su ficha, abrirlas, lo que entra y sale, cerrarlas contando y sus cierres.</summary>
public static class EndpointsCajas
{
    public sealed record PeticionFondo(decimal Fondo);

    public sealed record PeticionMotivoCaja(string? Motivo);

    public sealed record PeticionNota(string? Nota);

    /// <summary>Filtros de la lista de cierres.</summary>
    public sealed record PeticionCierres(Guid? CajaId, DateOnly? Desde, DateOnly? Hasta, bool? ConDiferencia)
    {
        internal FiltroTurnosCaja Filtro() => new(CajaId, Desde, Hasta, ConDiferencia == true);

        internal string? Subtitulo()
        {
            var fechas = (Desde, Hasta) switch
            {
                (null, null) => null,
                ({ } d, null) => $"Desde el {d:dd/MM/yyyy}",
                (null, { } h) => $"Hasta el {h:dd/MM/yyyy}",
                ({ } d, { } h) => $"Del {d:dd/MM/yyyy} al {h:dd/MM/yyyy}",
            };
            var partes = new[] { fechas, ConDiferencia == true ? "Con diferencias" : null }.OfType<string>().ToList();
            return partes.Count == 0 ? null : string.Join(" · ", partes);
        }
    }

    public static IEndpointRouteBuilder MapearCajas(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var cajas = rutas.MapGroup("/cajas").WithTags("TPV / Cajas");

        cajas.MapGet("", async (IContextoEmpresa c, GestionCajas caso, CancellationToken ct) => c.EmpresaId is { } e ? Results.Ok(await caso.ListarAsync(e, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Las cajas de la empresa y si están abiertas.").RequierePermiso(Permisos.FacturaLeer);
        cajas.MapGet("/{id:guid}", async (Guid id, IContextoEmpresa c, GestionCajas caso, CancellationToken ct) => c.EmpresaId is { } e ? (await caso.ObtenerAsync(e, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Una caja.").RequierePermiso(Permisos.FacturaLeer);
        cajas.MapPost("", async (DatosCaja datos, IContextoEmpresa c, GestionCajas caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var creada = await caso.CrearAsync(e, datos, ct).ConfigureAwait(false);
                return creada.EsCorrecto ? creada.ACreado($"/cajas/{creada.Valor.Id}") : ResultadosHttp.AProblema(creada.Error);
            })
            .WithSummary("Da de alta una caja. Desde que hay una, para cobrar en el mostrador hay que decir en cuál.").RequierePermiso(Permisos.CajaGestionar);
        cajas.MapPut("/{id:guid}", async (Guid id, JsonElement cuerpo, IContextoEmpresa c, GestionCajas caso, IOptions<JsonOptions> json, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var actual = await caso.ObtenerAsync(e, id, ct).ConfigureAwait(false);
                if (actual.EsFallo)
                {
                    return ResultadosHttp.AProblema(actual.Error);
                }

                var datos = ActualizacionParcial.Fusionar<CajaDto, DatosCaja>(actual.Valor, cuerpo, json.Value.SerializerOptions);
                return datos.EsFallo ? ResultadosHttp.AProblema(datos.Error) : (await caso.ActualizarAsync(e, id, datos.Valor, ct).ConfigureAwait(false)).AOk();
            })
            .WithSummary("Cambia los datos de una caja. Lo que no se manda se queda como estaba.").RequierePermiso(Permisos.CajaGestionar);
        cajas.MapPost("/{id:guid}/baja", async (Guid id, IContextoEmpresa c, GestionCajas caso, CancellationToken ct) => c.EmpresaId is { } e ? (await caso.ActivarAsync(e, id, false, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Da de baja una caja cerrada: ya no se puede abrir, y sus cierres se conservan.").RequierePermiso(Permisos.CajaGestionar);
        cajas.MapPost("/{id:guid}/reactivar", async (Guid id, IContextoEmpresa c, GestionCajas caso, CancellationToken ct) => c.EmpresaId is { } e ? (await caso.ActivarAsync(e, id, true, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Vuelve a poner en uso una caja dada de baja.").RequierePermiso(Permisos.CajaGestionar);
        cajas.MapDelete("/{id:guid}", async (Guid id, IContextoEmpresa c, GestionCajas caso, CancellationToken ct) => c.EmpresaId is { } e ? (await caso.EliminarAsync(e, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Borra una caja que no se ha abierto nunca.").RequierePermiso(Permisos.CajaGestionar);

        cajas.MapPost("/{id:guid}/abrir", async (Guid id, AbrirCajaComando comando, IContextoEmpresa c, GestionCajas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.AbrirAsync(e, id, comando, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Abre una caja con el dinero que hay en el cajón.").RequierePermiso(Permisos.CobroRegistrar);
        cajas.MapGet("/{id:guid}/turno", async (Guid id, IContextoEmpresa c, IPermisosUsuario p, GestionCajas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.VerAbiertoAsync(e, id, VeTodo(p), ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Cómo va la caja desde que se abrió. Si se cierra a ciegas, no dice lo que debería haber.").RequierePermiso(Permisos.CobroRegistrar);
        cajas.MapPut("/{id:guid}/turno/fondo", async (Guid id, PeticionFondo peticion, IContextoEmpresa c, IPermisosUsuario p, GestionCajas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.CambiarFondoAsync(e, id, peticion.Fondo, VeTodo(p), ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Corrige el dinero con el que se abrió. Queda anotado.").RequierePermiso(Permisos.CobroRegistrar);
        cajas.MapPost("/{id:guid}/turno/apuntes", async (Guid id, ApuntarEnCajaComando comando, IContextoEmpresa c, IPermisosUsuario p, GestionCajas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.ApuntarAsync(e, id, comando, VeTodo(p), ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Apunta dinero que entra en el cajón o sale de él sin ser de una venta.").RequierePermiso(Permisos.CobroRegistrar);
        cajas.MapDelete("/{id:guid}/turno/apuntes/{apunte:guid}", async (Guid id, Guid apunte, IContextoEmpresa c, IPermisosUsuario p, GestionCajas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.QuitarApunteAsync(e, id, apunte, VeTodo(p), ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Quita un apunte del cajón puesto por error. Queda anotado.").RequierePermiso(Permisos.CobroRegistrar);
        cajas.MapPost("/{id:guid}/cerrar", async (Guid id, CerrarCajaComando comando, IContextoEmpresa c, IPermisosUsuario p, GestionCajas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.CerrarAsync(e, id, comando, VeTodo(p), ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Cierra la caja con lo que se ha contado, y dice lo que sobra o falta.").RequierePermiso(Permisos.CobroRegistrar);

        MapearCierres(cajas.MapGroup("/cierres"));
        return rutas;
    }

    private static void MapearCierres(RouteGroupBuilder cierres)
    {
        cierres.MapGet("", async ([AsParameters] PeticionCierres p, IContextoEmpresa c, GestionCajas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await caso.TurnosAsync(e, p.Filtro(), ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Las veces que se han abierto y cerrado las cajas, las últimas primero.").RequierePermiso(Permisos.CobroRegistrar);
        cierres.MapGet("/lista.pdf", async ([AsParameters] PeticionCierres p, IContextoEmpresa c, GestionCajas caso, GenerarPdfInforme pdf, IReloj reloj, CancellationToken ct) =>
                c.EmpresaId is { } e
                    ? Pdf(await pdf.EjecutarAsync(e, ImpresosCajas.Lista(await caso.TurnosAsync(e, p.Filtro(), ct).ConfigureAwait(false), p.Subtitulo(), reloj.Zona), ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("La lista de cierres en PDF.").RequierePermiso(Permisos.CobroRegistrar);
        cierres.MapGet("/lista.csv", async ([AsParameters] PeticionCierres p, IContextoEmpresa c, GestionCajas caso, IReloj reloj, CancellationToken ct) =>
                c.EmpresaId is { } e ? EndpointsPreciosCompra.Csv(ImpresosCajas.CsvLista(await caso.TurnosAsync(e, p.Filtro(), ct).ConfigureAwait(false), reloj.Zona), "cierres-caja.csv") : SinEmpresa())
            .WithSummary("La lista de cierres para hoja de cálculo.").RequierePermiso(Permisos.CobroRegistrar).RequierePermiso(Permisos.DatosExportar);
        cierres.MapGet("/{id:guid}", async (Guid id, IContextoEmpresa c, IPermisosUsuario p, GestionCajas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.VerAsync(e, id, VeTodo(p), ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Un cierre: el arqueo, lo que entró y salió, las ventas y los cobros.").RequierePermiso(Permisos.CobroRegistrar);
        cierres.MapPost("/{id:guid}/reabrir", async (Guid id, PeticionMotivoCaja peticion, IContextoEmpresa c, GestionCajas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.ReabrirAsync(e, id, peticion.Motivo, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Vuelve a abrir el último cierre de una caja para corregirlo. Queda anotado quién y por qué.").RequierePermiso(Permisos.CajaGestionar);
        cierres.MapPut("/{id:guid}/nota", async (Guid id, PeticionNota peticion, IContextoEmpresa c, IPermisosUsuario p, GestionCajas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.AnotarAsync(e, id, peticion.Nota, VeTodo(p), ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Cambia la nota de un cierre.").RequierePermiso(Permisos.CobroRegistrar);
        cierres.MapGet("/{id:guid}/pdf", async (Guid id, bool? rollo, IContextoEmpresa c, IPermisosUsuario p, GestionCajas caso, ImprimirParte imprimir, IReloj reloj, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var cierre = await caso.VerAsync(e, id, VeTodo(p), ct).ConfigureAwait(false);
                return cierre.EsFallo ? ResultadosHttp.AProblema(cierre.Error) : Pdf(await imprimir.PdfAsync(e, ImpresosCajas.Cierre(cierre.Valor, reloj.Zona), rollo == true, ct).ConfigureAwait(false));
            })
            .WithSummary("Un cierre en PDF, en A4 o en el papel de 80 mm (rollo=true).").RequierePermiso(Permisos.CobroRegistrar);
        cierres.MapGet("/{id:guid}/rollo.svg", async (Guid id, IContextoEmpresa c, IPermisosUsuario p, GestionCajas caso, ImprimirParte imprimir, IReloj reloj, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var cierre = await caso.VerAsync(e, id, VeTodo(p), ct).ConfigureAwait(false);
                var rollo = cierre.EsFallo ? Resultado.Fallo<string>(cierre.Error) : await imprimir.EnRolloAsync(e, ImpresosCajas.Cierre(cierre.Valor, reloj.Zona), ct).ConfigureAwait(false);
                return rollo.EsCorrecto ? Results.Text(rollo.Valor, "image/svg+xml") : ResultadosHttp.AProblema(rollo.Error);
            })
            .WithSummary("Un cierre en el papel de 80 mm, como un dibujo que se imprime tal cual.").RequierePermiso(Permisos.CobroRegistrar);
    }

    /// <summary>Quien lleva las cajas ve lo que debería haber aunque se cierren a ciegas.</summary>
    private static bool VeTodo(IPermisosUsuario permisos) => permisos.Tiene(Permisos.CajaGestionar);

    private static IResult Pdf(Resultado<DocumentoPdf> documento) =>
        documento.EsCorrecto ? Results.File(documento.Valor.Contenido, "application/pdf", documento.Valor.NombreArchivo) : ResultadosHttp.AProblema(documento.Error);

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
