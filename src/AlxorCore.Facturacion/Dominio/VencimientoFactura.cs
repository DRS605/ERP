using AlxorCore.Nucleo.Dominio;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Un vencimiento que se le pone a una factura ya emitida.</summary>
public sealed record NuevoVencimiento(DateOnly Fecha, decimal Importe);

/// <summary>Una cuenta de la empresa en la que se cobra, con lo que se imprime de ella.</summary>
/// <param name="CuentaId">La cuenta en Tesorería. Null si es la de los datos de la empresa.</param>
public sealed record CuentaDeCobro(Guid? CuentaId, string Iban, string? Banco)
{
    public const int LongitudMaximaBanco = 80;
}

/// <summary>
/// Un vencimiento (plazo de cobro) de una factura: su número de orden, su fecha y su importe. Pertenece al
/// agregado <see cref="Factura"/> y se genera al emitir a partir de la forma de pago. La suma de los
/// importes de los vencimientos es el total de la factura. El cobro se sigue registrando contra la factura
/// entera (Tesorería); el reparto de lo cobrado entre los vencimientos se calcula FIFO en los informes.
/// </summary>
public sealed class VencimientoFactura : EntidadBase<Guid>
{
    private VencimientoFactura(Guid id)
        : base(id)
    {
    }

    internal VencimientoFactura(Guid empresaId, int numero, DateOnly fecha, decimal importe)
        : base(Guid.NewGuid())
    {
        EmpresaId = empresaId;
        Numero = numero;
        Fecha = fecha;
        Importe = importe;
    }

    public Guid EmpresaId { get; private set; }

    /// <summary>Número de orden del vencimiento dentro de la factura (1, 2, 3…).</summary>
    public int Numero { get; private set; }

    public DateOnly Fecha { get; private set; }

    public decimal Importe { get; private set; }
}
