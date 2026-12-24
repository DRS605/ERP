using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>La familia de un artículo que se guarda y lo que toma de ella.</summary>
public static class ResolverFamilia
{
    /// <summary>
    /// La familia indicada en los datos: por su id o, en un artículo nuevo que solo la trae escrita, por su código, su ruta o
    /// su nombre. Una de baja solo vale si el artículo ya la tenía. Null = sin familia del catálogo.
    /// </summary>
    public static async Task<Resultado<FamiliaDto?>> BuscarAsync(IConsultaFamilias familias, DatosProducto datos, Producto? actual, CancellationToken ct)
    {
        if (datos.FamiliaId is not { } id)
        {
            var escrita = actual is null && !string.IsNullOrWhiteSpace(datos.Familia)
                ? ArbolFamilias.Buscar(await familias.ListarAsync(ct).ConfigureAwait(false), datos.Familia)
                : null;
            return Resultado.Ok(escrita is { Activo: true } ? escrita : null);
        }

        var familia = await familias.ObtenerAsync(id, ct).ConfigureAwait(false);
        return familia is null ? Resultado.Fallo<FamiliaDto?>(Error.Validacion("producto.familia_no_valida", "La familia indicada no existe."))
            : !familia.Activo && actual?.FamiliaId != id
                ? Resultado.Fallo<FamiliaDto?>(Error.Validacion("producto.familia_no_valida", $"La familia «{familia.Nombre}» está de baja: reactívala o selecciona otra."))
                : Resultado.Ok<FamiliaDto?>(familia);
    }

    /// <summary>Enlaza el artículo con su familia. Sin una del catálogo, guarda la que venga escrita (importaciones antiguas).</summary>
    public static void Aplicar(Producto producto, FamiliaDto? familia, string? escrita)
    {
        if (familia is not null)
        {
            producto.EstablecerFamiliaId(familia.Id, familia.Nombre);
            return;
        }

        // Al quitarle la familia, su nombre se va con ella: no se queda escrito.
        var eraSuya = producto.FamiliaId is not null && string.Equals(producto.Familia, escrita?.Trim(), StringComparison.OrdinalIgnoreCase);
        producto.EstablecerFamiliaId(null, null);
        producto.EstablecerFamilia(eraSuya ? null : escrita);
    }

    /// <summary>
    /// Completa los datos de un artículo nuevo: lo que no trae sale de su familia (salvo <see cref="DatosProducto.HeredarDeFamilia"/>
    /// = false) y, si ella tampoco lo fija, del valor de siempre. El IVA se resuelve aparte, con el catálogo de la empresa.
    /// </summary>
    public static DatosProducto Completar(DatosProducto datos, ValoresFamilia? familia, TipoProducto tipoDefecto = TipoProducto.Servicio)
    {
        var f = datos.HeredarDeFamilia ? familia ?? new ValoresFamilia() : new ValoresFamilia();
        var clase = datos.Clase ?? (f.Clase is { } c && (datos.Tipo is null || Producto.TipoPorClase(c) == datos.Tipo) ? c : null);
        var tipo = clase is { } k ? Producto.TipoPorClase(k) : datos.Tipo ?? tipoDefecto;
        if (tipo == TipoProducto.Servicio)
        {
            // Un servicio en una familia de género no lleva existencias, ni origen, ni código Intrastat.
            f = f with { ControlarStock = null, Seguimiento = null, VidaUtilDias = null, DiasMinimosVida = null, SalidaLotes = null, CodigoIntrastat = null, PaisOrigen = null };
        }

        var controlarStock = datos.ControlarStock ?? f.ControlarStock ?? false;
        return datos with
        {
            Clase = clase,
            Tipo = tipo,
            Unidad = string.IsNullOrWhiteSpace(datos.Unidad) ? f.Unidad : datos.Unidad,
            ProveedorHabitualId = datos.ProveedorHabitualId ?? f.ProveedorHabitualId,
            ControlarStock = controlarStock,
            Seguimiento = datos.Seguimiento ?? (controlarStock ? f.Seguimiento : null) ?? SeguimientoArticulo.Ninguno,
            SeVende = datos.SeVende ?? f.SeVende ?? true,
            SeCompra = datos.SeCompra ?? f.SeCompra ?? true,
            CodigoIntrastat = string.IsNullOrWhiteSpace(datos.CodigoIntrastat) ? f.CodigoIntrastat : datos.CodigoIntrastat,
            PaisOrigen = string.IsNullOrWhiteSpace(datos.PaisOrigen) ? f.PaisOrigen : datos.PaisOrigen,
            VidaUtilDias = datos.VidaUtilDias ?? f.VidaUtilDias,
            DiasMinimosVida = datos.DiasMinimosVida ?? f.DiasMinimosVida,
            SalidaLotes = datos.SalidaLotes ?? f.SalidaLotes ?? OrdenSalidaLote.Caducidad,
        };
    }

    /// <summary>Al actualizar, lo que no viene se queda como está.</summary>
    public static DatosProducto Completar(DatosProducto datos, Producto actual) => datos with
    {
        Tipo = datos.Tipo ?? actual.Tipo,
        ControlarStock = datos.ControlarStock ?? actual.ControlarStock,
        Seguimiento = datos.Seguimiento ?? actual.Seguimiento,
        SeVende = datos.SeVende ?? actual.SeVende,
        SeCompra = datos.SeCompra ?? actual.SeCompra,
        SalidaLotes = datos.SalidaLotes ?? actual.SalidaLotes,
    };
}

/// <summary>
/// Qué se lleva de una familia a los artículos que ya tiene.
/// </summary>
/// <param name="Valores">Qué valores.</param>
/// <param name="IncluirSubfamilias">También a los de las familias que cuelgan de ella, cada uno con lo que recibe la suya.</param>
/// <param name="Sobrescribir">Cambiar también el IVA de compra, el proveedor, el código Intrastat y el país de los artículos que ya los tienen.</param>
/// <param name="Previsualizar">Solo decir qué cambiaría.</param>
/// <param name="ProductoIds">Solo a estos artículos (null = a todos los de la familia).</param>
public sealed record DatosAplicarFamilia(IReadOnlyList<ValorDeFamilia> Valores, bool IncluirSubfamilias = true, bool Sobrescribir = false, bool Previsualizar = true,
    IReadOnlyList<Guid>? ProductoIds = null);

/// <summary>Un artículo que cambia (o ha cambiado) al aplicarle los valores de su familia.</summary>
public sealed record ArticuloConCambiosDto(Guid Id, string? Codigo, string Nombre, IReadOnlyList<CambioDeFamilia> Cambios);

/// <summary>Un artículo al que no se le cambia algo, y por qué.</summary>
public sealed record ArticuloOmitidoDto(Guid Id, string? Codigo, string Nombre, string Motivo);

/// <summary>Resultado de aplicar una familia: cuántos artículos se han mirado, cuántos cambian y los primeros de cada lista.</summary>
public sealed record AplicacionFamiliaDto(bool Previsualizado, int Mirados, int Cambian, IReadOnlyList<ArticuloConCambiosDto> Articulos,
    int Omiten, IReadOnlyList<ArticuloOmitidoDto> Omitidos);

/// <summary>Artículos que pasan a una familia: los indicados o todos los de otra (con o sin los de sus subfamilias).</summary>
public sealed record DatosPasarArticulos(IReadOnlyList<Guid>? ProductoIds = null, Guid? DeFamiliaId = null, bool IncluirSubfamilias = false);

/// <summary>Cuántos artículos han cambiado de familia.</summary>
public sealed record ArticulosPasadosDto(int Articulos);

/// <summary>
/// Procesos sobre los artículos de una familia: ponerles lo que ella fija (que solo reciben solos al darlos de alta) y
/// pasarlos a otra.
/// </summary>
public sealed class ArticulosDeFamilia
{
    /// <summary>Artículos que se detallan en la respuesta; los totales son de todos.</summary>
    public const int MaximoDetalle = 200;

    private readonly IRepositorioFamilias _familias;
    private readonly IRepositorioProductos _productos;
    private readonly MaestroMercancias _mercancias;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    public ArticulosDeFamilia(IRepositorioFamilias familias, IRepositorioProductos productos, MaestroMercancias mercancias, IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _familias = familias;
        _productos = productos;
        _mercancias = mercancias;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>
    /// Pone en los artículos los valores de su familia. Llevar o no existencias, el lote y pasar de género a servicio (o al
    /// revés) no se cambia en un artículo con existencias en alguna empresa del grupo: se omite y se dice.
    /// </summary>
    public async Task<Resultado<AplicacionFamiliaDto>> AplicarAsync(Guid grupoId, Guid familiaId, DatosAplicarFamilia datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var cuales = (datos.Valores ?? []).Distinct().ToList();
        if (cuales.Count == 0 || cuales.Exists(v => !Enum.IsDefined(v)))
        {
            return Resultado.Fallo<AplicacionFamiliaDto>(Error.Validacion("familia.sin_valores", "Selecciona los valores de la familia a aplicar."));
        }

        var todas = await _familias.ListarTodasAsync(grupoId, ct).ConfigureAwait(false);
        var porId = todas.ToDictionary(f => f.Id);
        if (!porId.TryGetValue(familiaId, out var familia))
        {
            return Resultado.Fallo<AplicacionFamiliaDto>(ReglasFamilia.NoEncontrada);
        }

        var suyas = datos.IncluirSubfamilias ? ArbolFamilias.ConSubfamilias(familiaId, todas) : [familia];
        var valores = suyas.ToDictionary(f => f.Id, f => ValoresFamilia.Heredar(ArbolFamilias.Rama(f, porId).Select(x => x.Valores)));
        IEnumerable<Producto> articulos = await _productos.DeFamiliasAsync(valores.Keys, ct).ConfigureAwait(false);
        if (datos.ProductoIds is { } elegidos)
        {
            articulos = articulos.Where(p => elegidos.Contains(p.Id));
        }

        var mirados = articulos.OrderBy(p => p.Referencia, StringComparer.OrdinalIgnoreCase).ToList();
        var cambios = mirados
            .Select(p => (Articulo: p, Cambios: p.CambiosDeFamilia(valores[p.FamiliaId!.Value], cuales, datos.Sobrescribir)))
            .Where(x => x.Cambios.Count > 0).ToList();
        var conExistencias = await _productos.ConExistenciasAsync(cambios.Where(x => x.Cambios.Any(c => AfectaAExistencias(x.Articulo, c))).Select(x => x.Articulo.Id).ToList(), ct)
            .ConfigureAwait(false);

        var cambiados = new List<ArticuloConCambiosDto>();
        var omitidos = new List<ArticuloOmitidoDto>();
        foreach (var (articulo, propuestos) in cambios)
        {
            var finales = propuestos;
            if (conExistencias.Contains(articulo.Id))
            {
                // La clase, el control de stock y el lote dependen entre sí: si uno no se puede cambiar, se quedan los tres.
                finales = articulo.CambiosDeFamilia(valores[articulo.FamiliaId!.Value],
                    cuales.Where(v => v is not (ValorDeFamilia.Clase or ValorDeFamilia.ControlStock or ValorDeFamilia.Trazabilidad)).ToList(), datos.Sobrescribir);
                omitidos.Add(new ArticuloOmitidoDto(articulo.Id, articulo.Referencia, articulo.Nombre,
                    "Tiene existencias: no se pueden modificar el control de stock, el lote ni la clase."));
            }

            if (finales.Count == 0)
            {
                continue;
            }

            cambiados.Add(new ArticuloConCambiosDto(articulo.Id, articulo.Referencia, articulo.Nombre, finales));
            if (!datos.Previsualizar)
            {
                var (codigo, factor) = (articulo.CodigoIntrastat, articulo.FactorSuplementario);
                articulo.PonerDeFamilia(finales, _reloj);
                await _mercancias.AplicarAsync(articulo, articulo.CodigoIntrastat, codigo, factor, ct).ConfigureAwait(false);
            }
        }

        if (!datos.Previsualizar && cambiados.Count > 0)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return Resultado.Ok(new AplicacionFamiliaDto(datos.Previsualizar, mirados.Count, cambiados.Count, cambiados.Take(MaximoDetalle).ToList(),
            omitidos.Count, omitidos.Take(MaximoDetalle).ToList()));
    }

    /// <summary>Pasa artículos a una familia. Las variantes van con su plantilla si estaban en la misma familia que ella.</summary>
    public async Task<Resultado<ArticulosPasadosDto>> PasarAsync(Guid grupoId, Guid destinoId, DatosPasarArticulos datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var todas = await _familias.ListarTodasAsync(grupoId, ct).ConfigureAwait(false);
        var destino = todas.FirstOrDefault(f => f.Id == destinoId);
        if (destino is null)
        {
            return Resultado.Fallo<ArticulosPasadosDto>(ReglasFamilia.NoEncontrada);
        }

        if (!destino.Activo)
        {
            return Resultado.Fallo<ArticulosPasadosDto>(Error.Validacion("familia.de_baja", $"La familia «{destino.Nombre}» está de baja: reactívala o selecciona otra."));
        }

        List<Producto> articulos;
        if (datos.DeFamiliaId is { } origen)
        {
            if (todas.All(f => f.Id != origen))
            {
                return Resultado.Fallo<ArticulosPasadosDto>(ReglasFamilia.NoEncontrada);
            }

            articulos = [.. await _productos.DeFamiliasAsync(datos.IncluirSubfamilias ? ArbolFamilias.ConSubfamilias(origen, todas).Select(f => f.Id).ToList() : [origen], ct).ConfigureAwait(false)];
            if (datos.ProductoIds is { } elegidos)
            {
                articulos.RemoveAll(p => !elegidos.Contains(p.Id));
            }
        }
        else if (datos.ProductoIds is { Count: > 0 } ids)
        {
            articulos = [.. await _productos.PorVariosIdsAsync(ids, ct).ConfigureAwait(false)];
        }
        else
        {
            return Resultado.Fallo<ArticulosPasadosDto>(Error.Validacion("familia.sin_articulos", "Selecciona los artículos a cambiar de familia."));
        }

        var cambian = articulos.Where(p => p.FamiliaId != destinoId).ToDictionary(p => p.Id);
        foreach (var plantilla in cambian.Values.Where(p => p.EsPlantilla).ToList())
        {
            foreach (var variante in await _productos.VariantesDeAsync(plantilla.Id, ct).ConfigureAwait(false))
            {
                if (variante.FamiliaId == plantilla.FamiliaId)
                {
                    cambian.TryAdd(variante.Id, variante);
                }
            }
        }

        foreach (var articulo in cambian.Values)
        {
            articulo.CambiarFamilia(destino.Id, destino.Nombre, _reloj);
        }

        if (cambian.Count > 0)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return Resultado.Ok(new ArticulosPasadosDto(cambian.Count));
    }

    private static bool AfectaAExistencias(Producto articulo, CambioDeFamilia cambio) =>
        cambio.Valor is ValorDeFamilia.ControlStock or ValorDeFamilia.Trazabilidad
        || (cambio.Valor == ValorDeFamilia.Clase && (articulo.Clase == ClaseArticulo.Servicio || cambio.Despues == nameof(ClaseArticulo.Servicio)));
}
