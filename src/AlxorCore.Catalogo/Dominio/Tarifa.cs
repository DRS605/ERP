using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>
/// Tarifa o <b>lista de precios</b> del grupo: un conjunto de precios de venta (con descuento opcional)
/// para los productos, que se asigna a los clientes para venderles a precios distintos del de catálogo.
/// Una tarifa puede ser la <see cref="EsDefecto"/> (la que se aplica cuando el cliente no tiene otra) y
/// tener un periodo de <b>vigencia</b> (p. ej. tarifa de temporada).
/// </summary>
public sealed class Tarifa : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaNombre = 100;
    public const int LongitudMaximaCodigo = 20;

    private Tarifa(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
    }

    private Tarifa(Guid id, Guid grupoId, string nombre, string? codigo, bool esDefecto, DateOnly? fechaInicio, DateOnly? fechaFin, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Nombre = nombre;
        Codigo = codigo;
        EsDefecto = esDefecto;
        FechaInicio = fechaInicio;
        FechaFin = fechaFin;
        Activa = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public string Nombre { get; private set; }

    /// <summary>Código corto opcional de la tarifa (p. ej. «PVP», «MAYORISTA»). Único por grupo si se indica.</summary>
    public string? Codigo { get; private set; }

    /// <summary>La tarifa por defecto del grupo: se aplica a los clientes que no tienen otra asignada.</summary>
    public bool EsDefecto { get; private set; }

    /// <summary>Inicio de vigencia (inclusive). Null = sin límite inferior.</summary>
    public DateOnly? FechaInicio { get; private set; }

    /// <summary>Fin de vigencia (inclusive). Null = sin límite superior.</summary>
    public DateOnly? FechaFin { get; private set; }

    public bool Activa { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>¿La tarifa está activa y dentro de su periodo de vigencia en la fecha dada?</summary>
    public bool EstaVigente(DateOnly fecha) =>
        Activa
        && (FechaInicio is null || fecha >= FechaInicio.Value)
        && (FechaFin is null || fecha <= FechaFin.Value);

    public static Resultado<Tarifa> Crear(Guid grupoId, string? nombre, string? codigo, bool esDefecto, DateOnly? fechaInicio, DateOnly? fechaFin, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(nombre, fechaInicio, fechaFin);
        if (error is not null)
        {
            return Resultado.Fallo<Tarifa>(error);
        }

        return Resultado.Ok(new Tarifa(Guid.NewGuid(), grupoId, nombre!.Trim(), NormalizarCodigo(codigo), esDefecto, fechaInicio, fechaFin, reloj.AhoraUtc));
    }

    public Resultado Actualizar(string? nombre, string? codigo, bool esDefecto, DateOnly? fechaInicio, DateOnly? fechaFin, bool activa, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(nombre, fechaInicio, fechaFin);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        Nombre = nombre!.Trim();
        Codigo = NormalizarCodigo(codigo);
        EsDefecto = esDefecto;
        FechaInicio = fechaInicio;
        FechaFin = fechaFin;
        Activa = activa;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Marca o desmarca la tarifa como la de por defecto (la exclusividad la garantiza la aplicación).</summary>
    public void EstablecerDefecto(bool esDefecto, IReloj reloj)
    {
        EsDefecto = esDefecto;
        ActualizadoEn = reloj.AhoraUtc;
    }

    private static Error? Validar(string? nombre, DateOnly? fechaInicio, DateOnly? fechaFin)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return Error.Validacion("tarifa.nombre_vacio", "La tarifa necesita un nombre.");
        }

        if (nombre.Trim().Length > LongitudMaximaNombre)
        {
            return Error.Validacion("tarifa.nombre_largo", "El nombre de la tarifa es demasiado largo.");
        }

        if (fechaInicio is not null && fechaFin is not null && fechaFin.Value < fechaInicio.Value)
        {
            return Error.Validacion("tarifa.vigencia_invalida", "La fecha de fin no puede ser anterior a la de inicio.");
        }

        return null;
    }

    private static string? NormalizarCodigo(string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return null;
        }

        var limpio = codigo.Trim().ToUpperInvariant();
        return limpio.Length > LongitudMaximaCodigo ? limpio[..LongitudMaximaCodigo] : limpio;
    }
}

/// <summary>
/// Precio de un producto dentro de una <see cref="Tarifa"/>: el precio de venta y un descuento opcional
/// aplicable. El <see cref="PrecioNeto"/> es lo que se cobra tras el descuento. Un producto aparece como
/// mucho una vez en cada tarifa.
/// </summary>
public sealed class PrecioTarifa : RaizAgregadoGrupo<Guid>
{
    public const decimal DescuentoMaximo = 100m;

    private PrecioTarifa(Guid id)
        : base(id, Guid.Empty)
    {
    }

    private PrecioTarifa(Guid id, Guid grupoId, Guid tarifaId, Guid productoId, decimal precio, decimal descuentoPorcentaje, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        TarifaId = tarifaId;
        ProductoId = productoId;
        Precio = precio;
        DescuentoPorcentaje = descuentoPorcentaje;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public Guid TarifaId { get; private set; }

    public Guid ProductoId { get; private set; }

    /// <summary>Precio de venta base del producto en esta tarifa (antes de descuento).</summary>
    public decimal Precio { get; private set; }

    /// <summary>Descuento sobre el precio de la línea (0–100 %).</summary>
    public decimal DescuentoPorcentaje { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>Precio efectivo tras aplicar el descuento de la línea, a 4 decimales (precio unitario).</summary>
    public decimal PrecioNeto => CalcularNeto(Precio, DescuentoPorcentaje);

    /// <summary>
    /// Fórmula única del precio neto de una línea de tarifa (precio menos descuento, a 4 decimales: es un
    /// precio unitario, no un importe; el importe de la línea del documento se redondea a 2).
    /// Expuesta para que las proyecciones de lectura la reutilicen sin duplicar el cálculo.
    /// </summary>
    public static decimal CalcularNeto(decimal precio, decimal descuentoPorcentaje) =>
        Redondeo.Precio(precio * (1m - (descuentoPorcentaje / 100m)));

    public static Resultado<PrecioTarifa> Crear(Guid grupoId, Guid tarifaId, Guid productoId, decimal precio, decimal descuentoPorcentaje, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(tarifaId, productoId, precio, descuentoPorcentaje);
        if (error is not null)
        {
            return Resultado.Fallo<PrecioTarifa>(error);
        }

        return Resultado.Ok(new PrecioTarifa(Guid.NewGuid(), grupoId, tarifaId, productoId, Redondeo.Precio(precio), descuentoPorcentaje, reloj.AhoraUtc));
    }

    public Resultado Actualizar(decimal precio, decimal descuentoPorcentaje, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(TarifaId, ProductoId, precio, descuentoPorcentaje);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        Precio = Redondeo.Precio(precio);
        DescuentoPorcentaje = descuentoPorcentaje;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    private static Error? Validar(Guid tarifaId, Guid productoId, decimal precio, decimal descuento)
    {
        if (tarifaId == Guid.Empty)
        {
            return Error.Validacion("precio_tarifa.tarifa_requerida", "La línea de precio necesita una tarifa.");
        }

        if (productoId == Guid.Empty)
        {
            return Error.Validacion("precio_tarifa.producto_requerido", "La línea de precio necesita un producto.");
        }

        if (precio < 0m)
        {
            return Error.Validacion("precio_tarifa.precio_invalido", "El precio no puede ser negativo.");
        }

        if (descuento is < 0m or > DescuentoMaximo)
        {
            return Error.Validacion("precio_tarifa.descuento_invalido", "El descuento no es válido.");
        }

        return null;
    }
}
