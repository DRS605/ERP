using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Divisas.Dominio;

/// <summary>De dónde sale un tipo de cambio.</summary>
public enum OrigenCambio
{
    /// <summary>Puesto a mano.</summary>
    Manual = 1,

    /// <summary>Del Banco Central Europeo.</summary>
    BancoCentralEuropeo = 2,
}

/// <summary>
/// Tipo de cambio de una divisa frente al euro en una fecha. <see cref="TasaEur"/> es cuántos euros
/// vale <b>una unidad</b> de la divisa (p. ej. USD con tasa 0,92 ⇒ 1 USD = 0,92 €). Se guarda por
/// empresa; la tasa vigente a una fecha es la del registro más reciente con fecha ≤ la buscada.
/// </summary>
public sealed class TipoCambio : RaizAgregadoEmpresa<Guid>
{
    // Ninguna divisa vale tanto: es un número mal puesto.
    private const decimal TasaMaxima = TasaDeCambio.Maxima;

    private TipoCambio(Guid id)
        : base(id, Guid.Empty)
    {
        Divisa = null!;
    }

    private TipoCambio(Guid id, Guid empresaId, string divisa, DateOnly fecha, decimal tasaEur, OrigenCambio origen, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Divisa = divisa;
        Fecha = fecha;
        TasaEur = tasaEur;
        Origen = origen;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Código ISO 4217 de la divisa (nunca EUR: el euro no necesita tipo de cambio).</summary>
    public string Divisa { get; private set; }

    /// <summary>Fecha a la que aplica el tipo de cambio.</summary>
    public DateOnly Fecha { get; private set; }

    /// <summary>Euros por una unidad de la divisa.</summary>
    public decimal TasaEur { get; private set; }

    /// <summary>Cuántas unidades de la divisa se dan por un euro: como lo publica el Banco Central Europeo.</summary>
    public decimal PorEuro => TasaDeCambio.PorEuro(TasaEur);

    public OrigenCambio Origen { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<TipoCambio> Crear(Guid empresaId, string? divisa, DateOnly fecha, decimal tasaEur, IReloj reloj, OrigenCambio origen = OrigenCambio.Manual)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var codigo = DivisasConocidas.Normalizar(divisa);
        if (codigo is null)
        {
            return Resultado.Fallo<TipoCambio>(Error.Validacion("divisa.desconocida", "La divisa no está en el catálogo admitido."));
        }

        if (DivisasConocidas.EsEuro(codigo))
        {
            return Resultado.Fallo<TipoCambio>(Error.Validacion("divisa.euro", "El euro es la moneda funcional; no necesita tipo de cambio."));
        }

        var tasa = TasaDeCambio.Redondear(tasaEur);
        return tasa is <= 0m or > TasaMaxima ? Resultado.Fallo<TipoCambio>(NoValida())
            : Resultado.Ok(new TipoCambio(Guid.NewGuid(), empresaId, codigo, fecha, tasa, origen, reloj.AhoraUtc));
    }

    public Resultado Actualizar(decimal tasaEur, IReloj reloj, OrigenCambio origen = OrigenCambio.Manual)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var tasa = TasaDeCambio.Redondear(tasaEur);
        if (tasa is <= 0m or > TasaMaxima)
        {
            return Resultado.Fallo(NoValida());
        }

        TasaEur = tasa;
        Origen = origen;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    private static Error NoValida() => Error.Validacion("divisa.tasa_invalida", "El tipo de cambio ha de ser mayor que cero.");
}

/// <summary>Impacto en resultados de una diferencia de cambio (importe en euros y cuenta contable).</summary>
public sealed record ResultadoDiferenciaCambio(decimal DiferenciaEur, bool EsIngreso, string Cuenta);

/// <summary>
/// Cálculos puros de conversión de divisa y de <b>diferencias de cambio</b>. Todo se redondea a dos
/// decimales (la moneda funcional es el euro).
/// </summary>
public static class CalculadoraDivisa
{
    /// <summary>Cuenta de diferencias positivas de cambio (ingreso financiero).</summary>
    public const string CuentaDiferenciasPositivas = "768";

    /// <summary>Cuenta de diferencias negativas de cambio (gasto financiero).</summary>
    public const string CuentaDiferenciasNegativas = "668";

    /// <summary>Convierte un importe en divisa a euros aplicando la tasa (euros por unidad).</summary>
    public static decimal AEuros(decimal importeDivisa, decimal tasaEur) => Redondeo.Dos(importeDivisa * tasaEur);

    /// <summary>Convierte un importe en euros a la divisa aplicando la tasa (euros por unidad).</summary>
    public static decimal DeEuros(decimal importeEur, decimal tasaEur) => tasaEur > 0m ? Redondeo.Dos(importeEur / tasaEur) : 0m;

    /// <summary>
    /// Diferencia de cambio en euros de una posición en divisa entre dos tasas. Para un <b>activo</b>
    /// (saldo a cobrar) el resultado es <c>valorNuevo − valorOrigen</c>; para un <b>pasivo</b> (saldo a
    /// pagar) es el inverso (si la divisa se aprecia, se debe más y hay pérdida). Un resultado positivo
    /// es un ingreso (cuenta 768) y uno negativo, un gasto (668).
    /// </summary>
    public static ResultadoDiferenciaCambio Diferencia(decimal importeDivisa, decimal tasaOrigen, decimal tasaValoracion, bool esActivo)
    {
        var valorOrigen = AEuros(importeDivisa, tasaOrigen);
        var valorNuevo = AEuros(importeDivisa, tasaValoracion);
        var resultado = Redondeo.Dos(esActivo ? valorNuevo - valorOrigen : valorOrigen - valorNuevo);
        var esIngreso = resultado >= 0m;
        return new ResultadoDiferenciaCambio(resultado, esIngreso, esIngreso ? CuentaDiferenciasPositivas : CuentaDiferenciasNegativas);
    }
}
