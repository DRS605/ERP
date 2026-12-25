using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Compras.Dominio;

/// <summary>Un concepto adicional como ha de quedar en un pedido o en un albarán de compra.</summary>
/// <param name="Id">El que ya tenía el documento. Null = se añade.</param>
/// <param name="Datos">Con el identificador de su línea, si es de una sola.</param>
public sealed record DatosConceptoCompra(Guid? Id, DatosCargo Datos);

/// <summary>
/// Un concepto adicional de un pedido o de un albarán de compra: portes, envases, seguro, descuento de campaña… Los que entran en el precio o en el coste ya están
/// repartidos en las líneas; los que van aparte son una línea más de la factura del proveedor, con su IVA.
/// </summary>
public sealed class ConceptoDeCompra
{
    private ConceptoDeCompra()
    {
        Concepto = null!;
        CodigoIva = null!;
    }

    internal ConceptoDeCompra(int orden, DatosCargo datos)
    {
        Id = Guid.NewGuid();
        Concepto = null!;
        CodigoIva = null!;
        Cambiar(orden, datos);
    }

    public Guid Id { get; private set; }

    /// <summary>Su puesto entre los del documento (1, 2, 3…): el orden en que se aplican.</summary>
    public int Orden { get; private set; }

    public string Concepto { get; private set; }

    /// <summary>El importe, el tanto por ciento o lo que se cobra por cada kilo, unidad, bulto o palé. Nunca negativo.</summary>
    public decimal Valor { get; private set; }

    public string CodigoIva { get; private set; }

    public CalculoCargo Calculo { get; private set; }

    /// <summary>Resta en lugar de sumar.</summary>
    public bool EsAbono { get; private set; }

    public DestinoCargo Destino { get; private set; }

    public RepartoCargo Reparto { get; private set; }

    public BaseCargo Base { get; private set; }

    /// <summary>Lo puso la empresa, no quien hizo el documento.</summary>
    public bool PorDefecto { get; private set; }

    /// <summary>La cuenta de gasto de su línea en la factura. Null = la que digan las reglas de contabilización.</summary>
    public string? CuentaContable { get; private set; }

    /// <summary>Si lo factura otro, quién: el transportista, la aseguradora, un agente de aduanas…</summary>
    public Guid? AcreedorId { get; private set; }

    public string? AcreedorNombre { get; private set; }

    /// <summary>Va aparte, pero es parte de lo que cuesta la mercancía.</summary>
    public bool EnCoste { get; private set; }

    /// <summary>La línea sobre la que se calcula. Null = todo el documento.</summary>
    public Guid? LineaId { get; private set; }

    public DatosCargo Datos() => new(Concepto, Valor, CodigoIva, Calculo, EsAbono, Destino, Reparto, Base, PorDefecto)
    {
        LineaId = LineaId,
        Detalle = new DetalleCargo(CuentaContable, AcreedorId is { } id ? new AcreedorCargo(id, AcreedorNombre ?? string.Empty) : null) { EnCoste = EnCoste },
    };

    internal void Cambiar(int orden, DatosCargo datos)
    {
        Orden = orden;
        (Concepto, Valor, CodigoIva, Calculo, EsAbono, Destino, Reparto, Base, PorDefecto) = datos;
        (CuentaContable, AcreedorId, AcreedorNombre, EnCoste) = (datos.Detalle.Cuenta, datos.Detalle.Acreedor?.Id, datos.Detalle.Acreedor?.Nombre, datos.Detalle.EnCoste);
        LineaId = datos.LineaId;
    }
}

/// <summary>Lo que un concepto adicional que va aparte suma a una factura.</summary>
public sealed record ConceptoAFacturarCompra(ConceptoDeCompra Concepto, CargoAparte Calculado)
{
    public decimal Importe => Calculado.Importe;
}

/// <summary>Las reglas de los conceptos adicionales de un pedido de compra.</summary>
public static class ConceptosDePedido
{
    /// <summary>Lo que no se puede poner en una compra: lo que se paga por cuenta de otro no es del pedido, sino de su factura.</summary>
    public static Error? NoEsDeCompra(DatosCargo datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return datos.EsSuplido ? Error.Validacion("cargo.suplido_compra", $"«{datos.Concepto}» no puede ser un suplido en un pedido ni en un albarán de compra: se registra con la factura del proveedor.") : null;
    }

    /// <summary>
    /// Reparte en las líneas los conceptos que entran en su precio o en su coste. Con algo recibido, un importe fijo ya repartido se queda como estaba:
    /// en lo recibido no se puede volver a repartir.
    /// </summary>
    /// <param name="lineas">Con su precio sin conceptos y sin ninguno repartido.</param>
    /// <param name="actual">El pedido que se cambia. Null si es nuevo o un albarán: en él se reparte todo de nuevo.</param>
    public static Resultado<(IReadOnlyList<DatosLineaCompra> Lineas, IReadOnlyList<string> Avisos)> Repartir(IReadOnlyList<DatosLineaCompra> lineas, IReadOnlyList<DatosConceptoCompra> conceptos,
        PedidoCompra? actual)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(conceptos);
        if ((conceptos.Select(c => NoEsDeCompra(c.Datos)).FirstOrDefault(e => e is not null) ?? actual?.NoAdmiteConceptos(conceptos)) is { } noVale)
        {
            return Resultado.Fallo<(IReadOnlyList<DatosLineaCompra>, IReadOnlyList<string>)>(noVale);
        }

        var suyas = actual?.Lineas.ToDictionary(l => l.Id) ?? [];
        var puestos = actual?.Conceptos.ToDictionary(c => c.Id, c => c.Orden) ?? [];

        // De los que ya tenía el pedido, el puesto que ocupaban y el que ocupan ahora; y cuáles son importes que ya se han repartido.
        var queSiguen = conceptos.Select((c, i) => (c.Id, c.Datos, Orden: i + 1)).Where(c => actual is not null && c.Id is not null).ToList();
        var ahora = queSiguen.ToDictionary(c => puestos[c.Id!.Value], c => c.Orden);
        var fijados = queSiguen.Where(c => c.Datos.EsFijo && actual!.YaEnMercancia(c.Datos)).Select(c => c.Orden).ToHashSet();
        var porRepartir = conceptos.Select((c, i) => fijados.Contains(i + 1) ? c.Datos with { Valor = 0m } : c.Datos).ToList();
        var paraRepartir = lineas.Select(l => l.ParaConceptos()).ToList();
        var repartidos = CalculoCargos.RepartirCompra(paraRepartir, porRepartir);
        if (repartidos.EsFallo)
        {
            return Resultado.Fallo<(IReadOnlyList<DatosLineaCompra>, IReadOnlyList<string>)>(repartidos.Error);
        }

        var avisos = repartidos.Valor.Avisos.ToList();
        foreach (var c in conceptos.Select(c => c.Datos))
        {
            if (CalculoCargos.FaltaParaAparte(c, paraRepartir) is not { } falta)
            {
                continue;
            }

            if (!c.PorDefecto)
            {
                return Resultado.Fallo<(IReadOnlyList<DatosLineaCompra>, IReadOnlyList<string>)>(Error.Validacion("cargo.falta_medida", falta));
            }

            avisos.Add($"{falta} No se ha aplicado.");
        }

        var quedan = lineas.Select((l, i) =>
        {
            // Lo recibido o facturado se queda exactamente como estaba.
            var suya = l.LineaId is { } id ? suyas.GetValueOrDefault(id) : null;
            var deAntes = (suya?.Conceptos ?? []).Where(c => ahora.ContainsKey(c.Orden)).Select(c => c with { Orden = ahora[c.Orden] });
            var suyos = (suya is { ConMovimiento: true } ? deAntes : deAntes.Where(c => fijados.Contains(c.Orden)).Concat(repartidos.Valor.PorLinea[i])).OrderBy(c => c.Orden).ToList();
            return suyos.Count == 0 ? l : l with { Precio = l.Precio + CalculoCargos.EnElPrecio(suyos), Conceptos = suyos };
        }).ToList();
        return Resultado.Ok<(IReadOnlyList<DatosLineaCompra> Lineas, IReadOnlyList<string> Avisos)>((quedan, avisos));
    }

    /// <summary>De los que se añaden, los que la empresa pone siempre y en este pedido no suman nada: porque no lleva mercancía, porque falta lo que pesa…</summary>
    /// <param name="lineas">Con los conceptos ya repartidos.</param>
    public static IReadOnlyList<DatosConceptoCompra> QueNoSuman(IReadOnlyList<DatosConceptoCompra> conceptos, IReadOnlyList<DatosLineaCompra> lineas)
    {
        ArgumentNullException.ThrowIfNull(conceptos);
        ArgumentNullException.ThrowIfNull(lineas);
        var enLineas = lineas.SelectMany(l => l.Conceptos).Select(c => c.Orden).ToHashSet();
        var aparte = CalculoCargos.Aparte(conceptos.Select(c => c.Datos).ToList(), lineas.Select(l => l.ParaConceptos()).ToList()).Where(c => c.Importe != 0m).Select(c => c.Orden).ToHashSet();
        return conceptos.Where((c, i) => c is { Id: null, Datos.PorDefecto: true } && !enLineas.Contains(i + 1) && !aparte.Contains(i + 1)).ToList();
    }
}
