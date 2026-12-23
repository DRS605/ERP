using System.Text;
using AlxorCore.Api.Comun;
using AlxorCore.Contabilidad.Aplicacion.Plastico;
using AlxorCore.Contabilidad.Dominio.Plastico;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>El número de justificante y el NRC de una declaración ya presentada.</summary>
public sealed record CompletarPlasticoPeticion(string? Justificante, string? Nrc);

/// <summary>El día en que se pagó o se cobró y la cuenta contable del banco (la 572 si no se dice).</summary>
public sealed record PagarPlasticoPeticion(DateOnly Fecha, string? CuentaBanco);

/// <summary>Impuesto especial sobre los envases de plástico no reutilizables: modelos 592 y A22, con su libro.</summary>
internal static class EndpointsImpuestoPlastico
{
    private const string Ruta = "/impuesto-plastico";

    public static void MapearImpuestoPlastico(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup(Ruta).WithTags("Impuesto sobre los envases de plástico").RequireAuthorization();

        grupo.MapGet("/", (ActividadPlastico actividad, int? ejercicio, string? periodo, DestinoPlastico? destino, IContextoEmpresa contexto, DeclararPlastico caso, CancellationToken ct) =>
                ConEmpresaAsync(contexto, empresaId => caso.ObtenerAsync(empresaId, actividad, ejercicio, periodo, destino, ct)))
            .WithSummary("Un periodo del modelo 592 (fabricante o adquirente) o del A22: casillas, libro, avisos y lo que hay que revisar. Sin periodo, el que toca declarar.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/libro", LibroAsync)
            .WithSummary("El libro del periodo en CSV, con las columnas del anexo V de la Orden HFP/1314/2022.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/presentadas", async (ActividadPlastico actividad, IContextoEmpresa contexto, DeclararPlastico caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? Results.Ok(await caso.PresentadasAsync(empresaId, actividad, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Las declaraciones presentadas, con su resultado y lo que queda a favor de cada una.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapPost("/presentadas", (PresentarPlastico peticion, IContextoEmpresa contexto, DeclararPlastico caso, CancellationToken ct) =>
                ConEmpresaAsync(contexto, empresaId => caso.PresentarAsync(empresaId, peticion, ct), l => $"{Ruta}/presentadas/{l.Id}"))
            .WithSummary("Registra que un periodo se ha presentado: guarda sus casillas y su libro y, si se pide, hace el asiento.")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapPut("/presentadas/{id:guid}", (Guid id, CompletarPlasticoPeticion peticion, IContextoEmpresa contexto, DeclararPlastico caso, CancellationToken ct) =>
                ConEmpresaAsync(contexto, empresaId => caso.CompletarAsync(empresaId, id, peticion.Justificante, peticion.Nrc, ct)))
            .WithSummary("Apunta el número de justificante o el NRC de una declaración presentada.")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapPost("/presentadas/{id:guid}/pago", (Guid id, PagarPlasticoPeticion peticion, IContextoEmpresa contexto, DeclararPlastico caso, CancellationToken ct) =>
                ConEmpresaAsync(contexto, empresaId => caso.PagarAsync(empresaId, id, peticion.Fecha, peticion.CuentaBanco, ct)))
            .WithSummary("Apunta el pago o el cobro de una declaración, con su asiento si la contabilidad es completa.")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapPost("/presentadas/{id:guid}/anular", (Guid id, IContextoEmpresa contexto, DeclararPlastico caso, CancellationToken ct) =>
                ConEmpresaAsync(contexto, empresaId => caso.AnularAsync(empresaId, id, ct)))
            .WithSummary("Anula una declaración y deshace sus asientos, para volver a presentar el periodo.")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapGet("/datos", async (IContextoEmpresa contexto, DeclararPlastico caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? Results.Ok(await caso.ConfiguracionAsync(empresaId, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Los CIP de la empresa, cada cuánto declara y la persona de contacto.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapPut("/datos", (DatosConfiguracionPlastico datos, IContextoEmpresa contexto, DeclararPlastico caso, CancellationToken ct) =>
                ConEmpresaAsync(contexto, empresaId => caso.ConfigurarAsync(empresaId, datos, ct)))
            .WithSummary("Cambia los datos de la empresa en el impuesto.")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapGet("/apuntes/{id:guid}", (Guid id, IContextoEmpresa contexto, GestionApuntesPlastico caso, CancellationToken ct) =>
                ConEmpresaAsync(contexto, empresaId => caso.ObtenerAsync(empresaId, id, ct)))
            .WithSummary("Un apunte hecho a mano en el libro.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapPost("/apuntes", (DatosApuntePlastico datos, IContextoEmpresa contexto, GestionApuntesPlastico caso, CancellationToken ct) =>
                ConEmpresaAsync(contexto, empresaId => caso.CrearAsync(empresaId, datos, ct), a => $"{Ruta}/apuntes/{a.Id}"))
            .WithSummary("Apunta a mano en el libro: mermas, destrucciones, compras sin pedido, lo que se decide sobre una rectificativa o una devolución que se pide.")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapPut("/apuntes/{id:guid}", (Guid id, DatosApuntePlastico datos, IContextoEmpresa contexto, GestionApuntesPlastico caso, CancellationToken ct) =>
                ConEmpresaAsync(contexto, empresaId => caso.CambiarAsync(empresaId, id, datos, ct)))
            .WithSummary("Corrige un apunte hecho a mano, si su periodo no está presentado.")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapDelete("/apuntes/{id:guid}", (Guid id, IContextoEmpresa contexto, GestionApuntesPlastico caso, CancellationToken ct) =>
                ConEmpresaAsync(contexto, empresaId => caso.QuitarAsync(empresaId, id, ct)))
            .WithSummary("Quita un apunte hecho a mano, si su periodo no está presentado.")
            .RequierePermiso(Permisos.ContabilidadGestionar);
    }

    private static async Task<IResult> LibroAsync(ActividadPlastico actividad, int ejercicio, string periodo, IContextoEmpresa contexto, DeclararPlastico caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        var resultado = await caso.ObtenerAsync(empresaId, actividad, ejercicio, periodo, ct: ct).ConfigureAwait(false);
        if (resultado.EsFallo)
        {
            return ResultadosHttp.AProblema(resultado.Error);
        }

        var nombre = actividad switch
        {
            ActividadPlastico.Fabricante => "contabilidad-plastico",
            ActividadPlastico.Adquirente => "libro-existencias-plastico",
            _ => "devolucion-plastico",
        };
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(LibroPlasticoCsv.Generar(actividad, resultado.Valor.Libro))).ToArray();
        return Results.File(bytes, "text/csv; charset=utf-8", $"{nombre}-{resultado.Valor.Ejercicio}-{resultado.Valor.Periodo}.csv");
    }

    private static async Task<IResult> ConEmpresaAsync<T>(IContextoEmpresa contexto, Func<Guid, Task<Resultado<T>>> accion, Func<T, string>? creado = null)
    {
        if (contexto.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        var resultado = await accion(empresaId).ConfigureAwait(false);
        return resultado.EsFallo ? ResultadosHttp.AProblema(resultado.Error)
            : creado is null ? Results.Ok(resultado.Valor)
            : Results.Created(creado(resultado.Valor), resultado.Valor);
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
