using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Terceros.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>
/// El plástico de lo que se vende, para la declaración del impuesto sobre los envases. Lo que tributa es la entrega: cuenta el día del albarán y,
/// en lo que se factura sin él, el de la factura.
/// </summary>
internal sealed class VentasPlastico : IVentasPlastico
{
    private readonly FacturacionDbContext _contexto;
    private readonly IConsultaClientes _clientes;

    public VentasPlastico(FacturacionDbContext contexto, IConsultaClientes clientes)
    {
        _contexto = contexto;
        _clientes = clientes;
    }

    public async Task<IReadOnlyList<OperacionPlastico>> EntregasAsync(Guid empresaId, DateOnly desde, DateOnly hasta, bool soloFuera = false, CancellationToken ct = default)
    {
        var resultado = new List<OperacionPlastico>();
        var consulta = AlbaranesConPlastico(empresaId).Where(a => a.Fecha >= desde && a.Fecha <= hasta).AsNoTracking();
        var fichas = new Dictionary<Guid, ClienteDto>();
        foreach (var id in await consulta.Select(a => a.ClienteId).Distinct().ToListAsync(ct).ConfigureAwait(false))
        {
            if (await _clientes.ObtenerAsync(id, ct).ConfigureAwait(false) is { } ficha && (!soloFuera || EstaFuera(ficha.Pais)))
            {
                fichas[id] = ficha;
            }
        }

        var clientes = fichas.Keys.ToList();
        var albaranes = await consulta.Where(a => !soloFuera || clientes.Contains(a.ClienteId)).ToListAsync(ct).ConfigureAwait(false);
        foreach (var albaran in albaranes)
        {
            var ficha = fichas.GetValueOrDefault(albaran.ClienteId);
            resultado.AddRange(albaran.Lineas.SelectMany(l => l.Plastico.Select(p => De(DocumentoPlastico.AlbaranVenta, albaran.Id, $"Albarán {albaran.NumeroCompleto}", albaran.Fecha,
                p, l.Cantidad, albaran.ClienteNombre, ficha?.NifEnDocumentos(), ficha?.Pais))));
        }

        // Lo que sale con una factura puede ir a otro cliente que el que la paga: cuenta a dónde va.
        var facturas = await FacturasConPlastico(empresaId)
            .Where(f => f.FechaOperacion >= desde && f.FechaOperacion <= hasta && f.TipoFactura != TipoFactura.Rectificativa
                && (!soloFuera || (f.Pais != "ES" && f.Pais != "") || f.Lineas.Any(l => l.EntregadoAId != null)))
            .AsNoTracking().ToListAsync(ct).ConfigureAwait(false);
        var directas = facturas.SelectMany(f => f.Lineas.Where(l => l.CantidadQueMueveStock > 0m && l.Plastico.Count > 0).Select(l => (Factura: f, Linea: l))).ToList();
        var reciben = new Dictionary<Guid, ClienteDto?>();
        foreach (var id in directas.Select(d => d.Linea.EntregadoAId).OfType<Guid>().Distinct())
        {
            reciben[id] = fichas.GetValueOrDefault(id) ?? await _clientes.ObtenerAsync(id, ct).ConfigureAwait(false);
        }

        resultado.AddRange(directas.SelectMany(d => d.Linea.Plastico.Select(p => d.Linea.EntregadoAId is { } id
                ? De(DocumentoPlastico.Factura, d.Factura.Id, d.Factura.NumeroCompleto, d.Factura.FechaOperacion, p, d.Linea.CantidadQueMueveStock, d.Linea.EntregadoANombre,
                    reciben[id]?.NifEnDocumentos(), reciben[id]?.Pais ?? d.Factura.Pais)
                : DeFactura(d.Factura, p, d.Linea.CantidadQueMueveStock)))
            .Where(o => !soloFuera || o.FueraDeEspana));

        // Si una rectificativa vende más, lo de más se entrega con ella.
        foreach (var (rectificativa, original) in await RectificativasAsync(empresaId, desde, hasta, ct).ConfigureAwait(false))
        {
            resultado.AddRange(Diferencias(rectificativa, original).Where(d => d.Cantidad > 0m && (!soloFuera || EstaFuera(rectificativa.Pais))).Select(d => DeFactura(rectificativa, d.Plastico, d.Cantidad)));
        }

        await ConNifIvaAsync(resultado, facturas.Where(f => f.ClienteId is not null).ToDictionary(f => f.Id, f => f.ClienteId!.Value), ct).ConfigureAwait(false);
        return resultado.OrderBy(o => o.Fecha).ThenBy(o => o.Documento, StringComparer.Ordinal).ToList();
    }

    /// <summary>A la factura que se hizo sin el NIF del cliente se le pone el que tenga ahora en su ficha.</summary>
    private async Task ConNifIvaAsync(List<OperacionPlastico> operaciones, Dictionary<Guid, Guid> clientePorFactura, CancellationToken ct)
    {
        var fichas = new Dictionary<Guid, string?>();
        for (var i = 0; i < operaciones.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(operaciones[i].Nif) && clientePorFactura.TryGetValue(operaciones[i].DocumentoId, out var cliente))
            {
                if (!fichas.TryGetValue(cliente, out var nif))
                {
                    var ficha = await _clientes.ObtenerAsync(cliente, ct).ConfigureAwait(false);
                    fichas[cliente] = nif = ficha?.NifEnDocumentos();
                }

                operaciones[i] = operaciones[i] with { Nif = nif };
            }
        }
    }

    public async Task<IReadOnlyList<RectificacionPlastico>> RectificacionesAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default) =>
        (await RectificativasAsync(empresaId, desde, hasta, ct).ConfigureAwait(false))
            // De las que abonan una devolución cuenta la devolución, que es con la que volvió.
            .Where(x => x.Rectificativa.VuelveMercancia != false && x.Rectificativa.DevolucionVentaId is null)
            .SelectMany(x => Diferencias(x.Rectificativa, x.Original).Where(d => d.Cantidad < 0m && d.Plastico.SeRepercute)
                .GroupBy(d => d.Plastico.ProductoId)
                .Select(g => new RectificacionPlastico(x.Rectificativa.Id, x.Rectificativa.NumeroCompleto, x.Rectificativa.FechaEmision, x.Original.NumeroCompleto,
                    g.Key, g.First().Plastico.Articulo, g.First().Plastico.Clave, g.Sum(d => -d.Cantidad * d.Plastico.Kg), g.Sum(d => -d.Cantidad * d.Plastico.KgNoReciclado),
                    x.Rectificativa.ClienteNombre, x.Rectificativa.ClienteNif)))
            .Concat(await DevueltoAsync(empresaId, desde, hasta, ct).ConfigureAwait(false))
            .OrderBy(r => r.Fecha).ThenBy(r => r.Documento, StringComparer.Ordinal).ToList();

    /// <summary>El plástico de lo que han devuelto los clientes y ha entrado en el almacén.</summary>
    private async Task<List<RectificacionPlastico>> DevueltoAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct)
    {
        var devoluciones = await _contexto.DevolucionesVenta.AsNoTracking().Where(d => d.EmpresaId == empresaId && d.Estado != EstadoDevolucionVenta.PorRecibir && d.Estado != EstadoDevolucionVenta.Anulada
            && d.FechaRecepcion >= desde && d.FechaRecepcion <= hasta).AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        var resultado = new List<RectificacionPlastico>();
        foreach (var d in devoluciones)
        {
            var suyas = d.Lineas.Where(l => l.Destino is not DestinoDevolucion.NoVuelve).SelectMany(l => l.Plastico.Where(p => p.SeRepercute).Select(p => (Linea: l, Plastico: p))).GroupBy(x => x.Plastico.ProductoId).ToList();
            if (suyas.Count == 0)
            {
                continue;
            }

            var cliente = (d.FacturarAId ?? d.ClienteId) is { } id ? await _clientes.ObtenerAsync(id, ct).ConfigureAwait(false) : null;
            resultado.AddRange(suyas.Select(g => new RectificacionPlastico(d.Id, d.NumeroCompleto, d.FechaRecepcion!.Value,
                string.Join(", ", g.Select(x => x.Linea.AlbaranNumero ?? x.Linea.FacturaNumero).OfType<string>().Distinct()), g.Key, g.First().Plastico.Articulo, g.First().Plastico.Clave,
                g.Sum(x => x.Linea.Cantidad * x.Plastico.Kg), g.Sum(x => x.Linea.Cantidad * x.Plastico.KgNoReciclado), d.FacturarANombre ?? d.ClienteNombre, cliente?.NifEnDocumentos())));
        }

        return resultado;
    }

    private async Task<List<(Factura Rectificativa, Factura Original)>> RectificativasAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct)
    {
        // La que lo quita todo ya no lleva plástico: se buscan todas las del periodo y se miran las que corrigen una con él.
        var rectificativas = await _contexto.Facturas.AsNoTracking()
            .Where(f => f.EmpresaId == empresaId && f.TipoFactura == TipoFactura.Rectificativa && f.Estado != EstadoFactura.Anulada
                && f.FechaEmision >= desde && f.FechaEmision <= hasta && f.MetodoRectificacion != null)
            .ToListAsync(ct).ConfigureAwait(false);
        if (rectificativas.Count == 0)
        {
            return [];
        }

        var ids = rectificativas.SelectMany(r => r.Rectificadas).Select(r => r.Id).Distinct().ToList();
        var originales = await _contexto.Facturas.AsNoTracking().Where(f => f.EmpresaId == empresaId && ids.Contains(f.Id)).ToDictionaryAsync(f => f.Id, ct).ConfigureAwait(false);
        return rectificativas.SelectMany(r => r.Rectificadas.Where(o => originales.ContainsKey(o.Id)).Select(o => (r, originales[o.Id])))
            .Where(x => ConPlastico(x.r) || ConPlastico(x.Item2)).ToList();

        static bool ConPlastico(Factura f) => f.Lineas.Any(l => l.Plastico.Count > 0);
    }

    /// <summary>
    /// Lo que cambia de cada artículo entre la rectificativa y la que corrige, con el plástico que lleva cada unidad. En un kit cuenta la línea: sus
    /// envases van con ella.
    /// </summary>
    private static IEnumerable<(PlasticoDeLinea Plastico, decimal Cantidad)> Diferencias(Factura rectificativa, Factura original)
    {
        if (rectificativa.MetodoRectificacion == MetodoRectificacion.Diferencias)
        {
            foreach (var suyas in rectificativa.Lineas.Where(l => l.RectificaFacturaId == original.Id && l is { ProductoId: not null, PrecioUnitario: >= 0m, Plastico.Count: > 0 }).GroupBy(l => l.ProductoId))
            {
                foreach (var p in suyas.First().Plastico.Where(_ => suyas.Sum(l => l.Cantidad) != 0m))
                {
                    yield return (p, suyas.Sum(l => l.Cantidad));
                }
            }

            yield break;
        }

        var nuevas = PorArticulo(rectificativa);
        var antiguas = PorArticulo(original);
        foreach (var id in nuevas.Keys.Union(antiguas.Keys))
        {
            var (cantidad, plastico) = nuevas.GetValueOrDefault(id);
            var (antes, suyo) = antiguas.GetValueOrDefault(id);
            foreach (var p in (suyo ?? plastico ?? []).Where(_ => cantidad != antes))
            {
                yield return (p, cantidad - antes);
            }
        }

        static Dictionary<Guid, (decimal Cantidad, IReadOnlyList<PlasticoDeLinea>? Plastico)> PorArticulo(Factura f) => f.Lineas
            .Where(l => l is { ProductoId: not null, EsVentaDeMercancia: true, Plastico.Count: > 0 })
            .GroupBy(l => l.ProductoId!.Value)
            .ToDictionary(g => g.Key, g => (g.Sum(l => l.Cantidad), (IReadOnlyList<PlasticoDeLinea>?)g.First().Plastico));
    }

    private static OperacionPlastico DeFactura(Factura f, PlasticoDeLinea p, decimal cantidad) =>
        De(DocumentoPlastico.Factura, f.Id, f.NumeroCompleto, f.FechaOperacion, p, cantidad, f.ClienteNombre, f.ClienteNif, f.Pais);

    private static OperacionPlastico De(DocumentoPlastico origen, Guid id, string numero, DateOnly fecha, PlasticoDeLinea p, decimal cantidad, string? cliente, string? nif, string? pais) =>
        new(origen, id, numero, fecha, p.ProductoId, p.Articulo, p.Clave, cantidad * p.Kg, cantidad * p.KgNoReciclado, p.Regimen, cliente, nif, p.Fabricado,
            FueraDeEspana: EstaFuera(pais));

    private static bool EstaFuera(string? pais) => PaisesUe.Normalizar(pais) is { Length: > 0 } suyo && suyo != "ES";

    // La columna jsonb no se puede comparar desde LINQ: se filtra en SQL para no leer todas las ventas.
    private IQueryable<Factura> FacturasConPlastico(Guid empresaId) => _contexto.Facturas.FromSqlInterpolated($"""
        SELECT f.* FROM facturacion.factura f
        WHERE f.empresa_id = {empresaId} AND f.estado <> 'Anulada' AND NOT f.es_canje
          AND EXISTS (SELECT 1 FROM facturacion.linea_factura l WHERE l.factura_id = f.id AND l.plastico <> '[]'::jsonb)
        """);

    private IQueryable<AlbaranVenta> AlbaranesConPlastico(Guid empresaId) => _contexto.AlbaranesVenta.FromSqlInterpolated($"""
        SELECT a.* FROM facturacion.albaran_venta a
        WHERE a.empresa_id = {empresaId} AND a.estado <> 'Anulado'
          AND EXISTS (SELECT 1 FROM facturacion.linea_albaran_venta l WHERE l.albaran_venta_id = a.id AND l.plastico <> '[]'::jsonb)
        """);
}
