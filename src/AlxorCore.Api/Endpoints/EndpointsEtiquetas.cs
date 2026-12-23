using System.Security.Claims;
using AlxorCore.Api.Comun;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;

namespace AlxorCore.Api.Endpoints;

/// <summary>Etiquetas de artículos con su código de barras, e informe de los códigos que hay y los que faltan.</summary>
public static class EndpointsEtiquetas
{
    // Los que caben en la pantalla en la que se dice cuántas etiquetas se quieren de cada uno.
    private const int MaximoArticulos = 1_000;

    public sealed record PeticionArticulos(EndpointsFichasArticulo.SeleccionArticulos? Seleccion);

    public sealed record PeticionEtiquetas(IReadOnlyList<LineaEtiquetaArticulo>? Lineas, OpcionesEtiquetasArticulos? Opciones = null);

    /// <param name="Unidades">Las que se pueden etiquetar, la suya la primera.</param>
    public sealed record ArticuloParaEtiquetar(Guid Id, string? Codigo, string Nombre, decimal Stock, SeguimientoArticulo Seguimiento, IReadOnlyList<UnidadParaEtiquetar> Unidades);

    /// <param name="CodigoBarras">Null = no tiene.</param>
    public sealed record UnidadParaEtiquetar(string Unidad, decimal Factor, string? CodigoBarras);

    /// <param name="Muestra">La primera etiqueta, en PNG y en Base64.</param>
    public sealed record EtiquetasPrevistasDto(int Etiquetas, int Hojas, IReadOnlyList<string> Avisos, string? Muestra);

    public static IEndpointRouteBuilder MapearEtiquetas(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var etiquetas = rutas.MapGroup("/productos/etiquetas").WithTags("Productos");

        etiquetas.MapGet("/formatos", () => Results.Ok(FormatosEtiquetas.DeArticulo))
            .WithSummary("Hojas adhesivas y rollos en los que se pueden imprimir. Para un rollo de otra medida, «rollo-60x35».")
            .Produces<IReadOnlyList<FormatoEtiquetas>>()
            .RequierePermiso(Permisos.ProductoLeer);

        etiquetas.MapPost("/articulos", async (PeticionArticulos p, Lector lector, CancellationToken ct) => (await lector.ArticulosAsync(p.Seleccion, ct).ConfigureAwait(false)).AOk())
            .WithSummary("De los artículos elegidos, las unidades que se pueden etiquetar con su código de barras y sus existencias. De uno con variantes, sus variantes.")
            .Produces<IReadOnlyList<ArticuloParaEtiquetar>>()
            .RequierePermiso(Permisos.ProductoLeer);

        etiquetas.MapPost("/muestra", async (PeticionEtiquetas p, Lector lector, GenerarPdfEtiquetas pdf, CancellationToken ct) =>
            {
                var hojas = await lector.PrepararAsync(p, ct).ConfigureAwait(false);
                if (hojas.EsFallo)
                {
                    return ResultadosHttp.AProblema(hojas.Error);
                }

                var h = hojas.Valor.Hojas;
                return Results.Ok(new EtiquetasPrevistasDto(h.Cuantas, h.Hojas, hojas.Valor.Avisos, pdf.Muestra(h) is { } png ? Convert.ToBase64String(png) : null));
            })
            .WithSummary("Cuántas etiquetas saldrían y en cuántas hojas, lo que no va a salir como se espera y cómo queda la primera.")
            .Produces<EtiquetasPrevistasDto>()
            .RequierePermiso(Permisos.ProductoLeer);

        etiquetas.MapPost("/pdf", async (PeticionEtiquetas p, Lector lector, GenerarPdfEtiquetas pdf, CancellationToken ct) =>
            {
                var hojas = await lector.PrepararAsync(p, ct).ConfigureAwait(false);
                var documento = hojas.EsCorrecto ? pdf.Ejecutar(hojas.Valor.Hojas) : Resultado.Fallo<DocumentoPdf>(hojas.Error);
                return documento.EsCorrecto ? Results.File(documento.Valor.Contenido, "application/pdf", documento.Valor.NombreArchivo) : ResultadosHttp.AProblema(documento.Error);
            })
            .WithSummary("Imprime etiquetas de artículos: nombre, código de barras (el de la caja, en la de una caja), precio, lote y caducidad.")
            .RequierePermiso(Permisos.ProductoLeer);

        var codigos = rutas.MapGroup("/informes/codigos-barras").WithTags("Informes");

        codigos.MapGet("", async ([AsParameters] FiltroCodigos q, Lector lector, CancellationToken ct) => (await lector.CodigosAsync(q, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Los códigos de barras de los artículos y de sus cajas, los que faltan y los que tienen mal el dígito de control.")
            .Produces<CodigosBarrasDto>()
            .RequierePermiso(Permisos.ProductoLeer);

        codigos.MapGet("/pdf", async ([AsParameters] FiltroCodigos q, Lector lector, GenerarPdfInforme pdf, CancellationToken ct) =>
            {
                var datos = await lector.CodigosAsync(q, ct).ConfigureAwait(false);
                var documento = datos.EsCorrecto ? await pdf.EjecutarAsync(lector.EmpresaId, ImpresoCodigosBarras.Pdf(datos.Valor), ct).ConfigureAwait(false) : Resultado.Fallo<DocumentoPdf>(datos.Error);
                return documento.EsCorrecto ? Results.File(documento.Valor.Contenido, "application/pdf", $"codigos-de-barras-{datos.Valor.Dia:yyyyMMdd}.pdf") : ResultadosHttp.AProblema(documento.Error);
            })
            .WithSummary("Impreso del informe de códigos de barras, con los mismos filtros.")
            .RequierePermiso(Permisos.ProductoLeer);

        codigos.MapGet("/csv", async ([AsParameters] FiltroCodigos q, Lector lector, CancellationToken ct) =>
            {
                var datos = await lector.CodigosAsync(q, ct).ConfigureAwait(false);
                return datos.EsCorrecto ? EndpointsPreciosCompra.Csv(ImpresoCodigosBarras.Csv(datos.Valor), $"codigos-de-barras-{datos.Valor.Dia:yyyyMMdd}.csv") : ResultadosHttp.AProblema(datos.Error);
            })
            .WithSummary("El informe de códigos de barras en CSV.")
            .RequierePermiso(Permisos.DatosExportar);

        return rutas;
    }

    /// <summary>Filtros tal como llegan en la consulta; «sin» en familia pide los artículos que no la tienen.</summary>
    internal sealed record FiltroCodigos(string? Texto, string? Familia, Guid? Marca, SituacionCodigoBarras? Situacion, bool? Inactivos);

    /// <summary>Prepara las etiquetas y el informe con los artículos que puede ver quien los pide.</summary>
    internal sealed class Lector(IContextoEmpresa contexto, IHttpContextAccessor http, IConsultaVisibilidad visibilidad, EndpointsFichasArticulo.Lector fichas, IConsultaProductos productos,
        ILibroExistencias existencias, PrepararEtiquetasArticulos etiquetas, ConsultarCodigosBarras codigos)
    {
        public Guid EmpresaId => contexto.EmpresaId!.Value;

        public async Task<Resultado<IReadOnlyList<ArticuloParaEtiquetar>>> ArticulosAsync(EndpointsFichasArticulo.SeleccionArticulos? seleccion, CancellationToken ct)
        {
            if (contexto is not { EmpresaId: { } empresaId, GrupoId: { } grupoId })
            {
                return Resultado.Fallo<IReadOnlyList<ArticuloParaEtiquetar>>(SinEmpresa);
            }

            var elegidos = await fichas.ElegirAsync(seleccion, ct).ConfigureAwait(false);
            if (elegidos.EsFallo)
            {
                return Resultado.Fallo<IReadOnlyList<ArticuloParaEtiquetar>>(elegidos.Error);
            }

            var orden = elegidos.Valor.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
            var todos = await productos.ListarAsync(grupoId, true, await ActividadesAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);
            var suyos = todos.Where(a => !a.EsPlantilla && (orden.ContainsKey(a.Id) || (a.Activo && a.ProductoPadreId is { } padre && orden.ContainsKey(padre))))
                .OrderBy(a => orden.TryGetValue(a.Id, out var i) ? i : orden[a.ProductoPadreId!.Value]).ThenBy(a => a.Variante, StringComparer.OrdinalIgnoreCase).ToList();
            if (suyos.Count > MaximoArticulos)
            {
                return Resultado.Fallo<IReadOnlyList<ArticuloParaEtiquetar>>(Error.Validacion("etiquetas.demasiados_articulos", $"Son {suyos.Count} artículos: elige como mucho {MaximoArticulos} de una vez."));
            }

            var stock = await existencias.TotalesAsync(empresaId, suyos.Where(a => a.ControlarStock).Select(a => a.Id).ToList(), ct).ConfigureAwait(false);
            return Resultado.Ok<IReadOnlyList<ArticuloParaEtiquetar>>(suyos.ConvertAll(a => new ArticuloParaEtiquetar(a.Id, a.Referencia, PrepararEtiquetasArticulos.Nombre(a), stock.GetValueOrDefault(a.Id), a.Seguimiento,
                (a.Unidades ?? []).Select(u => new UnidadParaEtiquetar(u.Unidad, u.Factor, De(a, u.Unidad))).Prepend(new UnidadParaEtiquetar(a.Unidad, 1m, De(a, a.Unidad))).ToList())));
        }

        public async Task<Resultado<EtiquetasArticulosPreparadas>> PrepararAsync(PeticionEtiquetas p, CancellationToken ct) =>
            contexto is not { EmpresaId: { } empresaId, GrupoId: { } grupoId }
                ? Resultado.Fallo<EtiquetasArticulosPreparadas>(SinEmpresa)
                : await etiquetas.EjecutarAsync(empresaId, grupoId, p.Lineas, p.Opciones, await ActividadesAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);

        public async Task<Resultado<CodigosBarrasDto>> CodigosAsync(FiltroCodigos q, CancellationToken ct)
        {
            if (contexto is not { EmpresaId: not null, GrupoId: { } grupoId })
            {
                return Resultado.Fallo<CodigosBarrasDto>(SinEmpresa);
            }

            var familia = EndpointsPreciosCompra.Familia(q.Familia);
            return familia.EsFallo ? Resultado.Fallo<CodigosBarrasDto>(familia.Error)
                : Resultado.Ok(await codigos.EjecutarAsync(grupoId, new FiltroCodigosBarras(q.Texto, familia.Valor, q.Marca, q.Situacion ?? SituacionCodigoBarras.Todos, q.Inactivos ?? false),
                    await ActividadesAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false));
        }

        private static Error SinEmpresa => Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero.");

        private static string? De(ProductoDto a, string unidad) => a.CodigosBarras?.FirstOrDefault(c => string.Equals(c.Unidad ?? a.Unidad, unidad, StringComparison.OrdinalIgnoreCase))?.Codigo;

        private Task<IReadOnlyCollection<Guid>?> ActividadesAsync(CancellationToken ct) =>
            EndpointsCatalogo.ActividadesArticulosAsync(http.HttpContext?.User ?? new ClaimsPrincipal(), visibilidad, ct);
    }
}
