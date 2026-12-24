using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Imputa una factura, un ticket o una rectificativa a sus centros de coste.</summary>
internal static class CentrosFactura
{
    /// <summary>La lleva al centro indicado (ya comprobado) o, sin él, la reparte entre los de sus artículos.</summary>
    public static async Task FijarAsync(Guid empresaId, Factura factura, Guid? indicado, ImputacionCentros? centros, CancellationToken ct) =>
        factura.EstablecerCentros(centros is null
            ? new CentrosDeDocumento(indicado, [])
            : await centros.ResolverAsync(empresaId, indicado, DocumentoContableVenta.Lineas(factura), factura.BaseImponible, ct).ConfigureAwait(false));
}

/// <summary>Lo que Contabilidad necesita de una factura, un ticket, una rectificativa o un albarán de venta.</summary>
internal static class DocumentoContableVenta
{
    /// <param name="datos">
    /// Las líneas con las que se emitió la factura, en su orden: de ellas sale lo ya entregado con albarán de cada una
    /// (también de las que no son de un artículo, que no guardan esa cantidad porque no mueven almacén).
    /// </param>
    public static DocumentoContabilizable DeFactura(Factura f, string origen, Guid? clienteId, string? tipoCliente, IReadOnlyList<NuevaLinea>? datos = null) => new(
        SentidoContable.Venta, origen, f.Id, f.NumeroCompleto, clienteId, f.ClienteNombre, f.FechaEmision,
        f.BaseImponible, CodigoIva(f), f.CuotaIva, f.PorcentajeIrpf, f.RetencionIrpf, f.Total, TipoTercero: tipoCliente,
        CuotaRecargo: f.RecargoTotal, Lineas: RepartoContable.Agrupar(Reparto(f, datos)), CuotaIgic: CuotaIgic(f))
    {
        Suplidos = Suplidos(f, 1m).ToList(),
    };

    private static IEnumerable<SuplidoContabilizable> Suplidos(Factura f, decimal signo) => f.Suplidos.Select(s => new SuplidoContabilizable(s.CuentaContable, s.Concepto, signo * s.Importe));

    /// <summary>La diferencia rectificativa − original, artículo a artículo; null si no cambia ningún importe.</summary>
    public static DocumentoContabilizable? DeRectificativa(Factura r, Factura original, string? tipoCliente)
    {
        var baseImponible = r.BaseImponible - original.BaseImponible;
        var cuotaIva = r.CuotaIva - original.CuotaIva;
        var recargo = r.RecargoTotal - original.RecargoTotal;
        var retencion = r.RetencionIrpf - original.RetencionIrpf;
        var total = r.Total - original.Total;
        var lineas = RepartoContable.Diferencia(Reparto(r), Reparto(original));
        var suplidos = Suplidos(r, 1m).Concat(Suplidos(original, -1m)).GroupBy(s => (s.Cuenta, s.Concepto)).Select(g => g.First() with { Importe = g.Sum(s => s.Importe) }).Where(s => s.Importe != 0m).ToList();
        if (baseImponible == 0m && cuotaIva == 0m && recargo == 0m && retencion == 0m && total == 0m && lineas.Count == 0 && suplidos.Count == 0)
        {
            return null;
        }

        return new DocumentoContabilizable(
            SentidoContable.Venta, OrigenesContabilizacion.FacturaVenta, r.Id,
            $"{r.NumeroCompleto} (rect. {original.NumeroCompleto})", r.ClienteId, r.ClienteNombre, r.FechaEmision,
            baseImponible, CodigoIva(r), cuotaIva, r.PorcentajeIrpf, retencion, total, TipoTercero: tipoCliente,
            CuotaRecargo: recargo, Lineas: lineas, CuotaIgic: CuotaIgic(r) - CuotaIgic(original))
        {
            Suplidos = suplidos,
        };
    }

    /// <summary>Una rectificativa que solo lleva lo que cambia: el asiento de su factura, con las que corrige. Null si no cambia ningún importe.</summary>
    public static DocumentoContabilizable? DeDiferencias(Factura r, string? tipoCliente)
    {
        var documento = DeFactura(r, OrigenesContabilizacion.FacturaVenta, r.ClienteId, tipoCliente) with { Referencia = $"{r.NumeroCompleto} (rect. {Corregidas(r)})" };
        return documento is { BaseImponible: 0m, CuotaIva: 0m, CuotaRecargo: 0m, RetencionIrpf: 0m, Total: 0m, Lineas: null or { Count: 0 }, Suplidos.Count: 0 } ? null : documento;
    }

    /// <summary>Una rectificativa que recupera el IVA de un impago, o lo vuelve a repercutir: solo el impuesto contra el cliente. La venta y lo que debe de ella siguen igual.</summary>
    public static DocumentoContabilizable DeImpago(Factura r, string? tipoCliente) => new(
        SentidoContable.Venta, OrigenesContabilizacion.FacturaVenta, r.Id, $"{r.NumeroCompleto} ({(r.VuelveARepercutirId is null ? "IVA recuperado" : "IVA repercutido de nuevo")} de {Corregidas(r)})",
        r.ClienteId, r.ClienteNombre, r.FechaEmision, 0m, CodigoIva(r), r.CuotaIva, 0m, 0m, r.CuotaIva + r.RecargoTotal, TipoTercero: tipoCliente, CuotaRecargo: r.RecargoTotal);

    private static string Corregidas(Factura r) => r.Rectificadas.Count <= 3 ? string.Join(", ", r.Rectificadas.Select(f => f.Numero))
        : $"{string.Join(", ", r.Rectificadas.Take(2).Select(f => f.Numero))} y {r.Rectificadas.Count - 2} más";

    /// <summary>
    /// El albarán, valorado línea a línea con sus precios; null si no tiene importe. Cada línea se redondea como lo hará la factura, para que esta regularice el
    /// mismo importe. En euros, al cambio del albarán. De uno cerrado sin facturar solo cuenta lo que se facturó; de uno anulado, nada, y de los
    /// demás, tampoco lo que el cliente devolvió antes de facturárselo.
    /// </summary>
    /// <param name="impuestoIncluido">El precio lleva dentro el impuesto de los envases de plástico: esa parte no es ingreso.</param>
    public static DocumentoContabilizable? DeAlbaran(AlbaranVenta albaran, bool impuestoIncluido, string? tipoCliente)
    {
        if (albaran.Estado is EstadoAlbaranVenta.Anulado)
        {
            return null;
        }

        var lineas = albaran.Lineas
            .Select(l => (Linea: l, Cantidad: albaran.Estado is EstadoAlbaranVenta.SinFactura ? l.CantidadFacturada : l.Cantidad - l.CantidadDescontada))
            .Select(x => (x.Linea, Importe: albaran.Moneda.AEuros(x.Linea.BaseDe(x.Cantidad)), Impuesto: impuestoIncluido ? PlasticoDocumento.CuotaRepercutida(x.Linea.Plastico, x.Cantidad) : 0m))
            .Where(x => x.Importe > 0m).ToList();
        var total = lineas.Sum(l => l.Importe);
        return total <= 0m
            ? null
            : new DocumentoContabilizable(
                SentidoContable.Venta, OrigenesContabilizacion.AlbaranVenta, albaran.ContableId, albaran.NumeroCompleto,
                albaran.PagadorId, albaran.PagadorNombre, albaran.Fecha, total, lineas[0].Linea.CodigoIva, 0m, 0m, 0m, total, TipoTercero: tipoCliente,
                Lineas: RepartoContable.Agrupar(lineas.SelectMany(l => SinImpuesto(l.Linea.ProductoId, l.Importe, 0m, l.Impuesto, 0m))));
    }

    /// <summary>La base de la factura línea a línea, con su artículo.</summary>
    /// <param name="cuales">Null = todas.</param>
    public static IReadOnlyList<LineaContabilizable> Lineas(Factura f, Func<LineaFactura, bool>? cuales = null) => Reparto(f, cuales: cuales).ToList();

    private static string CodigoIva(Factura f) => f.Lineas.Count > 0 ? f.Lineas[0].CodigoIva : Impuesto.IvaGeneral.Codigo;

    private static decimal CuotaIgic(Factura f) => f.Lineas.Where(l => Impuesto.EsIgic(l.CodigoIva)).Sum(l => l.CuotaIva);

    // Un abono, un descuento de documento o el pronto pago son líneas sin artículo y en negativo. Uno con su propia cuenta no rebaja las demás: va a ella. Los
    // conceptos de una sola línea son más o menos importe de ella, sin contar como una devolución; con su propia cuenta, van a esa y al centro de su artículo.
    // Si el impuesto de los envases de plástico no va en su línea, lo que se repercute está dentro del precio de cada artículo.
    private static IEnumerable<LineaContabilizable> Reparto(Factura f, IReadOnlyList<NuevaLinea>? datos = null, Func<LineaFactura, bool>? cuales = null)
    {
        // Una rectificativa puede corregir unas facturas que lo llevaban en su línea y otras que no.
        var conLinea = f.Lineas.Where(l => l.EsImpuestoPlastico).Select(l => l.RectificaFacturaId).ToHashSet();
        var porId = f.Lineas.ToDictionary(l => l.Id);
        LineaFactura? Suya(LineaFactura l) => l.CargoDeLineaId is { } de ? porId.GetValueOrDefault(de) : null;
        var conceptos = f.Lineas.Where(l => l.CuentaContable is null && Suya(l) is not null).ToLookup(l => l.CargoDeLineaId!.Value, l => l.Base);
        return f.Lineas.SelectMany((l, i) =>
        {
            if (cuales?.Invoke(l) == false)
            {
                return [];
            }

            var aparte = f.MetodoRectificacion == MetodoRectificacion.Diferencias ? conLinea.Contains(l.RectificaFacturaId) : conLinea.Count > 0;
            if (l.EsImpuestoPlastico)
            {
                return [new LineaContabilizable(null, l.Base, Impuesto: true)];
            }

            if (Suya(l) is { } suya)
            {
                return l.CuentaContable is null ? [] : [new LineaContabilizable(suya.ProductoId, l.Base) { Cuenta = l.CuentaContable }];
            }

            var importe = l.Base + conceptos[l.Id].Sum();

            var dato = datos is not null && i < datos.Count ? datos[i] : null;
            var entregada = dato?.CantidadEntregada ?? 0m;
            var reconocida = Reconocida(l, entregada, dato?.Origen?.Albaran?.Tasa ?? f.Cambio);
            return aparte || l.ProductoId is null
                ? [new LineaContabilizable(l.ProductoId, importe, reconocida, Descuento: l is { ProductoId: null, CuentaContable: null, PrecioUnitario: < 0m }) { Cuenta = l.CuentaContable }]
                : SinImpuesto(l.ProductoId, importe, reconocida, PlasticoDocumento.CuotaRepercutida(l.Plastico, l.Cantidad), PlasticoDocumento.CuotaRepercutida(l.Plastico, entregada));
        });
    }

    /// <summary>La base de una línea y, si lleva dentro el impuesto de los envases, la parte que es impuesto.</summary>
    private static IEnumerable<LineaContabilizable> SinImpuesto(Guid? productoId, decimal importe, decimal reconocida, decimal impuesto, decimal impuestoReconocido)
    {
        var suyo = Math.Clamp(impuesto, Math.Min(0m, importe), Math.Max(0m, importe));
        if (suyo == 0m)
        {
            return [new LineaContabilizable(productoId, importe, reconocida)];
        }

        var yaReconocido = reconocida <= 0m ? 0m : Math.Min(suyo, Math.Min(impuestoReconocido, reconocida));
        return [new LineaContabilizable(productoId, importe - suyo, reconocida - yaReconocido), new LineaContabilizable(null, suyo, yaReconocido, Impuesto: true)];
    }

    /// <summary>Lo que se contó al entregarlo. En otra moneda, al cambio del albarán: puede ser algo más que la base de la línea, si el de la factura es menor.</summary>
    private static decimal Reconocida(LineaFactura l, decimal entregada, decimal tasa)
    {
        if (entregada <= 0m || l.Base <= 0m)
        {
            return 0m;
        }

        var importe = Math.Min(l.BaseDocumento, Redondeo.Dos(entregada * l.PrecioDocumento * (1m - (l.PorcentajeDescuento / 100m))));
        return l.BaseDivisa is null ? importe : Redondeo.Dos(importe * tasa);
    }
}
