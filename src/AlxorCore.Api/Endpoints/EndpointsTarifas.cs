using AlxorCore.Nucleo.Comun;
using System.Security.Claims;
using AlxorCore.Api.Comun;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Api.Endpoints;

/// <summary>Las tarifas de venta: sus datos, sus precios por artículo, familia o todos, quién las tiene y su histórico.</summary>
public static class EndpointsTarifas
{
    /// <summary>
    /// El precio de venta de un artículo y, si se vende a un cliente, cómo lo llama. <c>Precio</c> es el neto de una unidad base, sin IVA y en euros.
    /// </summary>
    public sealed record PrecioResueltoDto(Guid ProductoId, decimal Precio, string Origen, Guid? TarifaId, string? TarifaNombre, decimal PrecioSinDescuento, decimal DescuentoPorcentaje, decimal PrecioConIva,
        AmbitoPrecio? Ambito, decimal CantidadDesde, DateOnly? Hasta, bool PermiteCambiar, string? FaltaCambio, string? Sobre, ReferenciaVendida? DelCliente = null, decimal? KgPlastico = null)
    {
        public static PrecioResueltoDto Desde(PrecioVentaResuelto p, ReferenciaVendida? delCliente = null, decimal? kgPlastico = null)
        {
            ArgumentNullException.ThrowIfNull(p);
            return new PrecioResueltoDto(p.ProductoId, p.Neto, p.Origen.ToString(), p.TarifaId, p.TarifaNombre, p.Precio, p.Descuento, p.NetoConIva, p.Ambito, p.CantidadDesde, p.Hasta, p.PermiteCambiar,
                p.FaltaCambio, p.Sobre, delCliente, kgPlastico);
        }
    }

    /// <summary>Un artículo y la cantidad que se vende, en su unidad base.</summary>
    public sealed record ArticuloVendido(Guid ProductoId, decimal Cantidad = 1m);

    /// <summary>Los artículos de un documento de venta, para saber sus precios.</summary>
    /// <param name="FacturarAId">A quién se factura: cuenta en el impuesto del plástico. Null = a quien diga la ficha del cliente; vacío, a él mismo.</param>
    /// <param name="Divisa">En qué moneda está el documento: en ella vuelven los precios. Null = en euros.</param>
    /// <param name="Cambio">Las unidades de esa moneda que se dan por un euro. Null = el cambio de ese día.</param>
    public sealed record PreciosDeDocumento(IReadOnlyList<ArticuloVendido>? Lineas, Guid? ClienteId = null, DateOnly? Fecha = null, Guid? FacturarAId = null,
        string? Divisa = null, decimal? Cambio = null);

    /// <summary>El fichero con los precios de una tarifa y cómo leerlo.</summary>
    /// <param name="Mapa">En qué columna está cada dato (empezando en 0). Null = las que se reconozcan por su nombre.</param>
    /// <param name="Desde">Primer día de los precios. Null = hoy.</param>
    /// <param name="AnadirNuevos">Poner precio también a los artículos que no lo tienen en la tarifa.</param>
    public sealed record PeticionPreciosTarifa(string? Nombre, string? ContenidoBase64, IReadOnlyDictionary<CampoTarifa, int>? Mapa = null, DateOnly? Desde = null, DateOnly? Hasta = null,
        bool AnadirNuevos = true, bool Previsualizar = true);

    /// <summary>Los precios especiales de quién se calculan en bloque, y cómo.</summary>
    public sealed record PeticionCalculoEspecial(CalcularPreciosComando Calculo, Guid? ClienteId = null, Guid? TipoClienteId = null, bool SoloEmpresa = false);

    /// <summary>Los precios especiales de quién vienen en un fichero, y cómo leerlo.</summary>
    public sealed record PeticionFicheroEspecial(PeticionPreciosTarifa Fichero, Guid? ClienteId = null, Guid? TipoClienteId = null, bool SoloEmpresa = false);

    /// <summary>A cuántos clientes se les ha cambiado la tarifa.</summary>
    public sealed record ClientesCambiadosDto(int Clientes);

    public static IEndpointRouteBuilder MapearTarifas(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var tarifas = rutas.MapGroup("/tarifas").WithTags("Tarifas");

        tarifas.MapGet("", async (bool? soloActivas, IContextoEmpresa contexto, MaestroTarifas caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? Results.Ok(await caso.ListarAsync(empresaId, soloActivas ?? false, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Las tarifas de venta que usa la empresa: las del grupo y las suyas.")
            .Produces<IReadOnlyList<TarifaDto>>()
            .RequierePermiso(Permisos.ProductoLeer);

        tarifas.MapGet("/clientes", async (IContextoEmpresa contexto, TarifasDeClientes caso, CancellationToken ct) =>
                contexto.GrupoId is { } grupoId ? Results.Ok(await caso.ContarAsync(grupoId, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Cuántos clientes tienen cada tarifa, en su ficha o solo en la empresa activa.")
            .Produces<IReadOnlyDictionary<Guid, int>>()
            .RequierePermiso(Permisos.ClienteLeer);

        tarifas.MapPost("", async (DatosTarifa datos, IContextoEmpresa contexto, MaestroTarifas caso, CancellationToken ct) =>
                contexto.GrupoId is { } grupoId && contexto.EmpresaId is { } empresaId ? (await caso.CrearAsync(grupoId, empresaId, datos, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Crea una tarifa de venta.")
            .Produces<TarifaDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        tarifas.MapGet("/{id:guid}", async (Guid id, MaestroTarifas caso, CancellationToken ct) => (await caso.ObtenerAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Los datos de una tarifa.")
            .Produces<TarifaDto>()
            .RequierePermiso(Permisos.ProductoLeer);

        tarifas.MapPut("/{id:guid}", async (Guid id, DatosTarifa datos, IContextoEmpresa contexto, MaestroTarifas caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await caso.ActualizarAsync(id, empresaId, datos, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Cambia los datos de una tarifa. Con activa=false deja de aplicarse y conserva sus precios.")
            .Produces<TarifaDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        tarifas.MapDelete("/{id:guid}", async (Guid id, MaestroTarifas caso, CancellationToken ct) => (await caso.EliminarAsync(id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina una tarifa con sus precios y su histórico, si no la tiene ningún cliente.")
            .RequierePermiso(Permisos.ProductoGestionar);

        tarifas.MapPost("/{id:guid}/copia", async (Guid id, CopiarTarifaComando comando, ClaimsPrincipal usuario, IContextoEmpresa contexto, MaestroTarifas caso, CancellationToken ct) =>
                (await caso.CopiarAsync(id, comando, Autor(usuario, contexto), ct).ConfigureAwait(false)).AOk())
            .WithSummary("Crea otra tarifa con los mismos datos y los precios que aún valen.")
            .Produces<TarifaDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        tarifas.MapGet("/{id:guid}/precios", async (Guid id, IContextoEmpresa contexto, PreciosDeTarifa caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await caso.LineasAsync(empresaId, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Los precios de una tarifa —de artículos, de familias y de todos—, con sus fechas y sus tramos, lo que cuesta hoy cada artículo y su margen.")
            .Produces<IReadOnlyList<PreciosEnTarifaDto>>()
            .RequierePermiso(Permisos.ProductoLeer);

        tarifas.MapPut("/{id:guid}/precios", async (Guid id, DatosLineaTarifa datos, ClaimsPrincipal usuario, IContextoEmpresa contexto, PreciosDeTarifa caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await caso.FijarAsync(empresaId, id, datos, Autor(usuario, contexto), ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Pone los precios de un artículo (productoId), de una familia (familiaId) o de todos: fijos, o un descuento, un recargo o un importe sobre el precio de la ficha.")
            .Produces<PreciosEnTarifaDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        tarifas.MapDelete("/precios/{lineaId:guid}", async (Guid lineaId, ClaimsPrincipal usuario, IContextoEmpresa contexto, PreciosDeTarifa caso, CancellationToken ct) =>
                (await caso.QuitarAsync(lineaId, Autor(usuario, contexto), ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Quita de una tarifa los precios de un artículo, de una familia o de todos.")
            .RequierePermiso(Permisos.ProductoGestionar);

        tarifas.MapPost("/{id:guid}/calcular", async (Guid id, CalcularPreciosComando comando, ClaimsPrincipal usuario, IContextoEmpresa contexto, CalculoDeTarifa caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await caso.EjecutarAsync(empresaId, id, comando, Autor(usuario, contexto), ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Calcula los precios de muchos artículos: a partir del que tienen, de la ficha, de otra tarifa o del coste, con un porcentaje, un importe, un descuento o el margen que se quiere. Con previsualizar=true (lo normal) solo dice cómo quedan.")
            .Produces<PreciosCalculadosDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        tarifas.MapPost("/{id:guid}/importar", (Guid id, PeticionPreciosTarifa fichero, ClaimsPrincipal usuario, IContextoEmpresa contexto, ImportacionDeTarifa caso, Nucleo.Tiempo.IReloj reloj,
                CancellationToken ct) => contexto.EmpresaId is null ? Task.FromResult(SinEmpresa())
                    : ImportarAsync(fichero, reloj, (filas, opciones) => caso.EjecutarAsync(id, filas, opciones, Autor(usuario, contexto), ct)))
            .WithSummary("Pone los precios de un fichero de Excel o CSV (en Base64). Reconoce sus columnas y busca cada artículo por su código de barras o su código. Con previsualizar=true (lo normal) solo dice qué cambia.")
            .Produces<EndpointsPreciosCompra.LecturaTarifaDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        tarifas.MapGet("/{id:guid}/historico", async (Guid id, [AsParameters] FiltroHistoricoTarifaConsulta filtro, PreciosDeTarifa caso, CancellationToken ct) =>
                (await caso.HistoricoAsync(id, new FiltroHistoricoTarifa(filtro.ProductoId, filtro.FamiliaId, filtro.Desde, filtro.Hasta, filtro.Limite ?? 200), ct).ConfigureAwait(false)).AOk())
            .WithSummary("Los cambios de precio de una tarifa: qué precio había, cuál se puso, quién, cuándo y con qué proceso.")
            .Produces<HistoricoTarifaDto>()
            .RequierePermiso(Permisos.ProductoLeer);

        tarifas.MapGet("/{id:guid}/clientes", async (Guid id, IContextoEmpresa contexto, MaestroTarifas tarifas, TarifasDeClientes caso, CancellationToken ct) =>
                contexto.GrupoId is not { } grupoId ? SinEmpresa()
                    : (await tarifas.ObtenerAsync(id, ct).ConfigureAwait(false)) is { EsFallo: true } no ? ResultadosHttp.AProblema(no.Error)
                    : Results.Ok(await caso.ListarAsync(grupoId, id, ct).ConfigureAwait(false)))
            .WithSummary("Los clientes que tienen una tarifa, en su ficha o solo en la empresa activa.")
            .Produces<IReadOnlyList<ClienteConTarifaDto>>()
            .RequierePermiso(Permisos.ClienteLeer);

        tarifas.MapPost("/{id:guid}/clientes", async (Guid id, AsignarTarifaComando comando, IContextoEmpresa contexto, TarifasDeClientes caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? Cambiados(await caso.AsignarAsync(empresaId, id, comando, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Pone la tarifa a varios clientes, en su ficha o solo en la empresa activa (soloEmpresa).")
            .Produces<ClientesCambiadosDto>()
            .RequierePermiso(Permisos.ClienteGestionar);

        tarifas.MapPost("/{id:guid}/clientes/quitar", async (Guid id, AsignarTarifaComando comando, IContextoEmpresa contexto, TarifasDeClientes caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? Cambiados(await caso.QuitarAsync(empresaId, id, comando, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Quita la tarifa a varios clientes: pasan a la de por defecto.")
            .Produces<ClientesCambiadosDto>()
            .RequierePermiso(Permisos.ClienteGestionar);

        tarifas.MapGet("/resolver-precio", ResolverAsync)
            .WithSummary("El precio de venta de un artículo un día al vender una cantidad: el que le toca a un cliente (clienteId) o el de una tarifa (tarifaId).")
            .Produces<PrecioResueltoDto>()
            .RequierePermiso(Permisos.ProductoLeer);

        rutas.MapPost("/precios-venta", PreciosDeDocumentoAsync)
            .WithTags("Tarifas")
            .WithSummary("Los precios de venta de varios artículos para un cliente un día, cada uno con su cantidad. Sin cliente, los de la tarifa por defecto.")
            .Produces<IReadOnlyList<PrecioResueltoDto>>()
            .RequierePermiso(Permisos.ProductoLeer);

        rutas.MapGet("/productos/{id:guid}/tarifas", async (Guid id, IContextoEmpresa contexto, PreciosDeTarifa caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await caso.DeArticuloAsync(empresaId, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithTags("Tarifas")
            .WithSummary("Los precios de un artículo en cada tarifa activa: los suyos y, si no tiene, los que le tocan por su familia.")
            .Produces<IReadOnlyList<ArticuloEnTarifaDto>>()
            .RequierePermiso(Permisos.ProductoLeer);

        rutas.MapGet("/precios-especiales", async (Guid? clienteId, Guid? tipoClienteId, IContextoEmpresa contexto, PreciosEspeciales caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await caso.ObtenerAsync(empresaId, new DuenoPrecios(clienteId, tipoClienteId), ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithTags("Precios especiales")
            .WithSummary("Los precios especiales de un cliente o de un tipo de cliente: los de todo el grupo y los de la empresa activa, que van por delante.")
            .Produces<PreciosEspecialesDto>()
            .RequierePermiso(Permisos.ProductoLeer);

        rutas.MapPut("/precios-especiales", async (DatosPreciosEspeciales datos, IContextoEmpresa contexto, PreciosEspeciales caso, CancellationToken ct) =>
                contexto is { GrupoId: { } grupoId, EmpresaId: { } empresaId } ? (await caso.GuardarAsync(grupoId, empresaId, datos, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithTags("Precios especiales")
            .WithSummary("Guarda las fechas, las notas, la divisa y las reglas de los precios especiales de un cliente o de un tipo de cliente.")
            .Produces<PreciosEspecialesDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        rutas.MapPut("/precios-especiales/precios", async (DatosPrecioEspecial datos, ClaimsPrincipal usuario, IContextoEmpresa contexto, PreciosEspeciales caso, CancellationToken ct) =>
                contexto is { GrupoId: { } grupoId, EmpresaId: { } empresaId } ? (await caso.FijarAsync(grupoId, empresaId, datos, Autor(usuario, contexto), ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithTags("Precios especiales")
            .WithSummary("Pone los precios especiales de un artículo, de una familia o de todos: fijos, o un descuento, un recargo o un importe sobre su tarifa. Se quitan como los de una tarifa.")
            .Produces<PreciosEnTarifaDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        rutas.MapPost("/precios-especiales/copia", async (CopiarPreciosEspeciales comando, ClaimsPrincipal usuario, IContextoEmpresa contexto, PreciosEspeciales caso, CancellationToken ct) =>
                contexto is { GrupoId: { } grupoId, EmpresaId: { } empresaId } ? (await caso.CopiarAsync(grupoId, empresaId, comando, Autor(usuario, contexto), ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithTags("Precios especiales")
            .WithSummary("Copia a un cliente o a un tipo de cliente los precios especiales de otro que aún valen. Los que ya tenga se quedan como están.")
            .Produces<CopiaPreciosEspecialesDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        rutas.MapPost("/precios-especiales/calcular", async (PeticionCalculoEspecial p, ClaimsPrincipal usuario, IContextoEmpresa contexto, PreciosEspeciales caso, CancellationToken ct) =>
                contexto is { GrupoId: { } grupoId, EmpresaId: { } empresaId }
                    ? (await caso.CalcularAsync(grupoId, empresaId, new DuenoPrecios(p.ClienteId, p.TipoClienteId), p.SoloEmpresa, p.Calculo, Autor(usuario, contexto), ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithTags("Precios especiales")
            .WithSummary("Calcula en bloque los precios especiales de un cliente o de un tipo de cliente, como los de una tarifa. Con previsualizar=true (lo normal) solo dice cómo quedan.")
            .Produces<PreciosCalculadosDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        rutas.MapPost("/precios-especiales/importar", (PeticionFicheroEspecial p, ClaimsPrincipal usuario, IContextoEmpresa contexto, PreciosEspeciales caso, Nucleo.Tiempo.IReloj reloj, CancellationToken ct) =>
                contexto is { GrupoId: { } grupoId, EmpresaId: { } empresaId }
                    ? ImportarAsync(p.Fichero, reloj, (filas, opciones) => caso.ImportarAsync(grupoId, empresaId, new DuenoPrecios(p.ClienteId, p.TipoClienteId), p.SoloEmpresa, filas, opciones,
                        Autor(usuario, contexto), ct)) : Task.FromResult(SinEmpresa()))
            .WithTags("Precios especiales")
            .WithSummary("Pone los precios especiales que vienen en un fichero de Excel o CSV (en Base64), como los de una tarifa. Con previsualizar=true (lo normal) solo dice qué cambia.")
            .Produces<EndpointsPreciosCompra.LecturaTarifaDto>()
            .RequierePermiso(Permisos.ProductoGestionar);

        rutas.MapGet("/productos/{id:guid}/precios-especiales", async (Guid id, IContextoEmpresa contexto, PreciosEspeciales caso, CancellationToken ct) =>
                contexto is { EmpresaId: { } empresaId, GrupoId: { } grupoId } ? (await caso.DeArticuloAsync(grupoId, empresaId, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithTags("Precios especiales")
            .WithSummary("Qué clientes y qué tipos de cliente tienen un precio especial para un artículo.")
            .Produces<IReadOnlyList<PrecioEspecialDeArticuloDto>>()
            .RequierePermiso(Permisos.ProductoLeer);

        return rutas;
    }

    /// <summary>Filtros del histórico tal como llegan en la consulta.</summary>
    internal sealed record FiltroHistoricoTarifaConsulta(Guid? ProductoId, Guid? FamiliaId, DateOnly? Desde, DateOnly? Hasta, int? Limite);

    private static IResult Cambiados(Resultado<int> r) => r.EsCorrecto ? Results.Ok(new ClientesCambiadosDto(r.Valor)) : ResultadosHttp.AProblema(r.Error);

    private static async Task<IResult> PreciosDeDocumentoAsync(PreciosDeDocumento peticion, IContextoEmpresa contexto, IConsultaProductos productos, PreciosDeVenta precios, ReferenciasParaVender referencias,
        Facturacion.Aplicacion.PlasticoEnVentas plastico, Facturacion.Aplicacion.MonedasDeVenta monedas, Nucleo.Tiempo.IReloj reloj, CancellationToken ct)
    {
        if (contexto.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        var articulos = new Dictionary<Guid, ProductoDto>();
        foreach (var id in (peticion.Lineas ?? []).Select(l => l.ProductoId).Distinct())
        {
            if (await productos.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } articulo)
            {
                return ResultadosHttp.AProblema(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
            }

            articulos[id] = articulo;
        }

        var moneda = await monedas.ParaCalcularAsync(empresaId, peticion.Divisa, peticion.Cambio, peticion.Fecha ?? reloj.Hoy, ct).ConfigureAwait(false);
        if (moneda.EsFallo)
        {
            return ResultadosHttp.AProblema(moneda.Error);
        }

        var suMoneda = moneda.Valor;
        var libro = await precios.DeClienteAsync(empresaId, peticion.ClienteId, peticion.Fecha, articulos.Values, suMoneda.EsEuro ? null : (suMoneda.Divisa, suMoneda.Tasa), ct).ConfigureAwait(false);
        var suyas = await referencias.DelDiaAsync(empresaId, peticion.ClienteId, peticion.Fecha, articulos.Keys, ct).ConfigureAwait(false);
        var kgPlastico = await plastico.KgAparteAsync(empresaId, peticion.ClienteId, peticion.FacturarAId, peticion.Fecha ?? reloj.Hoy, articulos.Keys, ct).ConfigureAwait(false);
        return Results.Ok((peticion.Lineas ?? []).Select(l => PrecioResueltoDto.Desde(libro.Precio(articulos[l.ProductoId], l.Cantidad).En(suMoneda.Tasa), suyas.GetValueOrDefault(l.ProductoId),
            kgPlastico.TryGetValue(l.ProductoId, out var kg) ? kg : null)).ToList());
    }

    private static async Task<IResult> ResolverAsync(Guid productoId, Guid? tarifaId, Guid? clienteId, DateOnly? fecha, decimal? cantidad, IContextoEmpresa contexto, IConsultaProductos productos, PreciosDeVenta precios,
        ReferenciasParaVender referencias, CancellationToken ct)
    {
        if (contexto.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        if (await productos.ObtenerAsync(productoId, ct).ConfigureAwait(false) is not { } articulo)
        {
            return ResultadosHttp.AProblema(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
        }

        var libro = clienteId is not null
            ? await precios.DeClienteAsync(empresaId, clienteId, fecha, [articulo], ct).ConfigureAwait(false)
            : await precios.AbrirAsync(empresaId, tarifaId, fecha, [articulo], ct).ConfigureAwait(false);
        var suya = (await referencias.DelDiaAsync(empresaId, clienteId, fecha, [productoId], ct).ConfigureAwait(false)).GetValueOrDefault(productoId);
        return Results.Ok(PrecioResueltoDto.Desde(libro.Precio(articulo, cantidad ?? 1m), suya));
    }

    // Lee el fichero y, si están las columnas que hacen falta, pone sus precios (o solo dice qué cambia).
    private static async Task<IResult> ImportarAsync(PeticionPreciosTarifa p, Nucleo.Tiempo.IReloj reloj, Func<IReadOnlyList<FilaTarifa>, OpcionesImportarTarifa, Task<Resultado<TarifaImportadaDto>>> poner)
    {
        var abierto = EndpointsPreciosCompra.Abrir(p.ContenidoBase64, ClaseFicheroArticulos.TarifaVenta);
        if (abierto.EsFallo)
        {
            return ResultadosHttp.AProblema(abierto.Error);
        }

        var lector = abierto.Valor;
        var mapa = p.Mapa ?? lector.Reconocidas;
        var falta = !mapa.ContainsKey(CampoTarifa.Precio) ? "Indica la columna del precio."
            : !mapa.ContainsKey(CampoTarifa.Codigo) && !mapa.ContainsKey(CampoTarifa.CodigoBarras) ? "Indica la columna del código del artículo o de su código de barras." : null;
        if (falta is not null)
        {
            return p.Previsualizar ? Results.Ok(new EndpointsPreciosCompra.LecturaTarifaDto(lector.Columnas, mapa, falta, null))
                : ResultadosHttp.AProblema(Error.Validacion("tarifa.falta_columna", falta));
        }

        var opciones = new OpcionesImportarTarifa(p.Desde ?? reloj.Hoy, p.Hasta, p.Nombre, p.AnadirNuevos, p.Previsualizar);
        var tarifa = await poner(lector.Leer(mapa), opciones).ConfigureAwait(false);
        return tarifa.EsCorrecto ? Results.Ok(new EndpointsPreciosCompra.LecturaTarifaDto(lector.Columnas, mapa, null, tarifa.Valor)) : ResultadosHttp.AProblema(tarifa.Error);
    }

    private static AutorCambio Autor(ClaimsPrincipal usuario, IContextoEmpresa contexto) => new(contexto.UsuarioId, usuario.NombreVisible());

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
