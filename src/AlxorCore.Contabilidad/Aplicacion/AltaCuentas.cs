using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Contabilidad.Aplicacion;

/// <summary>Da de alta en el plan de la empresa las cuentas que un asiento automático necesita.</summary>
internal static class AltaCuentas
{
    /// <summary>
    /// La cuenta ha de estar en el plan. Si no está pero cuelga de una cuenta suya (p. ej. 62900001 de la 629), se da de alta
    /// como subcuenta con el nombre de la cuenta madre y del titular (proveedor, familia o artículo); si su cuenta de tres
    /// dígitos es del PGC y no está, se da de alta también con su nombre oficial. Si no, no se puede contabilizar.
    /// Devuelve el nombre de la cuenta si la ha dado de alta, null si ya estaba.
    /// </summary>
    /// <param name="deQue">Qué la pide, para el mensaje (p. ej. «de este documento (la del proveedor)»).</param>
    public static async Task<Resultado<string?>> AsegurarAsync(IRepositorioCuentas cuentas, Guid empresaId, string codigo, string? titular, string deQue, CancellationToken ct)
    {
        var plan = await cuentas.CodigosExistentesAsync(empresaId, ct).ConfigureAwait(false);
        if (plan.Contains(codigo))
        {
            return Resultado.Ok<string?>(null);
        }

        if (PlanGeneralContable.CuentasDeHacienda.TryGetValue(codigo, out var deHacienda))
        {
            return DeHacienda(cuentas, plan, empresaId, codigo, deHacienda);
        }

        // Las de Tesorería cuelgan de su cuenta oficial, que se da de alta con ellas: la 52010001, de la 5201, y esta, de la 520.
        foreach (var oficialDeTesoreria in new[] { 3, 4 }.Where(n => n <= codigo.Length).Select(n => codigo[..n]).Distinct(StringComparer.Ordinal))
        {
            if (!plan.Contains(oficialDeTesoreria) && PlanGeneralContable.CuentasDeTesoreria.TryGetValue(oficialDeTesoreria, out var suNombre))
            {
                var cuenta = Cuenta.Crear(empresaId, oficialDeTesoreria, suNombre);
                if (cuenta.EsFallo)
                {
                    return Resultado.Fallo<string?>(cuenta.Error);
                }

                cuentas.Agregar(cuenta.Valor);
                if (oficialDeTesoreria == codigo)
                {
                    return Resultado.Ok<string?>(suNombre);
                }

                plan = await cuentas.CodigosExistentesAsync(empresaId, ct).ConfigureAwait(false);
            }
        }

        string nombreMadre;
        if (PlanContable.CuentaOPadre(plan, codigo) is { } madre)
        {
            nombreMadre = (await cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false)).FirstOrDefault(c => c.Codigo == madre)?.Nombre
                ?? NombreOficial(madre)
                ?? madre;
        }
        else if (codigo.Length >= 3 && PlanGeneralContable.Cuentas.TryGetValue(codigo[..3], out var oficial))
        {
            var cuenta3 = Cuenta.Crear(empresaId, codigo[..3], oficial);
            if (cuenta3.EsFallo)
            {
                return Resultado.Fallo<string?>(cuenta3.Error);
            }

            cuentas.Agregar(cuenta3.Valor);
            if (codigo.Length == 3)
            {
                return Resultado.Ok<string?>(oficial);
            }

            nombreMadre = oficial;
        }
        else
        {
            return Resultado.Fallo<string?>(Error.Validacion("contabilizacion.cuenta_inexistente",
                $"La cuenta {codigo} {deQue} no existe en el plan contable ni cuelga de ninguna de sus cuentas: créala o cámbiala."));
        }

        var nombre = string.IsNullOrWhiteSpace(titular) ? nombreMadre : $"{nombreMadre} · {titular}";
        nombre = nombre.Length > Cuenta.LongitudMaximaNombre ? nombre[..Cuenta.LongitudMaximaNombre] : nombre;
        var nueva = Cuenta.Crear(empresaId, codigo, nombre);
        if (nueva.EsFallo)
        {
            return Resultado.Fallo<string?>(nueva.Error);
        }

        cuentas.Agregar(nueva.Valor);
        return Resultado.Ok<string?>(nombre);
    }

    /// <summary>Los nombres de las cuentas de la empresa y, para las que aún no tiene, los del plan básico y del PGC.</summary>
    public static async Task<Dictionary<string, string>> NombresAsync(IRepositorioCuentas cuentas, Guid empresaId, CancellationToken ct)
    {
        var nombres = (await cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false)).ToDictionary(c => c.Codigo, c => c.Nombre, StringComparer.Ordinal);
        foreach (var (codigo, nombre) in PlanBasico.Cuentas.Concat(PlanGeneralContable.Cuentas.Concat(PlanGeneralContable.CuentasDeHacienda).Concat(PlanGeneralContable.CuentasDeTesoreria).Select(c => (c.Key, c.Value))))
        {
            nombres.TryAdd(codigo, nombre);
        }

        return nombres;
    }

    /// <summary>Con su nombre, no con el de la que cuelga, y dando de alta también esa si falta.</summary>
    private static Resultado<string?> DeHacienda(IRepositorioCuentas cuentas, IReadOnlySet<string> plan, Guid empresaId, string codigo, string nombre)
    {
        foreach (var (suCodigo, suNombre) in new[] { (Codigo: codigo[..3], Nombre: NombreOficial(codigo[..3])), (Codigo: codigo, Nombre: nombre) }.DistinctBy(c => c.Codigo))
        {
            if (suNombre is null || plan.Contains(suCodigo))
            {
                continue;
            }

            var nueva = Cuenta.Crear(empresaId, suCodigo, suNombre);
            if (nueva.EsFallo)
            {
                return Resultado.Fallo<string?>(nueva.Error);
            }

            cuentas.Agregar(nueva.Valor);
        }

        return Resultado.Ok<string?>(nombre);
    }

    private static string? NombreOficial(string codigo) =>
        PlanBasico.Cuentas.Where(c => c.Codigo == codigo).Select(c => c.Nombre).FirstOrDefault() ?? PlanGeneralContable.Cuentas.GetValueOrDefault(codigo)
        ?? PlanGeneralContable.CuentasDeHacienda.GetValueOrDefault(codigo) ?? PlanGeneralContable.CuentasDeTesoreria.GetValueOrDefault(codigo);
}
