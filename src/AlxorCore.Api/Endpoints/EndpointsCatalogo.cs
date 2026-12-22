using System.Security.Claims;
using System.Text.Json;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using AlxorCore.Api.Comun;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Personalizacion.Aplicacion;

namespace AlxorCore.Api.Endpoints;

/// <summary>Endpoints REST del módulo Catálogo (productos e impuestos).</summary>
public static class EndpointsCatalogo
{
    public static IEndpointRouteBuilder MapearCatalogo(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var productos = rutas.MapGroup("/productos").WithTags("Productos");

        productos.MapGet("", ListarAsync)
            .WithSummary("Lista los productos de la empresa activa.")
            .RequierePermiso(Permisos.ProductoLeer);

        productos.MapGet("/buscar", BuscarAsync)
            .WithSummary("Busca artículos por nombre, código, alias, descripción corta o código de barras, con filtros (familia con sus subfamilias, clase, uso venta/compra, incluir de baja, características) y paginación. Cada característica es id, id:valor o id:mínimo..máximo.")
            .RequierePermiso(Permisos.ProductoLeer);

        productos.MapGet("/por-codigo", PorCodigoAsync)
            .WithSummary("Artículo de un código leído: de barras (EAN, DUN-14 de la caja o propio), de una etiqueta GS1 (con su lote y caducidad) o el código exacto del artículo. Devuelve también la unidad leída y cuántas unidades base son.")
            .RequierePermiso(Permisos.ProductoLeer);

        productos.MapGet("/siguiente-codigo", async (string? prefijo, Guid? familiaId, IContextoEmpresa contexto, IRepositorioProductos repositorio, IConsultaFamilias familias, CancellationToken ct) =>
            {
                if (contexto.GrupoId is not { } grupoId)
                {
                    return SinEmpresa();
                }

                var inicio = prefijo?.Trim()
                    ?? (familiaId is { } id ? (await familias.ObtenerAsync(id, ct).ConfigureAwait(false))?.Efectivos.PrefijoArticulos : null) ?? "";
                return Results.Ok(new SiguienteCodigoDto(await repositorio.SiguienteCodigoAsync(grupoId, inicio, ct).ConfigureAwait(false)));
            })
            .WithSummary("Código que tomará el siguiente artículo que se dé de alta sin código: con el prefijo indicado o con el de su familia.")
            .RequierePermiso(Permisos.ProductoLeer);

        productos.MapPost("/{id:guid}/baja", async (Guid id, BajasArticulos caso, CancellationToken ct) =>
                (await caso.CambiarEstadoAsync(id, false, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Da de baja el artículo: deja de ofrecerse en documentos nuevos y conserva su histórico.")
            .RequierePermiso(Permisos.ProductoGestionar);

        productos.MapPost("/{id:guid}/reactivar", async (Guid id, BajasArticulos caso, CancellationToken ct) =>
                (await caso.CambiarEstadoAsync(id, true, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Vuelve a dar de alta un artículo dado de baja.")
            .RequierePermiso(Permisos.ProductoGestionar);

        productos.MapDelete("/{id:guid}", async (Guid id, BajasArticulos caso, CancellationToken ct) =>
                (await caso.EliminarAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Elimina el artículo si no se ha usado en ninguna empresa del grupo; si figura en documentos, existencias, tarifas, composiciones o variantes responde 409 producto.en_uso (se puede dar de baja).")
            .RequierePermiso(Permisos.ProductoGestionar);

        productos.MapGet("/{id:guid}/imagen", async (Guid id, ImagenesArticulo caso, CancellationToken ct) =>
                await caso.ObtenerAsync(id, ct).ConfigureAwait(false) is { } imagen
                    ? Results.File(imagen.Contenido, imagen.TipoContenido)
                    : Results.NotFound())
            .WithSummary("Imagen del artículo (PNG, JPEG o WebP); 404 si no tiene.")
            .RequierePermiso(Permisos.ProductoLeer);

        productos.MapPut("/{id:guid}/imagen", async (Guid id, PeticionImagenArticulo peticion, ImagenesArticulo caso, CancellationToken ct) =>
                (await caso.PonerAsync(id, peticion.Base64, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Pone o cambia la imagen del artículo (Base64, se admite el prefijo data:). PNG, JPEG o WebP de hasta 1 MB.")
            .RequierePermiso(Permisos.ProductoGestionar);

        productos.MapDelete("/{id:guid}/imagen", async (Guid id, ImagenesArticulo caso, CancellationToken ct) =>
                (await caso.QuitarAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Quita la imagen del artículo.")
            .RequierePermiso(Permisos.ProductoGestionar);

        productos.MapGet("/{id:guid}", ObtenerAsync)
            .WithSummary("Obtiene un producto.")
            .RequierePermiso(Permisos.ProductoLeer);

        productos.MapGet("/{id:guid}/precios", HistoricoAsync)
            .WithSummary("Histórico de precios (compra y venta) del producto.")
            .RequierePermiso(Permisos.ProductoLeer);

        productos.MapPost("", CrearAsync)
            .WithSummary("Crea un producto.")
            .RequierePermiso(Permisos.ProductoGestionar);

        productos.MapPut("/{id:guid}", ActualizarAsync)
            .Accepts<DatosProducto>("application/json")
            .WithSummary("Actualiza un producto. Solo cambia los campos enviados; los omitidos conservan su valor (null = vaciar).")
            .RequierePermiso(Permisos.ProductoGestionar);

        productos.MapPost("/importar", ImportarAsync)
            .WithSummary("Importa productos desde CSV (previsualiza o confirma).")
            .RequierePermiso(Permisos.ProductoGestionar);

        productos.MapGet("/{id:guid}/stock", MovimientosStockAsync)
            .WithSummary("Histórico de movimientos de stock del producto.")
            .RequierePermiso(Permisos.ProductoLeer);

        productos.MapGet("/reposicion", ReposicionAsync)
            .WithSummary("Artículos en su punto de pedido o en su stock mínimo (el mayor), contando lo pendiente de recibir, con cantidad sugerida y proveedor recomendado.")
            .RequierePermiso(Permisos.ProductoLeer);

        productos.MapPut("/{id:guid}/niveles-stock", NivelesStockAsync)
            .WithSummary("Fija el stock mínimo y máximo (reposición) de un artículo.")
            .RequierePermiso(Permisos.ProductoGestionar);

        productos.MapGet("/{id:guid}/proveedores", async (Guid id, IContextoEmpresa contexto, ProveedoresDeArticulo caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await caso.ListarAsync(empresaId, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Proveedores del artículo con sus condiciones (referencia, unidad, mínimo, múltiplo, plazo, divisa) y todos sus precios por fechas y tramos; el habitual, el primero.")
            .Produces<IReadOnlyList<ProveedorArticuloDto>>()
            .RequierePermiso(Permisos.ProductoLeer);

        productos.MapPut("/{id:guid}/proveedores", GuardarProveedoresAsync)
            .Accepts<IReadOnlyList<DatosProveedorArticulo>>("application/json")
            .WithSummary("Fija los proveedores de un artículo: los que no vengan se quitan. De los que ya tenía solo cambian los campos enviados; «precios» sustituye a toda su lista y «precioCompra» es un atajo para poner desde hoy el precio de una unidad base.")
            .Produces<IReadOnlyList<ProveedorArticuloDto>>()
            .RequierePermiso(Permisos.ProductoGestionar);

        productos.MapPost("/{id:guid}/stock", RegistrarStockAsync)
            .WithSummary("Registra un movimiento de stock (entrada, salida o ajuste).")
            .RequierePermiso(Permisos.ProductoGestionar);

        productos.MapGet("/{id:guid}/cuentas", async (Guid id, IContextoEmpresa contexto, CuentasDeArticulo caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await caso.DeArticuloAsync(empresaId, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Cuentas contables del artículo en la empresa activa (ventas, compras y sus devoluciones, con excepciones por tipo de tercero) y las que hereda de su plantilla y sus familias.")
            .Produces<CuentasArticuloDto>()
            .RequierePermiso(Permisos.ProductoLeer);

        productos.MapPut("/{id:guid}/cuentas", (Guid id, [FromBody] JsonElement cuerpo, IOptions<JsonOptions> json, IContextoEmpresa contexto, CuentasDeArticulo caso, CancellationToken ct) =>
                GuardarCuentasAsync(contexto, cuerpo, json, e => caso.DeArticuloAsync(e, id, ct), (e, datos) => caso.GuardarDeArticuloAsync(e, id, datos, ct)))
            .Accepts<DatosCuentasArticulo>("application/json")
            .WithSummary("Fija las cuentas contables del artículo en la empresa activa (el juego completo) y su centro de coste. Lo que no se envía no cambia. Valen las cuentas del plan, las subcuentas de las suyas y las del PGC (se dan de alta al contabilizar).")
            .Produces<CuentasArticuloDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        productos.MapGet("/{id:guid}/composicion", ComposicionAsync)
            .WithSummary("Lista de materiales (escandallo) de un artículo compuesto.")
            .RequierePermiso(Permisos.ProductoLeer);

        productos.MapPut("/{id:guid}/composicion", DefinirComposicionAsync)
            .WithSummary("Define (o vacía) la lista de materiales de un artículo compuesto.")
            .RequierePermiso(Permisos.ProductoGestionar);

        productos.MapGet("/{id:guid}/variantes", VariantesAsync)
            .WithSummary("Lista las variantes de un artículo plantilla.")
            .RequierePermiso(Permisos.ProductoLeer);

        productos.MapPost("/{id:guid}/variantes", CrearVarianteAsync)
            .WithSummary("Crea una variante de un artículo. Cada atributo es una característica de tipo lista, por su id o por su nombre, y uno de sus valores.")
            .RequierePermiso(Permisos.ProductoGestionar);

        rutas.MapGet("/impuestos", async (ListarImpuestos caso, CancellationToken ct) => Results.Ok(await caso.EjecutarAsync(ct).ConfigureAwait(false)))
            .WithTags("Impuestos")
            .WithSummary("Lista los tipos de IVA (e IGIC) activos de la empresa, el general primero.")
            .RequierePermiso(Permisos.ProductoLeer);

        // Catálogo legal fijo (sin datos de la empresa): lo usan la ficha del proveedor y el gasto.
        rutas.MapGet("/impuestos/claves-retencion", () => Results.Ok(
                AlxorCore.Nucleo.Comun.ClaveRetencion.Todas.Select(c => new ClaveRetencionDto(c.Codigo, c.Clave, c.Subclave, (int)c.Modelo, c.Nombre))))
            .WithTags("Impuestos")
            .WithSummary("Claves de retención de IRPF (G01…G03, H01…H04, ARR): modelo al que van (111 o 115), clave y subclave del 190.")
            .RequireAuthorization();

        var familias = rutas.MapGroup("/familias").WithTags("Familias");

        familias.MapGet("", ListarFamiliasAsync)
            .WithSummary("Lista las familias de artículos (en plano, con su ruta completa).")
            .RequierePermiso(Permisos.ProductoLeer);

        familias.MapGet("/arbol", ArbolFamiliasAsync)
            .WithSummary("Devuelve el árbol de familias (raíces con sus subfamilias anidadas).")
            .RequierePermiso(Permisos.ProductoLeer);

        familias.MapGet("/{id:guid}", async (Guid id, IContextoEmpresa contexto, ListarFamilias caso, CancellationToken ct) =>
                contexto.GrupoId is { } grupoId ? (await caso.UnaAsync(grupoId, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Una familia: lo que fija ella, lo que reciben sus artículos nuevos (también lo heredado) y cuántos tiene.")
            .Produces<FamiliaDto>()
            .RequierePermiso(Permisos.ProductoLeer);

        familias.MapPost("", CrearFamiliaAsync)
            .WithSummary("Crea una familia (o subfamilia si se indica padre). Sin código, toma el siguiente libre.")
            .RequierePermiso(Permisos.ProductoGestionar);

        familias.MapPut("/{id:guid}", ActualizarFamiliaAsync)
            .Accepts<PeticionFamilia>("application/json")
            .WithSummary("Actualiza una familia. Solo cambia los campos enviados; los omitidos conservan su valor (null = vaciar).")
            .RequierePermiso(Permisos.ProductoGestionar);

        familias.MapGet("/cuentas", async (IContextoEmpresa contexto, CuentasDeArticulo caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? Results.Ok(await caso.DeFamiliasAsync(empresaId, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Las cuentas contables propias de todas las familias en la empresa activa.")
            .Produces<IReadOnlyList<CuentaDeFamiliaDto>>()
            .RequierePermiso(Permisos.ProductoLeer);

        familias.MapGet("/{id:guid}/cuentas", async (Guid id, IContextoEmpresa contexto, CuentasDeArticulo caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await caso.DeFamiliaAsync(empresaId, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Cuentas contables de la familia en la empresa activa (ventas, compras y sus devoluciones, con excepciones por tipo de tercero) y las que hereda de las familias de las que cuelga.")
            .Produces<CuentasArticuloDto>()
            .RequierePermiso(Permisos.ProductoLeer);

        familias.MapPut("/{id:guid}/cuentas", (Guid id, [FromBody] JsonElement cuerpo, IOptions<JsonOptions> json, IContextoEmpresa contexto, CuentasDeArticulo caso, CancellationToken ct) =>
                GuardarCuentasAsync(contexto, cuerpo, json, e => caso.DeFamiliaAsync(e, id, ct), (e, datos) => caso.GuardarDeFamiliaAsync(e, id, datos, ct)))
            .Accepts<DatosCuentasArticulo>("application/json")
            .WithSummary("Fija las cuentas contables de la familia en la empresa activa (el juego completo) y su centro de coste. Lo que no se envía no cambia. Valen las cuentas del plan, las subcuentas de las suyas y las del PGC (se dan de alta al contabilizar).")
            .Produces<CuentasArticuloDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        familias.MapDelete("/{id:guid}", async (Guid id, BajasFamilias caso, CancellationToken ct) =>
                (await caso.EliminarAsync(id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina una familia que no se usa. Con subfamilias, artículos, comisiones de comerciales o reglas de contabilización responde 409 familia.en_uso: se da de baja.")
            .RequierePermiso(Permisos.ProductoGestionar);

        familias.MapPost("/{id:guid}/baja", async (Guid id, BajasFamilias caso, CancellationToken ct) =>
                (await caso.CambiarEstadoAsync(id, false, ct: ct).ConfigureAwait(false)).AOk())
            .WithSummary("Da de baja la familia y las que cuelgan de ella: no se ofrecen a los artículos nuevos y los que las tienen las conservan.")
            .RequierePermiso(Permisos.ProductoGestionar);

        familias.MapPost("/{id:guid}/reactivar", async (Guid id, bool? subfamilias, BajasFamilias caso, CancellationToken ct) =>
                (await caso.CambiarEstadoAsync(id, true, subfamilias ?? false, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Reactiva la familia y, con subfamilias=true, también las que cuelgan de ella.")
            .RequierePermiso(Permisos.ProductoGestionar);

        familias.MapPost("/{id:guid}/aplicar", async (Guid id, DatosAplicarFamilia datos, IContextoEmpresa contexto, ArticulosDeFamilia caso, CancellationToken ct) =>
                contexto.GrupoId is { } grupoId ? (await caso.AplicarAsync(grupoId, id, datos, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Pone en los artículos que ya tiene la familia los valores que ella fija (IVA, proveedor, clase, stock, lote…). Con previsualizar=true (lo normal) solo dice qué cambiaría.")
            .Produces<AplicacionFamiliaDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        familias.MapPost("/{id:guid}/articulos", async (Guid id, DatosPasarArticulos datos, IContextoEmpresa contexto, ArticulosDeFamilia caso, CancellationToken ct) =>
                contexto.GrupoId is { } grupoId ? (await caso.PasarAsync(grupoId, id, datos, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Pasa artículos a esta familia: los indicados o todos los de otra.")
            .Produces<ArticulosPasadosDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        var tarifas = rutas.MapGroup("/tarifas").WithTags("Tarifas");
        tarifas.MapGet("", async (bool? soloActivas, IContextoEmpresa contexto, ListarTarifas caso, CancellationToken ct) =>
            contexto.GrupoId is null
                ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                : Results.Ok(await caso.EjecutarAsync(contexto.GrupoId.Value, soloActivas ?? false, ct).ConfigureAwait(false)))
            .WithSummary("Lista las tarifas (listas de precios) del grupo.")
            .RequierePermiso(Permisos.ProductoLeer);
        tarifas.MapPost("", async (DatosTarifa datos, IContextoEmpresa contexto, CrearTarifa caso, CancellationToken ct) =>
            contexto.GrupoId is null
                ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                : (await caso.EjecutarAsync(contexto.GrupoId.Value, datos, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Crea una tarifa.")
            .RequierePermiso(Permisos.ProductoGestionar);
        tarifas.MapPut("/{id:guid}", async (Guid id, DatosTarifa datos, ActualizarTarifa caso, CancellationToken ct) =>
            (await caso.EjecutarAsync(id, datos, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Actualiza una tarifa.")
            .RequierePermiso(Permisos.ProductoGestionar);
        tarifas.MapDelete("/{id:guid}", async (Guid id, EliminarTarifa caso, CancellationToken ct) =>
            (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina una tarifa y sus precios.")
            .RequierePermiso(Permisos.ProductoGestionar);
        tarifas.MapGet("/{id:guid}/precios", async (Guid id, ListarPreciosTarifa caso, CancellationToken ct) =>
            Results.Ok(await caso.EjecutarAsync(id, ct).ConfigureAwait(false)))
            .WithSummary("Lista las líneas de precio de una tarifa.")
            .RequierePermiso(Permisos.ProductoLeer);
        tarifas.MapPut("/{id:guid}/precios", async (Guid id, DatosPrecioTarifa datos, EstablecerPrecioTarifa caso, CancellationToken ct) =>
            (await caso.EjecutarAsync(id, datos, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Fija (crea o actualiza) el precio de un producto en la tarifa.")
            .RequierePermiso(Permisos.ProductoGestionar);
        tarifas.MapDelete("/precios/{precioId:guid}", async (Guid precioId, EliminarPrecioTarifa caso, CancellationToken ct) =>
            (await caso.EjecutarAsync(precioId, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Quita un producto de una tarifa.")
            .RequierePermiso(Permisos.ProductoGestionar);
        tarifas.MapGet("/resolver-precio", async (Guid productoId, Guid? tarifaId, DateOnly? fecha, IContextoEmpresa contexto, ResolverPrecioVenta caso, CancellationToken ct) =>
            contexto.GrupoId is null
                ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                : (await caso.EjecutarAsync(contexto.GrupoId.Value, productoId, tarifaId, fecha, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Resuelve el precio de venta de un producto según la tarifa indicada, la de por defecto o el catálogo.")
            .RequierePermiso(Permisos.ProductoLeer);

        return rutas;
    }

    /// <summary>Cuerpo de la petición para crear o actualizar una familia.</summary>
    public sealed record PeticionFamilia(string Nombre, string? Codigo = null, Guid? PadreId = null, bool Activo = true, string? Observaciones = null,
        string? CodigoIvaDefecto = null, string? CodigoIvaCompraDefecto = null, Guid? ProveedorHabitualId = null, decimal? MargenObjetivo = null,
        string? PrefijoArticulos = null, ClaseArticulo? Clase = null, string? Unidad = null, bool? ControlarStock = null, SeguimientoArticulo? Seguimiento = null,
        bool? SeVende = null, bool? SeCompra = null, string? CodigoIntrastat = null, string? PaisOrigen = null,
        IReadOnlyList<CaracteristicaDeFamilia>? Caracteristicas = null);

    private static DatosFamilia ADatos(PeticionFamilia p) => new(p.Nombre, p.Codigo, p.PadreId, p.Observaciones,
        new ValoresFamilia(p.CodigoIvaDefecto, p.CodigoIvaCompraDefecto, p.ProveedorHabitualId, p.MargenObjetivo, p.PrefijoArticulos, p.Clase, p.Unidad,
            p.ControlarStock, p.Seguimiento, p.SeVende, p.SeCompra, p.CodigoIntrastat, p.PaisOrigen), p.Caracteristicas);

    // El proveedor de la familia tiene que existir y estar activo, salvo que sea el que ya tenía.
    private static async Task<Error?> ProveedorDeFamiliaAsync(AlxorCore.Terceros.Aplicacion.IConsultaProveedores proveedores, Guid? nuevo, Guid? actual, CancellationToken ct)
    {
        if (nuevo is not { } id || id == Guid.Empty || id == actual)
        {
            return null;
        }

        var proveedor = await proveedores.ObtenerAsync(id, ct).ConfigureAwait(false);
        return proveedor is null ? Error.Validacion("familia.proveedor_no_valido", "El proveedor indicado no existe.")
            : proveedor.Activo ? null
            : Error.Validacion("familia.proveedor_no_valido", $"El proveedor «{proveedor.Nombre}» está de baja.");
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    // Comprueba los campos de serie marcados obligatorios por la empresa antes de guardar.
    private static Task<Resultado> ValidarEstandarAsync(IContextoEmpresa ctx, ValidarCamposEstandar validar, string entidad, Dictionary<string, string?> campos, CancellationToken ct) =>
        ctx.EmpresaId is Guid emp ? validar.EjecutarAsync(emp, entidad, campos, ct) : Task.FromResult(Resultado.Ok());

    private static Dictionary<string, string?> CamposEstandarFamilia(PeticionFamilia p) => new()
    {
        ["codigo"] = p.Codigo,
        ["iva_defecto"] = p.CodigoIvaDefecto,
        ["proveedor"] = p.ProveedorHabitualId?.ToString(),
        ["margen"] = p.MargenObjetivo?.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["prefijo"] = p.PrefijoArticulos,
    };

    private static Dictionary<string, string?> CamposEstandarArticulo(DatosProducto d) => new()
    {
        ["referencia"] = d.Referencia,
        ["familia"] = d.FamiliaId?.ToString(),
        ["proveedor"] = d.ProveedorHabitualId?.ToString(),
        ["codigo_barras"] = d.CodigoBarras ?? (d.CodigosBarras is [var primero, ..] ? primero.Codigo : null),
    };

    private static async Task<IResult> ListarFamiliasAsync(IContextoEmpresa contexto, ListarFamilias caso, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.GrupoId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ArbolFamiliasAsync(IContextoEmpresa contexto, ListarArbolFamilias caso, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.GrupoId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CrearFamiliaAsync(PeticionFamilia peticion, IContextoEmpresa contexto, CrearFamilia caso, AlxorCore.Terceros.Aplicacion.IConsultaProveedores proveedores, ValidarCamposEstandar validar, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var estandar = await ValidarEstandarAsync(contexto, validar, "familia", CamposEstandarFamilia(peticion), ct).ConfigureAwait(false);
        if (estandar.EsFallo)
        {
            return ResultadosHttp.AProblema(estandar.Error);
        }

        if (await ProveedorDeFamiliaAsync(proveedores, peticion.ProveedorHabitualId, null, ct).ConfigureAwait(false) is { } error)
        {
            return ResultadosHttp.AProblema(error);
        }

        var r = await caso.EjecutarAsync(contexto.GrupoId.Value, ADatos(peticion), ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado($"/familias/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ActualizarFamiliaAsync(Guid id, [FromBody] JsonElement cuerpo, IConsultaFamilias consulta, IOptions<JsonOptions> json, IContextoEmpresa contexto, ActualizarFamilia caso,
        AlxorCore.Terceros.Aplicacion.IConsultaProveedores proveedores, ValidarCamposEstandar validar, CancellationToken ct)
    {
        var actual = await consulta.ObtenerAsync(id, ct).ConfigureAwait(false);
        var fusion = await ActualizacionParcial.FusionarAsync<FamiliaDto, PeticionFamilia>(
            Task.FromResult(actual), Error.NoEncontrado("familia.no_encontrada", "La familia no existe."), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        if (fusion.EsFallo)
        {
            return ResultadosHttp.AProblema(fusion.Error);
        }

        var peticion = fusion.Valor;
        var estandar = await ValidarEstandarAsync(contexto, validar, "familia", CamposEstandarFamilia(peticion), ct).ConfigureAwait(false);
        if (estandar.EsFallo)
        {
            return ResultadosHttp.AProblema(estandar.Error);
        }

        if (await ProveedorDeFamiliaAsync(proveedores, peticion.ProveedorHabitualId, actual?.ProveedorHabitualId, ct).ConfigureAwait(false) is { } error)
        {
            return ResultadosHttp.AProblema(error);
        }

        return (await caso.EjecutarAsync(id, ADatos(peticion), peticion.Activo, ct).ConfigureAwait(false)).AOk();
    }

    // Resuelve las actividades que el usuario puede ver en Artículos (null = todas / sin restricción).
    private static async Task<IReadOnlyCollection<Guid>?> ActividadesArticulosAsync(ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, CancellationToken ct)
    {
        var usuarioId = usuario.ObtenerUsuarioId();
        return usuarioId is null ? null : await visibilidad.ActividadesPermitidasAsync(usuarioId.Value, AreaVisibilidad.Articulos, ct).ConfigureAwait(false);
    }

    private static async Task<IResult> ListarAsync(IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, ListarProductos caso, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var permitidas = await ActividadesArticulosAsync(usuario, visibilidad, ct).ConfigureAwait(false);
        return Results.Ok(await caso.EjecutarAsync(contexto.GrupoId.Value, permitidas, ct).ConfigureAwait(false));
    }

    public sealed record PeticionNiveles(decimal Minimo, decimal Maximo, int PlazoEntregaDias = 0, decimal StockSeguridad = 0m);

    public sealed record ReposicionDto(Guid ProductoId, string? Referencia, string Nombre, decimal StockActual, decimal StockMinimo, decimal StockMaximo,
        decimal CantidadSugerida, Guid? ProveedorHabitualId, string? ProveedorHabitual, decimal PrecioCompra,
        decimal ConsumoMedioDiario, decimal PuntoPedido, int PlazoEntregaDias, decimal? CoberturaDias,
        Guid? ProveedorRecomendadoId, string? ProveedorRecomendado, decimal PrecioRecomendado, int PlazoRecomendado, string Criterio,
        string Unidad, string UnidadCompra, decimal FactorCompra, decimal CantidadCompra, decimal PrecioUnidadCompra,
        decimal Umbral, decimal PendienteRecibir);

    /// <summary>Todos los proveedores del artículo, cada uno con los campos de <see cref="DatosProveedorArticulo"/>.</summary>
    public sealed record PeticionProveedores(IReadOnlyList<JsonElement>? Proveedores);

    private static async Task<IResult> NivelesStockAsync(Guid id, PeticionNiveles p, IContextoEmpresa contexto, EstablecerNivelesStock caso, CancellationToken ct)
    {
        if (contexto.GrupoId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return (await caso.EjecutarAsync(id, p.Minimo, p.Maximo, p.PlazoEntregaDias, p.StockSeguridad, ct).ConfigureAwait(false)).ASinContenido();
    }

    private static async Task<IResult> GuardarProveedoresAsync(Guid id, PeticionProveedores p, IOptions<JsonOptions> json, IContextoEmpresa contexto,
        AlxorCore.Terceros.Aplicacion.IConsultaProveedores proveedoresConsulta, ProveedoresDeArticulo caso, CancellationToken ct)
    {
        if (contexto.GrupoId is not { } grupoId || contexto.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        var guardados = await caso.ListarAsync(empresaId, id, ct).ConfigureAwait(false);
        if (guardados.EsFallo)
        {
            return ResultadosHttp.AProblema(guardados.Error);
        }

        var lineas = new List<DatosProveedorArticulo>();
        foreach (var linea in p.Proveedores ?? [])
        {
            var leida = LeerProveedor(linea, guardados.Valor, json.Value.SerializerOptions);
            if (leida.EsFallo)
            {
                return ResultadosHttp.AProblema(leida.Error);
            }

            lineas.Add(leida.Valor);
        }

        // Los proveedores deben existir en el maestro del grupo; uno de baja solo se conserva en los artículos que ya lo tenían.
        var maestro = (await proveedoresConsulta.ListarAsync(grupoId, incluirInactivos: true, ct: ct).ConfigureAwait(false)).ToDictionary(x => x.Id);
        foreach (var l in lineas)
        {
            if (!maestro.TryGetValue(l.ProveedorId, out var proveedor))
            {
                return ResultadosHttp.AProblema(Error.Validacion("proveedores.proveedor_desconocido", "Algún proveedor no existe en el maestro."));
            }

            if (!proveedor.Activo && guardados.Valor.All(g => g.ProveedorId != l.ProveedorId))
            {
                return ResultadosHttp.AProblema(Error.Validacion("proveedores.proveedor_de_baja", $"El proveedor «{proveedor.Nombre}» está de baja: reactívalo para comprarle el artículo."));
            }

            if (l.Divisa is { Length: > 0 } divisa && !AlxorCore.Divisas.Dominio.DivisasConocidas.EsConocida(divisa.Trim()))
            {
                return ResultadosHttp.AProblema(Error.Validacion("proveedores.divisa_no_valida", $"La divisa «{divisa}» no está entre las admitidas."));
            }
        }

        return (await caso.GuardarAsync(empresaId, id, lineas, ct).ConfigureAwait(false)).AOk();
    }

    // Lo que no se envía de un proveedor que ya estaba conserva su valor. El precio suelto solo cuenta si se envía y sin lista de precios.
    private static Resultado<DatosProveedorArticulo> LeerProveedor(JsonElement linea, IReadOnlyList<ProveedorArticuloDto> guardados, JsonSerializerOptions json)
    {
        var nuevo = ActualizacionParcial.Fusionar<DatosProveedorArticulo, DatosProveedorArticulo>(new DatosProveedorArticulo(Guid.Empty), linea, json);
        if (nuevo.EsFallo || guardados.FirstOrDefault(g => g.ProveedorId == nuevo.Valor.ProveedorId) is not { } guardado)
        {
            return nuevo;
        }

        var leido = ActualizacionParcial.Fusionar<ProveedorArticuloDto, DatosProveedorArticulo>(guardado, linea, json);
        return leido.EsFallo ? leido : Resultado.Ok(leido.Valor with { Precios = nuevo.Valor.Precios, PrecioCompra = nuevo.Valor.PrecioCompra });
    }

    /// <summary>Ventana (días) sobre la que se mide el consumo medio para la reposición inteligente.</summary>
    private const int VentanaConsumoDias = 90;

    private static async Task<IResult> ReposicionAsync(IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad,
        ListarProductos productosCaso, MaestroUnidades maestroUnidades, CondicionesCompra condicionesCompra, AlxorCore.Terceros.Aplicacion.ProveedoresParaPedir proveedoresParaPedir,
        AlxorCore.Terceros.Aplicacion.IConsultaProveedores proveedoresConsulta, AlxorCore.Facturacion.Aplicacion.IConsultaFacturas consultaFacturas, AlxorCore.Compras.Aplicacion.IRepositorioPedidos pedidosCompra,
        AlxorCore.Nucleo.Tiempo.IReloj reloj, string? criterio, CancellationToken ct)
    {
        if (contexto.GrupoId is null || contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var porPlazo = string.Equals(criterio, "plazo", StringComparison.OrdinalIgnoreCase);
        var criterioProveedor = porPlazo ? CriterioProveedor.Plazo : CriterioProveedor.Precio;
        var etiquetaCriterio = porPlazo ? "plazo" : "precio";

        var permitidas = await ActividadesArticulosAsync(usuario, visibilidad, ct).ConfigureAwait(false);
        var productos = await productosCaso.EjecutarAsync(contexto.GrupoId.Value, permitidas, ct).ConfigureAwait(false);
        var proveedores = await proveedoresParaPedir.ListarAsync(contexto.GrupoId.Value, ct).ConfigureAwait(false);
        var nombreProveedor = (await proveedoresConsulta.ListarAsync(contexto.GrupoId.Value, ct: ct).ConfigureAwait(false)).ToDictionary(x => x.Id, x => x.Nombre);
        var unidades = await maestroUnidades.UnidadesAsync(contexto.GrupoId.Value, ct).ConfigureAwait(false);

        // Consumo medio diario por artículo = unidades vendidas en la ventana / días de la ventana.
        var hoy = DateOnly.FromDateTime(reloj.AhoraUtc.UtcDateTime);
        var lineas = await consultaFacturas.ListarLineasMargenAsync(contexto.EmpresaId.Value, hoy.AddDays(-VentanaConsumoDias), hoy, ct).ConfigureAwait(false);
        var consumoDiario = lineas
            .Where(l => l.ProductoId is not null)
            .GroupBy(l => l.ProductoId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Cantidad) / VentanaConsumoDias);

        var pendienteRecibir = await pedidosCompra.PendienteRecibirPorProductoAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false);

        var faltan = productos
            .Where(p => p.ControlarStock)
            .Select(p =>
            {
                var consumo = Math.Round(consumoDiario.GetValueOrDefault(p.Id, 0m), 3, MidpointRounding.AwayFromZero);
                var enCamino = pendienteRecibir.GetValueOrDefault(p.Id);
                var propuesta = PropuestaReposicion.Calcular(p.Stock, enCamino, consumo, p.PlazoEntregaDias, p.StockSeguridad, p.StockMinimo, p.StockMaximo);
                var coberturaDias = consumo > 0m ? Math.Round(p.Stock / consumo, 1, MidpointRounding.AwayFromZero) : (decimal?)null;
                return (p, consumo, enCamino, propuesta, coberturaDias);
            })
            .Where(x => x.propuesta.HayQuePedir)
            .ToList();
        var ofertas = await condicionesCompra.OfertasAsync(contexto.GrupoId.Value, contexto.EmpresaId.Value,
            faltan.Select(x => new NecesidadArticulo(x.p, x.propuesta.Cantidad)).ToList(), hoy, proveedores.Plazos, ct).ConfigureAwait(false);
        var reposicion = faltan
            .Select(x =>
            {
                var (p, consumo, enCamino, propuesta, coberturaDias) = x;
                var sugerida = propuesta.Cantidad;
                var provNombre = p.ProveedorHabitualId is { } pid && nombreProveedor.TryGetValue(pid, out var n) ? n : null;

                // Proveedor recomendado: el mejor por el criterio pedido con lo que cuesta pedirle lo que falta; sin
                // condiciones de ninguno, el habitual al precio de la ficha.
                var mejor = CondicionesCompra.Mejor(ofertas[p.Id], criterioProveedor);
                var recId = mejor?.ProveedorId ?? p.ProveedorHabitualId;
                var recPrecio = mejor?.PrecioBase ?? p.PrecioCompra;
                var recPlazo = mejor is { PlazoEntregaDias: > 0 } ? mejor.PlazoEntregaDias : p.PlazoEntregaDias;
                var recNombre = recId is { } rid && nombreProveedor.TryGetValue(rid, out var rn) ? rn : null;

                // Lo que falta está en unidades base; al proveedor se le pide en la suya (30 botellas = 3 cajas de 12), con su mínimo y sus múltiplos.
                var unidadCompra = mejor?.Unidad ?? p.UnidadCompra ?? p.Unidad;
                var factorCompra = mejor?.Factor ?? p.FactorCompra;
                var cantidadCompra = mejor?.Cantidad ?? UnidadMedida.AlAlza(unidades, unidadCompra, sugerida / factorCompra);

                return new ReposicionDto(p.Id, p.Referencia, p.Nombre, p.Stock, p.StockMinimo, p.StockMaximo, sugerida,
                    p.ProveedorHabitualId, provNombre, p.PrecioCompra, consumo, propuesta.PuntoPedido, p.PlazoEntregaDias, coberturaDias,
                    recId, recNombre, Redondeo.Precio(recPrecio), recPlazo, etiquetaCriterio,
                    p.Unidad, unidadCompra, factorCompra, cantidadCompra, Redondeo.Precio(recPrecio * factorCompra),
                    propuesta.Umbral, enCamino);
            })
            .OrderBy(r => r.CoberturaDias ?? decimal.MaxValue)
            .ThenByDescending(r => r.Umbral - r.StockActual)
            .ToList();

        return Results.Ok(reposicion);
    }

    private static async Task<IResult> BuscarAsync(IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, BuscarProductos caso,
        LeerFiltrosCaracteristicas filtros, [FromQuery(Name = "caracteristica")] string[]? caracteristica, string? texto, Guid? familiaId, bool? soloEsaFamilia, bool? sinFamilia, bool? incluirInactivos, UsoArticulo? uso, ClaseArticulo? clase, int? pagina, int? tamanoPagina, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var caracteristicas = await filtros.EjecutarAsync(caracteristica, ct).ConfigureAwait(false);
        if (caracteristicas.EsFallo)
        {
            return ResultadosHttp.AProblema(caracteristicas.Error);
        }

        var permitidas = await ActividadesArticulosAsync(usuario, visibilidad, ct).ConfigureAwait(false);
        var filtro = new FiltroProductos(texto, familiaId, incluirInactivos ?? false, permitidas, uso, clase, soloEsaFamilia ?? false, sinFamilia ?? false,
            caracteristicas.Valor);
        return Results.Ok(await caso.EjecutarAsync(contexto.GrupoId.Value, filtro, Paginacion.Normalizar(pagina, tamanoPagina), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> PorCodigoAsync(string? codigo, UsoArticulo? uso, IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad,
        LeerCodigoArticulo caso, CancellationToken ct)
    {
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var permitidas = await ActividadesArticulosAsync(usuario, visibilidad, ct).ConfigureAwait(false);
        return (await caso.EjecutarAsync(contexto.GrupoId.Value, codigo, uso, permitidas, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> ObtenerAsync(Guid id, ObtenerProducto caso, CancellationToken ct) =>
        (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> HistoricoAsync(Guid id, ListarHistoricoPrecios caso, CancellationToken ct) =>
        Results.Ok(await caso.EjecutarAsync(id, ct).ConfigureAwait(false));

    private static async Task<IResult> MovimientosStockAsync(Guid id, IContextoEmpresa contexto, ListarMovimientosStock caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is not { } empresaId)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(empresaId, id, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> RegistrarStockAsync(Guid id, DatosMovimientoStock datos, IContextoEmpresa contexto, RegistrarMovimientoStock caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, id, datos, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> CrearAsync(DatosProducto datos, IContextoEmpresa contexto, CrearProducto caso, ValidarCamposEstandar validar, CancellationToken ct)
    {
        if (contexto.GrupoId is null || contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var estandar = await ValidarEstandarAsync(contexto, validar, "articulo", CamposEstandarArticulo(datos), ct).ConfigureAwait(false);
        if (estandar.EsFallo)
        {
            return ResultadosHttp.AProblema(estandar.Error);
        }

        var resultado = await caso.EjecutarAsync(contexto.GrupoId.Value, contexto.EmpresaId.Value, datos, ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? resultado.ACreado($"/productos/{resultado.Valor.Id}") : ResultadosHttp.AProblema(resultado.Error);
    }

    /// <summary>Guarda las cuentas y el centro de coste de un artículo o de una familia: lo que el cuerpo no trae se queda como está.</summary>
    private static async Task<IResult> GuardarCuentasAsync(IContextoEmpresa contexto, JsonElement cuerpo, IOptions<JsonOptions> json,
        Func<Guid, Task<Resultado<CuentasArticuloDto>>> leer, Func<Guid, DatosCuentasArticulo, Task<Resultado<CuentasArticuloDto>>> guardar)
    {
        if (contexto.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        var datos = await ActualizacionParcial.FusionarAsync<CuentasArticuloDto, DatosCuentasArticulo>(leer(empresaId), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        return datos.EsFallo ? ResultadosHttp.AProblema(datos.Error) : (await guardar(empresaId, datos.Valor).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> ActualizarAsync(Guid id, [FromBody] JsonElement cuerpo, ObtenerProducto obtener, IOptions<JsonOptions> json, IContextoEmpresa contexto, ActualizarProducto caso, ValidarCamposEstandar validar, CancellationToken ct)
    {
        var fusion = await ActualizacionParcial.FusionarAsync<ProductoDto, DatosProducto>(obtener.EjecutarAsync(id, ct), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        if (fusion.EsFallo)
        {
            return ResultadosHttp.AProblema(fusion.Error);
        }

        var datos = fusion.Valor;
        var estandar = await ValidarEstandarAsync(contexto, validar, "articulo", CamposEstandarArticulo(datos), ct).ConfigureAwait(false);
        if (estandar.EsFallo)
        {
            return ResultadosHttp.AProblema(estandar.Error);
        }

        return (await caso.EjecutarAsync(id, datos, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> ComposicionAsync(Guid id, ObtenerComposicion caso, CancellationToken ct) =>
        (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> DefinirComposicionAsync(Guid id, DatosComposicion datos, DefinirComposicion caso, CancellationToken ct) =>
        (await caso.EjecutarAsync(id, datos, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> VariantesAsync(Guid id, ListarVariantes caso, CancellationToken ct) =>
        Results.Ok(await caso.EjecutarAsync(id, ct).ConfigureAwait(false));

    private static async Task<IResult> CrearVarianteAsync(Guid id, DatosVariante datos, CrearVariante caso, CancellationToken ct)
    {
        var r = await caso.EjecutarAsync(id, datos, ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado($"/productos/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ImportarAsync(ImportarCsvPeticion peticion, IContextoEmpresa contexto, ImportarProductos caso, ICatalogoIvaEmpresa catalogoIva, CancellationToken ct)
    {
        var iva = await catalogoIva.ObtenerAsync(ct).ConfigureAwait(false);
        if (contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var filas = new List<FilaImportacionProducto>();
        foreach (var fila in LectorCsv.Parsear(peticion.Contenido ?? string.Empty))
        {
            var tipoTexto = LectorCsv.Normalizar(fila.Campo("tipo") ?? string.Empty);
            // Sin columna «tipo», el artículo es lo que diga su familia y, si no dice nada, un bien (mercancía): un servicio
            // no lleva recargo de equivalencia ni existencias.
            TipoProducto? tipo = tipoTexto is "servicio" or "servicios" ? TipoProducto.Servicio : tipoTexto.Length > 0 ? TipoProducto.Bien : null;
            // Un fichero que solo trae el EAN lo usa también como código del artículo; si no es un EAN válido, solo como código.
            var referencia = fila.Campo("referencia", "codigo", "sku");
            var barras = fila.Campo("codigo de barras", "codigo barras", "codigo_barras", "ean", "ean13", "gtin");
            var datos = new DatosProducto(
                Nombre: fila.Campo("nombre", "producto", "articulo", "descripcion") ?? string.Empty,
                PrecioUnitario: ImportacionCsv.Numero(fila.Campo("precio", "precio unitario", "importe", "pvp")),
                Referencia: referencia ?? barras,
                Tipo: tipo,
                Familia: fila.Campo("familia", "codigo familia", "categoria"),
                CodigoIva: ImportacionCsv.CodigoIva(fila.Campo("iva", "codigo iva", "tipo iva"), iva),
                CodigoIvaCompra: ImportacionCsv.CodigoIva(fila.Campo("iva compra", "iva de compra", "codigo iva compra"), iva),
                Unidad: fila.Campo("unidad"),
                PrecioCompra: ImportacionCsv.Numero(fila.Campo("precio compra", "coste", "compra", "precio de compra")),
                UnidadCompra: fila.Campo("unidad compra", "unidad de compra", "unidad_compra"),
                FactorCompra: Factor(fila.Campo("factor compra", "factor_compra", "unidades por unidad de compra")),
                UnidadVenta: fila.Campo("unidad venta", "unidad de venta", "unidad_venta"),
                FactorVenta: Factor(fila.Campo("factor venta", "factor_venta", "unidades por unidad de venta")),
                CodigoBarras: referencia is not null || CodigosBarras.EsGtin(barras) ? barras : null);
            filas.Add(new FilaImportacionProducto(fila.Numero, datos));
        }

        var resultado = await caso.EjecutarAsync(contexto.GrupoId.Value, filas, peticion.Previsualizar, ct).ConfigureAwait(false);
        return Results.Ok(resultado);

        static decimal Factor(string? texto) => string.IsNullOrWhiteSpace(texto) ? 1m : ImportacionCsv.Numero(texto);
    }
}

/// <summary>Una clave de retención de IRPF del catálogo legal.</summary>
public sealed record ClaveRetencionDto(string Codigo, string Clave, string Subclave, int Modelo, string Nombre);

/// <summary>Código que tomará el siguiente artículo sin código.</summary>
public sealed record SiguienteCodigoDto(string Codigo);

/// <summary>Imagen del artículo en Base64 (con o sin prefijo «data:»).</summary>
public sealed record PeticionImagenArticulo(string? Base64);
