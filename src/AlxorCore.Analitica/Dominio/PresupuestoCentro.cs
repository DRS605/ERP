using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Analitica.Dominio;

/// <summary>
/// Presupuesto de gasto de un centro de coste para un mes de un ejercicio: el importe que se espera
/// gastar, contra el que se mide la desviación comparándolo con el gasto real imputado al centro. Hay
/// como mucho un presupuesto por (empresa, centro, ejercicio, mes).
/// </summary>
public sealed class PresupuestoCentro : RaizAgregadoEmpresa<Guid>
{
    private PresupuestoCentro(Guid id)
        : base(id, Guid.Empty)
    {
    }

    private PresupuestoCentro(Guid id, Guid empresaId, Guid centroCosteId, int ejercicio, int mes, decimal importe)
        : base(id, empresaId)
    {
        CentroCosteId = centroCosteId;
        Ejercicio = ejercicio;
        Mes = mes;
        Importe = importe;
    }

    /// <summary>Centro de coste al que se presupuesta el gasto.</summary>
    public Guid CentroCosteId { get; private set; }

    /// <summary>Ejercicio (año) del presupuesto.</summary>
    public int Ejercicio { get; private set; }

    /// <summary>Mes del presupuesto (1–12).</summary>
    public int Mes { get; private set; }

    /// <summary>Importe presupuestado de gasto (base imponible) del mes, no negativo.</summary>
    public decimal Importe { get; private set; }

    public static Resultado<PresupuestoCentro> Crear(Guid empresaId, Guid centroCosteId, int ejercicio, int mes, decimal importe)
    {
        var error = Validar(centroCosteId, ejercicio, mes, importe);
        if (error is not null)
        {
            return Resultado.Fallo<PresupuestoCentro>(error);
        }

        return Resultado.Ok(new PresupuestoCentro(Guid.NewGuid(), empresaId, centroCosteId, ejercicio, mes, importe));
    }

    /// <summary>Cambia el importe presupuestado (no negativo).</summary>
    public Resultado EstablecerImporte(decimal importe)
    {
        if (importe < 0m)
        {
            return Resultado.Fallo(Error.Validacion("presupuesto.importe_invalido", "El importe presupuestado no puede ser negativo."));
        }

        Importe = importe;
        return Resultado.Ok();
    }

    private static Error? Validar(Guid centroCosteId, int ejercicio, int mes, decimal importe)
    {
        if (centroCosteId == Guid.Empty)
        {
            return Error.Validacion("presupuesto.centro_vacio", "Indica el centro de coste.");
        }

        if (ejercicio is < 2000 or > 2100)
        {
            return Error.Validacion("presupuesto.ejercicio_invalido", "El ejercicio no es válido.");
        }

        if (mes is < 1 or > 12)
        {
            return Error.Validacion("presupuesto.mes_invalido", "El mes debe estar entre 1 y 12.");
        }

        if (importe < 0m)
        {
            return Error.Validacion("presupuesto.importe_invalido", "El importe presupuestado no puede ser negativo.");
        }

        return null;
    }
}
