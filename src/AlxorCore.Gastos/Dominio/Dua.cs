using System.Text.RegularExpressions;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Gastos.Dominio;

/// <summary>Qué es el documento de la aduana.</summary>
public enum ClaseDua
{
    /// <summary>La declaración de importación (DUA o H7).</summary>
    Importacion = 1,

    /// <summary>Una liquidación complementaria de otra declaración.</summary>
    Complementaria = 2,

    /// <summary>La misma declaración, rectificada: lleva lo que cambia.</summary>
    Rectificacion = 3,
}

/// <summary>Quién paga a la aduana.</summary>
public enum PagoDua
{
    /// <summary>El representante aduanero, que lo repercute en su factura como suplido.</summary>
    Representante = 1,

    /// <summary>La empresa, con la carta de pago.</summary>
    Aduana = 2,
}

/// <summary>Una factura de un proveedor de fuera del territorio del impuesto cuya mercancía se despacha con el DUA.</summary>
/// <param name="Numero">El de registro.</param>
/// <param name="Total">En euros.</param>
public sealed record FacturaImportada(Guid FacturaId, string Numero, string? NumeroProveedor, string? Proveedor, DateOnly Fecha, decimal Total);

/// <summary>La declaración que se rectifica o a la que complementa.</summary>
/// <param name="DuaId">Null = no está registrada aquí.</param>
public sealed record DuaAnterior(Guid? DuaId, string Numero, DateOnly? Fecha);

/// <summary>
/// Los datos de una declaración aduanera de importación. Su número (MRN) y la fecha de su admisión son los de la factura; los aranceles, sus líneas; y el IVA a la importación, su desglose:
/// la base no se paga, solo la cuota.
/// </summary>
/// <param name="Aduana">La oficina en la que se despacha.</param>
/// <param name="ValorEnAduana">En euros.</param>
/// <param name="Diferido">La cuota no se paga en la aduana: se ingresa con la autoliquidación del IVA (casilla 77 del modelo 303).</param>
/// <param name="Facturas">Las del proveedor. Sin ninguna si aún no se han registrado.</param>
public sealed partial record DatosDua(ClaseDua Clase, string? Aduana, decimal? ValorEnAduana, PagoDua Pago, bool Diferido, IReadOnlyList<FacturaImportada> Facturas)
{
    public const int LongitudMaximaAduana = 120;

    public const int MaximoFacturas = 200;

    /// <summary>El concepto con el que se le liquida al representante lo que ha pagado.</summary>
    public const string ConceptoAnticipado = "Liquidación de aduana";

    public DuaAnterior? Anterior { get; init; }

    /// <summary>Lo que se paga en la aduana, en euros: los aranceles y, si no se difieren, las cuotas.</summary>
    public decimal Liquidado { get; init; }

    /// <summary>Lo que cambia puede ser a favor de la empresa.</summary>
    public bool PuedeRestar => Clase == ClaseDua.Rectificacion;

    /// <summary>Lo pagado en la aduana, para el asiento: al representante se le salda con su factura; si lo paga la empresa, se le debe a la Administración tributaria.</summary>
    internal SuplidoContabilizable PagoContable(string? representante) => Pago == PagoDua.Representante
        ? new(null, ConceptoAnticipado, -Liquidado) { Texto = $"Pagado por {representante}" }
        : new(CuentaDeAduana, ConceptoAnticipado, -Liquidado) { Texto = "Carta de pago de la aduana" };

    /// <summary>«H.P. acreedora por importaciones».</summary>
    public const string CuentaDeAduana = "4756";

    /// <summary>En mayúsculas y sin separadores.</summary>
    public static string? NormalizarNumero(string? numero) =>
        string.IsNullOrWhiteSpace(numero) ? null : string.Concat(numero.Where(char.IsLetterOrDigit)).ToUpperInvariant();

    /// <summary>
    /// El número de una declaración tiene 18 caracteres: el año, el país y 14 letras o cifras. El de una liquidación complementaria lo pone la Administración tributaria (LC, QZC, QRC, QCL, Q7C, A01 o A02).
    /// </summary>
    public static Error? NumeroNoValido(ClaseDua clase, string? numero) =>
        clase == ClaseDua.Complementaria
            ? numero is not null && Liquidacion().IsMatch(numero) ? null
                : Error.Validacion("gasto.dua_numero", "El número de una liquidación complementaria empieza por LC, QZC, QRC, QCL, Q7C, A01 o A02.")
            : numero is not null && Mrn().IsMatch(numero) ? null
                : Error.Validacion("gasto.dua_numero", "El número de referencia (MRN) tiene 18 caracteres: dos cifras del año, dos letras del país y otros 14, como 26ES00461110000012.");

    internal Error? NoValido() =>
        !Enum.IsDefined(Clase) || !Enum.IsDefined(Pago) ? Error.Validacion("gasto.dua_no_valido", "La clase de documento o la forma de pago de la importación no son válidas.")
        : Aduana?.Length > LongitudMaximaAduana ? Error.Validacion("gasto.texto_largo", $"La aduana admite hasta {LongitudMaximaAduana} caracteres.")
        : ValorEnAduana < 0m && !PuedeRestar ? Error.Validacion("gasto.dua_no_valido", "El valor en aduana no puede ser negativo.")
        : Facturas.Count > MaximoFacturas ? Error.Validacion("gasto.dua_no_valido", $"Un DUA admite hasta {MaximoFacturas} facturas.")
        : Clase != ClaseDua.Importacion && Anterior is null ? Error.Validacion("gasto.dua_sin_anterior", "Indica la declaración a la que corresponde.")
        : null;

    [GeneratedRegex("^[0-9]{2}[A-Z]{2}[A-Z0-9]{14}$")]
    private static partial Regex Mrn();

    [GeneratedRegex("^(LC|QZC|QRC|QCL|Q7C|A01|A02)[A-Z0-9]{3,40}$")]
    private static partial Regex Liquidacion();
}

/// <summary>El IVA a la importación que liquida la aduana a un tipo. En euros.</summary>
/// <param name="Cuota">Null = la que sale de la base.</param>
/// <param name="Recargo">El recargo de equivalencia. Null = el que sale de la base.</param>
public sealed record ImpuestoDua(string CodigoIva, decimal PorcentajeIva, decimal PorcentajeRecargo, decimal PorcentajeDeducible, decimal Base, decimal? Cuota = null, decimal? Recargo = null);
