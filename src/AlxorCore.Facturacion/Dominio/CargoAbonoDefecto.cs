using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>
/// <b>Cargo o abono por defecto</b> de la empresa: un recargo o descuento de documento (p. ej. recargo
/// financiero, gastos de gestión, ecotasa, descuento comercial) que se <b>aplica automáticamente</b> a las
/// facturas de venta, salvo que se omita expresamente. Un porcentaje se calcula sobre el neto de las líneas;
/// un abono resta. Pertenece a la empresa.
/// </summary>
public sealed class CargoAbonoDefecto : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudConcepto = 100;

    private CargoAbonoDefecto(Guid id)
        : base(id, Guid.Empty)
    {
        Concepto = null!;
        CodigoIva = null!;
    }

    private CargoAbonoDefecto(Guid id, Guid empresaId, string concepto, decimal valor, string codigoIva, bool porcentaje, bool esAbono, int orden, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Concepto = concepto;
        Valor = valor;
        CodigoIva = codigoIva;
        Porcentaje = porcentaje;
        EsAbono = esAbono;
        Orden = orden;
        Activo = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Descripción que aparecerá como línea en la factura.</summary>
    public string Concepto { get; private set; }

    /// <summary>Valor: importe fijo o porcentaje (según <see cref="Porcentaje"/>). Siempre ≥ 0; el signo lo da <see cref="EsAbono"/>.</summary>
    public decimal Valor { get; private set; }

    /// <summary>Código de IVA que se aplica a la línea del cargo/abono.</summary>
    public string CodigoIva { get; private set; }

    /// <summary>Si es <c>true</c>, <see cref="Valor"/> es un porcentaje sobre el neto de las líneas de producto.</summary>
    public bool Porcentaje { get; private set; }

    /// <summary>Si es <c>true</c>, resta (abono/descuento); si no, suma (cargo/recargo).</summary>
    public bool EsAbono { get; private set; }

    /// <summary>Si está activo, se aplica automáticamente al facturar.</summary>
    public bool Activo { get; private set; }

    /// <summary>Orden de aplicación (menor primero).</summary>
    public int Orden { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<CargoAbonoDefecto> Crear(Guid empresaId, string? concepto, decimal valor, string? codigoIva, bool porcentaje, bool esAbono, int orden, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var validado = Validar(concepto, valor, codigoIva, porcentaje);
        if (validado.EsFallo)
        {
            return Resultado.Fallo<CargoAbonoDefecto>(validado.Error);
        }

        return Resultado.Ok(new CargoAbonoDefecto(Guid.NewGuid(), empresaId, validado.Valor.Concepto, valor, validado.Valor.CodigoIva, porcentaje, esAbono, orden, reloj.AhoraUtc));
    }

    /// <summary>Actualiza los datos del cargo/abono.</summary>
    public Resultado Actualizar(string? concepto, decimal valor, string? codigoIva, bool porcentaje, bool esAbono, int orden, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var validado = Validar(concepto, valor, codigoIva, porcentaje);
        if (validado.EsFallo)
        {
            return Resultado.Fallo(validado.Error);
        }

        Concepto = validado.Valor.Concepto;
        Valor = valor;
        CodigoIva = validado.Valor.CodigoIva;
        Porcentaje = porcentaje;
        EsAbono = esAbono;
        Orden = orden;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Activa o desactiva el cargo/abono (sin borrarlo).</summary>
    public void Activar(bool activo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Activo = activo;
        ActualizadoEn = reloj.AhoraUtc;
    }

    private static Resultado<(string Concepto, string CodigoIva)> Validar(string? concepto, decimal valor, string? codigoIva, bool porcentaje)
    {
        var c = (concepto ?? string.Empty).Trim();
        if (c.Length == 0)
        {
            return Resultado.Fallo<(string, string)>(Error.Validacion("cargo.concepto_obligatorio", "El concepto del cargo/abono es obligatorio."));
        }

        if (c.Length > LongitudConcepto)
        {
            c = c[..LongitudConcepto];
        }

        var iva = (codigoIva ?? string.Empty).Trim();
        if (iva.Length == 0)
        {
            return Resultado.Fallo<(string, string)>(Error.Validacion("cargo.iva_obligatorio", "El código de IVA del cargo/abono es obligatorio."));
        }

        if (valor < 0m)
        {
            return Resultado.Fallo<(string, string)>(Error.Validacion("cargo.valor_invalido", "El valor no puede ser negativo (use «abono» para restar)."));
        }

        if (porcentaje && valor > 100m)
        {
            return Resultado.Fallo<(string, string)>(Error.Validacion("cargo.porcentaje_invalido", "El porcentaje no puede superar 100."));
        }

        return Resultado.Ok((c, iva));
    }
}
