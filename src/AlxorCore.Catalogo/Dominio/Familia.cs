using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>
/// Familia (categoría) de artículos, organizada en <b>árbol</b>: cada familia puede colgar de una
/// familia padre (<see cref="PadreId"/>), lo que permite crear <b>subfamilias</b> con la profundidad
/// que haga falta (p. ej. «Alimentación &gt; Bebidas &gt; Refrescos»). Las familias raíz no tienen
/// padre. Sustituye al antiguo texto libre del artículo por un catálogo normalizado y reutilizable
/// (evita erratas como «Servicios» vs «servicios») y sigue sirviendo para elegir la cuenta contable
/// mediante las reglas de contabilización.
/// </summary>
public sealed class Familia : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaNombre = 80;
    public const int LongitudMaximaCodigo = 20;

    // Constructor sin parámetros para EF Core.
    private Familia(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
    }

    private Familia(Guid id, Guid grupoId, string nombre, Guid? padreId, string? codigo, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Nombre = nombre;
        PadreId = padreId;
        Codigo = codigo;
        Activo = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Nombre visible de la familia.</summary>
    public string Nombre { get; private set; }

    /// <summary>Código corto opcional de la familia (para clasificaciones internas). Null = sin código.</summary>
    public string? Codigo { get; private set; }

    /// <summary>Familia padre de la que cuelga esta. Null = familia raíz (primer nivel).</summary>
    public Guid? PadreId { get; private set; }

    public bool Activo { get; private set; }

    // --- Contabilización e IVA por familia (heredable por sus artículos) ---

    /// <summary>Cuenta contable de <b>ventas/ingresos</b> por defecto de los artículos de la familia (700…). Null = según reglas.</summary>
    public string? CuentaVentas { get; private set; }

    /// <summary>Cuenta contable de <b>compras/gastos</b> por defecto (600…). Null = según reglas.</summary>
    public string? CuentaCompras { get; private set; }

    /// <summary>
    /// IVA de venta que toman los artículos nuevos de la familia (p. ej. <c>IVA21</c>). Null = el de la familia de la que
    /// cuelga y, sin ninguno, el general de la empresa.
    /// </summary>
    public string? CodigoIvaDefecto { get; private set; }

    /// <summary>IVA de compra que toman los artículos nuevos de la familia. Null = el de la familia de la que cuelga o el de venta.</summary>
    public string? CodigoIvaCompraDefecto { get; private set; }

    /// <summary>Proveedor habitual por defecto de la familia. Null = sin proveedor.</summary>
    public Guid? ProveedorHabitualId { get; private set; }

    /// <summary>Margen objetivo (%) de la familia, informativo/heredable. Null = sin objetivo.</summary>
    public decimal? MargenObjetivo { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>Fija la contabilización y los valores por defecto de la familia (todos opcionales).</summary>
    public void EstablecerContabilizacion(string? cuentaVentas, string? cuentaCompras, string? codigoIvaDefecto, Guid? proveedorHabitualId, decimal? margenObjetivo, IReloj reloj,
        string? codigoIvaCompraDefecto = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        CuentaVentas = NormalizarCuenta(cuentaVentas);
        CuentaCompras = NormalizarCuenta(cuentaCompras);
        CodigoIvaDefecto = NormalizarIva(codigoIvaDefecto);
        CodigoIvaCompraDefecto = NormalizarIva(codigoIvaCompraDefecto);
        ProveedorHabitualId = proveedorHabitualId is { } g && g != Guid.Empty ? g : null;
        MargenObjetivo = margenObjetivo is >= 0m and <= 100m ? margenObjetivo : null;
        ActualizadoEn = reloj.AhoraUtc;
    }

    private static string? NormalizarIva(string? codigo) =>
        string.IsNullOrWhiteSpace(codigo) ? null : codigo.Trim().ToUpperInvariant();

    private static string? NormalizarCuenta(string? v)
    {
        if (string.IsNullOrWhiteSpace(v))
        {
            return null;
        }

        var limpio = v.Trim();
        return limpio.Length > 15 ? limpio[..15] : limpio;
    }

    public static Resultado<Familia> Crear(Guid grupoId, string? nombre, Guid? padreId, string? codigo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(ref nombre, ref codigo);
        if (error is not null)
        {
            return Resultado.Fallo<Familia>(error);
        }

        return Resultado.Ok(new Familia(Guid.NewGuid(), grupoId, nombre!, padreId, codigo, reloj.AhoraUtc));
    }

    /// <summary>Renombra la familia y/o cambia su código.</summary>
    public Resultado Actualizar(string? nombre, string? codigo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(ref nombre, ref codigo);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        Nombre = nombre!;
        Codigo = codigo;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>
    /// Mueve la familia bajo otra (o a la raíz si <paramref name="nuevoPadreId"/> es null). La
    /// comprobación de ciclos (no colgar una familia de sí misma o de un descendiente) la hace el
    /// caso de uso, que conoce el árbol completo.
    /// </summary>
    public Resultado Reubicar(Guid? nuevoPadreId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        if (nuevoPadreId == Id)
        {
            return Resultado.Fallo(Error.Validacion("familia.padre_si_misma", "Una familia no puede ser su propio padre."));
        }

        PadreId = nuevoPadreId;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    public void Activar(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Activo = true;
        ActualizadoEn = reloj.AhoraUtc;
    }

    public void Desactivar(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Activo = false;
        ActualizadoEn = reloj.AhoraUtc;
    }

    private static Error? Validar(ref string? nombre, ref string? codigo)
    {
        nombre = string.IsNullOrWhiteSpace(nombre) ? null : nombre.Trim();
        if (nombre is null)
        {
            return Error.Validacion("familia.nombre_vacio", "La familia necesita un nombre.");
        }

        if (nombre.Length > LongitudMaximaNombre)
        {
            return Error.Validacion("familia.nombre_largo", $"El nombre no puede superar {LongitudMaximaNombre} caracteres.");
        }

        codigo = string.IsNullOrWhiteSpace(codigo) ? null : codigo.Trim();
        if (codigo is not null && codigo.Length > LongitudMaximaCodigo)
        {
            return Error.Validacion("familia.codigo_largo", $"El código no puede superar {LongitudMaximaCodigo} caracteres.");
        }

        return null;
    }
}
