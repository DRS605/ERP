using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Con qué se empieza una declaración de importación: las facturas que despacha y lo habitual en las anteriores.</summary>
/// <param name="Pendientes">Las facturas de importación sin declaración.</param>
/// <param name="Facturas">Las elegidas. Los importes, en euros.</param>
/// <param name="Albaranes">Los de la mercancía de esas facturas: los aranceles se imputan a su coste.</param>
/// <param name="ValorEnAduana">El importe de la mercancía. El definitivo es el de la declaración.</param>
/// <param name="Impuestos">Las bases por tipo, según el IVA de cada artículo. Las definitivas son las de la declaración, con sus aranceles y sus gastos accesorios.</param>
public sealed record InicioDua(IReadOnlyList<FacturaCompraEnLista> Pendientes, IReadOnlyList<FacturaImportada> Facturas, IReadOnlyList<DocumentoDeFacturaDto> Albaranes, decimal ValorEnAduana,
    IReadOnlyList<ImpuestoDuaComando> Impuestos, DeMaestro Representante, string? Aduana, PagoDua Pago, bool Diferido);

/// <summary>Propone los datos de una declaración de importación.</summary>
public sealed class EmpezarDua
{
    private readonly IConsultaFacturasCompra _lista;
    private readonly IConsultaGastos _gastos;
    private readonly IConsultaDuas _duas;
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly IvaDePedido _iva;
    private readonly IReloj _reloj;

    public EmpezarDua(IConsultaFacturasCompra lista, IConsultaGastos gastos, IConsultaDuas duas, IRepositorioAlbaranes albaranes, IvaDePedido iva, IReloj reloj) =>
        (_lista, _gastos, _duas, _albaranes, _iva, _reloj) = (lista, gastos, duas, albaranes, iva, reloj);

    /// <param name="facturas">Las que se despachan. Una que no exista no cuenta.</param>
    public async Task<InicioDua> EjecutarAsync(Guid empresaId, IReadOnlyCollection<Guid> facturas, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(facturas);
        var hoy = _reloj.Hoy;
        var pendientes = await _lista.ListarAsync(empresaId, new FiltroFacturasCompra(SinDua: true), hoy, ct).ConfigureAwait(false);
        var elegidas = new List<GastoDto>();
        var albaranes = new Dictionary<Guid, DocumentoDeFacturaDto>();
        foreach (var id in facturas.Distinct())
        {
            if (await _gastos.ObtenerAsync(id, ct).ConfigureAwait(false) is not { Dua: null } factura)
            {
                continue;
            }

            elegidas.Add(factura);
            foreach (var a in await _albaranes.ListarPorGastoAsync(empresaId, id, ct).ConfigureAwait(false))
            {
                albaranes[a.Id] = new DocumentoDeFacturaDto(a.Id, a.NumeroCompleto, a.Fecha);
            }
        }

        var lineas = elegidas.SelectMany(f => f.Lineas).Where(l => !l.Suplido).ToList();
        var impuestos = lineas.Count == 0 ? [] : (await _iva.TotalesAsync(empresaId, null, lineas.Select(l => ((string?)null, l.ProductoId, l.Base)).ToList(), [], ct).ConfigureAwait(false)).Desglose;
        var ultimo = (await _duas.ListarAsync(empresaId, new FiltroDuas(Desde: hoy.AddYears(-2)), ct).ConfigureAwait(false)).Declaraciones.FirstOrDefault(d => d.Situacion != SituacionDua.Anulado);
        var agente = ultimo is { Pago: PagoDua.Representante } ? new DeMaestro(ultimo.RepresentanteId, ultimo.Representante) : DeMaestro.Ninguno;
        return new InicioDua(pendientes.Facturas,
            elegidas.OrderBy(f => f.FechaFactura ?? f.Fecha).Select(f => new FacturaImportada(f.Id, f.NumeroCompleto!, f.NumeroFacturaProveedor, f.ProveedorTexto, f.FechaFactura ?? f.Fecha, f.Total)).ToList(),
            albaranes.Values.OrderBy(a => a.Fecha).ThenBy(a => a.NumeroCompleto, StringComparer.Ordinal).ToList(), Redondeo.Dos(lineas.Sum(l => l.Base)),
            impuestos.Select(i => new ImpuestoDuaComando(i.CodigoIva, i.Base)).ToList(), agente, ultimo?.Aduana, ultimo?.Pago ?? PagoDua.Representante, ultimo?.Diferido ?? false);
    }
}
