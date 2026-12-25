using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Comprueba la cuenta y el acreedor de unos cargos y abonos: que la cuenta se pueda usar en el plan de la empresa y que el acreedor exista, y le pone su nombre.</summary>
public sealed class DetallesDeCargos
{
    private readonly IConsultaPlanContable _plan;
    private readonly IConsultaProveedores _proveedores;

    public DetallesDeCargos(IConsultaPlanContable plan, IConsultaProveedores proveedores)
    {
        _plan = plan;
        _proveedores = proveedores;
    }

    /// <param name="soloDeAlta">Es para guardarlo en los de la empresa: un acreedor de baja no vale. En un documento sí, que puede ser de antes.</param>
    public async Task<Resultado<IReadOnlyList<DatosCargo>>> ComprobarAsync(Guid empresaId, IReadOnlyList<DatosCargo> cargos, bool soloDeAlta = false, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cargos);
        var cuentas = cargos.Select(c => c.Detalle.Cuenta).OfType<string>().Distinct().ToList();
        if (cuentas.Count > 0 && await _plan.NoAdmitidasAsync(empresaId, cuentas, ct).ConfigureAwait(false) is [var mala, ..])
        {
            return Fallo("cargo.cuenta_inexistente", $"La cuenta «{mala}» de «{cargos.First(c => c.Detalle.Cuenta == mala).Concepto}» no existe en el plan contable ni cuelga de ninguna de sus cuentas: selecciona una de la lista o una subcuenta suya.");
        }

        var nombres = new Dictionary<Guid, string>();
        foreach (var cargo in cargos.Where(c => c.Detalle.Acreedor is not null).DistinctBy(c => c.Detalle.Acreedor!.Id))
        {
            if (await _proveedores.ObtenerAsync(cargo.Detalle.Acreedor!.Id, ct).ConfigureAwait(false) is not { } proveedor)
            {
                return Fallo("cargo.acreedor_no_existe", $"El acreedor de «{cargo.Concepto}» no existe: selecciona uno de los proveedores.");
            }

            if (soloDeAlta && !proveedor.Activo)
            {
                return Fallo("cargo.acreedor_de_baja", $"«{proveedor.Nombre}» está de baja: selecciona otro acreedor para «{cargo.Concepto}».");
            }

            nombres[proveedor.Id] = proveedor.Nombre;
        }

        return Resultado.Ok<IReadOnlyList<DatosCargo>>(nombres.Count == 0 ? cargos
            : cargos.Select(c => c.Detalle.Acreedor is { } a ? c with { Detalle = c.Detalle with { Acreedor = a with { Nombre = nombres[a.Id] } } } : c).ToList());
    }

    private static Resultado<IReadOnlyList<DatosCargo>> Fallo(string codigo, string mensaje) => Resultado.Fallo<IReadOnlyList<DatosCargo>>(Error.Validacion(codigo, mensaje));
}
