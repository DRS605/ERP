using System.Globalization;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>
/// Código de artículo: obligatorio y único en el grupo sin distinguir mayúsculas. Sin código, el siguiente libre:
/// el mayor número con el mismo prefijo más uno, con tantas cifras como el más largo («ART-0009» → «ART-0010»).
/// </summary>
public static class CodigosArticulo
{
    /// <summary>
    /// Devuelve el código que tomará el artículo: el indicado (si es válido y nadie más lo tiene) o el siguiente libre.
    /// <paramref name="reservados"/> son los que ya se van a usar en la misma operación (una importación).
    /// </summary>
    public static async Task<Resultado<string>> ResolverAsync(ICodigosDeArticulos productos, Guid grupoId, string? codigo, Guid? excluir,
        ISet<string>? reservados = null, string? prefijo = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productos);
        if (string.IsNullOrWhiteSpace(codigo))
        {
            var siguiente = await productos.SiguienteCodigoAsync(grupoId, prefijo ?? "", ct).ConfigureAwait(false);
            while (reservados is not null && reservados.Contains(siguiente))
            {
                siguiente = Incrementar(siguiente, prefijo ?? "");
            }

            reservados?.Add(siguiente);
            return Resultado.Ok(siguiente);
        }

        var limpio = codigo.Trim();
        if (Producto.ValidarCodigo(limpio) is { } error)
        {
            return Resultado.Fallo<string>(error);
        }

        if (reservados is not null && reservados.Contains(limpio))
        {
            return Resultado.Fallo<string>(Duplicado(limpio, null));
        }

        var otro = await productos.NombreConCodigoAsync(grupoId, limpio, excluir, ct).ConfigureAwait(false);
        if (otro is not null)
        {
            return Resultado.Fallo<string>(Duplicado(limpio, otro));
        }

        reservados?.Add(limpio);
        return Resultado.Ok(limpio);
    }

    /// <summary>
    /// Siguiente código de una lista de códigos existentes con el prefijo dado: el mayor sufijo numérico más uno,
    /// rellenado con ceros hasta la anchura del sufijo más largo. Sin ninguno, «1» (o el prefijo seguido de «0001»).
    /// </summary>
    public static string Siguiente(IEnumerable<string> existentes, string prefijo)
    {
        ArgumentNullException.ThrowIfNull(existentes);
        ArgumentNullException.ThrowIfNull(prefijo);
        long mayor = 0;
        var anchura = 0;
        foreach (var codigo in existentes)
        {
            if (codigo is null || codigo.Length <= prefijo.Length || !codigo.StartsWith(prefijo, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var sufijo = codigo[prefijo.Length..];
            if (sufijo.Length > 18 || !sufijo.All(char.IsAsciiDigit))
            {
                continue;
            }

            var n = long.Parse(sufijo, CultureInfo.InvariantCulture);
            mayor = Math.Max(mayor, n);
            anchura = Math.Max(anchura, sufijo.Length);
        }

        if (anchura == 0)
        {
            return prefijo.Length == 0 ? "1" : prefijo + "0001";
        }

        return prefijo + (mayor + 1).ToString(CultureInfo.InvariantCulture).PadLeft(anchura, '0');
    }

    /// <summary>El código siguiente a uno dado con el mismo prefijo («ART-0010» → «ART-0011»).</summary>
    public static string Incrementar(string codigo, string prefijo) => Siguiente([codigo], prefijo);

    private static Error Duplicado(string codigo, string? nombre) =>
        Error.Conflicto("producto.codigo_duplicado", nombre is null
            ? $"El código «{codigo}» está repetido."
            : $"El código «{codigo}» ya lo tiene el artículo «{nombre}».");
}

/// <summary>Aplica a un artículo su identificación (clase, descripciones, alias, observaciones y usos) desde los datos de la ficha.</summary>
internal static class IdentificacionArticulo
{
    public static Resultado Aplicar(Producto producto, DatosProducto datos, IReloj reloj, bool nuevo)
    {
        var clase = datos.Clase ?? (nuevo ? Producto.ClasePorTipo(datos.Tipo ?? producto.Tipo) : producto.Clase);
        var r = producto.EstablecerClase(clase, reloj);
        if (r.EsFallo)
        {
            return r;
        }

        r = producto.EstablecerNombreEnIdiomas(datos.NombreEnIdiomas);
        return r.EsFallo ? r : producto.EstablecerIdentificacion(datos.DescripcionCorta, datos.Descripcion, datos.Alias, datos.Observaciones,
            datos.SeVende ?? producto.SeVende, datos.SeCompra ?? producto.SeCompra, reloj);
    }
}

/// <summary>
/// Reglas para poner un artículo en un documento nuevo: dado de baja no se ofrece, y solo se vende lo que se vende y
/// se compra lo que se compra. Los documentos que vienen de otro (facturar un albarán) no se comprueban: lo ya
/// pedido se termina.
/// </summary>
public static class ArticuloEnDocumento
{
    public static Error? ParaVender(ProductoDto producto)
    {
        ArgumentNullException.ThrowIfNull(producto);
        if (!producto.Activo)
        {
            return Error.Conflicto("producto.de_baja", $"«{Nombre(producto)}» está dado de baja: reactívalo en su ficha para venderlo.");
        }

        return producto.SeVende ? null
            : Error.Validacion("producto.no_se_vende", $"«{Nombre(producto)}» no se vende: márcalo «Se vende» en su ficha.");
    }

    public static Error? ParaComprar(ProductoDto producto)
    {
        ArgumentNullException.ThrowIfNull(producto);
        if (!producto.Activo)
        {
            return Error.Conflicto("producto.de_baja", $"«{Nombre(producto)}» está dado de baja: reactívalo en su ficha para comprarlo.");
        }

        return producto.SeCompra ? null
            : Error.Validacion("producto.no_se_compra", $"«{Nombre(producto)}» no se compra: márcalo «Se compra» en su ficha.");
    }

    /// <summary>Comprueba los artículos de las líneas de un documento de venta nuevo.</summary>
    public static Task<Error?> ComprobarVentaAsync(IConsultaProductos productos, IEnumerable<Guid?> ids, CancellationToken ct = default) =>
        ComprobarAsync(productos, ids, ParaVender, ct);

    /// <summary>Comprueba los artículos de las líneas de un documento de compra nuevo.</summary>
    public static Task<Error?> ComprobarCompraAsync(IConsultaProductos productos, IEnumerable<Guid?> ids, CancellationToken ct = default) =>
        ComprobarAsync(productos, ids, ParaComprar, ct);

    private static async Task<Error?> ComprobarAsync(IConsultaProductos productos, IEnumerable<Guid?> ids, Func<ProductoDto, Error?> regla, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(productos);
        ArgumentNullException.ThrowIfNull(ids);
        var suyos = ids.OfType<Guid>().Distinct().ToList();
        var articulos = await productos.ObtenerVariosAsync(suyos, ct).ConfigureAwait(false);
        foreach (var id in suyos)
        {
            if (articulos.TryGetValue(id, out var producto) && regla(producto) is { } error)
            {
                return error;
            }
        }

        return null;
    }

    private static string Nombre(ProductoDto p) => string.IsNullOrWhiteSpace(p.Referencia) ? p.Nombre : $"{p.Referencia} {p.Nombre}";
}

/// <summary>
/// Dar de baja, reactivar o eliminar artículos. Solo se elimina un artículo que no se ha usado en ninguna empresa del
/// grupo (documentos, existencias, tarifas, composición de otros, variantes); uno usado se da de baja: deja de
/// ofrecerse en los documentos nuevos y conserva su histórico.
/// </summary>
public sealed class BajasArticulos
{
    private readonly IRepositorioProductos _productos;
    private readonly IRepositorioHistoricoPrecios _historico;
    private readonly IComprobadorUso _uso;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    public BajasArticulos(IRepositorioProductos productos, IRepositorioHistoricoPrecios historico, IComprobadorUso uso, IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _productos = productos;
        _historico = historico;
        _uso = uso;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<BajaDto>> CambiarEstadoAsync(Guid id, bool activo, CancellationToken ct = default)
    {
        var producto = await _productos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (producto is null)
        {
            return Resultado.Fallo<BajaDto>(NoEncontrado());
        }

        if (activo)
        {
            producto.Reactivar(_reloj);
        }
        else
        {
            producto.Desactivar(_reloj);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new BajaDto(id, false, producto.Activo));
    }

    public async Task<Resultado<BajaDto>> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        var producto = await _productos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (producto is null)
        {
            return Resultado.Fallo<BajaDto>(NoEncontrado());
        }

        var uso = await _uso.BuscarUsoAsync(TiposRegistro.Articulo, id, ct).ConfigureAwait(false);
        if (uso is not null)
        {
            return Resultado.Fallo<BajaDto>(Bajas.EnUso("producto", "el artículo", uso));
        }

        // Su histórico de precios, su imagen, sus proveedores, su composición y sus atributos van con él.
        await _historico.EliminarDeProductoAsync(id, ct).ConfigureAwait(false);
        await _productos.QuitarImagenAsync(id, ct).ConfigureAwait(false);
        var padreId = producto.ProductoPadreId;
        _productos.Eliminar(producto);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _uso.SoltarArticuloAsync(id, ct).ConfigureAwait(false);

        // Una plantilla sin variantes deja de serlo.
        if (padreId is { } p && await _productos.ObtenerPorIdAsync(p, ct).ConfigureAwait(false) is { } padre
            && !await _productos.TieneVariantesAsync(p, ct).ConfigureAwait(false))
        {
            padre.MarcarPlantilla(false, _reloj);
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return Resultado.Ok(new BajaDto(id, true, false));
    }

    private static Error NoEncontrado() => Error.NoEncontrado("producto.no_encontrado", "El artículo no existe.");
}

/// <summary>Imagen del artículo (PNG, JPEG o WebP de hasta 1 MB), guardada aparte de la ficha.</summary>
public sealed record ImagenArticulo(byte[] Contenido, string TipoContenido);

/// <summary>Poner, leer o quitar la imagen de un artículo.</summary>
public sealed class ImagenesArticulo
{
    public const int TamanoMaximo = 1024 * 1024;

    private readonly IRepositorioProductos _productos;
    private readonly ICatalogoIvaEmpresa _iva;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    public ImagenesArticulo(IRepositorioProductos productos, ICatalogoIvaEmpresa iva, IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _iva = iva;
        _productos = productos;
        _unidad = unidad;
        _reloj = reloj;
    }

    public Task<ImagenArticulo?> ObtenerAsync(Guid id, CancellationToken ct = default) => _productos.ImagenAsync(id, ct);

    /// <summary>Guarda la imagen (en Base64). Reconoce el formato por su contenido, no por lo que diga quien la envía.</summary>
    public async Task<Resultado<ProductoDto>> PonerAsync(Guid id, string? base64, CancellationToken ct = default)
    {
        var producto = await _productos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (producto is null)
        {
            return Resultado.Fallo<ProductoDto>(Error.NoEncontrado("producto.no_encontrado", "El artículo no existe."));
        }

        var datos = Decodificar(base64);
        if (datos.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(datos.Error);
        }

        await _productos.GuardarImagenAsync(id, datos.Valor, ct).ConfigureAwait(false);
        producto.MarcarImagen(true, _reloj);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ProductoDto.Desde(producto, await _iva.ObtenerAsync(ct).ConfigureAwait(false)));
    }

    public async Task<Resultado<ProductoDto>> QuitarAsync(Guid id, CancellationToken ct = default)
    {
        var producto = await _productos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (producto is null)
        {
            return Resultado.Fallo<ProductoDto>(Error.NoEncontrado("producto.no_encontrado", "El artículo no existe."));
        }

        await _productos.QuitarImagenAsync(id, ct).ConfigureAwait(false);
        producto.MarcarImagen(false, _reloj);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ProductoDto.Desde(producto, await _iva.ObtenerAsync(ct).ConfigureAwait(false)));
    }

    /// <summary>Decodifica la imagen y comprueba su formato y su tamaño.</summary>
    public static Resultado<ImagenArticulo> Decodificar(string? base64)
    {
        if (string.IsNullOrWhiteSpace(base64))
        {
            return Resultado.Fallo<ImagenArticulo>(Error.Validacion("producto.imagen_vacia", "Falta la imagen."));
        }

        var limpio = base64.Trim();
        var coma = limpio.IndexOf(',', StringComparison.Ordinal);
        if (limpio.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && coma > 0)
        {
            limpio = limpio[(coma + 1)..];
        }

        var buffer = new byte[(limpio.Length * 3 / 4) + 3];
        if (!Convert.TryFromBase64String(limpio, buffer, out var escritos))
        {
            return Resultado.Fallo<ImagenArticulo>(Error.Validacion("producto.imagen_invalida", "La imagen no es válida."));
        }

        if (escritos > TamanoMaximo)
        {
            return Resultado.Fallo<ImagenArticulo>(Error.Validacion("producto.imagen_grande", "La imagen ocupa más de 1 MB: redúcela antes de subirla."));
        }

        var contenido = buffer[..escritos];
        var tipo = TipoPorContenido(contenido);
        return tipo is null
            ? Resultado.Fallo<ImagenArticulo>(Error.Validacion("producto.imagen_formato", "La imagen tiene que ser PNG, JPEG o WebP."))
            : Resultado.Ok(new ImagenArticulo(contenido, tipo));
    }

    private static string? TipoPorContenido(byte[] b)
    {
        if (b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47)
        {
            return "image/png";
        }

        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF)
        {
            return "image/jpeg";
        }

        return b.Length >= 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P'
            ? "image/webp"
            : null;
    }
}
