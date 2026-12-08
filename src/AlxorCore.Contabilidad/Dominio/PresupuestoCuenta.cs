using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Contabilidad.Dominio;

/// <summary>
/// Importe presupuestado de una cuenta de gestión (grupo 6 gasto / grupo 7 ingreso) para un ejercicio.
/// Es la base del informe de <b>presupuesto vs real</b>: compara lo previsto con lo contabilizado y
/// calcula la desviación. Una sola fila por empresa, ejercicio y cuenta.
/// </summary>
public sealed class PresupuestoCuenta : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaCuenta = 10;

    private PresupuestoCuenta(Guid id)
        : base(id, Guid.Empty)
    {
        CuentaCodigo = null!;
    }

    private PresupuestoCuenta(Guid id, Guid empresaId, int ejercicio, string cuentaCodigo, decimal importeAnual)
        : base(id, empresaId)
    {
        Ejercicio = ejercicio;
        CuentaCodigo = cuentaCodigo;
        ImporteAnual = importeAnual;
    }

    public int Ejercicio { get; private set; }

    /// <summary>Cuenta de gestión presupuestada (debe empezar por 6 o 7).</summary>
    public string CuentaCodigo { get; private set; }

    /// <summary>Importe anual presupuestado (gasto previsto para 6xx, ingreso previsto para 7xx).</summary>
    public decimal ImporteAnual { get; private set; }

    public static Resultado<PresupuestoCuenta> Crear(Guid empresaId, int ejercicio, string? cuentaCodigo, decimal importeAnual)
    {
        var error = Validar(ejercicio, ref cuentaCodigo, importeAnual);
        if (error is not null)
        {
            return Resultado.Fallo<PresupuestoCuenta>(error);
        }

        return Resultado.Ok(new PresupuestoCuenta(Guid.NewGuid(), empresaId, ejercicio, cuentaCodigo!, Redondeo.Dos(importeAnual)));
    }

    public Resultado CambiarImporte(decimal importeAnual)
    {
        if (importeAnual < 0m)
        {
            return Resultado.Fallo(Error.Validacion("presupuesto.importe_negativo", "El importe presupuestado no puede ser negativo."));
        }

        ImporteAnual = Redondeo.Dos(importeAnual);
        return Resultado.Ok();
    }

    private static Error? Validar(int ejercicio, ref string? cuentaCodigo, decimal importeAnual)
    {
        if (ejercicio < 2000 || ejercicio > 2100)
        {
            return Error.Validacion("presupuesto.ejercicio_invalido", "El ejercicio no es válido.");
        }

        cuentaCodigo = cuentaCodigo?.Trim();
        if (string.IsNullOrWhiteSpace(cuentaCodigo))
        {
            return Error.Validacion("presupuesto.cuenta_vacia", "Indica la cuenta a presupuestar.");
        }

        if (cuentaCodigo.Length > LongitudMaximaCuenta)
        {
            return Error.Validacion("presupuesto.cuenta_larga", "El código de cuenta es demasiado largo.");
        }

        if (cuentaCodigo[0] is not ('6' or '7'))
        {
            return Error.Validacion("presupuesto.cuenta_no_gestion", "Solo se presupuestan cuentas de gestión (gastos del grupo 6 e ingresos del grupo 7).");
        }

        if (importeAnual < 0m)
        {
            return Error.Validacion("presupuesto.importe_negativo", "El importe presupuestado no puede ser negativo.");
        }

        return null;
    }
}
