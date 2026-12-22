using System.Security.Claims;
using AlxorCore.Api.Comun;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Seguridad;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Api.Endpoints;

/// <summary>Los precios de venta que han cambiado entre dos días, en todas las tarifas: consulta, impreso y CSV.</summary>
public static class EndpointsCambiosPrecio
{
    public static IEndpointRouteBuilder MapearCambiosPrecio(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var informes = rutas.MapGroup("/informes/cambios-precio").WithTags("Informes");

        informes.MapGet("", async ([AsParameters] FiltroCambiosConsulta q, Lector lector, CancellationToken ct) => (await lector.LeerAsync(q, q.Limite ?? 500, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Los precios de venta que han cambiado entre dos días (los últimos 30): en las fichas de los artículos, en las tarifas y en los precios especiales. Cómo eran, cómo quedan, quién los cambió y cómo.")
            .Produces<CambiosPrecioDto>()
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/pdf", async ([AsParameters] FiltroCambiosConsulta q, Lector lector, GenerarPdfInforme pdf, CancellationToken ct) =>
            {
                var datos = await lector.LeerAsync(q, null, ct).ConfigureAwait(false);
                if (datos.EsFallo)
                {
                    return ResultadosHttp.AProblema(datos.Error);
                }

                var documento = await pdf.EjecutarAsync(lector.EmpresaId, ImpresoCambiosPrecio.Pdf(datos.Valor), ct).ConfigureAwait(false);
                return documento.EsCorrecto
                    ? Results.File(documento.Valor.Contenido, "application/pdf", ImpresoCambiosPrecio.NombreArchivo(datos.Valor, "pdf"))
                    : ResultadosHttp.AProblema(documento.Error);
            })
            .WithSummary("Impreso de los cambios de precio, con los mismos filtros que la consulta.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/csv", async ([AsParameters] FiltroCambiosConsulta q, Lector lector, CancellationToken ct) =>
            {
                var datos = await lector.LeerAsync(q, null, ct).ConfigureAwait(false);
                return datos.EsCorrecto
                    ? EndpointsPreciosCompra.Csv(ImpresoCambiosPrecio.Csv(datos.Valor), ImpresoCambiosPrecio.NombreArchivo(datos.Valor, "csv"))
                    : ResultadosHttp.AProblema(datos.Error);
            })
            .WithSummary("Los cambios de precio en CSV, uno por fila.")
            .RequierePermiso(Permisos.DatosExportar);

        return rutas;
    }

    /// <summary>Filtros tal como llegan en la consulta; «sin» en familia pide los artículos que no la tienen.</summary>
    internal sealed record FiltroCambiosConsulta(DateOnly? Desde, DateOnly? Hasta, OrigenCambioPrecio? De, Guid? Id, Guid? Articulo, string? Familia, string? Texto, string? Usuario, ProcesoPrecio? Proceso,
        SituacionCambioPrecio? Situacion, AgrupacionCambiosPrecio? Agrupar, int? Limite);

    /// <summary>Comprueba quién pide el informe y lo prepara.</summary>
    internal sealed class Lector(IContextoEmpresa contexto, IHttpContextAccessor http, IConsultaVisibilidad visibilidad, ConsultarCambiosPrecio caso)
    {
        public Guid EmpresaId => contexto.EmpresaId!.Value;

        public async Task<Resultado<CambiosPrecioDto>> LeerAsync(FiltroCambiosConsulta q, int? limite, CancellationToken ct)
        {
            if (contexto is not { EmpresaId: { } empresaId, GrupoId: { } grupoId })
            {
                return Resultado.Fallo<CambiosPrecioDto>(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
            }

            var usuario = http.HttpContext?.User ?? new ClaimsPrincipal();
            var veClientes = usuario.HasClaim(ClaimsAlxor.Permiso, Permisos.ClienteLeer);
            if (!usuario.HasClaim(ClaimsAlxor.Permiso, Permisos.ProductoLeer) || (q.De is OrigenCambioPrecio.Cliente or OrigenCambioPrecio.TipoCliente && !veClientes))
            {
                return Resultado.Fallo<CambiosPrecioDto>(Error.Prohibido("informe.precios_sin_permiso", "No tienes permiso para ver los artículos o los clientes."));
            }

            var familia = EndpointsPreciosCompra.Familia(q.Familia);
            if (familia.EsFallo)
            {
                return Resultado.Fallo<CambiosPrecioDto>(familia.Error);
            }

            var usuarioId = usuario.ObtenerUsuarioId();
            var articulos = usuarioId is null ? null : await visibilidad.ActividadesPermitidasAsync(usuarioId.Value, AreaVisibilidad.Articulos, ct).ConfigureAwait(false);
            var clientes = usuarioId is null || !veClientes ? null : await visibilidad.ActividadesPermitidasAsync(usuarioId.Value, AreaVisibilidad.Ventas, ct).ConfigureAwait(false);
            var filtro = new FiltroInformeCambios(q.Desde, q.Hasta, q.De, q.Id, q.Articulo, familia.Valor, q.Texto, q.Usuario, q.Proceso, q.Situacion ?? SituacionCambioPrecio.Todas,
                q.Agrupar ?? AgrupacionCambiosPrecio.Dia, limite is { } n ? Math.Clamp(n, 1, FiltroHistoricoTarifa.LimiteMaximo) : null);
            return await caso.EjecutarAsync(empresaId, grupoId, filtro, veClientes, articulos, clientes, ct).ConfigureAwait(false);
        }
    }
}
