using System.Text.Json;
using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

namespace AlxorCore.Api.Endpoints;

/// <summary>Los almacenes y sus ubicaciones: ficha, principal, bloqueo, baja, lo que hay en cada sitio y las etiquetas de las ubicaciones.</summary>
public static class EndpointsAlmacenes
{
    public sealed record PeticionAlmacen(string? Codigo, string? Nombre, bool EsCompartido = false);

    public sealed record PeticionMotivo(string? Motivo);

    /// <param name="Ubicaciones">Null = todas las que están en uso en el almacén.</param>
    /// <param name="Posicion">Por dónde se empieza la primera hoja.</param>
    public sealed record PeticionEtiquetasUbicacion(Guid AlmacenId, IReadOnlyList<Guid>? Ubicaciones = null, string? Formato = null, int Posicion = 1, int Copias = 1, bool ConAlmacen = true);

    public static IEndpointRouteBuilder MapearAlmacenes(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var almacenes = rutas.MapGroup("/inventario/almacenes").WithTags("Inventario");

        almacenes.MapGet("", async (IContextoEmpresa c, Lector lector, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await lector.ListarAsync(e, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Los almacenes de la empresa y los que comparten las demás del grupo, con cuál es el principal.").RequierePermiso(Permisos.InventarioLeer);
        almacenes.MapGet("/{id:guid}", async (Guid id, IContextoEmpresa c, Lector lector, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await lector.ObtenerAsync(e, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("La ficha de un almacén.").RequierePermiso(Permisos.InventarioLeer);
        almacenes.MapPost("", CrearAsync)
            .WithSummary("Da de alta un almacén, privado de la empresa o compartido con el grupo (esCompartido).").RequierePermiso(Permisos.InventarioGestionar);
        almacenes.MapPut("/{id:guid}", ActualizarAsync)
            .WithSummary("Modifica la ficha de un almacén (solo lo que se envía).").RequierePermiso(Permisos.InventarioGestionar);
        almacenes.MapDelete("/{id:guid}", async (Guid id, IContextoEmpresa c, GestionAlmacenes caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EliminarAsync(e, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Elimina un almacén que no se ha usado, con sus ubicaciones. Si se ha usado responde 409: se da de baja.").RequierePermiso(Permisos.InventarioGestionar);
        almacenes.MapPut("/{id:guid}/compartir", (Guid id, CompartirAlmacenComando cmd, IContextoEmpresa c, GestionAlmacenes caso, Lector lector, CancellationToken ct) =>
                HacerAsync(c, lector, e => caso.FijarCompartidoAsync(e, id, cmd.Compartido, ct), ct))
            .WithSummary("Comparte un almacén con el grupo o deja de compartirlo.").RequierePermiso(Permisos.InventarioGestionar);
        almacenes.MapPut("/{id:guid}/principal", (Guid id, IContextoEmpresa c, GestionAlmacenes caso, Lector lector, CancellationToken ct) =>
                HacerAsync(c, lector, e => caso.HacerPrincipalAsync(e, id, ct), ct))
            .WithSummary("Lo hace el principal de la empresa: a él va, y de él sale, lo que no dice almacén.").RequierePermiso(Permisos.InventarioGestionar);
        almacenes.MapPost("/{id:guid}/bloquear", (Guid id, PeticionMotivo p, IContextoEmpresa c, GestionAlmacenes caso, Lector lector, CancellationToken ct) =>
                HacerAsync(c, lector, e => caso.BloquearAsync(e, id, p.Motivo, ct), ct))
            .WithSummary("Lo bloquea: no entra nada y lo que hay ni se sirve ni se reserva. A mano se puede sacar, traspasar y recontar.").RequierePermiso(Permisos.InventarioGestionar);
        almacenes.MapPost("/{id:guid}/desbloquear", (Guid id, IContextoEmpresa c, GestionAlmacenes caso, Lector lector, CancellationToken ct) =>
                HacerAsync(c, lector, e => caso.DesbloquearAsync(e, id, ct), ct))
            .WithSummary("Lo desbloquea.").RequierePermiso(Permisos.InventarioGestionar);
        almacenes.MapPost("/{id:guid}/baja", (Guid id, IContextoEmpresa c, GestionAlmacenes caso, Lector lector, CancellationToken ct) =>
                HacerAsync(c, lector, e => caso.CambiarEstadoAsync(e, id, false, ct), ct))
            .WithSummary("Lo da de baja, si no le quedan existencias ni reservas de ninguna empresa.").RequierePermiso(Permisos.InventarioGestionar);
        almacenes.MapPost("/{id:guid}/reactivar", (Guid id, IContextoEmpresa c, GestionAlmacenes caso, Lector lector, CancellationToken ct) =>
                HacerAsync(c, lector, e => caso.CambiarEstadoAsync(e, id, true, ct), ct))
            .WithSummary("Lo vuelve a dar de alta.").RequierePermiso(Permisos.InventarioGestionar);
        almacenes.MapGet("/{id:guid}/ubicaciones", async (Guid id, IContextoEmpresa c, GestionUbicaciones caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.OcupacionAsync(e, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Sus ubicaciones con lo que hay en cada una: artículos, kilos y volumen, y si pasa de lo que aguanta.").RequierePermiso(Permisos.InventarioLeer);
        almacenes.MapPost("/{id:guid}/ubicaciones/serie", async (Guid id, SerieUbicacionesComando cmd, IContextoEmpresa c, GestionUbicaciones caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.CrearSerieAsync(e, id, cmd, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Da de alta de una vez las ubicaciones de un pasillo o una zona («1-4», «A-F», «01-12»). Con previsualizar solo dice cuáles saldrían.")
            .RequierePermiso(Permisos.InventarioGestionar);
        almacenes.MapGet("/{id:guid}/contenido", async (Guid id, Guid? ubicacionId, IContextoEmpresa c, GestionUbicaciones caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.ContenidoAsync(e, id, ubicacionId, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Lo que tiene la empresa en el almacén, o en una de sus ubicaciones, por artículo, ubicación y lote.").RequierePermiso(Permisos.InventarioLeer);

        var ubicaciones = rutas.MapGroup("/inventario/ubicaciones").WithTags("Inventario");

        ubicaciones.MapGet("", async (Guid? almacenId, IContextoEmpresa c, GestionUbicaciones caso, CancellationToken ct) =>
                c.EmpresaId is null ? SinEmpresa() : Results.Ok(await caso.ListarAsync(almacenId, ct).ConfigureAwait(false)))
            .WithSummary("Las ubicaciones, de un almacén o de todos.").RequierePermiso(Permisos.InventarioLeer);
        ubicaciones.MapGet("/{id:guid}", async (Guid id, IContextoEmpresa c, GestionUbicaciones caso, CancellationToken ct) =>
                c.EmpresaId is null ? SinEmpresa() : (await caso.ObtenerAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Una ubicación.").RequierePermiso(Permisos.InventarioLeer);
        ubicaciones.MapPost("", CrearUbicacionAsync)
            .WithSummary("Da de alta una ubicación en un almacén (almacenId).").RequierePermiso(Permisos.InventarioGestionar);
        ubicaciones.MapPut("/{id:guid}", ActualizarUbicacionAsync)
            .WithSummary("Modifica una ubicación (solo lo que se envía).").RequierePermiso(Permisos.InventarioGestionar);
        ubicaciones.MapPost("/acciones", async (AccionUbicacionesComando cmd, IContextoEmpresa c, GestionUbicaciones caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var hechas = await caso.AplicarAsync(e, cmd, ct).ConfigureAwait(false);
                return hechas.EsFallo ? ResultadosHttp.AProblema(hechas.Error) : Results.Ok(new AccionHecha(hechas.Valor));
            })
            .WithSummary("Bloquea, desbloquea, da de baja (Desactivar), reactiva (Activar) o elimina varias ubicaciones a la vez: o todas o ninguna.")
            .RequierePermiso(Permisos.InventarioGestionar);
        ubicaciones.MapPost("/etiquetas/muestra", async (PeticionEtiquetasUbicacion p, Lector lector, GenerarPdfEtiquetas pdf, CancellationToken ct) =>
            {
                var etiquetas = await lector.EtiquetasAsync(p, ct).ConfigureAwait(false);
                if (etiquetas.EsFallo)
                {
                    return ResultadosHttp.AProblema(etiquetas.Error);
                }

                var (hojas, avisos) = etiquetas.Valor;
                return Results.Ok(new EndpointsEtiquetas.EtiquetasPrevistasDto(hojas.Cuantas, hojas.Hojas, avisos, pdf.Muestra(hojas) is { } png ? Convert.ToBase64String(png) : null));
            })
            .WithSummary("Cuántas etiquetas de ubicación saldrían, en cuántas hojas y cómo queda la primera.")
            .Produces<EndpointsEtiquetas.EtiquetasPrevistasDto>().RequierePermiso(Permisos.InventarioLeer);
        ubicaciones.MapPost("/etiquetas/pdf", async (PeticionEtiquetasUbicacion p, Lector lector, GenerarPdfEtiquetas pdf, CancellationToken ct) =>
            {
                var hojas = await lector.EtiquetasAsync(p, ct).ConfigureAwait(false);
                var documento = hojas.EsCorrecto ? pdf.Ejecutar(hojas.Valor.Hojas) : Resultado.Fallo<DocumentoPdf>(hojas.Error);
                return documento.EsCorrecto ? Results.File(documento.Valor.Contenido, "application/pdf", documento.Valor.NombreArchivo) : ResultadosHttp.AProblema(documento.Error);
            })
            .WithSummary("Imprime las etiquetas de las ubicaciones: su código en grande y en código de barras (Code 128). Los formatos son los de las etiquetas de artículos.")
            .RequierePermiso(Permisos.InventarioLeer);

        return rutas;
    }

    /// <param name="Ubicaciones">Cuántas se han cambiado.</param>
    public sealed record AccionHecha(int Ubicaciones);

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    private static async Task<IResult> CrearAsync(JsonElement cuerpo, IContextoEmpresa c, GestionAlmacenes caso, Lector lector, IOptions<JsonOptions> json, CancellationToken ct)
    {
        if (c is not { EmpresaId: { } empresaId, GrupoId: { } grupoId })
        {
            return SinEmpresa();
        }

        var datos = ActualizacionParcial.Fusionar<object, DatosAlmacen>(new { }, cuerpo, json.Value.SerializerOptions);
        var peticion = ActualizacionParcial.Fusionar<object, PeticionAlmacen>(new { }, cuerpo, json.Value.SerializerOptions);
        if (datos.EsFallo || peticion.EsFallo)
        {
            return ResultadosHttp.AProblema(datos.EsFallo ? datos.Error : peticion.Error);
        }

        if (await lector.ComprobarDepositarioAsync(datos.Valor, null, ct).ConfigureAwait(false) is { } error)
        {
            return ResultadosHttp.AProblema(error);
        }

        var creado = await caso.CrearAsync(empresaId, grupoId, datos.Valor, peticion.Valor.EsCompartido, ct).ConfigureAwait(false);
        return creado.EsFallo ? ResultadosHttp.AProblema(creado.Error)
            : Resultado.Ok(await lector.ConDepositarioAsync(creado.Valor, ct).ConfigureAwait(false)).ACreado($"/inventario/almacenes/{creado.Valor.Id}");
    }

    private static async Task<IResult> ActualizarAsync(Guid id, JsonElement cuerpo, IContextoEmpresa c, GestionAlmacenes caso, Lector lector, IOptions<JsonOptions> json, CancellationToken ct)
    {
        if (c.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        var actual = await caso.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        var fusion = actual.EsFallo ? Resultado.Fallo<DatosAlmacen>(actual.Error)
            : ActualizacionParcial.Fusionar<AlmacenDto, DatosAlmacen>(actual.Valor, cuerpo, json.Value.SerializerOptions);
        if (fusion.EsFallo)
        {
            return ResultadosHttp.AProblema(fusion.Error);
        }

        return await lector.ComprobarDepositarioAsync(fusion.Valor, actual.Valor, ct).ConfigureAwait(false) is { } error
            ? ResultadosHttp.AProblema(error)
            : await HacerAsync(c, lector, e => caso.ActualizarAsync(e, id, fusion.Valor, ct), ct).ConfigureAwait(false);
    }

    private static async Task<IResult> CrearUbicacionAsync(JsonElement cuerpo, IContextoEmpresa c, GestionUbicaciones caso, IOptions<JsonOptions> json, CancellationToken ct)
    {
        if (c.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        var datos = ActualizacionParcial.Fusionar<object, DatosUbicacion>(new { }, cuerpo, json.Value.SerializerOptions);
        var donde = ActualizacionParcial.Fusionar<object, PeticionUbicacion>(new { }, cuerpo, json.Value.SerializerOptions);
        if (datos.EsFallo || donde.EsFallo)
        {
            return ResultadosHttp.AProblema(datos.EsFallo ? datos.Error : donde.Error);
        }

        return (await caso.CrearAsync(empresaId, donde.Valor.AlmacenId, datos.Valor, ct).ConfigureAwait(false)).ACreado("/inventario/ubicaciones");
    }

    private static async Task<IResult> ActualizarUbicacionAsync(Guid id, JsonElement cuerpo, IContextoEmpresa c, GestionUbicaciones caso, IOptions<JsonOptions> json, CancellationToken ct)
    {
        if (c.EmpresaId is null)
        {
            return SinEmpresa();
        }

        var fusion = await ActualizacionParcial.FusionarAsync<UbicacionDto, DatosUbicacion>(caso.ObtenerAsync(id, ct), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        return fusion.EsFallo ? ResultadosHttp.AProblema(fusion.Error) : (await caso.ActualizarAsync(id, fusion.Valor, ct).ConfigureAwait(false)).AOk();
    }

    private sealed record PeticionUbicacion(Guid AlmacenId);

    internal sealed record EtiquetasUbicaciones(HojasEtiquetasPdf Hojas, IReadOnlyList<string> Avisos);

    private static async Task<IResult> HacerAsync(IContextoEmpresa c, Lector lector, Func<Guid, Task<Resultado<AlmacenDto>>> accion, CancellationToken ct)
    {
        if (c.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        var hecho = await accion(empresaId).ConfigureAwait(false);
        return hecho.EsFallo ? ResultadosHttp.AProblema(hecho.Error) : Results.Ok(await lector.ConDepositarioAsync(hecho.Valor, ct).ConfigureAwait(false));
    }

    /// <summary>Lo que un almacén tiene de otros módulos: el cliente o el proveedor que guarda un depósito, y sus etiquetas.</summary>
    internal sealed class Lector(IContextoEmpresa contexto, GestionAlmacenes almacenes, GestionUbicaciones ubicaciones, IConsultaClientes clientes, IConsultaProveedores proveedores)
    {
        public async Task<IReadOnlyList<AlmacenDto>> ListarAsync(Guid empresaId, CancellationToken ct)
        {
            var lista = new List<AlmacenDto>();
            foreach (var almacen in await almacenes.ListarAsync(empresaId, ct).ConfigureAwait(false))
            {
                lista.Add(await ConDepositarioAsync(almacen, ct).ConfigureAwait(false));
            }

            return lista;
        }

        public async Task<Resultado<AlmacenDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct)
        {
            var almacen = await almacenes.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
            return almacen.EsFallo ? almacen : Resultado.Ok(await ConDepositarioAsync(almacen.Valor, ct).ConfigureAwait(false));
        }

        public async Task<AlmacenDto> ConDepositarioAsync(AlmacenDto a, CancellationToken ct) => a switch
        {
            { ClienteId: { } cliente } => a with { Depositario = (await clientes.ObtenerAsync(cliente, ct).ConfigureAwait(false))?.Nombre },
            { ProveedorId: { } proveedor } => a with { Depositario = (await proveedores.ObtenerAsync(proveedor, ct).ConfigureAwait(false))?.Nombre },
            _ => a,
        };

        /// <summary>El depositario tiene que existir y, si es otro que el que ya tenía, no estar de baja.</summary>
        public async Task<Error?> ComprobarDepositarioAsync(DatosAlmacen datos, AlmacenDto? actual, CancellationToken ct)
        {
            if (datos.Tipo != TipoAlmacen.Deposito)
            {
                return null;
            }

            if (datos.ClienteId is { } clienteId && clienteId != Guid.Empty && clienteId != actual?.ClienteId)
            {
                return await clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false) switch
                {
                    null => Error.Validacion("almacen.depositario", "El cliente que tiene la mercancía no existe."),
                    { Activo: false } c => Error.Validacion("almacen.depositario", $"El cliente {c.Nombre} está de baja."),
                    _ => null,
                };
            }

            if (datos.ProveedorId is { } proveedorId && proveedorId != Guid.Empty && proveedorId != actual?.ProveedorId)
            {
                return await proveedores.ObtenerAsync(proveedorId, ct).ConfigureAwait(false) switch
                {
                    null => Error.Validacion("almacen.depositario", "El proveedor que tiene la mercancía no existe."),
                    { Activo: false } p => Error.Validacion("almacen.depositario", $"El proveedor {p.Nombre} está de baja."),
                    _ => null,
                };
            }

            return null;
        }

        public async Task<Resultado<EtiquetasUbicaciones>> EtiquetasAsync(PeticionEtiquetasUbicacion p, CancellationToken ct)
        {
            if (contexto.EmpresaId is null)
            {
                return Resultado.Fallo<EtiquetasUbicaciones>(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
            }

            if (FormatosEtiquetas.BuscarDeArticulo(string.IsNullOrWhiteSpace(p.Formato) ? FormatosEtiquetas.Defecto : p.Formato) is not { } formato)
            {
                return Resultado.Fallo<EtiquetasUbicaciones>(Error.Validacion("etiquetas.formato_desconocido", $"No hay ningún formato de etiquetas «{p.Formato}»."));
            }

            if (p.Copias is < 1 or > GenerarPdfEtiquetas.MaximoCopias)
            {
                return Resultado.Fallo<EtiquetasUbicaciones>(Error.Validacion("etiquetas.copias", $"Las copias van de 1 a {GenerarPdfEtiquetas.MaximoCopias}."));
            }

            var todas = await ubicaciones.ListarAsync(p.AlmacenId, ct).ConfigureAwait(false);
            var pedidas = p.Ubicaciones?.ToHashSet();
            var elegidas = todas.Where(u => pedidas?.Contains(u.Id) ?? u.Activa).ToList();
            if (elegidas.Count == 0)
            {
                return Resultado.Fallo<EtiquetasUbicaciones>(Error.Validacion("etiquetas.sin_ubicaciones", "Sin ubicaciones para etiquetar."));
            }

            var almacen = p.ConAlmacen ? (await almacenes.ListarAsync(contexto.EmpresaId!.Value, ct).ConfigureAwait(false)).FirstOrDefault(a => a.Id == p.AlmacenId)?.Nombre : null;
            var sinBarras = new List<string>();
            var etiquetas = elegidas.SelectMany(u =>
            {
                var barras = CodigoDeBarrasPdf.Code128(u.Codigo);
                if (barras is null || !formato.Admite(barras))
                {
                    sinBarras.Add(u.Codigo);
                    barras = null;
                }

                var pie = string.Join(" · ", new[] { almacen, string.Equals(u.Nombre, u.Codigo, StringComparison.Ordinal) ? null : u.Nombre, Tipos.GetValueOrDefault(u.Tipo) }.Where(t => t is not null));
                return Enumerable.Repeat(new EtiquetaArticuloPdf(u.Codigo, null, barras, pie) { Titular = true }, p.Copias);
            }).ToList();
            IReadOnlyList<string> avisos = sinBarras.Count == 0 ? []
                : [$"{(sinBarras.Count == 1 ? "Sale" : "Salen")} sin código de barras, porque no cabe en este formato o contiene letras que no se pueden codificar: {string.Join(", ", sinBarras.Take(5))}{(sinBarras.Count > 5 ? $" y {sinBarras.Count - 5} más" : "")}."];
            return Resultado.Ok(new EtiquetasUbicaciones(new HojasEtiquetasPdf("Etiquetas de ubicaciones", formato, [], p.Posicion, Articulos: etiquetas), avisos));
        }

        // Las de almacenaje son casi todas: no hace falta decirlo.
        private static readonly Dictionary<TipoUbicacion, string> Tipos = new()
        {
            [TipoUbicacion.Picking] = "Preparación", [TipoUbicacion.Recepcion] = "Recepción", [TipoUbicacion.Expedicion] = "Expedición",
            [TipoUbicacion.Cuarentena] = "Cuarentena", [TipoUbicacion.Devoluciones] = "Devoluciones",
        };
    }
}
