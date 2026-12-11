using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Analitica.Dominio;

/// <summary>
/// Objetivo de venta de la empresa para un mes de un ejercicio, opcionalmente de un comercial concreto
/// (<see cref="ComercialId"/> nulo = objetivo <b>global</b> de la empresa). Es la cifra a batir, contra la
/// que se mide el cumplimiento comparándola con la venta real. Hay como mucho un objetivo por
/// (empresa, ejercicio, mes, comercial).
/// </summary>
public sealed class ObjetivoVenta : RaizAgregadoEmpresa<Guid>
{
    private ObjetivoVenta(Guid id)
        : base(id, Guid.Empty)
    {
    }

    private ObjetivoVenta(Guid id, Guid empresaId, int ejercicio, int mes, Guid? comercialId, decimal importe)
        : base(id, empresaId)
    {
        Ejercicio = ejercicio;
        Mes = mes;
        ComercialId = comercialId;
        Importe = importe;
    }

    /// <summary>Ejercicio (año) del objetivo.</summary>
    public int Ejercicio { get; private set; }

    /// <summary>Mes del objetivo (1–12).</summary>
    public int Mes { get; private set; }

    /// <summary>Comercial al que se asigna el objetivo; <c>null</c> = objetivo global de la empresa.</summary>
    public Guid? ComercialId { get; private set; }

    /// <summary>Importe objetivo de venta (base imponible) del mes, no negativo.</summary>
    public decimal Importe { get; private set; }

    public static Resultado<ObjetivoVenta> Crear(Guid empresaId, int ejercicio, int mes, Guid? comercialId, decimal importe)
    {
        var error = Validar(ejercicio, mes, importe);
        if (error is not null)
        {
            return Resultado.Fallo<ObjetivoVenta>(error);
        }

        return Resultado.Ok(new ObjetivoVenta(Guid.NewGuid(), empresaId, ejercicio, mes, comercialId, importe));
    }

    /// <summary>Cambia el importe objetivo (no negativo).</summary>
    public Resultado EstablecerImporte(decimal importe)
    {
        if (importe < 0m)
        {
            return Resultado.Fallo(Error.Validacion("objetivo.importe_invalido", "El importe objetivo no puede ser negativo."));
        }

        Importe = importe;
        return Resultado.Ok();
    }

    private static Error? Validar(int ejercicio, int mes, decimal importe)
    {
        if (ejercicio is < 2000 or > 2100)
        {
            return Error.Validacion("objetivo.ejercicio_invalido", "El ejercicio no es válido.");
        }

        if (mes is < 1 or > 12)
        {
            return Error.Validacion("objetivo.mes_invalido", "El mes debe estar entre 1 y 12.");
        }

        if (importe < 0m)
        {
            return Error.Validacion("objetivo.importe_invalido", "El importe objetivo no puede ser negativo.");
        }

        return null;
    }
}
