using System.Security.Claims;
using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Seguridad;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Api.Endpoints;

/// <summary>La lista de precios de venta de una tarifa, de un cliente o de un tipo de cliente: consulta, impreso, correo y CSV.</summary>
public static class EndpointsPreciosVenta
{
    public static IEndpointRouteBuilder MapearPreciosVenta(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var informes = rutas.MapGroup("/informes/precios-venta").WithTags("Informes");

        informes.MapGet("", async ([AsParameters] FiltroPreciosVentaConsulta q, Lector lector, CancellationToken ct) => (await lector.LeerAsync(q, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Los precios de venta de los artículos un día (hoy) con una tarifa, a un cliente o a los de un tipo, con sus cantidades, y lo que han cambiado respecto a otro día. Sin decir de quién, los de la tarifa por defecto.")
            .Produces<PreciosVentaDto>()
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/pdf", PdfAsync)
            .WithSummary("Impreso de la lista de precios, para el cliente. Con codigoBarras=true, con los códigos de barras; con soloNeto=true, solo el precio final.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/csv", async ([AsParameters] FiltroPreciosVentaConsulta q, Lector lector, CancellationToken ct) =>
            {
                var datos = await lector.LeerAsync(q, ct).ConfigureAwait(false);
                return datos.EsCorrecto
                    ? EndpointsPreciosCompra.Csv(ImpresoPreciosVenta.Csv(datos.Valor), ImpresoPreciosVenta.NombreArchivo(datos.Valor, "csv"))
                    : ResultadosHttp.AProblema(datos.Error);
            })
            .WithSummary("La lista de precios en CSV, una fila por cantidad. Sus columnas son las que lee la importación de precios de una tarifa.")
            .RequierePermiso(Permisos.DatosExportar);

        informes.MapPost("/correo", CorreoAsync)
            .WithSummary("Manda por correo el impreso de la lista de precios, con los mismos filtros que la consulta.")
            .RequierePermiso(Permisos.DatosExportar);

        informes.MapGet("/catalogo", CatalogoAsync)
            .WithSummary("Catálogo en PDF con la foto, los datos y el precio de los artículos de la lista: formato=DosColumnas|TresColumnas|Lista, precios=false para darlo sin precios, portada=true, paginaPorFamilia=true, soloConFoto=true…")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapPost("/catalogo/correo", CatalogoCorreoAsync)
            .WithSummary("Manda el catálogo por correo.")
            .RequierePermiso(Permisos.DatosExportar);

        return rutas;
    }

    /// <summary>Filtros tal como llegan en la consulta; «sin» en familia pide los artículos que no la tienen.</summary>
    internal sealed record FiltroPreciosVentaConsulta(Guid? Tarifa, Guid? Cliente, Guid? TipoCliente, DateOnly? Dia, DateOnly? Comparar, string? Familia, string? Texto, SituacionPrecioVenta? Situacion,
        bool? ConIva, bool? Variantes, AgrupacionPreciosVenta? Agrupar, OrdenPreciosVenta? Orden, Guid? Marca);

    /// <summary>Qué se enseña en el impreso.</summary>
    internal sealed record OpcionesConsulta(bool? CodigoBarras, bool? SoloNeto);

    /// <summary>Qué se enseña en el catálogo; lo que no se diga, como en <see cref="OpcionesCatalogo"/>.</summary>
    internal sealed record OpcionesCatalogoConsulta(FormatoCatalogo? Formato, string? Titulo, bool? Precios, bool? Codigo, bool? CodigoBarras, bool? ConMarca, bool? Descripcion, bool? Unidades, bool? Caracteristicas,
        bool? Portada, bool? PaginaPorFamilia, bool? SoloConFoto)
    {
        public OpcionesCatalogo Opciones()
        {
            var o = new OpcionesCatalogo();
            return new OpcionesCatalogo(Formato ?? o.Formato, Titulo, Precios ?? o.Precios, Codigo ?? o.Codigo, CodigoBarras ?? o.CodigoBarras, ConMarca ?? o.Marca, Descripcion ?? o.Descripcion, Unidades ?? o.Unidades,
                Caracteristicas ?? o.Caracteristicas, Portada ?? o.Portada, PaginaPorFamilia ?? o.PaginaPorFamilia, SoloConFoto ?? o.SoloConFoto);
        }
    }

    internal sealed record CorreoListaPrecios(string? Email, string? Asunto, string? Cuerpo);

    /// <summary>Comprueba quién pide la lista y la prepara.</summary>
    internal sealed class Lector(IContextoEmpresa contexto, IHttpContextAccessor http, IConsultaVisibilidad visibilidad, ConsultarPreciosVenta caso, PrepararCatalogo catalogo)
    {
        public Guid EmpresaId => contexto.EmpresaId!.Value;

        /// <summary>El catálogo de los artículos de la lista, y con qué nombre se guarda.</summary>
        public async Task<Resultado<(CatalogoPdf Catalogo, string Archivo)>> CatalogoAsync(FiltroPreciosVentaConsulta q, OpcionesCatalogoConsulta o, CancellationToken ct)
        {
            var precios = await LeerAsync(q, ct).ConfigureAwait(false);
            var listo = precios.EsCorrecto ? await catalogo.EjecutarAsync(contexto.GrupoId!.Value, precios.Valor, o.Opciones(), ct).ConfigureAwait(false) : Resultado.Fallo<CatalogoPdf>(precios.Error);
            return listo.EsCorrecto ? Resultado.Ok((listo.Valor, PrepararCatalogo.NombreArchivo(precios.Valor))) : Resultado.Fallo<(CatalogoPdf, string)>(listo.Error);
        }

        public async Task<Resultado<PreciosVentaDto>> LeerAsync(FiltroPreciosVentaConsulta q, CancellationToken ct)
        {
            if (contexto is not { EmpresaId: { } empresaId, GrupoId: { } grupoId })
            {
                return Resultado.Fallo<PreciosVentaDto>(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
            }

            var usuario = http.HttpContext?.User ?? new ClaimsPrincipal();
            if (!usuario.HasClaim(ClaimsAlxor.Permiso, Permisos.ProductoLeer) || ((q.Cliente ?? q.TipoCliente) is not null && !usuario.HasClaim(ClaimsAlxor.Permiso, Permisos.ClienteLeer)))
            {
                return Resultado.Fallo<PreciosVentaDto>(Error.Prohibido("informe.precios_sin_permiso", "No tienes permiso para ver los artículos o los clientes."));
            }

            var familia = EndpointsPreciosCompra.Familia(q.Familia);
            if (familia.EsFallo)
            {
                return Resultado.Fallo<PreciosVentaDto>(familia.Error);
            }

            var usuarioId = usuario.ObtenerUsuarioId();
            var articulos = usuarioId is null ? null : await visibilidad.ActividadesPermitidasAsync(usuarioId.Value, AreaVisibilidad.Articulos, ct).ConfigureAwait(false);
            var clientes = usuarioId is null || q.Cliente is null ? null : await visibilidad.ActividadesPermitidasAsync(usuarioId.Value, AreaVisibilidad.Ventas, ct).ConfigureAwait(false);
            var filtro = new FiltroPreciosVenta(q.Tarifa, q.Cliente, q.TipoCliente, q.Dia, q.Comparar, familia.Valor, q.Texto, q.Situacion ?? SituacionPrecioVenta.Todas, q.ConIva, q.Variantes ?? false,
                q.Agrupar ?? AgrupacionPreciosVenta.Familia, q.Orden ?? OrdenPreciosVenta.Articulo, q.Marca);
            return await caso.EjecutarAsync(empresaId, grupoId, filtro, articulos, clientes, ct).ConfigureAwait(false);
        }
    }

    private static OpcionesListaPrecios Opciones(OpcionesConsulta o) => new(o.CodigoBarras ?? false, o.SoloNeto ?? false);

    private static async Task<IResult> PdfAsync([AsParameters] FiltroPreciosVentaConsulta q, [AsParameters] OpcionesConsulta o, Lector lector, GenerarPdfInforme pdf, CancellationToken ct)
    {
        var datos = await lector.LeerAsync(q, ct).ConfigureAwait(false);
        if (datos.EsFallo)
        {
            return ResultadosHttp.AProblema(datos.Error);
        }

        var documento = await pdf.EjecutarAsync(lector.EmpresaId, ImpresoPreciosVenta.Pdf(datos.Valor, Opciones(o)), ct).ConfigureAwait(false);
        return documento.EsCorrecto
            ? Results.File(documento.Valor.Contenido, "application/pdf", ImpresoPreciosVenta.NombreArchivo(datos.Valor, "pdf"))
            : ResultadosHttp.AProblema(documento.Error);
    }

    private static async Task<IResult> CatalogoAsync([AsParameters] FiltroPreciosVentaConsulta q, [AsParameters] OpcionesCatalogoConsulta o, Lector lector, GenerarPdfCatalogo pdf, CancellationToken ct)
    {
        var catalogo = await lector.CatalogoAsync(q, o, ct).ConfigureAwait(false);
        var documento = catalogo.EsCorrecto ? await pdf.EjecutarAsync(lector.EmpresaId, catalogo.Valor.Catalogo, ct).ConfigureAwait(false) : Resultado.Fallo<byte[]>(catalogo.Error);
        return documento.EsCorrecto ? Results.File(documento.Valor, "application/pdf", catalogo.Valor.Archivo) : ResultadosHttp.AProblema(documento.Error);
    }

    private static async Task<IResult> CatalogoCorreoAsync([AsParameters] FiltroPreciosVentaConsulta q, [AsParameters] OpcionesCatalogoConsulta o, CorreoListaPrecios correo, Lector lector, GenerarPdfCatalogo pdf,
        CancellationToken ct)
    {
        var catalogo = await lector.CatalogoAsync(q, o, ct).ConfigureAwait(false);
        return (catalogo.EsCorrecto
            ? await pdf.EnviarAsync(lector.EmpresaId, catalogo.Valor.Catalogo, correo.Email, correo.Asunto, correo.Cuerpo, catalogo.Valor.Archivo, ct).ConfigureAwait(false)
            : Resultado.Fallo(catalogo.Error)).ASinContenido();
    }

    private static async Task<IResult> CorreoAsync([AsParameters] FiltroPreciosVentaConsulta q, [AsParameters] OpcionesConsulta o, CorreoListaPrecios correo, Lector lector, EnviarInformePorEmail envio,
        CancellationToken ct)
    {
        var datos = await lector.LeerAsync(q, ct).ConfigureAwait(false);
        if (datos.EsFallo)
        {
            return ResultadosHttp.AProblema(datos.Error);
        }

        var comando = new EnviarInformeComando(correo.Email ?? "", ImpresoPreciosVenta.Pdf(datos.Valor, Opciones(o)), string.IsNullOrWhiteSpace(correo.Asunto) ? "Tarifa de precios" : correo.Asunto,
            string.IsNullOrWhiteSpace(correo.Cuerpo) ? "Te enviamos nuestra tarifa de precios." : correo.Cuerpo, ImpresoPreciosVenta.NombreArchivo(datos.Valor, "pdf"));
        return (await envio.EjecutarAsync(lector.EmpresaId, comando, ct).ConfigureAwait(false)).ASinContenido();
    }
}
