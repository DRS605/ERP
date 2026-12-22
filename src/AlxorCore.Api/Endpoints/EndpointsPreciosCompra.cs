using System.Security.Claims;
using System.Text;
using AlxorCore.Api.Comun;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Seguridad;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Api.Endpoints;

/// <summary>Precios de compra de todos los artículos: consulta, cambio en bloque y tarifas de los proveedores.</summary>
public static class EndpointsPreciosCompra
{
    public static IEndpointRouteBuilder MapearPreciosCompra(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var informes = rutas.MapGroup("/informes/precios-compra").WithTags("Informes");

        informes.MapGet("", ConsultarAsync)
            .WithSummary("Precios de compra de cada proveedor en cada artículo un día (hoy), con sus tramos, lo que han cambiado, quién lo da más barato, hasta cuándo valen y la última compra.")
            .Produces<PreciosCompraDto>()
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/pdf", PdfAsync)
            .WithSummary("Impreso de los precios de compra con los mismos filtros.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/csv", CsvAsync)
            .WithSummary("Exporta los precios de compra a CSV, un tramo por fila. Sus columnas son las que lee la importación de tarifas.")
            .RequierePermiso(Permisos.DatosExportar);

        var precios = rutas.MapGroup("/precios-compra").WithTags("Productos");

        precios.MapPost("/modificar", async (ModificarPreciosComando comando, IContextoEmpresa contexto, TarifasDeCompra caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await caso.ModificarAsync(empresaId, comando, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Cambia desde un día los precios de varios artículos (porcentaje, importe o descuentos), con redondeo; con fecha de fin, es una oferta. Con previsualizar=true (lo normal) solo dice cómo quedan.")
            .Produces<PreciosModificadosDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        precios.MapPost("/importar", ImportarAsync)
            .WithSummary("Lee la tarifa de un proveedor (Excel o CSV, en Base64), reconoce sus columnas y busca cada artículo por la referencia del proveedor, el código de barras o el código propio. Con previsualizar=true (lo normal) solo dice qué cambia.")
            .Produces<LecturaTarifaDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        return rutas;
    }

    /// <summary>Filtros tal como llegan en la consulta; «sin» en familia pide los artículos que no la tienen.</summary>
    internal sealed record FiltroPreciosConsulta(DateOnly? Dia, Guid? Proveedor, string? Familia, string? Texto, SituacionPrecioCompra? Situacion, bool? SoloHabituales, bool? IncluirBajas,
        AgrupacionPreciosCompra? Agrupar, OrdenPreciosCompra? Orden);

    /// <summary>El fichero de la tarifa y cómo leerlo.</summary>
    /// <param name="Mapa">En qué columna está cada dato (empezando en 0). Null = las que se reconozcan por su nombre.</param>
    /// <param name="Desde">Primer día de los precios. Null = hoy.</param>
    public sealed record PeticionTarifa(Guid ProveedorId, string? Nombre, string? ContenidoBase64, IReadOnlyDictionary<CampoTarifa, int>? Mapa = null, DateOnly? Desde = null, DateOnly? Hasta = null,
        string? Divisa = null, bool AnadirNuevos = true, bool CosteFicha = false, bool Previsualizar = true);

    /// <summary>Lo que se ha leído de un fichero.</summary>
    /// <param name="Falta">Qué columna falta por indicar para poder leer los precios. Null = ninguna.</param>
    /// <param name="Tarifa">Qué cambia. Null si falta alguna columna.</param>
    public sealed record LecturaTarifaDto(IReadOnlyList<ColumnaTarifa> Columnas, IReadOnlyDictionary<CampoTarifa, int> Mapa, string? Falta, TarifaImportadaDto? Tarifa);

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    private static async Task<Resultado<PreciosCompraDto>> LeerAsync(FiltroPreciosConsulta q, IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad,
        ConsultarPreciosCompra caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is not { } empresaId || contexto.GrupoId is not { } grupoId)
        {
            return Resultado.Fallo<PreciosCompraDto>(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (!usuario.HasClaim(ClaimsAlxor.Permiso, Permisos.ProductoLeer) || !usuario.HasClaim(ClaimsAlxor.Permiso, Permisos.CompraLeer))
        {
            return Resultado.Fallo<PreciosCompraDto>(Error.Prohibido("informe.precios_sin_permiso", "No tienes permiso para ver los artículos y las compras."));
        }

        var familia = Familia(q.Familia);
        if (familia.EsFallo)
        {
            return Resultado.Fallo<PreciosCompraDto>(familia.Error);
        }

        var usuarioId = usuario.ObtenerUsuarioId();
        var articulos = usuarioId is null ? null : await visibilidad.ActividadesPermitidasAsync(usuarioId.Value, AreaVisibilidad.Articulos, ct).ConfigureAwait(false);
        var proveedores = usuarioId is null ? null : await visibilidad.ActividadesPermitidasAsync(usuarioId.Value, AreaVisibilidad.Compras, ct).ConfigureAwait(false);
        var filtro = new FiltroPreciosCompra(q.Dia, q.Proveedor, familia.Valor, q.Texto, q.Situacion ?? SituacionPrecioCompra.Todas, q.SoloHabituales ?? false, q.IncluirBajas ?? false,
            q.Agrupar ?? AgrupacionPreciosCompra.Proveedor, q.Orden ?? OrdenPreciosCompra.Articulo);
        return await caso.EjecutarAsync(empresaId, grupoId, filtro, articulos, proveedores, ct).ConfigureAwait(false);
    }

    private static async Task<IResult> ConsultarAsync([AsParameters] FiltroPreciosConsulta q, IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad,
        ConsultarPreciosCompra caso, CancellationToken ct) => (await LeerAsync(q, contexto, usuario, visibilidad, caso, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> PdfAsync([AsParameters] FiltroPreciosConsulta q, IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad,
        ConsultarPreciosCompra caso, AlxorCore.Documentos.Aplicacion.GenerarPdfInforme pdf, CancellationToken ct)
    {
        var datos = await LeerAsync(q, contexto, usuario, visibilidad, caso, ct).ConfigureAwait(false);
        if (datos.EsFallo)
        {
            return ResultadosHttp.AProblema(datos.Error);
        }

        var documento = await pdf.EjecutarAsync(contexto.EmpresaId!.Value, ImpresoPreciosCompra.Pdf(datos.Valor), ct).ConfigureAwait(false);
        return documento.EsCorrecto
            ? Results.File(documento.Valor.Contenido, "application/pdf", ImpresoPreciosCompra.NombreArchivo(datos.Valor, "pdf"))
            : ResultadosHttp.AProblema(documento.Error);
    }

    private static async Task<IResult> CsvAsync([AsParameters] FiltroPreciosConsulta q, IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad,
        ConsultarPreciosCompra caso, CancellationToken ct)
    {
        var datos = await LeerAsync(q, contexto, usuario, visibilidad, caso, ct).ConfigureAwait(false);
        return datos.EsCorrecto
            ? Csv(ImpresoPreciosCompra.Csv(datos.Valor), ImpresoPreciosCompra.NombreArchivo(datos.Valor, "csv"))
            : ResultadosHttp.AProblema(datos.Error);
    }

    /// <summary>La familia de un filtro. <see cref="Guid.Empty"/> = los artículos que no la tienen; null = todas.</summary>
    internal static Resultado<Guid?> Familia(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return Resultado.Ok<Guid?>(null);
        }

        if (texto.Trim().Equals(FiltroListadoTerceros.SinAsignar, StringComparison.OrdinalIgnoreCase))
        {
            return Resultado.Ok<Guid?>(Guid.Empty);
        }

        return Guid.TryParse(texto, out var familia) ? Resultado.Ok<Guid?>(familia) : Resultado.Fallo<Guid?>(Error.Validacion("informe.familia_no_valida", "La familia no es válida."));
    }

    /// <summary>Con BOM, para que Excel abra el UTF-8 con sus tildes al hacer doble clic.</summary>
    internal static IResult Csv(string contenido, string nombre) => Results.File([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(contenido)], "text/csv", nombre);

    /// <summary>El fichero de precios que llega en Base64, abierto para leerlo.</summary>
    internal static Resultado<LectorTarifa> Abrir(string? contenidoBase64, bool deVenta)
    {
        try
        {
            return Resultado.Ok(LectorTarifa.Abrir(Convert.FromBase64String(contenidoBase64 ?? string.Empty), deVenta));
        }
        catch (FormatException)
        {
            return Resultado.Fallo<LectorTarifa>(Error.Validacion("importar.base64", "El archivo no es un base64 válido."));
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or System.Xml.XmlException)
        {
            return Resultado.Fallo<LectorTarifa>(Error.Validacion("importar.archivo_invalido", "No se pudo leer el archivo. " + ex.Message));
        }
    }

    private static async Task<IResult> ImportarAsync(PeticionTarifa p, IContextoEmpresa contexto, IConsultaProveedores proveedores, TarifasDeCompra caso, Nucleo.Tiempo.IReloj reloj, CancellationToken ct)
    {
        if (contexto.EmpresaId is not { } empresaId || contexto.GrupoId is not { } grupoId)
        {
            return SinEmpresa();
        }

        if (await proveedores.ObtenerAsync(p.ProveedorId, ct).ConfigureAwait(false) is not { } proveedor)
        {
            return ResultadosHttp.AProblema(Error.Validacion("proveedores.proveedor_desconocido", "Elige el proveedor de la tarifa."));
        }

        if (!proveedor.Activo)
        {
            return ResultadosHttp.AProblema(TerceroDeBaja.Proveedor(proveedor.Nombre));
        }

        if (p.Divisa is { Length: > 0 } divisa && !AlxorCore.Divisas.Dominio.DivisasConocidas.EsConocida(divisa.Trim()))
        {
            return ResultadosHttp.AProblema(Error.Validacion("proveedores.divisa_no_valida", $"La divisa «{divisa}» no está entre las admitidas."));
        }

        var abierto = Abrir(p.ContenidoBase64, deVenta: false);
        if (abierto.EsFallo)
        {
            return ResultadosHttp.AProblema(abierto.Error);
        }

        var lector = abierto.Valor;
        var mapa = p.Mapa ?? lector.Reconocidas;
        var falta = !mapa.ContainsKey(CampoTarifa.Precio) ? "Indica en qué columna está el precio."
            : !mapa.ContainsKey(CampoTarifa.Referencia) && !mapa.ContainsKey(CampoTarifa.Codigo) && !mapa.ContainsKey(CampoTarifa.CodigoBarras)
                ? "Indica en qué columna está la referencia, el código de barras o nuestro código." : null;
        if (falta is not null)
        {
            return p.Previsualizar ? Results.Ok(new LecturaTarifaDto(lector.Columnas, mapa, falta, null)) : ResultadosHttp.AProblema(Error.Validacion("tarifa.falta_columna", falta));
        }

        var opciones = new OpcionesTarifa(proveedor.Id, p.Desde ?? DateOnly.FromDateTime(reloj.AhoraUtc.UtcDateTime), p.Hasta, p.Nombre, string.IsNullOrWhiteSpace(p.Divisa) ? null : p.Divisa,
            p.AnadirNuevos, p.CosteFicha, p.Previsualizar);
        var filas = lector.Leer(mapa).Select(f => f.Divisa is { } d && !AlxorCore.Divisas.Dominio.DivisasConocidas.EsConocida(d) ? f with { Error = f.Error ?? $"La divisa «{d}» no está entre las admitidas." } : f).ToList();
        var tarifa = await caso.ImportarAsync(grupoId, empresaId, filas, opciones, ct).ConfigureAwait(false);
        return tarifa.EsCorrecto ? Results.Ok(new LecturaTarifaDto(lector.Columnas, mapa, null, tarifa.Valor)) : ResultadosHttp.AProblema(tarifa.Error);
    }
}
