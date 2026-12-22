using AlxorCore.Api.Comun;
using AlxorCore.Api.Contratos;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using System.Security.Claims;
using System.Text.Json;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace AlxorCore.Api.Endpoints;

/// <summary>Endpoints REST del módulo Organización (empresas y series).</summary>
public static class EndpointsOrganizacion
{
    public static IEndpointRouteBuilder MapearOrganizacion(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var empresas = rutas.MapGroup("/empresas").WithTags("Empresas");

        empresas.MapPost("", CrearAsync)
            .WithSummary("Crea una empresa; el usuario pasa a ser su propietario.")
            .RequireAuthorization();

        empresas.MapGet("", ListarMiasAsync)
            .WithSummary("Lista las empresas del usuario autenticado.")
            .RequireAuthorization();

        empresas.MapPost("/{empresaId:guid}/seleccionar", SeleccionarAsync)
            .WithSummary("Selecciona la empresa activa y devuelve un token con su alcance.")
            .RequireAuthorization();

        empresas.MapGet("/actual", ActualAsync)
            .WithSummary("Devuelve la empresa activa.")
            .RequireAuthorization();

        rutas.MapGet("/grupos/actual", (AlxorCore.Nucleo.Multiempresa.IContextoEmpresa contexto) =>
                Results.Ok(new { id = contexto.GrupoId }))
            .WithTags("Grupos")
            .WithSummary("Devuelve el grupo (holding) de la empresa activa; sus maestros son compartidos.")
            .RequireAuthorization();

        empresas.MapPut("/actual/cobro", DatosCobroAsync)
            .WithSummary("Fija los datos de cobro por domiciliación (IBAN e identificador del acreedor SEPA).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        empresas.MapPut("/actual/metodo-valoracion", MetodoValoracionAsync)
            .WithSummary("Fija el método de valoración de existencias/consumos de la empresa (parámetro de implantación).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        empresas.MapPut("/actual/exigir-2fa", ExigirDobleFactorAsync)
            .WithSummary("Exige (o no) la verificación en dos pasos a todos los usuarios de la empresa.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        empresas.MapPut("/actual/control-riesgo", ControlRiesgoAsync)
            .WithSummary("Fija el control de riesgo de la empresa (avisar, bloquear o cobrar al contado al superar el límite) y si lo pendiente de facturar suma al riesgo.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        empresas.MapPut("/actual/modalidad-facturacion", ModalidadFacturacionAsync)
            .WithSummary("Fija la modalidad del sistema de facturación (NoVerifactu, Verifactu o Sii): decide el QR de cotejo y la leyenda VERI*FACTU de las facturas.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        empresas.MapPut("/actual/plan", PlanAsync)
            .WithSummary("Cambia el plan de suscripción de la empresa (Autónomo, Pyme o Empresa).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        empresas.MapPut("/actual/plantilla", PlantillaAsync)
            .WithSummary("Configura la plantilla de documentos (datos de cabecera, contacto, color, pie y logotipo).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        var series = rutas.MapGroup("/series").WithTags("Series");

        series.MapGet("", ListarSeriesAsync)
            .WithSummary("Lista las series de la empresa activa.")
            .RequireAuthorization();

        series.MapPost("", CrearSerieAsync)
            .WithSummary("Crea una serie de numeración.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        series.MapGet("/asignaciones", ListarAsignacionesAsync)
            .WithSummary("Lista las asignaciones de serie (empresa/cliente/proveedor por documento).")
            .RequireAuthorization();

        series.MapPost("/asignaciones", AsignarSerieAsync)
            .WithSummary("Asigna una serie a un tipo de documento (empresa, cliente o proveedor).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        series.MapDelete("/asignaciones/{id:guid}", EliminarAsignacionAsync)
            .WithSummary("Elimina una asignación de serie.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        var formasPago = rutas.MapGroup("/formas-pago").WithTags("Formas de pago");

        formasPago.MapGet("", ListarFormasPagoAsync)
            .WithSummary("Lista las formas de pago (modalidades: contado, aplazada…). ?uso=cobros|pagos deja las que valen para eso; ?inactivas=true incluye las desactivadas.")
            .RequireAuthorization();

        formasPago.MapGet("/{id:guid}", ObtenerFormaPagoAsync)
            .WithSummary("Una forma de pago de la empresa.")
            .RequireAuthorization();

        formasPago.MapPost("/simulacion", SimularFormaPagoAsync)
            .WithSummary("Calcula sin guardar los vencimientos que daría una forma de pago (guardada o en edición) para un importe y una fecha.")
            .RequireAuthorization();

        formasPago.MapPost("", CrearFormaPagoAsync)
            .WithSummary("Crea una forma de pago.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        formasPago.MapPut("/{id:guid}", ActualizarFormaPagoAsync)
            .Accepts<DatosFormaPago>("application/json")
            .WithSummary("Actualiza una forma de pago. Solo cambia los campos enviados; los omitidos conservan su valor (null = vaciar).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        formasPago.MapDelete("/{id:guid}", EliminarFormaPagoAsync)
            .WithSummary("Desactiva una forma de pago.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        return rutas;
    }

    private static async Task<IResult> ListarFormasPagoAsync(IContextoEmpresa contexto, ListarFormasPago caso, string? uso, bool? inactivas, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        UsoFormaPago? filtro = null;
        if (!string.IsNullOrWhiteSpace(uso))
        {
            if (!Enum.TryParse<UsoFormaPago>(uso, ignoreCase: true, out var u) || !Enum.IsDefined(u))
            {
                return ResultadosHttp.AProblema(Error.Validacion("forma_pago.uso_invalido", "El uso debe ser «cobros», «pagos» o «ambos»."));
            }

            filtro = u;
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, inactivas == true, filtro, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ObtenerFormaPagoAsync(Guid id, IContextoEmpresa contexto, IConsultaFormasPago consulta, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var formas = await consulta.ListarAsync(contexto.EmpresaId.Value, incluirInactivas: true, ct).ConfigureAwait(false);
        var forma = formas.FirstOrDefault(f => f.Id == id);
        return forma is null
            ? ResultadosHttp.AProblema(Error.NoEncontrado("forma_pago.no_encontrada", "La forma de pago no existe."))
            : Results.Ok(forma);
    }

    /// <summary>Cuerpo de la simulación: los datos de la forma de pago, el importe y la fecha del documento (hoy si no se indica).</summary>
    internal sealed record SimulacionFormaPagoPeticion(DatosFormaPago? Forma, decimal Importe, DateOnly? Fecha);

    private static IResult SimularFormaPagoAsync(SimulacionFormaPagoPeticion peticion, IContextoEmpresa contexto, IReloj reloj)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (peticion.Forma is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("forma_pago.simulacion_sin_forma", "Faltan los datos de la forma de pago."));
        }

        var fecha = peticion.Fecha ?? reloj.Hoy;
        var r = SimuladorFormaPago.Simular(peticion.Forma, peticion.Importe, fecha);
        return r.EsCorrecto ? Results.Ok(r.Valor) : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> CrearFormaPagoAsync(DatosFormaPago datos, IContextoEmpresa contexto, GuardarFormaPago caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, null, datos, ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado("/formas-pago") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ActualizarFormaPagoAsync(Guid id, [FromBody] JsonElement cuerpo, IConsultaFormasPago consulta, IOptions<JsonOptions> json, IContextoEmpresa contexto, GuardarFormaPago caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var fusion = await ActualizacionParcial.FusionarAsync<FormaPagoDto, DatosFormaPago>(
            consulta.ObtenerAsync(id, ct), Error.NoEncontrado("formapago.no_encontrada", "La forma de pago no existe."), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        if (fusion.EsFallo)
        {
            return ResultadosHttp.AProblema(fusion.Error);
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, id, fusion.Valor, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok(r.Valor) : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> EliminarFormaPagoAsync(Guid id, IContextoEmpresa contexto, EliminarFormaPago caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.NoContent() : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ListarAsignacionesAsync(IContextoEmpresa contexto, ListarAsignacionesSerie caso, CancellationToken ct)
        => contexto.EmpresaId is null
            ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
            : Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));

    private static async Task<IResult> AsignarSerieAsync(AsignarSerieComando comando, IContextoEmpresa contexto, AsignarSerie caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado("/series/asignaciones") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> EliminarAsignacionAsync(Guid id, EliminarAsignacionSerie caso, CancellationToken ct)
    {
        var r = await caso.EjecutarAsync(id, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.NoContent() : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> CrearAsync(CrearEmpresaPeticion peticion, ClaimsPrincipal usuario, CrearEmpresa caso, CancellationToken ct)
    {
        var usuarioId = usuario.ObtenerUsuarioId();
        if (usuarioId is null)
        {
            return ResultadosHttp.AProblema(Error.NoAutenticado("auth.token_invalido", "El token no identifica al usuario."));
        }

        var comando = new CrearEmpresaComando(
            usuarioId.Value, peticion.Nif, peticion.RazonSocial,
            peticion.Calle, peticion.CodigoPostal, peticion.Poblacion, peticion.Provincia, peticion.RegimenIva, peticion.GrupoId);

        var resultado = await caso.EjecutarAsync(comando, ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? resultado.ACreado("/empresas/actual") : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> ListarMiasAsync(ClaimsPrincipal usuario, ListarMisEmpresas caso, CancellationToken ct)
    {
        var usuarioId = usuario.ObtenerUsuarioId();
        if (usuarioId is null)
        {
            return ResultadosHttp.AProblema(Error.NoAutenticado("auth.token_invalido", "El token no identifica al usuario."));
        }

        var empresas = await caso.EjecutarAsync(usuarioId.Value, ct).ConfigureAwait(false);
        return Results.Ok(empresas);
    }

    private static async Task<IResult> SeleccionarAsync(Guid empresaId, ClaimsPrincipal usuario, SeleccionarEmpresa caso,
        AlxorCore.Identidad.Aplicacion.CasosDeUso.ConsultarDobleFactor dobleFactor, CancellationToken ct)
    {
        var identidad = usuario.ObtenerIdentidad();
        if (identidad is null)
        {
            return ResultadosHttp.AProblema(Error.NoAutenticado("auth.token_invalido", "El token no identifica al usuario."));
        }

        var estado = await dobleFactor.EjecutarAsync(identidad.Id, ct).ConfigureAwait(false);
        var dobleFactorActivo = estado.EsCorrecto && estado.Valor.Activo;

        var resultado = await caso.EjecutarAsync(identidad, empresaId, dobleFactorActivo, ct).ConfigureAwait(false);
        return resultado.AOk();
    }

    private static async Task<IResult> ActualAsync(IContextoEmpresa contexto, ObtenerEmpresa caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false);
        return resultado.AOk();
    }

    private static async Task<IResult> DatosCobroAsync(DatosCobroComando comando, IContextoEmpresa contexto, ActualizarDatosCobro caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        return resultado.AOk();
    }

    private static async Task<IResult> ExigirDobleFactorAsync(ExigirDobleFactorComando comando, IContextoEmpresa contexto, ActualizarExigirDobleFactor caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> MetodoValoracionAsync(MetodoValoracionComando comando, IContextoEmpresa contexto, ActualizarMetodoValoracion caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> ControlRiesgoAsync(ControlRiesgoComando comando, IContextoEmpresa contexto, ActualizarControlRiesgo caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> ModalidadFacturacionAsync(ModalidadFacturacionComando comando, IContextoEmpresa contexto, ActualizarModalidadFacturacion caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> PlanAsync(CambiarPlanComando comando, IContextoEmpresa contexto, CambiarPlan caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> PlantillaAsync(PlantillaDocumentoComando comando, IContextoEmpresa contexto, ActualizarPlantillaDocumento caso, ZonasEmpresa zonas, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        zonas.Olvidar(contexto.EmpresaId.Value); // el domicilio decide la zona horaria
        return resultado.AOk();
    }

    private static async Task<IResult> ListarSeriesAsync(IContextoEmpresa contexto, ListarSeries caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var series = await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false);
        return Results.Ok(series);
    }

    private static async Task<IResult> CrearSerieAsync(CrearSeriePeticion peticion, IContextoEmpresa contexto, CrearSerie caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var comando = new CrearSerieComando(peticion.TipoDocumento, peticion.Ejercicio, peticion.Prefijo);
        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        return resultado.AOk();
    }
}
