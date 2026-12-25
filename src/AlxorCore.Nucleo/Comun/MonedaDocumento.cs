namespace AlxorCore.Nucleo.Comun;

/// <summary>En qué moneda está un documento de venta o de compra y a cuánto va.</summary>
/// <param name="Divisa">Su código ISO 4217.</param>
/// <param name="Tasa">Los euros que vale una unidad. Uno si es el euro.</param>
/// <param name="Pactado">Se ha acordado ese cambio con el cliente o el proveedor: es también el de los documentos que salgan de este. Si no, cada uno lleva el de su día.</param>
public sealed record MonedaDocumento(string Divisa, decimal Tasa, bool Pactado = false)
{
    public static readonly MonedaDocumento Euro = new(DivisasConocidas.Euro, 1m);

    public bool EsEuro => DivisasConocidas.EsEuro(Divisa);

    /// <summary>Cuántas unidades se dan por un euro, como lo publica el Banco Central Europeo.</summary>
    public decimal PorEuro => EsEuro ? 1m : TasaDeCambio.PorEuro(Tasa);

    /// <summary>Lo que se escribe detrás de un importe.</summary>
    public string Simbolo => EsEuro ? "€" : Divisa;

    /// <summary>Lo que vale en euros un importe del documento.</summary>
    public decimal AEuros(decimal importe) => EsEuro ? importe : Redondeo.Dos(importe * Tasa);

    /// <summary>Lo que es en la moneda del documento un importe en euros.</summary>
    public decimal DeEuros(decimal importe) => EsEuro ? importe : Redondeo.Dos(importe / Tasa);

    /// <summary>El precio en euros de una línea del documento.</summary>
    public decimal PrecioAEuros(decimal precio) => EsEuro ? precio : Redondeo.PrecioLinea(precio * Tasa);

    /// <summary>Un precio en euros, en la moneda del documento.</summary>
    public decimal PrecioDeEuros(decimal precio) => EsEuro ? precio : TasaDeCambio.PrecioConvertido(precio / Tasa);

    /// <summary>Lo que era un precio en otra moneda, en esta.</summary>
    public decimal PrecioDesde(decimal precio, MonedaDocumento otra)
    {
        ArgumentNullException.ThrowIfNull(otra);
        return MismaDivisa(otra) ? precio : TasaDeCambio.PrecioConvertido(precio * otra.Tasa / Tasa);
    }

    /// <summary>Lo que era un importe en otra moneda, en esta.</summary>
    public decimal Desde(decimal importe, MonedaDocumento otra)
    {
        ArgumentNullException.ThrowIfNull(otra);
        return MismaDivisa(otra) ? importe : Redondeo.Dos(importe * otra.Tasa / Tasa);
    }

    public bool MismaDivisa(MonedaDocumento otra)
    {
        ArgumentNullException.ThrowIfNull(otra);
        return DivisasConocidas.EsLaMisma(Divisa, otra.Divisa);
    }

    /// <summary>Lo que se dice de un importe, con su moneda.</summary>
    public string Formatear(decimal importe) => $"{Redondeo.Formatear(importe)} {Simbolo}";
}

/// <summary>Un documento, con la moneda en la que está.</summary>
public interface IDocumentoConMoneda
{
    string NumeroCompleto { get; }

    /// <summary>En la que están todos sus importes.</summary>
    MonedaDocumento Moneda { get; }
}

/// <summary>La moneda que se pide para un documento.</summary>
/// <param name="Divisa">Su código ISO 4217. Null = la de los documentos de los que sale o la de la ficha del tercero; al cambiarlo, la que tiene.</param>
/// <param name="Cambio">Las unidades que se dan por un euro, si se ha acordado. Null = no se dice; cero = el del día.</param>
public sealed record MonedaPedida(string? Divisa = null, decimal? Cambio = null)
{
    public static readonly MonedaPedida SinDecir = new();

    /// <summary>En euros aunque la ficha del tercero diga otra.</summary>
    public static readonly MonedaPedida EnEuros = new(DivisasConocidas.Euro);
}
