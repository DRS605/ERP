using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Resolución canónica del tipo de IVA aplicable a un documento: primero el <b>catálogo editable de la
/// empresa</b> (<see cref="IResolverIvaBasico"/>) y, si la empresa no tiene ese código configurado, el
/// <b>catálogo estatal fijo</b> (<see cref="Impuesto"/>). Centraliza aquí la prelación para que gastos,
/// recepción, facturas recurrentes y contabilización apliquen exactamente el mismo porcentaje que la
/// factura de venta cuando la empresa edita un tipo de IVA; sin catálogo propio, el comportamiento es el
/// mismo respaldo estatal de siempre.
/// </summary>
public static class ResolucionIva
{
    /// <summary>
    /// Resuelve el código indicado (o el IVA general si viene vacío). Falla con el mismo error que el
    /// catálogo estatal cuando el código no existe ni en la empresa ni en el respaldo fijo.
    /// </summary>
    public static async Task<Resultado<IvaBasico>> ResolverAsync(
        IResolverIvaBasico? resolver, Guid? empresaId, string? codigoIva,
        bool recargoEquivalencia = false, CancellationToken ct = default)
    {
        var codigo = string.IsNullOrWhiteSpace(codigoIva) ? Impuesto.IvaGeneral.Codigo : codigoIva!;

        if (empresaId is { } emp && resolver is not null &&
            await resolver.ResolverAsync(emp, codigo, ct).ConfigureAwait(false) is { } iva)
        {
            return Resultado.Ok(new IvaBasico(iva.Codigo, iva.Porcentaje, recargoEquivalencia ? iva.RecargoEquivalencia : 0m));
        }

        var impuesto = Impuesto.PorCodigoImpuesto(codigo);
        if (impuesto.EsFallo)
        {
            return Resultado.Fallo<IvaBasico>(impuesto.Error);
        }

        return Resultado.Ok(new IvaBasico(
            impuesto.Valor.Codigo, impuesto.Valor.Porcentaje,
            recargoEquivalencia ? Impuesto.RecargoEquivalencia(impuesto.Valor.Porcentaje) : 0m));
    }
}
