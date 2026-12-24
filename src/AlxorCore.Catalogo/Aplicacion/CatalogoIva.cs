using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Un tipo del catálogo de IVA de la empresa. <paramref name="Porcentaje"/> es el que se repercute (0 en exentos, no sujetos, ISP…).</summary>
public sealed record TipoIvaCatalogo(string Codigo, string Nombre, decimal Porcentaje, decimal RecargoEquivalencia, ClaseIva Clase, bool Activo);

/// <summary>
/// Los tipos de IVA de la empresa, para comprobar y describir los códigos que llevan artículos y familias. Una empresa que
/// aún no ha abierto su catálogo tiene el estándar.
/// </summary>
public sealed class CatalogoIva
{
    private readonly Dictionary<string, TipoIvaCatalogo> _porCodigo;

    private CatalogoIva(IEnumerable<TipoIvaCatalogo> tipos) =>
        _porCodigo = tipos.ToDictionary(t => t.Codigo, StringComparer.OrdinalIgnoreCase);

    /// <summary>El catálogo estándar español.</summary>
    public static CatalogoIva Estandar { get; } = new(TipoIva.Predeterminados
        .Select(p => new TipoIvaCatalogo(p.Codigo, p.Nombre, p.Clase.Repercute() ? p.Porcentaje : 0m, p.Recargo, p.Clase, true)));

    /// <summary>El de la empresa; sin ninguno, el estándar.</summary>
    public static CatalogoIva De(IReadOnlyCollection<TipoIva> tipos)
    {
        ArgumentNullException.ThrowIfNull(tipos);
        return tipos.Count == 0
            ? Estandar
            : new CatalogoIva(tipos.Select(t => new TipoIvaCatalogo(t.Codigo, t.Nombre, t.PorcentajeRepercutido, t.RecargoEquivalencia, t.Clase, t.Activo)));
    }

    /// <summary>El tipo con ese código (sin distinguir mayúsculas), activo o no; null si la empresa no lo tiene.</summary>
    public TipoIvaCatalogo? Buscar(string? codigo) =>
        string.IsNullOrWhiteSpace(codigo) ? null : _porCodigo.GetValueOrDefault(codigo.Trim());

    /// <summary>Porcentaje que repercute ese código; el del catálogo estándar si la empresa no lo tiene, y 0 si tampoco existe ahí.</summary>
    public decimal Porcentaje(string? codigo) =>
        (Buscar(codigo) ?? (ReferenceEquals(this, Estandar) ? null : Estandar.Buscar(codigo)))?.Porcentaje ?? 0m;

    /// <summary>El general cuando la empresa no ha elegido otro: IVA21 y, si no está activo, el ordinario o del IGIC más alto.</summary>
    public string PorDefecto =>
        Buscar(Impuesto.IvaGeneral.Codigo) is { Activo: true } general
            ? general.Codigo
            : Activos.Where(t => t.Clase is ClaseIva.Ordinario or ClaseIva.Igic).OrderBy(t => t.Clase).ThenByDescending(t => t.Porcentaje)
                .Select(t => t.Codigo).FirstOrDefault() ?? Impuesto.IvaGeneral.Codigo;

    /// <summary>Los tipos que se pueden elegir.</summary>
    public IEnumerable<TipoIvaCatalogo> Activos => _porCodigo.Values.Where(t => t.Activo);

    /// <summary>
    /// Código de venta de un artículo o familia: existe en la empresa, está activo y no es de importación. El que ya tenía
    /// (<paramref name="actual"/>) se conserva sin comprobarlo: puede ser de otra empresa del grupo o haberse desactivado.
    /// </summary>
    public Resultado<string> ParaVenta(string codigo, string? actual = null) =>
        Comprobar(codigo, actual, clase => clase == ClaseIva.Importacion
            ? Error.Validacion("impuesto.solo_compra", $"El tipo de IVA «{codigo}» es de importación: solo es válido para compras.")
            : null);

    /// <summary>Código de compra de un artículo o familia: existe en la empresa, está activo y no es solo de venta.</summary>
    public Resultado<string> ParaCompra(string codigo, string? actual = null) =>
        Comprobar(codigo, actual, clase => clase is ClaseIva.Exportacion or ClaseIva.Viajeros or ClaseIva.VentanillaUnicaOSS
            ? Error.Validacion("impuesto.solo_venta", $"El tipo de IVA «{codigo}» solo es válido para ventas.")
            : null);

    /// <summary>
    /// IVA con el que se compra un artículo: el suyo de compra o, sin él, el de venta cuando también se da en una compra.
    /// Un tipo propio de la venta no se arrastra: con criterio de caja se compra al tipo ordinario del mismo porcentaje, y
    /// de una exportación o un régimen de margen no se deduce nada (null = el del proveedor o el general).
    /// </summary>
    public string? DeCompra(string codigoVenta, string? codigoCompra)
    {
        if (!string.IsNullOrWhiteSpace(codigoCompra))
        {
            return codigoCompra;
        }

        var venta = Buscar(codigoVenta) ?? Estandar.Buscar(codigoVenta);
        return venta?.Clase switch
        {
            ClaseIva.Ordinario or ClaseIva.Exento or ClaseIva.NoSujeto or ClaseIva.InversionSujetoPasivo or ClaseIva.Igic => venta.Codigo,
            ClaseIva.CriterioCaja => Activos.Where(t => t.Clase == ClaseIva.Ordinario && t.Porcentaje == venta.Porcentaje)
                .OrderBy(t => t.Codigo, StringComparer.Ordinal).Select(t => t.Codigo).FirstOrDefault(),
            _ => null,
        };
    }

    /// <summary>Tipo ordinario (o del IGIC) activo con ese porcentaje; null si no hay ninguno. Lo usa la importación de «21» o «10 %».</summary>
    public string? PorPorcentaje(decimal porcentaje) =>
        porcentaje == 0m
            ? (Activos.FirstOrDefault(t => t.Codigo == "IVA0") ?? Activos.Where(t => t.Clase == ClaseIva.Exento).MinBy(t => t.Codigo, StringComparer.Ordinal))?.Codigo
            : Activos.Where(t => t.Porcentaje == porcentaje && t.Clase is ClaseIva.Ordinario or ClaseIva.Igic)
                .OrderBy(t => t.Clase).ThenBy(t => t.Codigo, StringComparer.Ordinal).Select(t => t.Codigo).FirstOrDefault();

    /// <summary>
    /// El código de lo que alguien ha escrito como IVA: «21», «21 %», «IVA21», «exento», «REAGP12». Un porcentaje sin tipo en la empresa da
    /// «IVA» y el número: al comprobarlo dirá que ese tipo no existe.
    /// </summary>
    public string Leer(string escrito)
    {
        ArgumentNullException.ThrowIfNull(escrito);
        var v = escrito.Trim().ToUpperInvariant().Replace(" ", string.Empty, StringComparison.Ordinal).Replace("%", string.Empty, StringComparison.Ordinal);
        return v.StartsWith("EXENT", StringComparison.Ordinal) ? PorPorcentaje(0m) ?? "IVA0"
            : v.Any(char.IsAsciiLetter) || !NumeroEscrito.TryLeer(v, out var porcentaje) ? v
            // Una celda de Excel con formato de porcentaje guarda 0,21.
            : PorPorcentaje(porcentaje) ?? (porcentaje is > 0m and < 1m ? PorPorcentaje(porcentaje * 100m) : null) ?? "IVA" + porcentaje.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
    }

    private Resultado<string> Comprobar(string codigo, string? actual, Func<ClaseIva, Error?> uso)
    {
        ArgumentNullException.ThrowIfNull(codigo);
        var limpio = codigo.Trim().ToUpperInvariant();
        if (actual is not null && string.Equals(limpio, actual, StringComparison.OrdinalIgnoreCase))
        {
            return Resultado.Ok(actual);
        }

        if (Buscar(limpio) is not { } tipo)
        {
            return Resultado.Fallo<string>(Error.Validacion("impuesto.desconocido",
                $"El tipo de IVA «{limpio}» no existe en la empresa: créalo en Tipos de IVA o selecciona otro."));
        }

        if (!tipo.Activo)
        {
            return Resultado.Fallo<string>(Error.Validacion("impuesto.inactivo", $"El tipo de IVA «{tipo.Codigo}» está desactivado: selecciona otro o actívalo en Tipos de IVA."));
        }

        return uso(tipo.Clase) is { } error ? Resultado.Fallo<string>(error) : Resultado.Ok(tipo.Codigo);
    }
}

/// <summary>Puerto: el catálogo de IVA de la empresa activa (sin empresa, el estándar).</summary>
public interface ICatalogoIvaEmpresa
{
    Task<CatalogoIva> ObtenerAsync(CancellationToken ct = default);

    /// <summary>Código general de la empresa: su ajuste «IVA por defecto» si está activo en el catálogo; si no, <see cref="CatalogoIva.PorDefecto"/>.</summary>
    Task<string> GeneralAsync(CancellationToken ct = default);
}

/// <summary>Resuelve el IVA de venta y de compra con el que se guarda un artículo.</summary>
public static class FiscalidadArticulo
{
    /// <summary>
    /// Un artículo nuevo sin IVA toma los de su familia (o los de la familia de la que cuelga) y, sin ellos, el general de la
    /// empresa. Los códigos que cambian tienen que existir en el catálogo de la empresa.
    /// </summary>
    /// <param name="familia">Lo que reciben los artículos de su familia; null = no tiene.</param>
    public static async Task<Resultado<DatosProducto>> ResolverAsync(ICatalogoIvaEmpresa catalogo, ValoresFamilia? familia, DatosProducto datos,
        Producto? actual, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(catalogo);
        ArgumentNullException.ThrowIfNull(datos);
        var iva = await catalogo.ObtenerAsync(ct).ConfigureAwait(false);
        var venta = Limpio(datos.CodigoIva);
        var compra = Limpio(datos.CodigoIvaCompra);
        if (venta is null && actual is not null)
        {
            venta = actual.CodigoIva;
        }

        if (venta is null)
        {
            venta = familia?.CodigoIva is { } deFamilia && iva.ParaVenta(deFamilia).EsCorrecto
                ? deFamilia
                : await catalogo.GeneralAsync(ct).ConfigureAwait(false);
            compra ??= familia?.CodigoIvaCompra is { } compraFamilia && iva.ParaCompra(compraFamilia).EsCorrecto ? compraFamilia : null;
        }

        var ventaValida = iva.ParaVenta(venta, actual?.CodigoIva);
        if (ventaValida.EsFallo)
        {
            return Resultado.Fallo<DatosProducto>(ventaValida.Error);
        }

        if (compra is not null)
        {
            var compraValida = iva.ParaCompra(compra, actual?.CodigoIvaCompra);
            if (compraValida.EsFallo)
            {
                return Resultado.Fallo<DatosProducto>(compraValida.Error);
            }

            compra = compraValida.Valor;
        }

        return Resultado.Ok(datos with { CodigoIva = ventaValida.Valor, CodigoIvaCompra = compra });
    }

    private static string? Limpio(string? codigo) => string.IsNullOrWhiteSpace(codigo) ? null : codigo.Trim();
}

/// <summary>Caso de uso: los tipos de IVA que se pueden elegir en la empresa, primero los del impuesto general, de mayor a menor.</summary>
public sealed class ListarImpuestos
{
    private readonly ICatalogoIvaEmpresa _catalogo;

    public ListarImpuestos(ICatalogoIvaEmpresa catalogo) => _catalogo = catalogo;

    public async Task<IReadOnlyList<ImpuestoDto>> EjecutarAsync(CancellationToken ct = default)
    {
        var catalogo = await _catalogo.ObtenerAsync(ct).ConfigureAwait(false);
        var general = await _catalogo.GeneralAsync(ct).ConfigureAwait(false);
        var claseGeneral = catalogo.Buscar(general)?.Clase ?? ClaseIva.Ordinario;
        return catalogo.Activos
            .OrderByDescending(t => string.Equals(t.Codigo, general, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(t => t.Clase == claseGeneral)
            .ThenByDescending(t => t.Clase is ClaseIva.Ordinario or ClaseIva.Igic)
            .ThenBy(t => t.Clase)
            .ThenByDescending(t => t.Porcentaje)
            .ThenBy(t => t.Codigo, StringComparer.Ordinal)
            .Select(t => new ImpuestoDto(t.Codigo, t.Nombre, t.Clase == ClaseIva.Igic ? TipoImpuesto.Igic : TipoImpuesto.Iva, t.Porcentaje, t.RecargoEquivalencia, t.Clase))
            .ToList();
    }
}
