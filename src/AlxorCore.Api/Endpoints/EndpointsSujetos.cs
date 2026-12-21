using System.Security.Claims;
using AlxorCore.Api.Comun;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Personalizacion.Aplicacion;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Api.Endpoints;

/// <summary>Endpoints REST de sujetos (identidad fiscal raíz de terceros) y vinculación de roles.</summary>
public static class EndpointsSujetos
{
    /// <summary>Petición para vincular/desvincular un tercero a un sujeto.</summary>
    public sealed record VincularSujetoPeticion(Guid? SujetoId);

    /// <summary>Respuesta de «resolver o crear»: el sujeto y si hubo que darlo de alta.</summary>
    public sealed record ResolverSujetoRespuesta(SujetoDto Sujeto, bool Creado);

    public static IEndpointRouteBuilder MapearSujetos(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var sujetos = rutas.MapGroup("/sujetos").WithTags("Sujetos");

        sujetos.MapGet("", BuscarAsync)
            .WithSummary("Busca sujetos por nombre o identificador fiscal (paginado), con los roles que desempeña cada uno.")
            .RequierePermiso(Permisos.ClienteLeer);

        sujetos.MapGet("/{id:guid}", ObtenerAsync)
            .WithSummary("Obtiene un sujeto y los roles (cliente/proveedor) que desempeña.")
            .RequierePermiso(Permisos.ClienteLeer);

        sujetos.MapGet("/{id:guid}/roles", async (Guid id, ListarRolesSujeto caso, CancellationToken ct) => Results.Ok(await caso.EjecutarAsync(id, ct).ConfigureAwait(false)))
            .WithSummary("Fichas del sujeto: clientes, proveedores/acreedores y agricultores que comparten su NIF y su razón social.")
            .RequierePermiso(Permisos.ClienteLeer);

        sujetos.MapGet("/identificar", IdentificarAsync)
            .WithSummary("Valida un NIF (o NIF-IVA) con el país de la ficha y dice si ya pertenece a un sujeto y en qué fichas se usa. Para avisar antes de guardar.")
            .RequierePermiso(Permisos.ClienteLeer);

        sujetos.MapPost("", CrearAsync)
            .WithSummary("Crea un sujeto (controla que el identificador fiscal no esté duplicado).")
            .RequierePermiso(Permisos.ClienteGestionar);

        sujetos.MapPost("/resolver", ResolverAsync)
            .WithSummary("Resuelve un sujeto por su identificador fiscal; lo crea si no existe (dedupe por NIF).")
            .RequierePermiso(Permisos.ClienteGestionar);

        sujetos.MapPut("/{id:guid}", ActualizarAsync)
            .WithSummary("Actualiza un sujeto.")
            .RequierePermiso(Permisos.ClienteGestionar);

        rutas.MapPost("/clientes/{id:guid}/sujeto", VincularClienteAsync)
            .WithSummary("Vincula el cliente a un sujeto (o lo desvincula con sujetoId nulo).")
            .RequierePermiso(Permisos.ClienteGestionar);

        rutas.MapPost("/proveedores/{id:guid}/sujeto", VincularProveedorAsync)
            .WithSummary("Vincula el proveedor a un sujeto (o lo desvincula con sujetoId nulo).")
            .RequierePermiso(Permisos.GastoGestionar);

        rutas.MapGet("/clientes/{id:guid}/condiciones", (Guid id, ObtenerCondicionesTercero caso, CancellationToken ct) => CondicionesAsync(TipoTercero.Cliente, id, caso, ct))
            .WithSummary("Condiciones del cliente en la empresa activa (forma de cobro, días, días de pago, cuenta por la que se le cobra y banco propio).")
            .RequierePermiso(Permisos.ClienteLeer);

        rutas.MapPut("/clientes/{id:guid}/condiciones", (Guid id, DatosCondicionesTercero datos, IContextoEmpresa contexto, GuardarCondicionesTercero caso, CancellationToken ct) => GuardarCondicionesAsync(TipoTercero.Cliente, id, datos, contexto, caso, ct))
            .WithSummary("Fija las condiciones del cliente en la empresa activa.")
            .RequierePermiso(Permisos.ClienteGestionar);

        rutas.MapGet("/proveedores/{id:guid}/condiciones", (Guid id, ObtenerCondicionesTercero caso, CancellationToken ct) => CondicionesAsync(TipoTercero.Proveedor, id, caso, ct))
            .WithSummary("Condiciones del proveedor en la empresa activa (forma de pago, días, días de pago, cuenta por la que se le paga, banco propio y cuenta de gasto).")
            .RequierePermiso(Permisos.CompraLeer);

        rutas.MapPut("/proveedores/{id:guid}/condiciones", (Guid id, DatosCondicionesTercero datos, IContextoEmpresa contexto, GuardarCondicionesTercero caso, CancellationToken ct) => GuardarCondicionesAsync(TipoTercero.Proveedor, id, datos, contexto, caso, ct))
            .WithSummary("Fija las condiciones del proveedor en la empresa activa.")
            .RequierePermiso(Permisos.GastoGestionar);

        // --- Bloque de contacto del sujeto (lo que comparten sus fichas): teléfonos, web, emails, personas, direcciones ---
        sujetos.MapGet("/{id:guid}/contactabilidad", async (Guid id, ContactabilidadSujeto caso, CancellationToken ct) => (await caso.ObtenerAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Contacto completo del sujeto: teléfonos, web, emails por uso, personas de contacto, direcciones y las fichas que lo comparten.")
            .RequierePermiso(Permisos.ClienteLeer);
        sujetos.MapPut("/{id:guid}/contactabilidad", async (Guid id, DatosContactabilidad datos, ContactabilidadSujeto caso, CancellationToken ct) => (await caso.GuardarAsync(id, datos, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Guarda de una vez el contacto del sujeto (todo o nada). Cada lista es el estado final: con id se modifica, sin id se crea, lo que falta se elimina; una lista nula no se toca.")
            .RequierePermiso(Permisos.ClienteGestionar);

        sujetos.MapGet("/{id:guid}/emails", async (Guid id, EmailsSujeto caso, CancellationToken ct) => Results.Ok(await caso.ListarAsync(id, ct).ConfigureAwait(false)))
            .WithSummary("Emails de un sujeto con su uso (facturas, presupuestos, pedidos, albaranes, pagos o general).").RequierePermiso(Permisos.ClienteLeer);
        sujetos.MapPost("/{id:guid}/emails", async (Guid id, DatosEmailSujeto datos, EmailsSujeto caso, CancellationToken ct) => (await caso.CrearAsync(id, datos, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Añade un email con su uso a un sujeto.").RequierePermiso(Permisos.ClienteGestionar);
        sujetos.MapPut("/emails/{eid:guid}", async (Guid eid, DatosEmailSujeto datos, EmailsSujeto caso, CancellationToken ct) => (await caso.ActualizarAsync(eid, datos, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Actualiza un email de un sujeto.").RequierePermiso(Permisos.ClienteGestionar);
        sujetos.MapDelete("/emails/{eid:guid}", async (Guid eid, EmailsSujeto caso, CancellationToken ct) => (await caso.EliminarAsync(eid, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina un email de un sujeto.").RequierePermiso(Permisos.ClienteGestionar);

        rutas.MapGet("/clientes/{id:guid}/destinatarios", async (Guid id, UsoCorreo? uso, IDestinatariosCorreo caso, CancellationToken ct) =>
                Results.Ok(await caso.DeClienteAsync(id, uso ?? UsoCorreo.General, ct).ConfigureAwait(false)))
            .WithSummary("Emails a los que enviar un documento del cliente según su uso (Facturas, Presupuestos, Pedidos, Albaranes, Pagos o General); los recomendados primero.")
            .RequierePermiso(Permisos.ClienteLeer);
        rutas.MapGet("/proveedores/{id:guid}/destinatarios", async (Guid id, UsoCorreo? uso, IDestinatariosCorreo caso, CancellationToken ct) =>
                Results.Ok(await caso.DeProveedorAsync(id, uso ?? UsoCorreo.General, ct).ConfigureAwait(false)))
            .WithSummary("Emails a los que enviar un documento al proveedor según su uso (Pedidos, Pagos…); los recomendados primero.")
            .RequierePermiso(Permisos.CompraLeer);

        // --- Colecciones 1:N del sujeto: direcciones, contactos, cuentas bancarias ---
        sujetos.MapGet("/{id:guid}/direcciones", async (Guid id, DireccionesSujeto caso, CancellationToken ct) => Results.Ok(await caso.ListarAsync(id, ct).ConfigureAwait(false)))
            .WithSummary("Direcciones de un sujeto (fiscal, de envío…).").RequierePermiso(Permisos.ClienteLeer);
        sujetos.MapPost("/{id:guid}/direcciones", async (Guid id, DatosDireccionSujeto datos, DireccionesSujeto caso, CancellationToken ct) => (await caso.CrearAsync(id, datos, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Añade una dirección a un sujeto.").RequierePermiso(Permisos.ClienteGestionar);
        sujetos.MapPut("/direcciones/{did:guid}", async (Guid did, DatosDireccionSujeto datos, DireccionesSujeto caso, CancellationToken ct) => (await caso.ActualizarAsync(did, datos, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Actualiza una dirección.").RequierePermiso(Permisos.ClienteGestionar);
        sujetos.MapDelete("/direcciones/{did:guid}", async (Guid did, DireccionesSujeto caso, CancellationToken ct) => (await caso.EliminarAsync(did, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina una dirección.").RequierePermiso(Permisos.ClienteGestionar);

        sujetos.MapGet("/{id:guid}/contactos", async (Guid id, ContactosSujeto caso, CancellationToken ct) => Results.Ok(await caso.ListarAsync(id, ct).ConfigureAwait(false)))
            .WithSummary("Personas de contacto de un sujeto.").RequierePermiso(Permisos.ClienteLeer);
        sujetos.MapPost("/{id:guid}/contactos", async (Guid id, DatosContactoSujeto datos, ContactosSujeto caso, CancellationToken ct) => (await caso.CrearAsync(id, datos, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Añade un contacto a un sujeto.").RequierePermiso(Permisos.ClienteGestionar);
        sujetos.MapPut("/contactos/{cid:guid}", async (Guid cid, DatosContactoSujeto datos, ContactosSujeto caso, CancellationToken ct) => (await caso.ActualizarAsync(cid, datos, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Actualiza un contacto.").RequierePermiso(Permisos.ClienteGestionar);
        sujetos.MapDelete("/contactos/{cid:guid}", async (Guid cid, ContactosSujeto caso, CancellationToken ct) => (await caso.EliminarAsync(cid, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina un contacto.").RequierePermiso(Permisos.ClienteGestionar);

        sujetos.MapGet("/{id:guid}/bancos", async (Guid id, CuentasBancariasSujeto caso, CancellationToken ct) => (await caso.ObtenerAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Pestaña Bancos: cuentas del sujeto (IBAN, entidad, BIC, titular, predeterminadas para cobros y pagos) y las fichas que las comparten.")
            .RequierePermiso(Permisos.ClienteLeer);
        sujetos.MapPut("/{id:guid}/bancos", GuardarBancosAsync)
            .WithSummary("Guarda todas las cuentas del sujeto de una vez (alta, cambio y baja); valida el IBAN y deriva entidad y BIC.")
            .RequierePermiso(Permisos.ClienteGestionar);
        rutas.MapGet("/comprobar-iban", async (string? iban, CuentasBancariasSujeto caso, CancellationToken ct) => Results.Ok(await caso.ComprobarAsync(iban, ct).ConfigureAwait(false)))
            .WithTags("Sujetos")
            .WithSummary("Comprueba un IBAN (dígitos de control) y devuelve su formato, país, y la entidad y el BIC del maestro de entidades bancarias del grupo (o de la lista estándar).")
            .RequireAuthorization();
        sujetos.MapGet("/{id:guid}/cuentas-bancarias", async (Guid id, CuentasBancariasSujeto caso, CancellationToken ct) => Results.Ok(await caso.ListarAsync(id, ct).ConfigureAwait(false)))
            .WithSummary("Cuentas bancarias de un sujeto.").RequierePermiso(Permisos.ClienteLeer);
        sujetos.MapPost("/{id:guid}/cuentas-bancarias", async (Guid id, DatosCuentaBancariaSujeto datos, CuentasBancariasSujeto caso, CancellationToken ct) => (await caso.CrearAsync(id, datos, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Añade una cuenta bancaria a un sujeto.").RequierePermiso(Permisos.ClienteGestionar);
        sujetos.MapPut("/cuentas-bancarias/{bid:guid}", async (Guid bid, DatosCuentaBancariaSujeto datos, CuentasBancariasSujeto caso, CancellationToken ct) => (await caso.ActualizarAsync(bid, datos, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Actualiza una cuenta bancaria.").RequierePermiso(Permisos.ClienteGestionar);
        sujetos.MapDelete("/cuentas-bancarias/{bid:guid}", async (Guid bid, CuentasBancariasSujeto caso, CancellationToken ct) => (await caso.EliminarAsync(bid, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina una cuenta bancaria.").RequierePermiso(Permisos.ClienteGestionar);

        // --- Mandatos SEPA del deudor en la empresa activa ---
        sujetos.MapGet("/{id:guid}/mandatos", async (Guid id, MandatosSepa caso, CancellationToken ct) => (await caso.ListarAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Mandatos SEPA del sujeto en la empresa activa, con su cuenta, su estado (vigente, pendiente de firma, caducado…), sus adeudos y la secuencia del siguiente.")
            .RequierePermiso(Permisos.ClienteLeer);
        sujetos.MapPost("/{id:guid}/mandatos", async (Guid id, DatosMandatoSepa datos, MandatosSepa caso, CancellationToken ct) => (await caso.CrearAsync(id, datos, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Da de alta un mandato SEPA (CORE o B2B, recurrente o único) en una cuenta del sujeto; sin referencia se le pone NIF-001.")
            .RequierePermiso(Permisos.ClienteGestionar);
        sujetos.MapGet("/mandatos/{mid:guid}", async (Guid mid, MandatosSepa caso, CancellationToken ct) => (await caso.ObtenerAsync(mid, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Un mandato SEPA con su cuenta y su uso.").RequierePermiso(Permisos.ClienteLeer);
        sujetos.MapPut("/mandatos/{mid:guid}", async (Guid mid, DatosMandatoSepa datos, MandatosSepa caso, CancellationToken ct) => (await caso.ActualizarAsync(mid, datos, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Cambia un mandato. Ya presentado al banco puede cambiar de referencia o de cuenta (el siguiente adeudo lo comunica), no de esquema ni de tipo.")
            .RequierePermiso(Permisos.ClienteGestionar);
        sujetos.MapPost("/mandatos/{mid:guid}/baja", async (Guid mid, DatosBajaMandato? datos, MandatosSepa caso, CancellationToken ct) =>
                (await caso.DarDeBajaAsync(mid, datos ?? new DatosBajaMandato(), ct).ConfigureAwait(false)).AOk())
            .WithSummary("Da de baja un mandato (revocado, sustituido…): deja de domiciliarse y se conserva.").RequierePermiso(Permisos.ClienteGestionar);
        sujetos.MapPost("/mandatos/{mid:guid}/reactivar", async (Guid mid, MandatosSepa caso, CancellationToken ct) => (await caso.ReactivarAsync(mid, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Vuelve a dar de alta un mandato de baja.").RequierePermiso(Permisos.ClienteGestionar);
        sujetos.MapDelete("/mandatos/{mid:guid}", async (Guid mid, MandatosSepa caso, CancellationToken ct) => (await caso.EliminarAsync(mid, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina un mandato que nunca se presentó al banco.").RequierePermiso(Permisos.ClienteGestionar);
        sujetos.MapGet("/mandatos/{mid:guid}/pdf", MandatoPdfAsync)
            .WithSummary("Impreso del mandato (orden de domiciliación SEPA CORE o B2B) para que lo firme el deudor.").RequierePermiso(Permisos.ClienteLeer);

        // --- Bloqueos y avisos de tercero por proceso en la empresa activa ---
        sujetos.MapGet("/bloqueos/vigentes", async (ListarBloqueosVigentes caso, CancellationToken ct) => Results.Ok(await caso.EjecutarAsync(ct).ConfigureAwait(false)))
            .WithSummary("Bloqueos y avisos vigentes hoy en la empresa activa (para marcar las listas de clientes y proveedores).")
            .RequierePermiso(Permisos.ClienteLeer);
        sujetos.MapGet("/{id:guid}/bloqueos", async (Guid id, ListarBloqueosTercero caso, CancellationToken ct) => Results.Ok(await caso.EjecutarAsync(id, ct).ConfigureAwait(false)))
            .WithSummary("Bloqueos y avisos de un tercero en la empresa activa: los activos y el histórico de los levantados.").RequierePermiso(Permisos.ClienteLeer);
        sujetos.MapPost("/{id:guid}/bloqueos", CrearBloqueoAsync)
            .WithSummary("Bloquea un tercero o le pone un aviso en un proceso (ventas, compras, una operación concreta, cobros, pagos o todo), con motivo y vigencia.")
            .RequierePermiso(Permisos.TerceroBloquear);
        sujetos.MapPut("/bloqueos/{bid:guid}", async (Guid bid, DatosBloqueoTercero datos, ModificarBloqueoTercero caso, CancellationToken ct) =>
                (await caso.EjecutarAsync(bid, datos, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Cambia un bloqueo activo: proceso, nivel (bloqueo o aviso), motivo o vigencia.").RequierePermiso(Permisos.TerceroBloquear);
        sujetos.MapDelete("/bloqueos/{bid:guid}", async (Guid bid, ClaimsPrincipal usuario, LevantarBloqueoTercero caso, CancellationToken ct) =>
                (await caso.EjecutarAsync(bid, usuario.NombreVisible(), ct).ConfigureAwait(false)).AOk())
            .WithSummary("Levanta un bloqueo: deja de aplicarse y queda en el histórico con quién y cuándo lo levantó.").RequierePermiso(Permisos.TerceroBloquear);

        return rutas;
    }

    // La pestaña Bancos guarda fuera de la ficha: si alguna ficha del sujeto exige IBAN en la empresa
    // activa, tiene que quedar al menos una cuenta activa (será la predeterminada para cobros y pagos).
    private static async Task<IResult> GuardarBancosAsync(
        Guid id, DatosBancosSujeto datos, IContextoEmpresa contexto, CuentasBancariasSujeto caso, ValidarCamposEstandar validar, CancellationToken ct)
    {
        if (contexto.EmpresaId is Guid empresaId)
        {
            var actual = await caso.ObtenerAsync(id, ct).ConfigureAwait(false);
            if (actual.EsFallo)
            {
                return ResultadosHttp.AProblema(actual.Error);
            }

            var iban = datos?.Cuentas?.FirstOrDefault(c => c.Activa && !string.IsNullOrWhiteSpace(c.Iban))?.Iban;
            foreach (var entidad in actual.Valor.Fichas.Select(f => f.Rol == "acreedor" ? "proveedor" : f.Rol).Distinct(StringComparer.Ordinal))
            {
                var regla = await validar.ComprobarCampoAsync(empresaId, entidad, "iban", iban, ct).ConfigureAwait(false);
                if (regla.EsFallo)
                {
                    return ResultadosHttp.AProblema(regla.Error);
                }
            }
        }

        return (await caso.GuardarAsync(id, datos ?? new DatosBancosSujeto(null), ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> MandatoPdfAsync(Guid mid, IContextoEmpresa contexto, AlxorCore.Documentos.Aplicacion.GenerarPdfMandato caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, mid, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.File(r.Valor.Contenido, "application/pdf", r.Valor.NombreArchivo) : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> CrearBloqueoAsync(Guid id, DatosBloqueoTercero datos, ClaimsPrincipal usuario, IContextoEmpresa contexto,
        CrearBloqueoTercero caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, id, datos, usuario.NombreVisible(), ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> CondicionesAsync(TipoTercero tipo, Guid terceroId, ObtenerCondicionesTercero caso, CancellationToken ct) =>
        Results.Ok(await caso.EjecutarAsync(tipo, terceroId, ct).ConfigureAwait(false));

    private static async Task<IResult> GuardarCondicionesAsync(TipoTercero tipo, Guid terceroId, DatosCondicionesTercero datos, IContextoEmpresa contexto, GuardarCondicionesTercero caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, tipo, terceroId, datos, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> BuscarAsync(IContextoEmpresa contexto, BuscarSujetos caso,
        string? texto, bool? incluirInactivos, int? pagina, int? tamanoPagina, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.GrupoId.Value, texto, incluirInactivos ?? false, Paginacion.Normalizar(pagina, tamanoPagina), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> IdentificarAsync(IContextoEmpresa contexto, IdentidadTerceros identidad,
        string? nif, string? nifIva, string? pais, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await identidad.IdentificarAsync(contexto.GrupoId.Value, nif, nifIva, pais, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ObtenerAsync(Guid id, ObtenerSujeto caso, CancellationToken ct) =>
        (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> CrearAsync(DatosSujeto datos, IContextoEmpresa contexto, CrearSujeto caso, ValidarCamposEstandar validar, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var estandar = await ValidarEstandarSujetoAsync(contexto, validar, datos, ct).ConfigureAwait(false);
        if (estandar.EsFallo)
        {
            return ResultadosHttp.AProblema(estandar.Error);
        }

        var resultado = await caso.EjecutarAsync(contexto.GrupoId.Value, datos, ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? resultado.ACreado($"/sujetos/{resultado.Valor.Id}") : ResultadosHttp.AProblema(resultado.Error);
    }

    private static Task<Resultado> ValidarEstandarSujetoAsync(IContextoEmpresa ctx, ValidarCamposEstandar validar, DatosSujeto datos, CancellationToken ct) =>
        ctx.EmpresaId is Guid emp
            ? validar.EjecutarAsync(emp, "sujeto", new Dictionary<string, string?> { ["identificador"] = datos.Identificador }, ct)
            : Task.FromResult(Resultado.Ok());

    private static async Task<IResult> ResolverAsync(DatosSujeto datos, IContextoEmpresa contexto, ResolverOCrearSujeto caso, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.GrupoId.Value, datos, ct).ConfigureAwait(false);
        return resultado.EsCorrecto
            ? Results.Ok(new ResolverSujetoRespuesta(resultado.Valor.Sujeto, resultado.Valor.Creado))
            : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> ActualizarAsync(Guid id, DatosSujeto datos, IContextoEmpresa contexto, ActualizarSujeto caso, ValidarCamposEstandar validar, CancellationToken ct)
    {
        var estandar = await ValidarEstandarSujetoAsync(contexto, validar, datos, ct).ConfigureAwait(false);
        if (estandar.EsFallo)
        {
            return ResultadosHttp.AProblema(estandar.Error);
        }

        return (await caso.EjecutarAsync(id, datos, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> VincularClienteAsync(Guid id, VincularSujetoPeticion peticion, VincularSujetoACliente caso, CancellationToken ct) =>
        (await caso.EjecutarAsync(id, peticion.SujetoId, ct).ConfigureAwait(false)).ASinContenido();

    private static async Task<IResult> VincularProveedorAsync(Guid id, VincularSujetoPeticion peticion, VincularSujetoAProveedor caso, CancellationToken ct) =>
        (await caso.EjecutarAsync(id, peticion.SujetoId, ct).ConfigureAwait(false)).ASinContenido();
}
