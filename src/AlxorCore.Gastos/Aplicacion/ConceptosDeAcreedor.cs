using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Gastos.Aplicacion;

/// <summary>El concepto adicional de una venta o de una compra que liquida una línea de la factura de su acreedor.</summary>
/// <param name="Fecha">La de su documento.</param>
public sealed record ConceptoALiquidar(OrigenConceptoAcreedor Origen, Guid DocumentoId, DateOnly Fecha, string Concepto, DestinoCargo Destino)
{
    internal static ConceptoALiquidar De(ConceptoLiquidado c) => new(c.Origen, c.DocumentoId, c.Fecha, c.Concepto, c.Destino);
}

/// <summary>Una factura de compra que liquida un concepto.</summary>
public sealed record FacturaQueLiquida(Guid Id, string Numero);

/// <summary>Lo que un documento de venta o de compra le deja a pagar a un acreedor, y cuánto queda por liquidar. En euros y sin IVA.</summary>
/// <param name="Tercero">El cliente de la venta o el proveedor de la mercancía.</param>
/// <param name="Facturas">Las del acreedor que lo liquidan, enteras o en parte.</param>
public sealed record ConceptoDeAcreedor(OrigenConceptoAcreedor Origen, Guid DocumentoId, string Documento, DateOnly Fecha, string Concepto, DestinoCargo Destino, string Tercero, decimal Importe, decimal Pendiente,
    IReadOnlyList<FacturaQueLiquida> Facturas)
{
    /// <summary>De una factura emitida, los albaranes que factura.</summary>
    public IReadOnlyList<Guid> Albaranes { get; init; } = [];
}

/// <summary>Los conceptos adicionales de las ventas y las compras que la empresa le paga a un acreedor.</summary>
public interface IConceptosDeAcreedor
{
    /// <summary>Los de los documentos de esos días, liquidados o no.</summary>
    /// <param name="sinContar">Una factura cuyas liquidaciones no cuentan: la que se está corrigiendo.</param>
    Task<IReadOnlyList<ConceptoDeAcreedor>> ListarAsync(Guid empresaId, Guid acreedorId, DateOnly desde, DateOnly hasta, Guid? sinContar = null, CancellationToken ct = default);
}

/// <summary>Un concepto que una factura de compra liquida.</summary>
public sealed record LiquidacionDeConcepto(Guid AcreedorId, ConceptoLiquidado Concepto, FacturaQueLiquida Factura);

/// <summary>Los conceptos de acreedores que ya están en una factura de compra.</summary>
public interface IConsultaConceptosLiquidados
{
    /// <summary>Los de esos documentos, sean la factura o los albaranes que factura. Una factura de compra anulada no liquida nada.</summary>
    /// <param name="acreedorId">Null = los de todos.</param>
    Task<IReadOnlyList<LiquidacionDeConcepto>> ListarAsync(Guid empresaId, Guid? acreedorId, IReadOnlyCollection<Guid> documentos, CancellationToken ct = default);
}

/// <summary>Las facturas de compra que cuentan en el coste de una mercancía sin facturarla.</summary>
public interface IConsultaFacturasEnElCoste
{
    /// <summary>Las que liquidan un concepto adicional de ese albarán de compra o le imputan una de sus líneas. Sin las anuladas.</summary>
    Task<IReadOnlyList<Guid>> DelAlbaranAsync(Guid empresaId, Guid albaranId, CancellationToken ct = default);
}

/// <summary>Comprueba los conceptos que liquida una factura de compra: son de su acreedor y están pendientes.</summary>
public sealed class ConceptosEnFacturaCompra
{
    private readonly IConceptosDeAcreedor _conceptos;
    private readonly IReloj _reloj;

    public ConceptosEnFacturaCompra(IConceptosDeAcreedor conceptos, IReloj reloj) => (_conceptos, _reloj) = (conceptos, reloj);

    /// <param name="actual">La factura que se corrige: lo que ya liquida se queda como está. Null = una nueva.</param>
    internal async Task<Resultado<IReadOnlyList<LineaFacturaCompraComando>>> ResolverAsync(Guid empresaId, Guid? acreedorId, IReadOnlyList<LineaFacturaCompraComando> lineas, Gasto? actual, CancellationToken ct)
    {
        var pedidos = lineas.SelectMany(l => l.Liquida ?? []).ToList();
        if (pedidos.Count == 0)
        {
            return Resultado.Ok(lineas);
        }

        if (acreedorId is not { } acreedor)
        {
            return Fallo(Error.Validacion("gasto.concepto_sin_acreedor", "Para liquidar conceptos adicionales, la factura ha de ser de un proveedor con ficha."));
        }

        if (lineas.Any(l => l.Liquida is { Count: > 0 } && l.Origen is not null))
        {
            return Fallo(Error.Validacion("gasto.concepto_con_origen", "Una línea que factura un albarán o un pedido no puede liquidar también conceptos adicionales."));
        }

        if (pedidos.GroupBy(Clave).FirstOrDefault(g => g.Count() > 1) is { } repetido)
        {
            return Fallo(Error.Validacion("gasto.concepto_repetido", $"«{repetido.Key.Concepto}» está dos veces en la factura para el mismo documento."));
        }

        var suyos = actual?.ProveedorId != acreedor ? [] : actual.Lineas.SelectMany(l => l.Liquida).DistinctBy(c => Clave(ConceptoALiquidar.De(c))).ToDictionary(c => Clave(ConceptoALiquidar.De(c)));
        var nuevos = pedidos.Where(p => !suyos.ContainsKey(Clave(p))).ToList();
        var deEl = nuevos.Count == 0 ? []
            : (await _conceptos.ListarAsync(empresaId, acreedor, nuevos.Min(p => p.Fecha), nuevos.Max(p => p.Fecha), actual?.Id, ct).ConfigureAwait(false))
                .ToDictionary(c => (c.Origen, c.DocumentoId, c.Concepto, c.Destino));
        foreach (var p in nuevos)
        {
            if (!deEl.TryGetValue(Clave(p), out var c))
            {
                return Fallo(Error.Validacion("gasto.concepto_desconocido", $"«{p.Concepto}» no es un concepto pendiente de este acreedor: actualiza la lista de conceptos e inténtalo de nuevo."));
            }

            if (c.Pendiente == 0m)
            {
                return Fallo(Error.Conflicto("gasto.concepto_liquidado", $"«{c.Concepto}», de {c.Documento}, ya está liquidado en la factura {string.Join(", ", c.Facturas.Select(f => f.Numero))}."));
            }
        }

        var ahora = _reloj.AhoraUtc;
        return Resultado.Ok<IReadOnlyList<LineaFacturaCompraComando>>(lineas.Select(l => l.Liquida is not { Count: > 0 } suyas ? l : l with
        {
            Liquidados = suyas.Select(p => suyos.GetValueOrDefault(Clave(p)) ?? De(deEl[Clave(p)], ahora)).ToList(),
        }).ToList());
    }

    private static ConceptoLiquidado De(ConceptoDeAcreedor c, DateTimeOffset ahora) => new(c.Origen, c.DocumentoId, c.Documento, c.Fecha, c.Concepto, c.Destino, c.Pendiente, ahora) { Albaranes = c.Albaranes };

    private static (OrigenConceptoAcreedor Origen, Guid DocumentoId, string Concepto, DestinoCargo Destino) Clave(ConceptoALiquidar c) => (c.Origen, c.DocumentoId, c.Concepto, c.Destino);

    private static Resultado<IReadOnlyList<LineaFacturaCompraComando>> Fallo(Error error) => Resultado.Fallo<IReadOnlyList<LineaFacturaCompraComando>>(error);
}
