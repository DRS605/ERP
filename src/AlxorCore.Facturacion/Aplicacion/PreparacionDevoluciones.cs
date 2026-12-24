using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Lo que se devuelve, con sus líneas resueltas: todas del mismo cliente, facturadas al mismo y en la misma moneda.</summary>
/// <param name="UltimaEntrega">El último día en que se entregó algo de ello.</param>
internal sealed record DevolucionPreparada(Guid? ClienteId, string ClienteNombre, Guid? PagadorId, string? PagadorNombre, MonedaDocumento Moneda, IReadOnlyList<NuevaLineaDevolucion> Lineas, DateOnly UltimaEntrega);

/// <summary>Algo que se puede devolver, y quién lo recibió.</summary>
internal sealed record DevolvibleDe(Guid? ClienteId, string ClienteNombre, LineaDevolvible Linea);

/// <summary>Lo que se puede devolver y lo que lleva cada línea de una devolución: de dónde sale, a qué precio se vendió y adónde va.</summary>
public sealed class PreparacionDevoluciones
{
    private readonly OrigenesDeDevolucion _origenes;
    private readonly IConsultaDevolucionesVenta _consulta;
    private readonly GestionMotivosIncidencia _motivos;
    private readonly IConsultaProductos _productos;
    private readonly IConsultaClientes _clientes;
    private readonly ObtenerAlbaranVenta _albaranes;
    private readonly IStockVentas _stock;
    private readonly IReloj _reloj;

    public PreparacionDevoluciones(OrigenesDeDevolucion origenes, IConsultaDevolucionesVenta consulta, GestionMotivosIncidencia motivos, IConsultaProductos productos, IConsultaClientes clientes,
        ObtenerAlbaranVenta albaranes, IStockVentas stock, IReloj reloj)
    {
        _origenes = origenes;
        _consulta = consulta;
        _motivos = motivos;
        _productos = productos;
        _clientes = clientes;
        _albaranes = albaranes;
        _stock = stock;
        _reloj = reloj;
    }

    // ------------------------------------------------------------------------- Lo que se puede devolver

    /// <summary>Lo que se puede devolver de un albarán, de una factura o un ticket, o de lo último que se llevó un cliente.</summary>
    public async Task<Resultado<LoDevolvible>> DevolvibleAsync(Guid empresaId, FiltroDevolvible filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if ((filtro.AlbaranId ?? filtro.FacturaId ?? filtro.ClienteId) is null)
        {
            return Resultado.Fallo<LoDevolvible>(Error.Validacion("devolucion.sin_origen", "Di de qué cliente o de qué documento es lo que se devuelve."));
        }

        var texto = string.IsNullOrWhiteSpace(filtro.Texto) ? null : filtro.Texto.Trim();
        var deCliente = filtro.AlbaranId is null && filtro.FacturaId is null;
        var cuales = filtro.AlbaranId is { } albaranId ? new OrigenesPedidos([albaranId], [])
            : filtro.FacturaId is { } facturaId ? new OrigenesPedidos([], [facturaId])
            : await _consulta.EntregasDeClienteAsync(empresaId, filtro.ClienteId!.Value, filtro.Desde, texto, ct).ConfigureAwait(false);
        var documentos = await _origenes.LeerAsync(empresaId, cuales, ct).ConfigureAwait(false);

        // De un albarán, solo lo suyo, aunque su factura lleve también otros. De una factura, también lo de los albaranes que factura.
        var suyos = filtro.FacturaId is null ? documentos.Albaranes.Where(a => cuales.Albaranes.Contains(a.Id)).ToList() : documentos.Albaranes;
        var facturas = cuales.Facturas.Count == 0 ? [] : (await _consulta.CadenaDeFacturasAsync(empresaId, cuales.Facturas, ct).ConfigureAwait(false)).ToHashSet();
        var lineas = suyos.SelectMany(a => a.Lineas.Where(l => l.PrecioUnitario is null or >= 0m).Select(l => new DevolvibleDe(a.ClienteId, a.ClienteNombre, DeAlbaran(documentos, a, l))))
            .Concat(documentos.SinAlbaran().Where(l => facturas.Contains(l.DeOrigen.Id)).Select(l => new DevolvibleDe(Receptor(l).Id, Receptor(l).Nombre, DeFactura(documentos, l))))
            .Where(l => filtro.ClienteId is null || !deCliente || l.ClienteId == filtro.ClienteId).ToList();
        if (filtro.FacturaId is not null)
        {
            // Lo que va en esa factura, no lo demás de sus albaranes.
            var enElla = documentos.Facturas.Lineas.Where(l => facturas.Contains(l.DeOrigen.Id)).SelectMany(l => documentos.Albaranes.Select(a => FacturasDeHoy.LineaDe(a, l.Origen))).OfType<Guid>().ToHashSet();
            lineas = lineas.FindAll(l => l.Linea.LineaAlbaranId is not { } id || enElla.Contains(id));
        }

        var articulos = await _productos.ObtenerVariosAsync(lineas.Select(l => l.Linea.ProductoId).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false);
        var hay = lineas.Where(l => l.Linea.Devolvible > 0m && (l.Linea.ProductoId is not { } id || articulos.GetValueOrDefault(id)?.Tipo != TipoProducto.Servicio) && (!deCliente || Coincide(l.Linea, texto)))
            .OrderByDescending(l => l.Linea.Fecha).ThenByDescending(l => l.Linea.Numero.Length).ThenByDescending(l => l.Linea.Numero, StringComparer.Ordinal).ToList();
        var primera = lineas.FirstOrDefault();
        var clienteId = filtro.ClienteId ?? primera?.ClienteId;
        return Resultado.Ok(new LoDevolvible(clienteId, primera?.ClienteNombre ?? (clienteId is { } c ? (await _clientes.ObtenerAsync(c, ct).ConfigureAwait(false))?.Nombre : null) ?? string.Empty,
            hay.Take(FiltroDevolvible.Maximo).Select(l => l.Linea).ToList(),
            hay.Count > FiltroDevolvible.Maximo || (deCliente && cuales.Albaranes.Count + cuales.Facturas.Count >= FiltroDevolvible.Maximo)));
    }

    /// <summary>Los lotes con los que salió cada línea de un albarán o de una factura.</summary>
    public async Task<IReadOnlyList<LotesDeLinea>> LotesAsync(Guid empresaId, Guid? albaranId, Guid? facturaId, CancellationToken ct = default)
    {
        if (albaranId is { } id)
        {
            var albaran = await _albaranes.EjecutarAsync(empresaId, id, ct).ConfigureAwait(false);
            return albaran.EsFallo ? [] : albaran.Valor.Lineas.Where(l => l.Lotes.Count > 0 && l.Kit is null).Select(l => new LotesDeLinea(l.Id, l.Lotes)).ToList();
        }

        if (facturaId is not { } factura)
        {
            return [];
        }

        var documentos = await _origenes.LeerAsync(empresaId, new OrigenesPedidos([], [factura]), ct).ConfigureAwait(false);
        var lotes = new List<LotesDeLinea>();
        foreach (var linea in documentos.SinAlbaran().Where(l => l.Origen.Kit is null))
        {
            var suyos = await _stock.LotesVendidosAsync(empresaId, _origenes.Entrega(documentos, linea), [linea.Origen.ProductoId!.Value], ct).ConfigureAwait(false);
            if (suyos.Count > 0)
            {
                lotes.Add(new LotesDeLinea(linea.Origen.Id, suyos));
            }
        }

        return lotes;
    }

    private static bool Coincide(LineaDevolvible l, string? texto) => texto is null || TextoPlano.SinAcentos($"{l.Descripcion} {l.Numero} {l.ReferenciaCliente} {string.Join(' ', l.Facturas)}")
        .Contains(TextoPlano.SinAcentos(texto), StringComparison.OrdinalIgnoreCase);

    private static LineaDevolvible DeAlbaran(DocumentosDevueltos documentos, AlbaranVenta a, LineaAlbaranVenta l)
    {
        var maximo = documentos.Maximo(a, l);
        var facturada = documentos.Facturas.De(a, l).Where(f => f.Linea.Cantidad > 0m).ToList();
        return new LineaDevolvible(a.Id, l.Id, null, null, a.NumeroCompleto, false, a.Fecha, l.ProductoId, l.Descripcion, l.ReferenciaCliente, l.Cantidad, l.CantidadDevuelta, maximo,
            Math.Min(maximo, l.Cantidad - l.CantidadFacturada - l.CantidadDescontada), l.PrecioUnitario, l.PorcentajeDescuento, a.Divisa)
        {
            Facturas = facturada.Select(f => f.Factura.Factura.NumeroCompleto).Distinct().ToList(),
            FacturarANombre = a.FacturarANombre,
        };
    }

    private static LineaDevolvible DeFactura(DocumentosDevueltos documentos, LineaFacturada l)
    {
        var (receptor, factura) = (Receptor(l), l.Factura.Factura);
        var maximo = documentos.Maximo(l);
        return new LineaDevolvible(null, null, l.DeOrigen.Id, l.Origen.Id, factura.NumeroCompleto, factura.TipoFactura == TipoFactura.Simplificada, l.DeOrigen.FechaEmision, l.Origen.ProductoId,
            l.Linea.Linea.Descripcion, l.Origen.ReferenciaCliente, l.Linea.Cantidad, l.Linea.Cantidad - maximo, maximo, 0m, l.Linea.Linea.PrecioDocumento, l.Linea.Linea.PorcentajeDescuento, factura.Divisa)
        {
            Facturas = [factura.NumeroCompleto],
            FacturarANombre = receptor.Id == factura.ClienteId ? null : factura.ClienteNombre,
        };
    }

    private static (Guid? Id, string Nombre) Receptor(LineaFacturada l) =>
        l.Origen.EntregadoAId is { } otro ? (otro, l.Origen.EntregadoANombre ?? string.Empty) : (l.Factura.Factura.ClienteId, l.Factura.Factura.ClienteNombre);

    // ------------------------------------------------------------------------- Lo que se devuelve

    internal async Task<Resultado<DevolucionPreparada>> LineasAsync(Guid empresaId, DocumentosDevueltos documentos, IReadOnlyList<LineaDevolverComando> pedidas, MotivoIncidencia motivo,
        IReadOnlyCollection<Guid> motivosDeAntes, CancellationToken ct)
    {
        static Resultado<DevolucionPreparada> No(Error error) => Resultado.Fallo<DevolucionPreparada>(error);
        var lineas = new List<(Guid? ClienteId, string ClienteNombre, Guid? PagadorId, string? PagadorNombre, MonedaDocumento Moneda, DateOnly Entrega, NuevaLineaDevolucion Linea)>();
        foreach (var l in pedidas.Where(l => l.Cantidad != 0m))
        {
            var suyo = motivo;
            if (l.MotivoId is { } otro && otro != Guid.Empty && otro != motivo.Id)
            {
                var elegido = await _motivos.ParaDevolverAsync(otro, motivosDeAntes.Contains(otro) ? otro : null, ct).ConfigureAwait(false);
                if (elegido.EsFallo)
                {
                    return No(elegido.Error);
                }

                suyo = elegido.Valor;
            }

            var (cantidad, destino, propio) = (Math.Round(l.Cantidad, 3, MidpointRounding.AwayFromZero), l.Destino ?? suyo.Destino, suyo.Id == motivo.Id ? null : suyo);
            var facturada = l.LineaFacturaId is { } lineaFactura ? documentos.Facturas.Lineas.FirstOrDefault(f => f.Origen.Id == lineaFactura || f.Linea.Id == lineaFactura) : null;

            // Lo que factura un albarán salió con él: se devuelve de él, y se abona antes de esa factura.
            var lineaAlbaran = l.LineaAlbaranId ?? (facturada is null ? null : documentos.Albaranes.Select(a => FacturasDeHoy.LineaDe(a, facturada.Origen)).FirstOrDefault(id => id is not null));
            if (lineaAlbaran is { } id && documentos.LineaDeAlbaran(id) is var (a, linea))
            {
                var preferida = facturada?.DeOrigen ?? documentos.Facturas.Lineas.Select(f => f.Factura.Factura).Concat(documentos.Facturas.Lineas.Select(f => f.DeOrigen)).FirstOrDefault(f => f.Id == l.FacturaId);
                lineas.Add((a.ClienteId, a.ClienteNombre, a.PagadorId, a.FacturarANombre, a.Moneda, a.Fecha, new NuevaLineaDevolucion(a.Id, linea.Id, a.NumeroCompleto, a.Fecha, preferida?.Id, null, preferida?.NumeroCompleto,
                    preferida?.FechaEmision, linea.ProductoId, linea.Descripcion, cantidad, destino, l.Lote, linea.PrecioUnitario, linea.PorcentajeDescuento, linea.CodigoIva, linea.Instantanea(), linea.Plastico, propio?.Id, propio?.Nombre)));
            }
            else if (facturada is { } f)
            {
                if (f.Origen.ProductoId is null || f.Linea.Linea.PrecioDocumento < 0m)
                {
                    return No(Error.Validacion("devolucion.sin_articulo", $"«{f.Linea.Linea.Descripcion}» no es un artículo: para quitarlo de la {f.Factura.Factura.NumeroCompleto}, rectifícala."));
                }

                var (receptor, factura) = (Receptor(f), f.Factura.Factura);
                lineas.Add((receptor.Id, receptor.Nombre, factura.ClienteId, factura.ClienteNombre, factura.Moneda, f.DeOrigen.FechaEmision, new NuevaLineaDevolucion(null, null, null, null, f.DeOrigen.Id, f.Origen.Id,
                    f.DeOrigen.NumeroCompleto, f.DeOrigen.FechaEmision, f.Origen.ProductoId, f.Linea.Linea.Descripcion, cantidad, destino, l.Lote, f.Linea.Linea.PrecioDocumento, f.Linea.Linea.PorcentajeDescuento,
                    f.Linea.Linea.CodigoIva, f.Origen.Instantanea(), f.Origen.Plastico, propio?.Id, propio?.Nombre)));
            }
            else
            {
                return No(Error.Validacion("devolucion.linea_desconocida", "Una de las líneas no es de ningún albarán, factura ni ticket."));
            }
        }

        if (lineas.Count == 0)
        {
            return No(Error.Validacion("devolucion.sin_lineas", "Di qué se devuelve."));
        }

        var primera = lineas[0];
        if (lineas.Exists(l => l.ClienteId != primera.ClienteId || (l.ClienteId is null && l.Linea.FacturaId != primera.Linea.FacturaId)))
        {
            return No(Error.Validacion("devolucion.varios_clientes", "Lo que se devuelve es de clientes distintos: haz una devolución de cada uno."));
        }

        if (lineas.Exists(l => l.PagadorId != primera.PagadorId))
        {
            return No(Error.Validacion("devolucion.varios_pagadores", "Lo que se devuelve no se factura al mismo cliente: haz una devolución para cada uno."));
        }

        if (lineas.Exists(l => l.Moneda.Divisa != primera.Moneda.Divisa))
        {
            return No(Error.Validacion("devolucion.varias_monedas", "Lo que se devuelve está en monedas distintas: haz una devolución para cada una."));
        }

        var articulos = await _productos.ObtenerVariosAsync(lineas.Select(l => l.Linea.ProductoId).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false);
        if (lineas.Find(l => l.Linea.ProductoId is { } id && articulos.GetValueOrDefault(id)?.Tipo == TipoProducto.Servicio) is { Linea: { } servicio })
        {
            return No(Error.Validacion("devolucion.servicio", $"«{servicio.Descripcion}» es un servicio: no se devuelve. Si no hay que cobrarlo, rectifica la factura."));
        }

        if (NoCabe(documentos, lineas.ConvertAll(l => (l.Linea.LineaAlbaranId, l.Linea.LineaFacturaId, l.Linea.Descripcion, l.Linea.Cantidad))) is { } deMas)
        {
            return No(deMas);
        }

        var conLote = await ConSuLoteAsync(empresaId, lineas.ConvertAll(l => l.Linea), ct).ConfigureAwait(false);
        return Resultado.Ok(new DevolucionPreparada(primera.ClienteId, primera.ClienteNombre, primera.PagadorId == primera.ClienteId ? null : primera.PagadorId, primera.PagadorId == primera.ClienteId ? null : primera.PagadorNombre,
            primera.Moneda with { Pactado = false }, conLote, lineas.Max(l => l.Entrega)));
    }

    /// <summary>Si no se dice de qué lote es y salió de uno solo, es ese: consta en la devolución y en su impreso.</summary>
    private async Task<List<NuevaLineaDevolucion>> ConSuLoteAsync(Guid empresaId, List<NuevaLineaDevolucion> lineas, CancellationToken ct)
    {
        var salieron = new Dictionary<Guid, IReadOnlyList<LoteVendido>>();
        foreach (var (albaran, factura) in lineas.Where(l => string.IsNullOrWhiteSpace(l.Lote)).Select(l => (l.AlbaranId, FacturaId: l.AlbaranId is null ? l.FacturaId : null)).Distinct())
        {
            foreach (var suya in await LotesAsync(empresaId, albaran, factura, ct).ConfigureAwait(false))
            {
                salieron[suya.LineaId] = suya.Lotes;
            }
        }

        return lineas.ConvertAll(l => string.IsNullOrWhiteSpace(l.Lote) && salieron.GetValueOrDefault(l.LineaAlbaranId ?? l.LineaFacturaId ?? Guid.Empty) is [var unico] && unico.Cantidad >= l.Cantidad
            ? l with { Lote = unico.Lote } : l);
    }

    /// <summary>Se devuelve de una línea más de lo que se le puede devolver. Null si no.</summary>
    internal static Error? NoCabe(DocumentosDevueltos documentos, IReadOnlyList<(Guid? LineaAlbaranId, Guid? LineaFacturaId, string Descripcion, decimal Cantidad)> lineas)
    {
        foreach (var suyas in lineas.GroupBy(l => l.LineaAlbaranId ?? l.LineaFacturaId))
        {
            var (primera, cantidad) = (suyas.First(), suyas.Sum(l => l.Cantidad));
            var (maximo, donde) = primera.LineaAlbaranId is { } deAlbaran
                ? documentos.LineaDeAlbaran(deAlbaran) is var (a, l) ? (documentos.Maximo(a, l), $"con el albarán {a.NumeroCompleto}") : (0m, "con ese albarán")
                : documentos.Facturas.Lineas.FirstOrDefault(f => f.Origen.Id == primera.LineaFacturaId) is { } f ? (documentos.Maximo(f), $"con la {f.Factura.Factura.NumeroCompleto}") : (0m, "con esa factura, que ya no vale");
            if (cantidad > maximo)
            {
                return Error.Conflicto("devolucion.excede", maximo > 0m
                    ? $"De «{primera.Descripcion}» solo puede devolver {maximo.EnEspanol()} de lo que se le entregó {donde}."
                    : $"De «{primera.Descripcion}» ya no puede devolver nada de lo que se le entregó {donde}.");
            }
        }

        return null;
    }

    /// <summary>Lo que entra en el almacén. Lo que el cliente no trae, no.</summary>
    internal IReadOnlyList<VueltaDeVenta> Vuelven(DocumentosDevueltos documentos, DevolucionVenta devolucion) =>
        devolucion.Lineas.Where(l => l.Destino is not DestinoDevolucion.NoVuelve).SelectMany(l => l.Mercancia.Select(m =>
            new VueltaDeVenta(m.ProductoId, m.Cantidad, l.Kit is null ? l.Lote : null, l.Destino is DestinoDevolucion.Revision, _origenes.Entrega(documentos, l)))).ToList();

    internal Error? FechaNoValida(DateOnly fecha, DateOnly ultimaEntrega) =>
        fecha > _reloj.Hoy ? Error.Validacion("devolucion.fecha_futura", "La fecha de la devolución no puede ser futura.")
        : fecha < ultimaEntrega ? Error.Validacion("devolucion.fecha", $"No puede devolverlo antes del día en que se le entregó, el {ultimaEntrega:dd/MM/yyyy}.")
        : null;
}
