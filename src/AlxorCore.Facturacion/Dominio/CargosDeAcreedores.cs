using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Lo que hay que pagarle a un acreedor por un cargo de un documento de venta, en euros y sin IVA.</summary>
/// <param name="Importe">Negativo si es un abono o si una rectificativa lo quita.</param>
public sealed record ImporteDeAcreedor(AcreedorCargo Acreedor, string Concepto, DestinoCargo Destino, decimal Importe);

/// <summary>Lo que los cargos de los documentos de venta le dejan a pagar a la empresa: los portes al transportista, el seguro a la aseguradora…</summary>
public static class CargosDeAcreedores
{
    /// <summary>Los de una factura: los que van en una línea suya, los que van dentro del precio o del coste de la mercancía y los suplidos.</summary>
    public static IReadOnlyList<ImporteDeAcreedor> De(Factura factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return Juntar(factura.Lineas.SelectMany(l => DeLinea(l.Cargos, l.Cantidad, l.PorcentajeDescuento, factura.Moneda)
            .Concat(l.AcreedorId is { } id ? [new ImporteDeAcreedor(new AcreedorCargo(id, l.AcreedorNombre ?? string.Empty), l.Descripcion, DestinoCargo.Aparte, l.Base)] : []))
            .Concat(factura.Suplidos.Where(s => s.AcreedorId is not null)
                .Select(s => new ImporteDeAcreedor(new AcreedorCargo(s.AcreedorId!.Value, s.AcreedorNombre ?? string.Empty), s.Concepto, DestinoCargo.Suplido, s.Importe))));
    }

    /// <summary>
    /// Los de lo entregado y sin facturar, por albarán: los suyos y los que le tocan de sus pedidos y presupuestos. De lo que se cerró sin factura solo
    /// queda lo que cuesta, que se debe aunque no se cobre.
    /// </summary>
    public static IReadOnlyList<(AlbaranVenta Albaran, IReadOnlyList<ImporteDeAcreedor> Importes)> SinFacturar(IEnumerable<AlbaranVenta> albaranes, DocumentosDeEntregas documentos)
    {
        ArgumentNullException.ThrowIfNull(albaranes);
        ArgumentNullException.ThrowIfNull(documentos);
        var conFijos = new HashSet<Guid>();
        var resultado = new List<(AlbaranVenta, IReadOnlyList<ImporteDeAcreedor>)>();
        foreach (var a in albaranes.Where(a => a.AdmiteFactura || a.Estado == EstadoAlbaranVenta.SinFactura).OrderBy(a => a.Fecha).ThenBy(a => a.Numero))
        {
            var pendientes = a.Lineas.Where(l => l.PendienteFacturar > 0m).Select(l => new EntregaAFacturar(a, l, l.PendienteFacturar)).ToList();
            var importes = pendientes.SelectMany(p => DeLinea(p.Linea.Cargos, p.Cantidad, p.Linea.PorcentajeDescuento, a.Moneda)).Where(i => a.AdmiteFactura || i.Destino == DestinoCargo.SoloCoste);
            if (a.AdmiteFactura)
            {
                // Los de importe fijo de un pedido van con el primer albarán suyo que se facture.
                var aparte = documentos.Repartir(pendientes).SelectMany(d => d.Documento.CargosDe(d.Entregas.Select(e => e.ParaCargos(d.Documento)).ToList(), c => conFijos.Add(c.Id)))
                    .Concat(a.CargosDe(a.ParaCargosPendientes())).ToList();
                importes = importes.Concat(aparte.Where(c => c.Cargo.Detalle.Acreedor is not null)
                    .Select(c => new ImporteDeAcreedor(c.Cargo.Detalle.Acreedor!, c.ConceptoConMedida, c.Cargo.Destino, a.Moneda.AEuros(c.Importe))));
            }

            if (Juntar(importes) is { Count: > 0 } suyos)
            {
                resultado.Add((a, suyos));
            }
        }

        return resultado;
    }

    /// <summary>Los que lleva una línea dentro del precio, con el descuento de la línea, o en su coste.</summary>
    private static IEnumerable<ImporteDeAcreedor> DeLinea(IEnumerable<CargoDeLinea> cargos, decimal cantidad, decimal descuento, MonedaDocumento moneda) =>
        cargos.Where(c => c.Acreedor is not null).Select(c => new ImporteDeAcreedor(c.Acreedor!, c.Concepto, c.Destino,
            moneda.AEuros(Redondeo.Dos(cantidad * c.PorUnidad * (c.Destino == DestinoCargo.EnElPrecio ? 1m - (descuento / 100m) : 1m)))));

    /// <summary>Uno por acreedor, concepto y destino: un cargo se reparte entre todas las líneas.</summary>
    private static List<ImporteDeAcreedor> Juntar(IEnumerable<ImporteDeAcreedor> importes) =>
        importes.GroupBy(i => (i.Acreedor.Id, i.Concepto, i.Destino)).Select(g => g.First() with { Importe = g.Sum(i => i.Importe) }).Where(i => i.Importe != 0m).ToList();
}
