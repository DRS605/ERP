using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Un suplido que se le pide al cliente en una factura.</summary>
/// <param name="Importe">En la moneda de la factura. Negativo solo en una rectificativa por diferencias, si lo baja.</param>
/// <param name="Rectifica">En una rectificativa por diferencias, el suplido al que le cambia el importe.</param>
public sealed record NuevoSuplido(string Concepto, decimal Importe, DetalleCargo? Detalle = null, LineaRectificada? Rectifica = null)
{
    internal static NuevoSuplido De(CargoAparte cargo) => new(cargo.Cargo.Concepto, cargo.Importe, cargo.Cargo.Detalle);

    internal Error? Comprobar() => string.IsNullOrWhiteSpace(Concepto) ? Error.Validacion("cargo.concepto_obligatorio", "Escribe qué se ha pagado por cuenta del cliente.")
        : Concepto.Trim().Length > DatosCargo.LongitudConcepto ? Error.Validacion("cargo.concepto_largo", $"El concepto «{Concepto.Trim()[..40]}…» tiene como mucho {DatosCargo.LongitudConcepto} caracteres.")
        : Importe <= 0m && Rectifica is null ? Error.Validacion("cargo.valor_invalido", $"El importe de «{Concepto.Trim()}» tiene que ser mayor que cero.")
        : null;
}

/// <summary>
/// Lo que la empresa ha pagado en nombre y por cuenta del cliente y le pide en una factura. No es una venta: no lleva IVA ni retención, no está en la base imponible
/// ni en lo que se declara, y no es un ingreso (LIVA art. 78.Tres.3.º). Pero sí lo debe.
/// </summary>
public sealed class SuplidoFactura : EntidadBase<Guid>
{
    private SuplidoFactura(Guid id)
        : base(id)
    {
        Concepto = null!;
    }

    internal SuplidoFactura(Guid empresaId, int orden, NuevoSuplido datos, MonedaDocumento moneda)
        : base(Guid.NewGuid())
    {
        EmpresaId = empresaId;
        Orden = orden;
        Concepto = datos.Concepto.Trim();
        Importe = moneda.AEuros(datos.Importe);
        ImporteDivisa = moneda.EsEuro ? null : Redondeo.Dos(datos.Importe);
        var detalle = datos.Detalle ?? DetalleCargo.Ninguno;
        (Justificante, CuentaContable, AcreedorId, AcreedorNombre) = (detalle.Justificante, detalle.Cuenta, detalle.Acreedor?.Id, detalle.Acreedor?.Nombre);
        (RectificaFacturaId, RectificaSuplidoId) = (datos.Rectifica?.FacturaId, datos.Rectifica?.LineaId);
    }

    public Guid EmpresaId { get; private set; }

    public int Orden { get; private set; }

    public string Concepto { get; private set; }

    /// <summary>La factura o el recibo que está a nombre del cliente.</summary>
    public string? Justificante { get; private set; }

    /// <summary>En euros.</summary>
    public decimal Importe { get; private set; }

    /// <summary>En la moneda de la factura, si no es el euro.</summary>
    public decimal? ImporteDivisa { get; private set; }

    /// <summary>En la moneda de la factura.</summary>
    public decimal ImporteDocumento => ImporteDivisa ?? Importe;

    /// <summary>La cuenta en la que estaba apuntado desde que se pagó. Null = la de siempre.</summary>
    public string? CuentaContable { get; private set; }

    /// <summary>A quién se le pagó.</summary>
    public Guid? AcreedorId { get; private set; }

    public string? AcreedorNombre { get; private set; }

    /// <summary>En una rectificativa por diferencias, la factura y el suplido a los que les cambia el importe.</summary>
    public Guid? RectificaFacturaId { get; private set; }

    public Guid? RectificaSuplidoId { get; private set; }

    public DetalleCargo Detalle => new(CuentaContable, AcreedorId is { } id ? new AcreedorCargo(id, AcreedorNombre ?? string.Empty) : null) { Justificante = Justificante };

    /// <summary>El mismo en otra factura.</summary>
    /// <param name="importe">En la moneda de la factura.</param>
    public NuevoSuplido Copia(decimal importe, LineaRectificada? rectifica = null) => new(Concepto, importe, Detalle, rectifica);
}

/// <summary>Un suplido de una factura como está hoy, con lo que le han cambiado sus rectificativas por diferencias.</summary>
/// <param name="Importe">En la moneda de la factura.</param>
public sealed record SuplidoVigente(SuplidoFactura Suplido, decimal Importe);
