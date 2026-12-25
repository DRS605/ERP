using System.Security.Claims;
using System.Text.Json;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Personalizacion.Aplicacion;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using AlxorCore.Tesoreria.Aplicacion;

namespace AlxorCore.Api.Endpoints;

/// <summary>Endpoints REST del módulo Terceros (clientes).</summary>
public static class EndpointsTerceros
{
    public static IEndpointRouteBuilder MapearTerceros(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var clientes = rutas.MapGroup("/clientes").WithTags("Clientes");

        clientes.MapGet("", ListarAsync)
            .WithSummary("Lista los clientes de alta del grupo; ?incluirInactivos=true añade los dados de baja.")
            .RequierePermiso(Permisos.ClienteLeer);

        clientes.MapGet("/buscar", BuscarClientesAsync)
            .WithSummary("Busca clientes por texto (nombre, NIF, email) con paginación.")
            .RequierePermiso(Permisos.ClienteLeer);

        clientes.MapGet("/{id:guid}", ObtenerAsync)
            .WithSummary("Obtiene un cliente.")
            .RequierePermiso(Permisos.ClienteLeer);

        clientes.MapPost("", CrearAsync)
            .WithSummary("Crea un cliente.")
            .RequierePermiso(Permisos.ClienteGestionar);

        clientes.MapPut("/{id:guid}", ActualizarAsync)
            .Accepts<DatosCliente>("application/json")
            .WithSummary("Actualiza un cliente. Solo cambia los campos enviados; los omitidos conservan su valor (null = vaciar).")
            .RequierePermiso(Permisos.ClienteGestionar);

        clientes.MapPost("/importar", ImportarClientesAsync)
            .WithSummary("Importa clientes desde CSV (previsualiza o confirma).")
            .RequierePermiso(Permisos.ClienteGestionar);

        clientes.MapGet("/siguiente-codigo", async (IContextoEmpresa contexto, IRepositorioClientes repo, CancellationToken ct) =>
            {
                if (contexto.GrupoId is null)
                {
                    return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
                }

                return Results.Ok(new { codigo = await repo.CodigoPropuestoAsync(contexto.GrupoId.Value, ct).ConfigureAwait(false) });
            })
            .WithSummary("Siguiente código de cliente libre del grupo.")
            .RequierePermiso(Permisos.ClienteLeer);

        clientes.MapGet("/riesgos", async (IContextoEmpresa contexto, CalculoRiesgoClientes calculo, CancellationToken ct) =>
                contexto.EmpresaId is null || contexto.GrupoId is null
                    ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : Results.Ok(await calculo.TodosAsync(contexto.EmpresaId.Value, contexto.GrupoId.Value, ct).ConfigureAwait(false)))
            .WithSummary("Riesgo de los clientes con límite o algo pendiente, del más comprometido al menos.")
            .RequierePermiso(Permisos.ClienteLeer);

        clientes.MapGet("/{id:guid}/riesgo", async (Guid id, IContextoEmpresa contexto, CalculoRiesgoClientes calculo, CancellationToken ct) =>
                contexto.EmpresaId is null
                    ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : (await calculo.ClienteAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Riesgo del cliente: desglose, disponible, descubierto sobre avales y documentos que lo forman.")
            .RequierePermiso(Permisos.ClienteLeer);

        clientes.MapGet("/{id:guid}/facturados", async (Guid id, ListarFacturadosACliente caso, CancellationToken ct) => Results.Ok(await caso.EjecutarAsync(id, ct).ConfigureAwait(false)))
            .WithSummary("Los clientes cuyas entregas se facturan a este.")
            .RequierePermiso(Permisos.ClienteLeer);

        clientes.MapGet("/actividad", async (IContextoEmpresa contexto, ConsultarActividadTerceros caso, CancellationToken ct, int? ejercicio = null) =>
                contexto.EmpresaId is null
                    ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : (await caso.TodosAsync(contexto.EmpresaId.Value, LadoActividad.Clientes, ejercicio, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Ventas sin IVA de cada cliente en el ejercicio (?ejercicio=, por defecto el actual) hasta hoy, frente al anterior hasta la misma fecha y completo.")
            .RequierePermiso(Permisos.FacturaLeer);

        clientes.MapGet("/{id:guid}/actividad", async (Guid id, IContextoEmpresa contexto, ConsultarActividadTerceros caso, CancellationToken ct, int? ejercicio = null) =>
                contexto.EmpresaId is null
                    ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : (await caso.TerceroAsync(contexto.EmpresaId.Value, LadoActividad.Clientes, id, ejercicio, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Ventas del cliente en el ejercicio y el anterior, variación, pendiente de cobro y sus últimas facturas.")
            .RequierePermiso(Permisos.FacturaLeer);

        clientes.MapGet("/{id:guid}/situacion", async (Guid id, IContextoEmpresa contexto, ConsultarSituacionTerceros caso, CancellationToken ct) =>
                contexto.EmpresaId is null
                    ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : (await caso.ClienteAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Situación del cliente en la empresa: riesgo y su desglose, facturas y cartera pendientes, pedidos abiertos, albaranes sin facturar, presupuestos abiertos, ventas del ejercicio y bloqueos vigentes.")
            .RequierePermiso(Permisos.ClienteLeer);

        clientes.MapGet("/{id:guid}/situacion/pdf", async (Guid id, IContextoEmpresa contexto, ConsultarSituacionTerceros caso, GenerarPdfFicha pdf, CancellationToken ct) =>
            {
                if (contexto.EmpresaId is not { } empresaId)
                {
                    return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
                }

                var situacion = await caso.ClienteAsync(empresaId, id, ct).ConfigureAwait(false);
                if (situacion.EsFallo)
                {
                    return ResultadosHttp.AProblema(situacion.Error);
                }

                var r = await pdf.EjecutarAsync(empresaId, ImpresoSituacionTerceros.Cliente(situacion.Valor), ct).ConfigureAwait(false);
                return r.EsCorrecto ? Results.File(r.Valor.Contenido, "application/pdf", r.Valor.NombreArchivo) : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Impreso (PDF) de la situación del cliente con la plantilla de la empresa.")
            .RequierePermiso(Permisos.ClienteLeer);

        clientes.MapGet("/{id:guid}/credito", async (Guid id, ObtenerCreditoCliente caso, CancellationToken ct) =>
                (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Límite de riesgo, avales e historial de cambios del límite del cliente.")
            .RequierePermiso(Permisos.ClienteLeer);

        clientes.MapPut("/{id:guid}/limite-riesgo", async (Guid id, ComandoLimiteRiesgo comando, CambiarLimiteRiesgoCliente caso, CancellationToken ct) =>
                (await caso.EjecutarAsync(id, comando, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Cambia el límite de riesgo del cliente (0 o vacío = sin límite) y deja el motivo en el historial.")
            .RequierePermiso(Permisos.ClienteGestionar);

        clientes.MapPut("/{id:guid}/avales", async (Guid id, ComandoAvalesCliente comando, EstablecerAvalesCliente caso, CancellationToken ct) =>
                (await caso.EjecutarAsync(id, comando, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Sustituye los avales y garantías del cliente.")
            .RequierePermiso(Permisos.ClienteGestionar);

        clientes.MapPost("/{id:guid}/baja", async (Guid id, BajasTerceros caso, CancellationToken ct) =>
                (await caso.CambiarEstadoClienteAsync(id, false, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Da de baja al cliente: deja de ofrecerse en los documentos nuevos y conserva su histórico.")
            .RequierePermiso(Permisos.ClienteGestionar);

        clientes.MapPost("/{id:guid}/reactivar", async (Guid id, BajasTerceros caso, CancellationToken ct) =>
                (await caso.CambiarEstadoClienteAsync(id, true, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Vuelve a dar de alta al cliente dado de baja.")
            .RequierePermiso(Permisos.ClienteGestionar);

        clientes.MapDelete("/{id:guid}", async (Guid id, BajasTerceros caso, CancellationToken ct) =>
                (await caso.EliminarClienteAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Elimina el cliente si no se ha usado en ninguna empresa del grupo; si se ha usado responde 409 cliente.en_uso (se puede dar de baja).")
            .RequierePermiso(Permisos.ClienteGestionar);

        var proveedores = rutas.MapGroup("/proveedores").WithTags("Proveedores");

        proveedores.MapGet("", ListarProvAsync)
            .WithSummary("Lista los proveedores y acreedores de alta del grupo; ?clase=proveedor|acreedor y ?tipoAcreedor=Profesional… filtran y ?incluirInactivos=true añade los dados de baja.")
            .RequierePermiso(Permisos.CompraLeer);

        proveedores.MapGet("/buscar", BuscarProvAsync)
            .WithSummary("Busca proveedores por texto (nombre, NIF, email) con paginación; ?clase=proveedor|acreedor y ?tipoAcreedor= filtran.")
            .RequierePermiso(Permisos.CompraLeer);

        proveedores.MapGet("/tipos-acreedor", () => Results.Ok(TiposAcreedor.Catalogo))
            .WithSummary("Tipos de acreedor con su cuenta de gasto habitual y la parte fiscal que se propone (IVA, retención de persona física y de sociedad, clave).")
            .RequierePermiso(Permisos.CompraLeer);

        proveedores.MapGet("/actividad", async (IContextoEmpresa contexto, ConsultarActividadTerceros caso, CancellationToken ct, int? ejercicio = null) =>
                contexto.EmpresaId is null
                    ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : (await caso.TodosAsync(contexto.EmpresaId.Value, LadoActividad.Proveedores, ejercicio, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Compras sin IVA (gastos registrados) de cada proveedor o acreedor en el ejercicio hasta hoy, frente al anterior hasta la misma fecha y completo.")
            .RequierePermiso(Permisos.GastoLeer);

        proveedores.MapGet("/{id:guid}/actividad", async (Guid id, IContextoEmpresa contexto, ConsultarActividadTerceros caso, CancellationToken ct, int? ejercicio = null) =>
                contexto.EmpresaId is null
                    ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : (await caso.TerceroAsync(contexto.EmpresaId.Value, LadoActividad.Proveedores, id, ejercicio, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Compras al proveedor en el ejercicio y el anterior, variación, pendiente de pago y sus últimas facturas.")
            .RequierePermiso(Permisos.GastoLeer);

        proveedores.MapGet("/{id:guid}/situacion", async (Guid id, IContextoEmpresa contexto, ConsultarSituacionTerceros caso, CancellationToken ct) =>
                contexto.EmpresaId is null
                    ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : (await caso.ProveedorAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Situación del proveedor o acreedor en la empresa: pendiente de pago frente a su límite, vencimientos, pedidos de compra abiertos, albaranes sin facturar, compras del ejercicio y bloqueos vigentes.")
            .RequierePermiso(Permisos.CompraLeer);

        proveedores.MapGet("/{id:guid}/situacion/pdf", async (Guid id, IContextoEmpresa contexto, ConsultarSituacionTerceros caso, GenerarPdfFicha pdf, CancellationToken ct) =>
            {
                if (contexto.EmpresaId is not { } empresaId)
                {
                    return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
                }

                var situacion = await caso.ProveedorAsync(empresaId, id, ct).ConfigureAwait(false);
                if (situacion.EsFallo)
                {
                    return ResultadosHttp.AProblema(situacion.Error);
                }

                var r = await pdf.EjecutarAsync(empresaId, ImpresoSituacionTerceros.Proveedor(situacion.Valor), ct).ConfigureAwait(false);
                return r.EsCorrecto ? Results.File(r.Valor.Contenido, "application/pdf", r.Valor.NombreArchivo) : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Impreso (PDF) de la situación del proveedor o acreedor con la plantilla de la empresa.")
            .RequierePermiso(Permisos.CompraLeer);

        proveedores.MapGet("/{id:guid}", ObtenerProvAsync)
            .WithSummary("Obtiene un proveedor.")
            .RequierePermiso(Permisos.CompraLeer);

        proveedores.MapPost("", CrearProvAsync)
            .WithSummary("Crea un proveedor.")
            .RequierePermiso(Permisos.GastoGestionar);

        proveedores.MapPost("/importar", ImportarProveedoresAsync)
            .WithSummary("Importa proveedores por lotes desde CSV (previsualizar o aplicar).")
            .RequierePermiso(Permisos.GastoGestionar);

        proveedores.MapPost("/{id:guid}/baja", async (Guid id, BajasTerceros caso, CancellationToken ct) =>
                (await caso.CambiarEstadoProveedorAsync(id, false, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Da de baja al proveedor: deja de ofrecerse en los documentos nuevos y conserva su histórico.")
            .RequierePermiso(Permisos.GastoGestionar);

        proveedores.MapPost("/{id:guid}/reactivar", async (Guid id, BajasTerceros caso, CancellationToken ct) =>
                (await caso.CambiarEstadoProveedorAsync(id, true, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Vuelve a dar de alta al proveedor dado de baja.")
            .RequierePermiso(Permisos.GastoGestionar);

        proveedores.MapDelete("/{id:guid}", async (Guid id, BajasTerceros caso, CancellationToken ct) =>
                (await caso.EliminarProveedorAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Elimina el proveedor si no se ha usado en ninguna empresa del grupo; si se ha usado responde 409 proveedor.en_uso (se puede dar de baja).")
            .RequierePermiso(Permisos.GastoGestionar);

        proveedores.MapGet("/siguiente-codigo", async (IContextoEmpresa contexto, IRepositorioProveedores repo, CancellationToken ct) =>
            {
                if (contexto.GrupoId is null)
                {
                    return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
                }

                return Results.Ok(new { codigo = await repo.CodigoPropuestoAsync(contexto.GrupoId.Value, ct).ConfigureAwait(false) });
            })
            .WithSummary("Siguiente código de proveedor libre del grupo.")
            .RequierePermiso(Permisos.CompraLeer);

        proveedores.MapPut("/{id:guid}", ActualizarProvAsync)
            .Accepts<DatosProveedor>("application/json")
            .WithSummary("Actualiza un proveedor. Solo cambia los campos enviados; los omitidos conservan su valor (null = vaciar).")
            .RequierePermiso(Permisos.GastoGestionar);

        var agricultores = rutas.MapGroup("/agricultores").WithTags("Agricultores");

        agricultores.MapGet("", ListarAgriAsync)
            .WithSummary("Lista los agricultores/socios de alta del grupo; ?incluirInactivos=true añade los dados de baja.")
            .RequierePermiso(Permisos.CompraLeer);

        agricultores.MapGet("/buscar", BuscarAgriAsync)
            .WithSummary("Busca agricultores por texto (nombre, código, NIF, nº socio, email) con paginación.")
            .RequierePermiso(Permisos.CompraLeer);

        agricultores.MapGet("/{id:guid}", ObtenerAgriAsync)
            .WithSummary("Obtiene un agricultor.")
            .RequierePermiso(Permisos.CompraLeer);

        agricultores.MapGet("/siguiente-codigo", async (IContextoEmpresa contexto, IRepositorioAgricultores repo, CancellationToken ct) =>
            {
                if (contexto.GrupoId is null)
                {
                    return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
                }

                return Results.Ok(new { codigo = await repo.CodigoPropuestoAsync(contexto.GrupoId.Value, ct).ConfigureAwait(false) });
            })
            .WithSummary("Siguiente código de agricultor libre del grupo.")
            .RequierePermiso(Permisos.CompraLeer);

        agricultores.MapPost("", CrearAgriAsync)
            .WithSummary("Crea un agricultor.")
            .RequierePermiso(Permisos.GastoGestionar);

        agricultores.MapPut("/{id:guid}", ActualizarAgriAsync)
            .Accepts<DatosAgricultor>("application/json")
            .WithSummary("Actualiza un agricultor. Solo cambia los campos enviados; los omitidos conservan su valor (null = vaciar).")
            .RequierePermiso(Permisos.GastoGestionar);

        agricultores.MapPost("/{id:guid}/baja", async (Guid id, BajasAgricultores caso, CancellationToken ct) =>
                (await caso.CambiarEstadoAsync(id, false, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Da de baja al agricultor: deja de ofrecerse en los documentos nuevos y conserva su histórico.")
            .RequierePermiso(Permisos.GastoGestionar);

        agricultores.MapPost("/{id:guid}/reactivar", async (Guid id, BajasAgricultores caso, CancellationToken ct) =>
                (await caso.CambiarEstadoAsync(id, true, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Vuelve a dar de alta al agricultor dado de baja.")
            .RequierePermiso(Permisos.GastoGestionar);

        agricultores.MapDelete("/{id:guid}", async (Guid id, BajasAgricultores caso, CancellationToken ct) =>
                (await caso.EliminarAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Elimina el agricultor si no se ha usado; si se ha usado responde 409 agricultor.en_uso (se puede dar de baja).")
            .RequierePermiso(Permisos.GastoGestionar);

        agricultores.MapPost("/{id:guid}/proveedor", async (Guid id, ProveedorDeAgricultorPeticion? peticion, ProveedorAgricultor caso, CancellationToken ct) =>
                (await caso.VincularAsync(id, peticion?.ProveedorId, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Ficha de proveedor con la que se compra al agricultor: la indicada (de su mismo NIF) o, sin indicarla, la única de su NIF o una nueva. Su régimen, IVA y retención pasan a llevarse desde el agricultor; 409 agricultor.proveedor_elegir si su NIF tiene varias.")
            .RequierePermiso(Permisos.GastoGestionar);

        agricultores.MapDelete("/{id:guid}/proveedor", async (Guid id, ProveedorAgricultor caso, CancellationToken ct) =>
                (await caso.DesvincularAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Deja de comprar al agricultor con su ficha de proveedor (la ficha sigue y su parte fiscal vuelve a editarse en ella).")
            .RequierePermiso(Permisos.GastoGestionar);

        var zonas = rutas.MapGroup("/zonas-reparto").WithTags("Zonas de reparto");
        zonas.MapGet("", async (bool? soloActivas, IContextoEmpresa contexto, ListarZonasReparto caso, CancellationToken ct) =>
            contexto.GrupoId is null
                ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                : Results.Ok(await caso.EjecutarAsync(contexto.GrupoId.Value, soloActivas ?? false, ct).ConfigureAwait(false)))
            .WithSummary("Lista las zonas/rutas de reparto del grupo, con sus días, transportista, próximo reparto y cuántos clientes y direcciones las usan.")
            .RequierePermiso(Permisos.ClienteLeer);
        zonas.MapGet("/{id:guid}", async (Guid id, ObtenerZonaReparto caso, CancellationToken ct) =>
            (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Lee una zona/ruta de reparto.")
            .RequierePermiso(Permisos.ClienteLeer);
        zonas.MapGet("/{id:guid}/clientes", async (Guid id, ObtenerZonaReparto caso, CancellationToken ct) =>
            (await caso.ClientesAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Clientes de la zona/ruta: los que la tienen en su ficha y los que tienen en ella una dirección de envío (con quién recibe, teléfono y horario).")
            .RequierePermiso(Permisos.ClienteLeer);
        zonas.MapPost("", async (DatosZonaReparto datos, IContextoEmpresa contexto, CrearZonaReparto caso, CancellationToken ct) =>
            contexto.GrupoId is null
                ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                : (await caso.EjecutarAsync(contexto.GrupoId.Value, datos, ct).ConfigureAwait(false)).ACreado("/zonas-reparto"))
            .WithSummary("Crea una zona/ruta de reparto.")
            .RequierePermiso(Permisos.EmpresaAjustes);
        zonas.MapPut("/{id:guid}", async (Guid id, DatosZonaReparto datos, IContextoEmpresa contexto, ActualizarZonaReparto caso, CancellationToken ct) =>
            contexto.GrupoId is null
                ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                : (await caso.EjecutarAsync(contexto.GrupoId.Value, id, datos, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Actualiza una zona/ruta de reparto.")
            .RequierePermiso(Permisos.EmpresaAjustes);
        zonas.MapDelete("/{id:guid}", async (Guid id, EliminarZonaReparto caso, CancellationToken ct) =>
            (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina una zona/ruta de reparto. Si la usa algún cliente o dirección de envío responde 409: se desactiva en su lugar.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        var entidades = rutas.MapGroup("/entidades-bancarias").WithTags("Entidades bancarias");
        entidades.MapGet("", async (bool? soloActivas, IContextoEmpresa contexto, MaestroEntidadesBancarias caso, CancellationToken ct) =>
            contexto.GrupoId is null
                ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                : Results.Ok(await caso.ListarAsync(contexto.GrupoId.Value, soloActivas ?? false, ct).ConfigureAwait(false)))
            .WithSummary("Maestro de entidades bancarias del grupo (país, código en el IBAN, nombre, BIC, contacto) con cuántas cuentas de terceros hay en cada una. La primera vez se siembra con la lista estándar; ?soloActivas=true quita las de baja.")
            .RequireAuthorization();
        entidades.MapGet("/{id:guid}", async (Guid id, MaestroEntidadesBancarias caso, CancellationToken ct) =>
            (await caso.ObtenerAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Lee una entidad bancaria.")
            .RequireAuthorization();
        entidades.MapGet("/{id:guid}/uso", async (Guid id, MaestroEntidadesBancarias caso, CancellationToken ct) =>
            (await caso.UsoAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Cuentas que están en la entidad: las de los terceros del grupo (con su titular y sus fichas) y las de la empresa activa.")
            .RequierePermiso(Permisos.ClienteLeer);
        entidades.MapPost("", async (DatosEntidadBancaria datos, IContextoEmpresa contexto, MaestroEntidadesBancarias caso, CancellationToken ct) =>
            contexto.GrupoId is null
                ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                : (await caso.CrearAsync(contexto.GrupoId.Value, datos, ct).ConfigureAwait(false)).ACreado("/entidades-bancarias"))
            .WithSummary("Da de alta una entidad bancaria propia del grupo (un banco extranjero, una caja que no está en la lista).")
            .RequierePermiso(Permisos.EmpresaAjustes);
        entidades.MapPut("/{id:guid}", ActualizarEntidadBancariaAsync)
            .WithSummary("Modifica una entidad bancaria (solo lo que se envía). De las estándar no cambian el país ni el código.")
            .RequierePermiso(Permisos.EmpresaAjustes);
        entidades.MapPost("/{id:guid}/restablecer", async (Guid id, MaestroEntidadesBancarias caso, CancellationToken ct) =>
            (await caso.RestablecerAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Vuelve a poner el nombre y el BIC de la lista estándar.")
            .RequierePermiso(Permisos.EmpresaAjustes);
        entidades.MapDelete("/{id:guid}", async (Guid id, MaestroEntidadesBancarias caso, CancellationToken ct) =>
            (await caso.EliminarAsync(id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina una entidad propia sin cuentas. Las estándar y las que tienen cuentas responden 409: se dan de baja.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        var transportistas = rutas.MapGroup("/transportistas").WithTags("Transportistas");
        transportistas.MapGet("", async (bool? soloActivos, IContextoEmpresa contexto, ListarTransportistas caso, CancellationToken ct) =>
            contexto.GrupoId is null
                ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                : Results.Ok(await caso.EjecutarAsync(contexto.GrupoId.Value, soloActivos ?? false, ct).ConfigureAwait(false)))
            .WithSummary("Lista los transportistas del grupo con su flota, conductores y cuántas rutas, clientes y proveedores los usan; ?soloActivos=true quita los de baja.")
            .RequierePermiso(Permisos.ClienteLeer);

        transportistas.MapGet("/siguiente-codigo", async (IContextoEmpresa contexto, SiguienteCodigoTransportista caso, CancellationToken ct) =>
            contexto.GrupoId is null
                ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                : Results.Ok(new { codigo = await caso.EjecutarAsync(contexto.GrupoId.Value, ct).ConfigureAwait(false) }))
            .WithSummary("Código que se le daría a un transportista nuevo si no se indica otro.")
            .RequierePermiso(Permisos.ClienteLeer);

        transportistas.MapGet("/{id:guid}", async (Guid id, ObtenerTransportista caso, CancellationToken ct) =>
            (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Ficha de un transportista: identificación, acreedor de portes, vehículos y conductores.")
            .RequierePermiso(Permisos.ClienteLeer);

        transportistas.MapPost("", async (DatosTransportista datos, IContextoEmpresa contexto, FichaTransportistas caso, CancellationToken ct) =>
            {
                if (contexto.GrupoId is null)
                {
                    return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
                }

                var r = await caso.CrearAsync(contexto.GrupoId.Value, datos, ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/transportistas/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Da de alta un transportista (agencia, transportista por carretera o medios propios): sujeto + rol, como clientes y proveedores.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        transportistas.MapPut("/{id:guid}", ActualizarTransportistaAsync)
            .WithSummary("Modifica un transportista: los campos que no se envían se conservan; si se envían vehículos o conductores, la lista sustituye a la anterior.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        transportistas.MapPost("/{id:guid}/baja", async (Guid id, BajasTransportistas caso, CancellationToken ct) =>
            (await caso.CambiarEstadoAsync(id, false, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Da de baja al transportista: deja de proponerse en documentos nuevos y conserva su histórico.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        transportistas.MapPost("/{id:guid}/reactivar", async (Guid id, BajasTransportistas caso, CancellationToken ct) =>
            (await caso.CambiarEstadoAsync(id, true, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Vuelve a dar de alta al transportista dado de baja.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        transportistas.MapDelete("/{id:guid}", async (Guid id, BajasTransportistas caso, CancellationToken ct) =>
            (await caso.EliminarAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Elimina el transportista si no se ha usado; si cubre rutas, es habitual de algún tercero o figura en documentos responde 409 transportista.en_uso (se puede dar de baja).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        transportistas.MapGet("/{id:guid}/uso", async (Guid id, UsoTransportistas caso, CancellationToken ct) =>
            (await caso.ListarAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Rutas que cubre y clientes y proveedores que lo tienen como transportista habitual.")
            .RequierePermiso(Permisos.ClienteLeer);

        transportistas.MapPost("/{id:guid}/traspasar", async (Guid id, PeticionTraspasoTransportista p, UsoTransportistas caso, CancellationToken ct) =>
            (await caso.TraspasarAsync(id, p.DestinoId, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Pasa a otro transportista (o deja sin transportista) sus rutas y los clientes y proveedores que lo tienen como habitual; los documentos hechos no cambian.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        var tipos = rutas.MapGroup("/tipos-tercero").WithTags("Tipos de tercero");

        tipos.MapGet("", async (AmbitoCategoria? ambito, bool? soloActivos, IContextoEmpresa contexto, ListarCategoriasTercero caso, CancellationToken ct) =>
            {
                if (contexto.GrupoId is null)
                {
                    return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
                }

                return Results.Ok(await caso.EjecutarAsync(contexto.GrupoId.Value, ambito, soloActivos ?? false, ct).ConfigureAwait(false));
            })
            .WithSummary("Lista los tipos de tercero (opcionalmente por ámbito y solo activos), con cuántos clientes y proveedores llevan cada uno.")
            .RequierePermiso(Permisos.ClienteLeer);

        tipos.MapGet("/{id:guid}", async (Guid id, ObtenerCategoriaTercero caso, CancellationToken ct) =>
            (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Un tipo de tercero con cuántos clientes y proveedores lo llevan.")
            .RequierePermiso(Permisos.ClienteLeer);

        tipos.MapGet("/{id:guid}/uso", async (Guid id, UsoCategoriaTercero caso, CancellationToken ct) =>
            (await caso.ListarAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Clientes y proveedores que llevan el tipo y, en cada empresa del grupo, reglas de contabilización y cargos por defecto que lo usan.")
            .RequierePermiso(Permisos.ClienteLeer);

        tipos.MapPost("/{id:guid}/traspasar", async (Guid id, PeticionTraspasoTipoTercero p, UsoCategoriaTercero caso, CancellationToken ct) =>
            (await caso.TraspasarAsync(id, p.DestinoId, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Pasa a otro tipo (o deja sin tipo) los clientes y proveedores que llevan este; las reglas y cargos por defecto no cambian.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        tipos.MapPost("", async (DatosCategoriaTercero p, IContextoEmpresa contexto, CrearCategoriaTercero caso, CancellationToken ct) =>
            {
                if (contexto.GrupoId is null)
                {
                    return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
                }

                var r = await caso.EjecutarAsync(contexto.GrupoId.Value, p, ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/tipos-tercero/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Crea un tipo de tercero.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        tipos.MapPut("/{id:guid}", ActualizarTipoTerceroAsync)
            .WithSummary("Edita un tipo de tercero (solo cambian los campos enviados). Si cambia el nombre, el nuevo se lleva a sus clientes, " +
                         "proveedores, reglas de contabilización, cargos por defecto y documentos pendientes de contabilizar de todas las empresas del grupo.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        tipos.MapDelete("/{id:guid}", async (Guid id, EliminarCategoriaTercero caso, CancellationToken ct) =>
            (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina un tipo de tercero que no lleva nadie (409 si está en uso: desactívalo o pasa antes sus terceros a otro).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        var comerciales = rutas.MapGroup("/comerciales").WithTags("Comerciales");

        comerciales.MapGet("", async (bool? soloActivos, IContextoEmpresa contexto, ListarComerciales caso, CancellationToken ct) =>
            {
                if (contexto.GrupoId is null)
                {
                    return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
                }

                return Results.Ok(await caso.EjecutarAsync(contexto.GrupoId.Value, soloActivos ?? false, ct).ConfigureAwait(false));
            })
            .WithSummary("Lista los comerciales y agentes del grupo (con su responsable y cuántos clientes atienden); ?soloActivos=true quita los de baja.")
            .RequierePermiso(Permisos.ClienteLeer);

        comerciales.MapGet("/siguiente-codigo", async (IContextoEmpresa contexto, SiguienteCodigoComercial caso, CancellationToken ct) =>
            contexto.GrupoId is null
                ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                : Results.Ok(new { codigo = await caso.EjecutarAsync(contexto.GrupoId.Value, ct).ConfigureAwait(false) }))
            .WithSummary("Código que se le daría a un comercial nuevo si no se indica otro.")
            .RequierePermiso(Permisos.ClienteLeer);

        comerciales.MapGet("/{id:guid}", async (Guid id, ObtenerComercial caso, CancellationToken ct) =>
            (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Ficha de un comercial con sus comisiones particulares por cliente y familia.")
            .RequierePermiso(Permisos.ClienteLeer);

        comerciales.MapPost("", async (DatosComercial datos, IContextoEmpresa contexto, FichaComerciales caso, CancellationToken ct) =>
            {
                if (contexto.GrupoId is null)
                {
                    return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
                }

                var r = await caso.CrearAsync(contexto.GrupoId.Value, datos, ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/comerciales/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Da de alta un comercial (vendedor de la casa o agente externo): sujeto + rol, como clientes y proveedores.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        comerciales.MapPut("/{id:guid}", ActualizarComercialAsync)
            .WithSummary("Modifica un comercial: los campos que no se envían se conservan.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        comerciales.MapPost("/{id:guid}/baja", async (Guid id, BajasComerciales caso, CancellationToken ct) =>
            (await caso.CambiarEstadoAsync(id, false, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Da de baja al comercial: deja de ofrecerse en los documentos nuevos y conserva su histórico.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        comerciales.MapPost("/{id:guid}/reactivar", async (Guid id, BajasComerciales caso, CancellationToken ct) =>
            (await caso.CambiarEstadoAsync(id, true, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Vuelve a dar de alta al comercial dado de baja.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        comerciales.MapDelete("/{id:guid}", async (Guid id, BajasComerciales caso, CancellationToken ct) =>
            (await caso.EliminarAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Elimina el comercial si no se ha usado; si tiene clientes, documentos u objetivos responde 409 comercial.en_uso (se puede dar de baja).")
            .RequierePermiso(Permisos.EmpresaAjustes);

        comerciales.MapGet("/{id:guid}/clientes", async (Guid id, ClientesComercial caso, CancellationToken ct) =>
            (await caso.ListarAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Clientes que atiende el comercial.")
            .RequierePermiso(Permisos.ClienteLeer);

        comerciales.MapPost("/{id:guid}/traspasar-clientes", async (Guid id, PeticionTraspasoClientes p, ClientesComercial caso, CancellationToken ct) =>
            (await caso.TraspasarAsync(id, p.DestinoId, p.ClienteIds, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Pasa a otro comercial (o deja sin comercial) todos sus clientes o los indicados; las facturas emitidas no cambian.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        return rutas;
    }

    /// <summary>Cuerpo para crear o editar un tipo de tercero.</summary>
    public sealed record PeticionTraspasoTipoTercero(Guid? DestinoId);

    /// <summary>Ficha de proveedor con la que se compra a un agricultor (null = la única de su NIF o una nueva).</summary>
    public sealed record ProveedorDeAgricultorPeticion(Guid? ProveedorId);

    /// <summary>Transportista al que se pasan las rutas y los habituales (null: a ninguno).</summary>
    public sealed record PeticionTraspasoTransportista(Guid? DestinoId);

    /// <summary>Clientes que se pasan a otro comercial (null: a ninguno) y cuáles (null o vacío: todos).</summary>
    public sealed record PeticionTraspasoClientes(Guid? DestinoId, IReadOnlyList<Guid>? ClienteIds = null);

    private static async Task<IResult> ActualizarTransportistaAsync(Guid id, [FromBody] JsonElement cuerpo, ObtenerTransportista obtener, IOptions<JsonOptions> json,
        IContextoEmpresa contexto, FichaTransportistas caso, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var fusion = await ActualizacionParcial.FusionarAsync<TransportistaDto, DatosTransportista>(obtener.EjecutarAsync(id, ct), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        return fusion.EsFallo
            ? ResultadosHttp.AProblema(fusion.Error)
            : (await caso.ActualizarAsync(contexto.GrupoId.Value, id, fusion.Valor, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> ActualizarTipoTerceroAsync(Guid id, [FromBody] JsonElement cuerpo, ObtenerCategoriaTercero obtener, IOptions<JsonOptions> json,
        IContextoEmpresa contexto, ActualizarCategoriaTercero caso, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var fusion = await ActualizacionParcial.FusionarAsync<CategoriaTerceroDto, DatosCategoriaTercero>(obtener.EjecutarAsync(id, ct), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        return fusion.EsFallo
            ? ResultadosHttp.AProblema(fusion.Error)
            : (await caso.EjecutarAsync(contexto.GrupoId.Value, id, fusion.Valor, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> ActualizarEntidadBancariaAsync(Guid id, [FromBody] JsonElement cuerpo, MaestroEntidadesBancarias caso, IOptions<JsonOptions> json,
        CancellationToken ct)
    {
        var fusion = await ActualizacionParcial.FusionarAsync<EntidadBancariaDto, DatosEntidadBancaria>(caso.ObtenerAsync(id, ct), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        return fusion.EsFallo
            ? ResultadosHttp.AProblema(fusion.Error)
            : (await caso.ActualizarAsync(id, fusion.Valor, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> ActualizarComercialAsync(Guid id, [FromBody] JsonElement cuerpo, ObtenerComercial obtener, IOptions<JsonOptions> json,
        IContextoEmpresa contexto, FichaComerciales caso, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var fusion = await ActualizacionParcial.FusionarAsync<ComercialDto, DatosComercial>(obtener.EjecutarAsync(id, ct), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        return fusion.EsFallo
            ? ResultadosHttp.AProblema(fusion.Error)
            : (await caso.ActualizarAsync(contexto.GrupoId.Value, id, fusion.Valor, ct).ConfigureAwait(false)).AOk();
    }

    // Resuelve las actividades que el usuario puede ver en un área (null = todas / sin restricción).
    private static async Task<IReadOnlyCollection<Guid>?> ActividadesPermitidasAsync(
        ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, AreaVisibilidad area, CancellationToken ct)
    {
        var usuarioId = usuario.ObtenerUsuarioId();
        return usuarioId is null ? null : await visibilidad.ActividadesPermitidasAsync(usuarioId.Value, area, ct).ConfigureAwait(false);
    }

    // Comprueba los campos de serie marcados obligatorios por la empresa (NIF, email…) antes de guardar.
    private static Task<Resultado> ValidarEstandarAsync(IContextoEmpresa ctx, ValidarCamposEstandar validar, string entidad, Dictionary<string, string?> campos, CancellationToken ct) =>
        ctx.EmpresaId is Guid emp ? validar.EjecutarAsync(emp, entidad, campos, ct) : Task.FromResult(Resultado.Ok());

    // Uno de otro Estado de la Unión se identifica con su NIF-IVA: con él, el campo obligatorio está.
    private static string? NifDe(string? nif, string? nifIva) => string.IsNullOrWhiteSpace(nif) ? nifIva : nif;

    private static Dictionary<string, string?> CamposEstandarCliente(DatosCliente d) => new()
    {
        ["nif"] = NifDe(d.NifFiscal, d.NifIva),
        ["email"] = d.Email,
        ["tipo"] = d.Tipo,
        ["forma_pago"] = d.FormaPagoDefectoId?.ToString(),
        ["iban"] = d.Iban,
    };

    private static Dictionary<string, string?> CamposEstandarProveedor(DatosProveedor d) => new()
    {
        ["nif"] = NifDe(d.NifFiscal, d.NifIva),
        ["email"] = d.Email,
        ["tipo"] = d.Tipo,
        ["forma_pago"] = d.FormaPagoDefectoId?.ToString(),
        ["iban"] = d.Iban,
    };

    private static Dictionary<string, string?> CamposEstandarAgricultor(DatosAgricultor d) => new()
    {
        ["nif"] = d.NifFiscal,
        ["email"] = d.Email,
        ["iban"] = d.Iban,
    };

    private static async Task<IResult> ListarAgriAsync(IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, ListarAgricultores caso,
        bool? incluirInactivos, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var permitidas = await ActividadesPermitidasAsync(usuario, visibilidad, AreaVisibilidad.Compras, ct).ConfigureAwait(false);
        return Results.Ok(await caso.EjecutarAsync(contexto.GrupoId.Value, permitidas, incluirInactivos ?? false, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> BuscarAgriAsync(IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, BuscarAgricultores caso,
        string? texto, bool? incluirInactivos, int? pagina, int? tamanoPagina, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var permitidas = await ActividadesPermitidasAsync(usuario, visibilidad, AreaVisibilidad.Compras, ct).ConfigureAwait(false);
        var filtro = new FiltroTerceros(texto, incluirInactivos ?? false, permitidas);
        return Results.Ok(await caso.EjecutarAsync(contexto.GrupoId.Value, filtro, Paginacion.Normalizar(pagina, tamanoPagina), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ObtenerAgriAsync(Guid id, ObtenerAgricultor caso, CancellationToken ct) =>
        (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> CrearAgriAsync(DatosAgricultor datos, IContextoEmpresa contexto, CrearAgricultor caso, ValidarCamposEstandar validar, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var estandar = await ValidarEstandarAsync(contexto, validar, "agricultor", CamposEstandarAgricultor(datos), ct).ConfigureAwait(false);
        if (estandar.EsFallo)
        {
            return ResultadosHttp.AProblema(estandar.Error);
        }

        var resultado = await caso.EjecutarAsync(contexto.GrupoId.Value, datos, ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? resultado.ACreado($"/agricultores/{resultado.Valor.Id}") : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> ActualizarAgriAsync(Guid id, [FromBody] JsonElement cuerpo, ObtenerAgricultor obtener, IOptions<JsonOptions> json, IContextoEmpresa contexto, ActualizarAgricultor caso, ValidarCamposEstandar validar, CancellationToken ct)
    {
        var fusion = await ActualizacionParcial.FusionarAsync<AgricultorDto, DatosAgricultor>(obtener.EjecutarAsync(id, ct), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        if (fusion.EsFallo)
        {
            return ResultadosHttp.AProblema(fusion.Error);
        }

        var datos = fusion.Valor;
        var estandar = await ValidarEstandarAsync(contexto, validar, "agricultor", CamposEstandarAgricultor(datos), ct).ConfigureAwait(false);
        if (estandar.EsFallo)
        {
            return ResultadosHttp.AProblema(estandar.Error);
        }

        return (await caso.EjecutarAsync(id, datos, datos.Activo, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> ListarProvAsync(IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, ListarProveedores caso,
        string? clase, TipoAcreedor? tipoAcreedor, bool? incluirInactivos, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var claseValida = ClaseProveedor(clase);
        if (claseValida.EsFallo)
        {
            return ResultadosHttp.AProblema(claseValida.Error);
        }

        var acreedores = claseValida.Valor;
        var permitidas = await ActividadesPermitidasAsync(usuario, visibilidad, AreaVisibilidad.Compras, ct).ConfigureAwait(false);
        var lista = await caso.EjecutarAsync(contexto.GrupoId.Value, permitidas, incluirInactivos ?? false, ct).ConfigureAwait(false);
        return Results.Ok(lista
            .Where(p => acreedores is null || p.EsAcreedor == acreedores)
            .Where(p => tipoAcreedor is null || p.TipoAcreedor == tipoAcreedor)
            .ToList());
    }

    /// <summary>clase = proveedor | acreedor (vacío = todos): true solo acreedores, false solo proveedores de la actividad.</summary>
    private static Resultado<bool?> ClaseProveedor(string? clase) => clase?.Trim().ToUpperInvariant() switch
    {
        null or "" => Resultado.Ok<bool?>(null),
        "ACREEDOR" or "ACREEDORES" => Resultado.Ok<bool?>(true),
        "PROVEEDOR" or "PROVEEDORES" => Resultado.Ok<bool?>(false),
        _ => Resultado.Fallo<bool?>(Error.Validacion("proveedor.clase_invalida", "La clase es «proveedor» o «acreedor».")),
    };

    private static async Task<IResult> BuscarProvAsync(IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, BuscarProveedores caso,
        string? texto, bool? incluirInactivos, int? pagina, int? tamanoPagina, string? clase, TipoAcreedor? tipoAcreedor, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var claseValida = ClaseProveedor(clase);
        if (claseValida.EsFallo)
        {
            return ResultadosHttp.AProblema(claseValida.Error);
        }

        var permitidas = await ActividadesPermitidasAsync(usuario, visibilidad, AreaVisibilidad.Compras, ct).ConfigureAwait(false);
        var filtro = new FiltroTerceros(texto, incluirInactivos ?? false, permitidas, claseValida.Valor, tipoAcreedor);
        return Results.Ok(await caso.EjecutarAsync(contexto.GrupoId.Value, filtro, Paginacion.Normalizar(pagina, tamanoPagina), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> BuscarClientesAsync(IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, BuscarClientes caso,
        string? texto, bool? incluirInactivos, int? pagina, int? tamanoPagina, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var permitidas = await ActividadesPermitidasAsync(usuario, visibilidad, AreaVisibilidad.Ventas, ct).ConfigureAwait(false);
        var filtro = new FiltroTerceros(texto, incluirInactivos ?? false, permitidas);
        return Results.Ok(await caso.EjecutarAsync(contexto.GrupoId.Value, filtro, Paginacion.Normalizar(pagina, tamanoPagina), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ObtenerProvAsync(Guid id, ObtenerProveedor caso, CancellationToken ct) =>
        (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> CrearProvAsync(DatosProveedor datos, IContextoEmpresa contexto, CrearProveedor caso, ValidarCamposEstandar validar, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var estandar = await ValidarEstandarAsync(contexto, validar, "proveedor", CamposEstandarProveedor(datos), ct).ConfigureAwait(false);
        if (estandar.EsFallo)
        {
            return ResultadosHttp.AProblema(estandar.Error);
        }

        var resultado = await caso.EjecutarAsync(contexto.GrupoId.Value, datos, ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? resultado.ACreado($"/proveedores/{resultado.Valor.Id}") : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> ImportarProveedoresAsync(ImportarCsvPeticion peticion, IContextoEmpresa contexto, ImportarProveedores caso, AlxorCore.Catalogo.Aplicacion.ICatalogoIvaEmpresa catalogoIva, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var ivaEmpresa = await catalogoIva.ObtenerAsync(ct).ConfigureAwait(false);
        var filas = new List<FilaImportacionProveedor>();
        foreach (var fila in LectorCsv.Parsear(peticion.Contenido ?? string.Empty))
        {
            // Con tipo de acreedor, lo fiscal que la fila deja vacío se toma de su propuesta (TiposAcreedor).
            var nif = fila.Campo("nif", "cif", "dni", "nif fiscal");
            var tipoAcreedor = ImportacionCsv.TipoAcreedor(fila.Campo("tipo acreedor", "tipo de acreedor"));
            var propuesta = tipoAcreedor is { } tipo && Enum.IsDefined(tipo) ? TiposAcreedor.Proponer(tipo, nif) : null;
            var irpf = fila.Campo("irpf", "retencion");
            var regimen = fila.Campo("regimen iva", "regimen de iva", "regimen");
            var iva = fila.Campo("iva", "tipo iva", "iva por defecto", "codigo iva");
            var datos = new DatosProveedor(
                Nombre: fila.Campo("nombre", "razon social", "proveedor") ?? string.Empty,
                NifFiscal: nif,
                Email: fila.Campo("email", "correo", "e-mail"),
                Calle: fila.Campo("direccion", "calle"),
                CodigoPostal: fila.Campo("cp", "codigo postal"),
                Poblacion: fila.Campo("poblacion", "ciudad", "localidad"),
                Provincia: fila.Campo("provincia"),
                Pais: fila.Campo("pais", "codigo pais"),
                PorcentajeIrpfDefecto: irpf is not null ? ImportacionCsv.Numero(irpf) : propuesta?.PorcentajeIrpf ?? 0m,
                ClaveRetencion: fila.Campo("clave retencion", "clave de retencion") ?? propuesta?.ClaveRetencion,
                EsAcreedor: ImportacionCsv.Si(fila.Campo("acreedor", "es acreedor")) || tipoAcreedor is not null,
                TipoAcreedor: tipoAcreedor,
                NifIva: fila.Campo("nif iva", "nif-iva", "nif intracomunitario", "vat"),
                Codigo: fila.Campo("codigo", "cod", "codigo proveedor"),
                NombreComercial: fila.Campo("nombre comercial", "alias"),
                Iban: fila.Campo("iban", "cuenta bancaria", "cuenta"),
                Observaciones: fila.Campo("observaciones", "notas"),
                ObservacionesDocumentos: fila.Campo("observaciones documentos", "notas documentos", "observaciones pedidos"),
                DescuentoProntoPago: ImportacionCsv.Numero(fila.Campo("pronto pago", "dto pronto pago", "descuento pronto pago")),
                Portes: ImportacionCsv.Portes(fila.Campo("portes")),
                Incoterm: fila.Campo("incoterm"),
                PlazoEntregaDias: fila.Campo("plazo entrega", "plazo de entrega", "dias entrega") is { Length: > 0 } plazo ? (int)ImportacionCsv.Numero(plazo) : null,
                PedidoMinimo: fila.Campo("pedido minimo", "importe minimo") is { Length: > 0 } minimo ? ImportacionCsv.Numero(minimo) : null,
                RegimenIva: regimen is not null ? ImportacionCsv.RegimenIvaProveedor(regimen) : propuesta?.RegimenIva ?? RegimenIvaProveedor.General,
                CodigoIvaDefecto: iva is not null ? ImportacionCsv.CodigoIva(iva, ivaEmpresa) : propuesta?.CodigoIvaDefecto,
                CriterioCaja: ImportacionCsv.Si(fila.Campo("criterio caja", "criterio de caja", "recc")),
                ExcluirModelo347: ImportacionCsv.Si(fila.Campo("excluir 347", "excluir modelo 347", "fuera del 347")),
                Divisa: fila.Campo("divisa", "moneda"),
                Idioma: fila.Campo("idioma", "lengua", "idioma documentos"));
            filas.Add(new FilaImportacionProveedor(fila.Numero, datos));
        }

        var resultado = await caso.EjecutarAsync(contexto.GrupoId.Value, filas, peticion.Previsualizar, ct).ConfigureAwait(false);
        return Results.Ok(resultado);
    }

    private static async Task<IResult> ActualizarProvAsync(Guid id, [FromBody] JsonElement cuerpo, ObtenerProveedor obtener, IOptions<JsonOptions> json, IContextoEmpresa contexto, ActualizarProveedor caso, ValidarCamposEstandar validar, CancellationToken ct)
    {
        var fusion = await ActualizacionParcial.FusionarAsync<ProveedorDto, DatosProveedor>(obtener.EjecutarAsync(id, ct), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        if (fusion.EsFallo)
        {
            return ResultadosHttp.AProblema(fusion.Error);
        }

        var datos = fusion.Valor;
        var estandar = await ValidarEstandarAsync(contexto, validar, "proveedor", CamposEstandarProveedor(datos), ct).ConfigureAwait(false);
        if (estandar.EsFallo)
        {
            return ResultadosHttp.AProblema(estandar.Error);
        }

        return (await caso.EjecutarAsync(id, datos, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> ListarAsync(IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, ListarClientes caso,
        bool? incluirInactivos, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var permitidas = await ActividadesPermitidasAsync(usuario, visibilidad, AreaVisibilidad.Ventas, ct).ConfigureAwait(false);
        return Results.Ok(await caso.EjecutarAsync(contexto.GrupoId.Value, permitidas, incluirInactivos ?? false, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ObtenerAsync(Guid id, ObtenerCliente caso, CancellationToken ct) =>
        (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> CrearAsync(DatosCliente datos, IContextoEmpresa contexto, CrearCliente caso, ValidarCamposEstandar validar, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var estandar = await ValidarEstandarAsync(contexto, validar, "cliente", CamposEstandarCliente(datos), ct).ConfigureAwait(false);
        if (estandar.EsFallo)
        {
            return ResultadosHttp.AProblema(estandar.Error);
        }

        var resultado = await caso.EjecutarAsync(contexto.GrupoId.Value, datos, ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? resultado.ACreado($"/clientes/{resultado.Valor.Id}") : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> ImportarClientesAsync(ImportarCsvPeticion peticion, IContextoEmpresa contexto, ImportarClientes caso, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var filas = new List<FilaImportacionCliente>();
        foreach (var fila in LectorCsv.Parsear(peticion.Contenido ?? string.Empty))
        {
            var datos = new DatosCliente(
                Nombre: fila.Campo("nombre", "razon social", "cliente") ?? string.Empty,
                NifFiscal: fila.Campo("nif", "cif", "dni", "nif fiscal"),
                Email: fila.Campo("email", "correo", "e-mail"),
                Calle: fila.Campo("direccion", "calle"),
                CodigoPostal: fila.Campo("cp", "codigo postal"),
                Poblacion: fila.Campo("poblacion", "ciudad", "localidad"),
                Provincia: fila.Campo("provincia"),
                Pais: fila.Campo("pais", "codigo pais"),
                PorcentajeIrpfDefecto: ImportacionCsv.Numero(fila.Campo("irpf")),
                NifIva: fila.Campo("nif iva", "nif-iva", "nif intracomunitario", "vat"),
                Codigo: fila.Campo("codigo", "cod", "codigo cliente"),
                NombreComercial: fila.Campo("nombre comercial", "alias"),
                Iban: fila.Campo("iban", "cuenta bancaria", "cuenta"),
                EsPotencial: ImportacionCsv.Si(fila.Campo("potencial", "cliente potencial")),
                Observaciones: fila.Campo("observaciones", "notas"),
                ObservacionesDocumentos: fila.Campo("observaciones documentos", "notas documentos"),
                DescuentoProntoPago: ImportacionCsv.Numero(fila.Campo("pronto pago", "dto pronto pago", "descuento pronto pago")),
                Portes: ImportacionCsv.Portes(fila.Campo("portes")),
                Incoterm: fila.Campo("incoterm"),
                RegimenIva: ImportacionCsv.RegimenIva(fila.Campo("regimen iva", "regimen de iva", "regimen")),
                ExcluirModelo347: ImportacionCsv.Si(fila.Campo("excluir 347", "excluir modelo 347", "fuera del 347")),
                LimiteRiesgo: fila.Campo("limite riesgo", "limite de riesgo", "limite credito", "limite de credito") is { Length: > 0 } limite ? ImportacionCsv.Numero(limite) : null,
                AlbaranValorado: ImportacionCsv.Si(fila.Campo("albaranes con precios", "albaran valorado")),
                AgrupacionAlbaran: ImportacionCsv.AgrupacionAlbaran(fila.Campo("albaranes por pedido", "agrupacion albaran", "agrupacion albaranes", "agrupar albaranes")),
                AgrupacionFactura: ImportacionCsv.AgrupacionFactura(fila.Campo("agrupacion factura", "agrupacion facturas", "agrupar facturas", "agrupacion")),
                PeriodicidadFactura: ImportacionCsv.PeriodicidadFactura(fila.Campo("periodicidad factura", "periodicidad facturas", "periodicidad")),
                Divisa: fila.Campo("divisa", "moneda"),
                Idioma: fila.Campo("idioma", "lengua", "idioma documentos"),
                EsParticular: ImportacionCsv.Si(fila.Campo("particular", "es particular", "consumidor final")),
                EsVinculado: ImportacionCsv.Si(fila.Campo("vinculado", "empresa vinculada", "parte vinculada")));
            filas.Add(new FilaImportacionCliente(fila.Numero, datos, fila.Campo("se factura a", "cliente de facturacion", "cliente de facturación", "facturar a", "cliente factura", "codigo cliente factura")));
        }

        var resultado = await caso.EjecutarAsync(contexto.GrupoId.Value, filas, peticion.Previsualizar, ct).ConfigureAwait(false);
        return Results.Ok(resultado);
    }

    private static async Task<IResult> ActualizarAsync(Guid id, [FromBody] JsonElement cuerpo, ObtenerCliente obtener, IOptions<JsonOptions> json, IContextoEmpresa contexto, ActualizarCliente caso, ValidarCamposEstandar validar, CancellationToken ct)
    {
        var fusion = await ActualizacionParcial.FusionarAsync<ClienteDto, DatosCliente>(obtener.EjecutarAsync(id, ct), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        if (fusion.EsFallo)
        {
            return ResultadosHttp.AProblema(fusion.Error);
        }

        var datos = fusion.Valor;
        var estandar = await ValidarEstandarAsync(contexto, validar, "cliente", CamposEstandarCliente(datos), ct).ConfigureAwait(false);
        if (estandar.EsFallo)
        {
            return ResultadosHttp.AProblema(estandar.Error);
        }

        return (await caso.EjecutarAsync(id, datos, ct).ConfigureAwait(false)).AOk();
    }
}
