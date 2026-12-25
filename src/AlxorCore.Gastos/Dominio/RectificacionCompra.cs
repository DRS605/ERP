using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Gastos.Dominio;

/// <summary>Por qué rectifica el proveedor una factura. Decide con qué clave se declara y si cambia el coste de la mercancía.</summary>
public enum CausaRectificacionCompra
{
    /// <summary>Se le devuelve la mercancía, o parte (LIVA art. 80.Dos).</summary>
    DevolucionMercancia = 1,

    /// <summary>Se le devuelven envases o embalajes que había facturado (LIVA art. 80.Uno.1.º).</summary>
    DevolucionEnvases = 2,

    /// <summary>Un descuento, una bonificación o un rappel posterior a la compra (LIVA art. 80.Uno.2.º).</summary>
    DescuentoPosterior = 3,

    /// <summary>El precio facturado no es el acordado.</summary>
    DiferenciaPrecio = 4,

    /// <summary>La cantidad facturada no es la recibida.</summary>
    DiferenciaCantidad = 5,

    /// <summary>La mercancía se queda con un precio menor por su calidad o su estado.</summary>
    CalidadMercancia = 6,

    /// <summary>La compra queda sin efecto, entera o en parte (LIVA art. 80.Dos).</summary>
    OperacionSinEfecto = 7,

    /// <summary>Se aplicó un tipo o un régimen de IVA que no era: un error de derecho.</summary>
    ErrorIva = 8,

    /// <summary>El nombre, el NIF o el domicilio de una de las partes estaban mal.</summary>
    ErrorDatos = 9,

    /// <summary>Cualquier otra, que hay que explicar.</summary>
    Otra = 10,
}

/// <summary>Cómo corrige la rectificativa a la factura.</summary>
public enum MetodoRectificacionCompra
{
    /// <summary>Lleva la factura entera como debe quedar, y ocupa el lugar de la anterior.</summary>
    Sustitucion = 1,

    /// <summary>Lleva solo lo que cambia. La anterior sigue valiendo por lo demás.</summary>
    Diferencias = 2,
}

/// <summary>La clave con la que se declara una factura rectificativa en el SII.</summary>
public enum ClaveRectificacionCompra
{
    /// <summary>Error fundado en derecho y artículo 80.Uno, Dos y Seis de la LIVA.</summary>
    R1 = 1,

    /// <summary>Concurso de acreedores (art. 80.Tres).</summary>
    R2 = 2,

    /// <summary>Créditos incobrables (art. 80.Cuatro).</summary>
    R3 = 3,

    /// <summary>Las demás.</summary>
    R4 = 4,

    /// <summary>De facturas simplificadas.</summary>
    R5 = 5,
}

/// <summary>Una factura del proveedor que se rectifica.</summary>
/// <param name="FacturaId">Null = no está registrada aquí.</param>
/// <param name="Numero">El que le puso el proveedor.</param>
/// <param name="Fecha">La de expedición.</param>
public sealed record FacturaRectificada(Guid? FacturaId, string Numero, DateOnly Fecha)
{
    /// <summary>Su número de registro en la empresa.</summary>
    public string? Registro { get; init; }

    /// <summary>La de registro: dice en qué periodo se declaró.</summary>
    public DateOnly? FechaRegistro { get; init; }

    /// <summary>Lo que lleva escrito, en su moneda. Null si no está registrada aquí.</summary>
    public decimal? Total { get; init; }

    /// <summary>Lo que la rectificativa cambia de su base, en euros.</summary>
    public decimal Cambia { get; init; }

    /// <summary>Lo que cambia de su total, en la moneda de la factura.</summary>
    public decimal CambiaTotal { get; init; }
}

/// <summary>Lo que sumaban las facturas a las que sustituye una rectificativa.</summary>
/// <param name="Total">En euros.</param>
/// <param name="TotalDivisa">En la moneda de la factura.</param>
public sealed record ImportesSustituidos(decimal Total, decimal TotalDivisa, decimal Retencion, IReadOnlyList<SuplidoContabilizable> Suplidos);

/// <summary>Lo que dice de una factura rectificativa del proveedor: qué corrige, cómo y por qué.</summary>
/// <param name="Facturas">Las rectificadas. Puede no haber ninguna en un descuento por volumen de compras, que dice de qué periodo es (RD 1619/2012 art. 15.4).</param>
public sealed record RectificacionCompra(MetodoRectificacionCompra Metodo, CausaRectificacionCompra Causa, ClaveRectificacionCompra Clave, string? Explicacion, IReadOnlyList<FacturaRectificada> Facturas)
{
    public const int LongitudMaximaExplicacion = 300;

    public const int MaximoFacturas = 100;

    /// <summary>Con <see cref="Hasta"/>, el periodo de las compras a las que se aplica el descuento.</summary>
    public DateOnly? Desde { get; init; }

    public DateOnly? Hasta { get; init; }

    /// <summary>Solo si sustituye a otras.</summary>
    public ImportesSustituidos? Sustituido { get; init; }

    public bool Sustituye => Metodo == MetodoRectificacionCompra.Sustitucion;

    /// <summary>Cambia lo que cuesta la mercancía que se queda en el almacén. Lo que se devuelve o no llegó no cambia lo que cuesta el resto.</summary>
    public bool CambiaElCoste => Causa is CausaRectificacionCompra.DescuentoPosterior or CausaRectificacionCompra.DiferenciaPrecio or CausaRectificacionCompra.CalidadMercancia or CausaRectificacionCompra.ErrorIva;

    /// <summary>La causa como se escribe en la factura.</summary>
    public static string NombreDe(CausaRectificacionCompra causa) => causa switch
    {
        CausaRectificacionCompra.DevolucionMercancia => "Devolución de mercancía",
        CausaRectificacionCompra.DevolucionEnvases => "Devolución de envases y embalajes",
        CausaRectificacionCompra.DescuentoPosterior => "Descuento o bonificación posterior",
        CausaRectificacionCompra.DiferenciaPrecio => "Diferencia de precio",
        CausaRectificacionCompra.DiferenciaCantidad => "Diferencia de cantidad",
        CausaRectificacionCompra.CalidadMercancia => "Calidad de la mercancía",
        CausaRectificacionCompra.OperacionSinEfecto => "Operación sin efecto",
        CausaRectificacionCompra.ErrorIva => "Error en el IVA aplicado",
        CausaRectificacionCompra.ErrorDatos => "Error en los datos de identificación",
        _ => "Otra causa",
    };

    /// <summary>La clave que le corresponde por su causa.</summary>
    public static ClaveRectificacionCompra ClaveDe(CausaRectificacionCompra causa) =>
        causa is CausaRectificacionCompra.ErrorDatos or CausaRectificacionCompra.Otra ? ClaveRectificacionCompra.R4 : ClaveRectificacionCompra.R1;

    internal Error? NoValida() =>
        !Enum.IsDefined(Metodo) || !Enum.IsDefined(Causa) || !Enum.IsDefined(Clave) ? Error.Validacion("gasto.rectificacion_no_valida", "El método, la causa o la clave de la rectificación no son válidos.")
        : Causa == CausaRectificacionCompra.Otra && string.IsNullOrWhiteSpace(Explicacion) ? Error.Validacion("gasto.rectificacion_sin_explicacion", "Indica el motivo de la rectificación.")
        : Explicacion?.Length > LongitudMaximaExplicacion ? Error.Validacion("gasto.texto_largo", $"El motivo de la rectificación admite hasta {LongitudMaximaExplicacion} caracteres.")
        : Facturas.Count > MaximoFacturas ? Error.Validacion("gasto.rectificacion_no_valida", $"Una rectificativa admite hasta {MaximoFacturas} facturas rectificadas.")
        : Desde > Hasta ? Error.Validacion("gasto.rectificacion_no_valida", "El periodo del descuento termina antes de empezar.")
        : Facturas.Count == 0 && (Causa != CausaRectificacionCompra.DescuentoPosterior || Desde is null || Hasta is null)
            ? Error.Validacion("gasto.sin_rectificadas", Causa == CausaRectificacionCompra.DescuentoPosterior ? "Indica las facturas rectificadas o el periodo del descuento." : "Indica al menos una factura rectificada.")
        : Sustituye && Facturas.Any(f => f.FacturaId is null) ? Error.Validacion("gasto.sustitucion_sin_registrar", "Para sustituir una factura tiene que estar registrada: regístrala antes o indica la rectificación por diferencias.")
        : null;
}

/// <summary>De qué factura rectificada es una línea y, si se sabe, de cuál de sus líneas.</summary>
public sealed record LineaRectificada(Guid FacturaId, Guid? LineaId);
