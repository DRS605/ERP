using System.Security.Claims;
using AlxorCore.Api.Comun;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Seguridad;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Api.Endpoints;

/// <summary>Lo que cuesta y lo que deja cada artículo, y el cambio de los precios de sus fichas en bloque.</summary>
public static class EndpointsMargenes
{
    public static IEndpointRouteBuilder MapearMargenes(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var informes = rutas.MapGroup("/informes/margenes").WithTags("Informes");

        informes.MapGet("", async ([AsParameters] FiltroMargenesConsulta q, Lector lector, CancellationToken ct) => (await lector.LeerAsync(q, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Lo que deja cada artículo que se vende: su precio (el de la ficha o el de una tarifa) contra su coste (el de la ficha, el medio o el de la última entrada), y si llega al margen que se quiere en su familia.")
            .Produces<MargenesDto>()
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/pdf", async ([AsParameters] FiltroMargenesConsulta q, Lector lector, GenerarPdfInforme pdf, CancellationToken ct) =>
            {
                var datos = await lector.LeerAsync(q, ct).ConfigureAwait(false);
                if (datos.EsFallo)
                {
                    return ResultadosHttp.AProblema(datos.Error);
                }

                var documento = await pdf.EjecutarAsync(lector.EmpresaId, ImpresoMargenes.Pdf(datos.Valor), ct).ConfigureAwait(false);
                return documento.EsCorrecto
                    ? Results.File(documento.Valor.Contenido, "application/pdf", ImpresoMargenes.NombreArchivo(datos.Valor, "pdf"))
                    : ResultadosHttp.AProblema(documento.Error);
            })
            .WithSummary("Impreso de los márgenes con los mismos filtros.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/csv", async ([AsParameters] FiltroMargenesConsulta q, Lector lector, CancellationToken ct) =>
            {
                var datos = await lector.LeerAsync(q, ct).ConfigureAwait(false);
                return datos.EsCorrecto
                    ? EndpointsPreciosCompra.Csv(ImpresoMargenes.Csv(datos.Valor), ImpresoMargenes.NombreArchivo(datos.Valor, "csv"))
                    : ResultadosHttp.AProblema(datos.Error);
            })
            .WithSummary("Los márgenes en CSV, un artículo por fila.")
            .RequierePermiso(Permisos.DatosExportar);

        var productos = rutas.MapGroup("/productos").WithTags("Productos");

        productos.MapGet("/{id:guid}/costes", async (Guid id, ClaimsPrincipal usuario, IContextoEmpresa contexto, IConsultaVisibilidad visibilidad, ConsultarCostesArticulo caso, CancellationToken ct) =>
            {
                if (contexto is not { EmpresaId: { } empresaId, GrupoId: { } grupoId })
                {
                    return ResultadosHttp.AProblema(SinEmpresa);
                }

                var veProveedores = usuario.HasClaim(ClaimsAlxor.Permiso, Permisos.CompraLeer);
                var usuarioId = usuario.ObtenerUsuarioId();
                var actividades = usuarioId is null || !veProveedores ? null
                    : await visibilidad.ActividadesPermitidasAsync(usuarioId.Value, AreaVisibilidad.Compras, ct).ConfigureAwait(false);
                return (await caso.EjecutarAsync(empresaId, grupoId, id, veProveedores, actividades, ct).ConfigureAwait(false)).AOk();
            })
            .WithSummary("Lo que cuesta un artículo por unidad base: el de su ficha, el medio, el FIFO y el de la última entrada en el almacén de la empresa, y lo que cobra hoy cada proveedor.")
            .Produces<CostesArticuloDto>()
            .RequierePermiso(Permisos.ProductoLeer);

        productos.MapPost("/precios", async (CambiarPreciosComando comando, ClaimsPrincipal usuario, IContextoEmpresa contexto, IConsultaVisibilidad visibilidad, PreciosDeFicha caso, CancellationToken ct) =>
            {
                if (contexto is not { EmpresaId: { } empresaId, GrupoId: { } grupoId })
                {
                    return ResultadosHttp.AProblema(SinEmpresa);
                }

                var actividades = usuario.ObtenerUsuarioId() is { } usuarioId ? await visibilidad.ActividadesPermitidasAsync(usuarioId, AreaVisibilidad.Articulos, ct).ConfigureAwait(false) : null;
                return (await caso.EjecutarAsync(empresaId, grupoId, comando, actividades, ct).ConfigureAwait(false)).AOk();
            })
            .WithSummary("Cambia el precio de venta o el de compra de la ficha de varios artículos: a partir del que tienen o de su coste, con un porcentaje, un importe o el margen que se quiere. Con previsualizar=true (lo normal) solo dice cómo quedan.")
            .Produces<PreciosCambiadosDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        return rutas;
    }

    private static Error SinEmpresa => Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero.");

    /// <summary>Filtros tal como llegan en la consulta; «sin» en familia pide los artículos que no la tienen.</summary>
    internal sealed record FiltroMargenesConsulta(CosteMargen? Coste, Guid? Tarifa, string? Familia, Guid? Marca, string? Texto, SituacionMargen? Situacion, AgrupacionMargenes? Agrupar, OrdenMargenes? Orden);

    /// <summary>Comprueba quién pide el informe y lo prepara.</summary>
    internal sealed class Lector(IContextoEmpresa contexto, IHttpContextAccessor http, IConsultaVisibilidad visibilidad, ConsultarMargenes caso)
    {
        public Guid EmpresaId => contexto.EmpresaId!.Value;

        public async Task<Resultado<MargenesDto>> LeerAsync(FiltroMargenesConsulta q, CancellationToken ct)
        {
            if (contexto is not { EmpresaId: { } empresaId, GrupoId: { } grupoId })
            {
                return Resultado.Fallo<MargenesDto>(SinEmpresa);
            }

            var usuario = http.HttpContext?.User ?? new ClaimsPrincipal();
            if (!usuario.HasClaim(ClaimsAlxor.Permiso, Permisos.ProductoLeer))
            {
                return Resultado.Fallo<MargenesDto>(Error.Prohibido("informe.precios_sin_permiso", "No tienes permiso para ver los artículos."));
            }

            var familia = EndpointsPreciosCompra.Familia(q.Familia);
            if (familia.EsFallo)
            {
                return Resultado.Fallo<MargenesDto>(familia.Error);
            }

            var actividades = usuario.ObtenerUsuarioId() is { } usuarioId ? await visibilidad.ActividadesPermitidasAsync(usuarioId, AreaVisibilidad.Articulos, ct).ConfigureAwait(false) : null;
            return await caso.EjecutarAsync(empresaId, grupoId, new FiltroMargenes(q.Coste ?? CosteMargen.Ficha, q.Tarifa, familia.Valor, q.Marca, q.Texto, q.Situacion ?? SituacionMargen.Todas,
                q.Agrupar ?? AgrupacionMargenes.Familia, q.Orden ?? OrdenMargenes.Articulo), actividades, ct).ConfigureAwait(false);
        }
    }
}
