using AlxorCore.Api.Comun;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Cómo llaman los clientes y los tipos de cliente a nuestros artículos.</summary>
public static class EndpointsReferenciasCliente
{
    /// <summary>Un fichero con las referencias de un cliente o de un tipo de cliente.</summary>
    /// <param name="Mapa">En qué columna está cada dato (empezando en 0). Null = las que se reconozcan por su nombre.</param>
    /// <param name="Desde">Desde qué día valen, si sustituyen a las de ahora. Null = corrigen las de ahora.</param>
    public sealed record PeticionReferencias(string? ContenidoBase64, Guid? ClienteId = null, Guid? TipoClienteId = null, IReadOnlyDictionary<CampoTarifa, int>? Mapa = null, DateOnly? Desde = null,
        bool Previsualizar = true);

    /// <summary>Lo que se ha leído del fichero.</summary>
    /// <param name="Falta">La columna que falta por indicar. Null = se ha podido leer.</param>
    public sealed record LecturaReferenciasDto(IReadOnlyList<ColumnaTarifa> Columnas, IReadOnlyDictionary<CampoTarifa, int> Mapa, string? Falta, ReferenciasImportadasDto? Referencias);

    public static IEndpointRouteBuilder MapearReferenciasCliente(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var grupo = rutas.MapGroup("/referencias-cliente").WithTags("Referencias de cliente");

        grupo.MapGet("", async (Guid? clienteId, Guid? tipoClienteId, IContextoEmpresa contexto, ReferenciasDeCliente caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await caso.ListarAsync(empresaId, new DuenoPrecios(clienteId, tipoClienteId), ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Los códigos y los nombres que un cliente, o los de un tipo de cliente, dan a los artículos.")
            .Produces<ReferenciasDeDuenoDto>()
            .RequierePermiso(Permisos.ProductoLeer);

        grupo.MapPost("", async (DatosReferenciaCliente datos, IContextoEmpresa contexto, ReferenciasDeCliente caso, CancellationToken ct) =>
                contexto is { GrupoId: { } grupoId, EmpresaId: { } empresaId } ? (await caso.GuardarAsync(grupoId, empresaId, null, datos, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Añade la referencia de un artículo para un cliente o un tipo de cliente. Si ya tiene una, la nueva lleva el día desde el que vale.")
            .Produces<ReferenciaClienteDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        grupo.MapPut("/{id:guid}", async (Guid id, DatosReferenciaCliente datos, IContextoEmpresa contexto, ReferenciasDeCliente caso, CancellationToken ct) =>
                contexto is { GrupoId: { } grupoId, EmpresaId: { } empresaId } ? (await caso.GuardarAsync(grupoId, empresaId, id, datos, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Cambia una referencia: su código, su nombre, su código de barras, sus fechas y sus notas. El cliente y el artículo no cambian.")
            .Produces<ReferenciaClienteDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        grupo.MapDelete("/{id:guid}", async (Guid id, ReferenciasDeCliente caso, CancellationToken ct) => (await caso.EliminarAsync(id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Quita una referencia. Los documentos hechos conservan la suya.")
            .RequierePermiso(Permisos.ProductoGestionar);

        grupo.MapPost("/copia", async (CopiarReferencias comando, IContextoEmpresa contexto, ReferenciasDeCliente caso, CancellationToken ct) =>
                contexto is { GrupoId: { } grupoId, EmpresaId: { } empresaId } ? (await caso.CopiarAsync(grupoId, empresaId, comando, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Copia a un cliente o a un tipo de cliente las referencias de otro que aún valen. Los artículos que ya tengan una se quedan como están.")
            .Produces<CopiaReferenciasDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        grupo.MapPost("/importar", ImportarAsync)
            .WithSummary("Pone las referencias que vienen en un fichero de Excel o CSV (en Base64). Con previsualizar=true (lo normal) solo dice qué cambia.")
            .Produces<LecturaReferenciasDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        rutas.MapGet("/productos/{id:guid}/referencias-cliente", async (Guid id, ReferenciasDeCliente caso, CancellationToken ct) => (await caso.DeArticuloAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithTags("Referencias de cliente")
            .WithSummary("Cómo llaman a un artículo los clientes y los tipos de cliente.")
            .Produces<IReadOnlyList<ReferenciaClienteDto>>()
            .RequierePermiso(Permisos.ProductoLeer);

        return rutas;
    }

    private static async Task<IResult> ImportarAsync(PeticionReferencias p, IContextoEmpresa contexto, ReferenciasDeCliente caso, CancellationToken ct)
    {
        if (contexto is not { GrupoId: { } grupoId, EmpresaId: { } empresaId })
        {
            return SinEmpresa();
        }

        var abierto = EndpointsPreciosCompra.Abrir(p.ContenidoBase64, ClaseFicheroArticulos.ReferenciasCliente);
        if (abierto.EsFallo)
        {
            return ResultadosHttp.AProblema(abierto.Error);
        }

        var lector = abierto.Valor;
        var mapa = p.Mapa ?? lector.Reconocidas;
        var falta = !mapa.ContainsKey(CampoTarifa.CodigoCliente) ? "Indica en qué columna está el código que da el cliente."
            : !mapa.ContainsKey(CampoTarifa.Codigo) && !mapa.ContainsKey(CampoTarifa.CodigoBarras) ? "Indica en qué columna está nuestro código o el código de barras del artículo." : null;
        if (falta is not null)
        {
            return p.Previsualizar ? Results.Ok(new LecturaReferenciasDto(lector.Columnas, mapa, falta, null)) : ResultadosHttp.AProblema(Error.Validacion("referencia_cliente.falta_columna", falta));
        }

        var leidas = await caso.ImportarAsync(grupoId, empresaId, new DuenoPrecios(p.ClienteId, p.TipoClienteId), lector.LeerReferencias(mapa), p.Desde, p.Previsualizar, ct).ConfigureAwait(false);
        return leidas.EsCorrecto ? Results.Ok(new LecturaReferenciasDto(lector.Columnas, mapa, null, leidas.Valor)) : ResultadosHttp.AProblema(leidas.Error);
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
