using AlxorCore.Nucleo.Dominio;

namespace AlxorCore.Gastos.Dominio;

/// <summary>
/// Un vencimiento (plazo de pago) de un gasto: su número de orden, su fecha y su importe. Pertenece al
/// agregado <see cref="Gasto"/> y se genera al registrarlo a partir de la forma de pago y de las condiciones
/// del proveedor en la empresa. La suma de los importes es el total del gasto. Los pagos se registran contra
/// el gasto entero (Tesorería); el reparto de lo pagado entre los vencimientos se calcula por orden de fecha.
/// </summary>
public sealed class VencimientoGasto : EntidadBase<Guid>
{
    private VencimientoGasto(Guid id)
        : base(id)
    {
    }

    internal VencimientoGasto(Guid empresaId, int numero, DateOnly fecha, decimal importe, decimal? importeDivisa)
        : base(Guid.NewGuid())
    {
        EmpresaId = empresaId;
        Numero = numero;
        Fecha = fecha;
        Importe = importe;
        ImporteDivisa = importeDivisa;
    }

    public Guid EmpresaId { get; private set; }

    /// <summary>Número de orden del vencimiento dentro del gasto (1, 2, 3…).</summary>
    public int Numero { get; private set; }

    public DateOnly Fecha { get; private set; }

    /// <summary>En euros.</summary>
    public decimal Importe { get; private set; }

    /// <summary>En la moneda de la factura. Null = en euros.</summary>
    public decimal? ImporteDivisa { get; private set; }
}
