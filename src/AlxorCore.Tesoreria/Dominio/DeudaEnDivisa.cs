using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Tesoreria.Dominio;

/// <summary>Lo que falta por pagar de un vencimiento, en la moneda de la factura y en los euros que valía en ella.</summary>
public sealed record PlazoEnDivisa(decimal Pendiente, decimal PendienteEuros);

/// <summary>
/// Lo que falta por cobrar o por pagar de una factura que no va en euros. Lo que se paga en su moneda salda los euros que valía en la factura, vencimiento a
/// vencimiento y empezando por el primero: el que se paga entero salda justo los suyos, sin que baile un céntimo.
/// </summary>
/// <param name="Plazos">Por orden de vencimiento.</param>
public sealed record DeudaEnDivisa(string Divisa, IReadOnlyList<PlazoEnDivisa> Plazos)
{
    public decimal Pendiente => Plazos.Sum(p => p.Pendiente);

    public decimal PendienteEuros => Plazos.Sum(p => p.PendienteEuros);

    /// <summary>Los euros de la factura que salda un importe en su moneda.</summary>
    public decimal EurosQueSalda(decimal enDivisa) => Repartir(enDivisa, Plazos.Select(p => (p.Pendiente, p.PendienteEuros)));

    /// <summary>Lo que queda después de pagar una parte, en su moneda.</summary>
    public DeudaEnDivisa Menos(decimal enDivisa)
    {
        var quedan = new List<PlazoEnDivisa>();
        foreach (var p in Plazos)
        {
            var suyo = Math.Min(enDivisa, p.Pendiente);
            enDivisa -= suyo;
            if (suyo < p.Pendiente)
            {
                quedan.Add(new PlazoEnDivisa(p.Pendiente - suyo, p.PendienteEuros - Repartir(suyo, [(p.Pendiente, p.PendienteEuros)])));
            }
        }

        return this with { Plazos = quedan };
    }

    /// <summary>Lo que son en su moneda unos euros que se han cobrado sin decir más: al cambio de la factura.</summary>
    public decimal EnSuMoneda(decimal euros) => Repartir(euros, Plazos.Select(p => (p.PendienteEuros, p.Pendiente)));

    private static decimal Repartir(decimal importe, IEnumerable<(decimal DeEsta, decimal DeLaOtra)> plazos)
    {
        var suma = 0m;
        foreach (var (deEsta, deLaOtra) in plazos)
        {
            if (importe >= deEsta)
            {
                suma += deLaOtra;
                importe -= deEsta;
                continue;
            }

            // Mientras le quede algo por pagar en una de las dos, en la otra le queda al menos un céntimo.
            return suma + Math.Max(0m, Math.Min(Redondeo.Dos(importe * deLaOtra / deEsta), deLaOtra - 0.01m));
        }

        return suma;
    }
}

/// <summary>La parte de un cobro o de un pago que no va en euros.</summary>
/// <param name="Importe">Lo que se ha pagado, en su moneda.</param>
/// <param name="Diferencia">Los euros que han entrado o salido de más (positiva) o de menos (negativa) que los que salda.</param>
public sealed record CobroEnDivisa(string Divisa, decimal Importe, decimal Diferencia);

/// <summary>Lo que se compensa de una factura: los euros que valía en ella y, si no va en euros, lo que es en su moneda.</summary>
public sealed record ImporteCompensado(decimal Euros, decimal? EnDivisa = null);
