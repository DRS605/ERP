using AlxorCore.Compras.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>
/// Comprueba los albaranes a cuyo coste se carga cada línea de una factura de compra —el transporte, el arancel, la descarga…— y anota lo que pesa cada uno en el reparto. Lo que pesan no
/// cambia después aunque cambie otro de los albaranes.
/// </summary>
public sealed class ImputacionesDeFactura
{
    /// <summary>Los albaranes que admite una línea.</summary>
    public const int Maximo = 200;

    private readonly IRepositorioAlbaranes _albaranes;

    public ImputacionesDeFactura(IRepositorioAlbaranes albaranes) => _albaranes = albaranes;

    /// <summary>¿Cambia el coste de algún albarán sin facturarlo?</summary>
    internal static bool Imputa(LineaFacturaCompraComando l) => l.Imputa is not null || l.Liquida?.Any(c => c.Origen == OrigenConceptoAcreedor.Recepcion) == true;

    /// <param name="actual">La factura que se corrige: una línea que no cambia de albaranes ni de reparto conserva lo que pesaba cada uno.</param>
    internal async Task<Resultado<RegistrarGastoComando>> ResolverAsync(Guid empresaId, RegistrarGastoComando factura, GastoDto? actual, CancellationToken ct)
    {
        if (factura.Lineas?.Any(l => l.Imputa is not null) != true)
        {
            return Resultado.Ok(factura);
        }

        var suyas = actual?.Lineas.ToDictionary(l => l.Id) ?? [];
        var leidos = new Dictionary<Guid, AlbaranCompra?>();
        var lineas = new List<LineaFacturaCompraComando>(factura.Lineas.Count);
        foreach (var l in factura.Lineas)
        {
            if (l.Imputa is not { Albaranes: { Count: > 0 } pedidos, Reparto: var reparto })
            {
                lineas.Add(l);
                continue;
            }

            var ids = pedidos.Distinct().ToList();
            var suya = l.Id is { } id ? suyas.GetValueOrDefault(id) : null;
            if (NoSePuede(l, suya, ids, reparto) is { } no)
            {
                return Fallo(no);
            }

            if (suya?.Imputa is { } misma && misma.EsLaDe(ids, reparto))
            {
                lineas.Add(l with { Imputado = misma });
                continue;
            }

            var imputados = new List<AlbaranImputado>(ids.Count);
            foreach (var albaranId in ids)
            {
                if (!leidos.TryGetValue(albaranId, out var albaran))
                {
                    leidos[albaranId] = albaran = await _albaranes.ObtenerAsync(empresaId, albaranId, ct).ConfigureAwait(false);
                }

                var peso = PesoDe(albaran, reparto);
                if (peso.EsFallo)
                {
                    return Fallo(peso.Error);
                }

                imputados.Add(new AlbaranImputado(albaranId, albaran!.NumeroCompleto, albaran.Fecha, peso.Valor));
            }

            if (imputados.Sum(a => a.Peso) == 0m)
            {
                return Fallo(Error.Validacion("gasto.reparto_sin_datos", $"Los albaranes de «{l.Descripcion}» suman cero en ese reparto: indica otro."));
            }

            lineas.Add(l with { Imputado = new ImputacionCoste(reparto, imputados.OrderBy(a => a.Fecha).ThenBy(a => a.Numero, StringComparer.Ordinal).ToList()) });
        }

        return Resultado.Ok(factura with { Lineas = lineas });
    }

    private static Error? NoSePuede(LineaFacturaCompraComando l, LineaGastoDto? suya, List<Guid> albaranes, RepartoCargo reparto) =>
        l.Suplido ? Error.Validacion("gasto.imputacion_no_valida", $"«{l.Descripcion}» es un suplido: no se puede imputar al coste de una mercancía.")
        : OrigenesDeFacturaCompra.ConOrigen(l) || suya?.Origen is not null ? Error.Validacion("gasto.imputacion_no_valida", $"«{l.Descripcion}» ya es de un albarán o de un pedido: su coste es de esa mercancía.")
        : (l.Liquida?.Count ?? suya?.Liquida.Count ?? 0) > 0 ? Error.Validacion("gasto.imputacion_no_valida", $"«{l.Descripcion}» liquida conceptos adicionales de otros documentos: su coste ya es de ellos.")
        : !Enum.IsDefined(reparto) ? Error.Validacion("gasto.imputacion_no_valida", $"El reparto de «{l.Descripcion}» no es válido.")
        : albaranes.Count > Maximo ? Error.Validacion("gasto.imputacion_no_valida", $"Una línea se puede imputar a {Maximo} albaranes como máximo.")
        : null;

    private static Resultado<decimal> PesoDe(AlbaranCompra? albaran, RepartoCargo reparto)
    {
        if (albaran is null)
        {
            return Resultado.Fallo<decimal>(Error.Validacion("gasto.imputacion_desconocida", "Uno de los albaranes de compra a los que se imputa un gasto no existe."));
        }

        if (albaran.Estado == EstadoAlbaranCompra.Anulado)
        {
            return Resultado.Fallo<decimal>(Error.Conflicto("albaran.anulado", $"El albarán {albaran.NumeroCompleto} está anulado: no se le puede imputar ningún gasto."));
        }

        var articulos = albaran.Lineas.Where(l => l.ProductoId is not null).ToList();
        if (articulos.Count == 0)
        {
            return Resultado.Fallo<decimal>(Error.Validacion("gasto.imputacion_sin_articulos", $"El albarán {albaran.NumeroCompleto} no tiene artículos: no hay mercancía a la que imputar el gasto."));
        }

        var peso = 0m;
        foreach (var l in articulos)
        {
            if (AjustesDeCoste.Peso(l, reparto, albaran.Cambio) is not { } suyo)
            {
                return Resultado.Fallo<decimal>(Error.Validacion("gasto.reparto_sin_datos", reparto == RepartoCargo.PorImporte
                    ? $"«{l.Descripcion}» no tiene precio en el albarán {albaran.NumeroCompleto}: indícalo o reparte el gasto por kilos, unidades o bultos."
                    : $"«{l.Descripcion}», del albarán {albaran.NumeroCompleto}, no tiene el peso o los bultos en su ficha: indícalos o reparte el gasto por importe o por unidades."));
            }

            peso += suyo;
        }

        return Resultado.Ok(peso);
    }

    private static Resultado<RegistrarGastoComando> Fallo(Error error) => Resultado.Fallo<RegistrarGastoComando>(error);
}
