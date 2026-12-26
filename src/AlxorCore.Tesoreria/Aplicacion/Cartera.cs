using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Un vencimiento por cobrar o por pagar, o lo que un documento tiene a favor.</summary>
/// <param name="Numero">El del documento. En una factura de compra, el del proveedor si lo tiene.</param>
/// <param name="Vencimiento">El número del plazo. Null si el importe es del documento entero.</param>
/// <param name="Pendiente">En euros. En negativo, saldo a favor del cliente (en cobros) o de la empresa (en pagos).</param>
/// <param name="Medio">El de su forma de pago.</param>
/// <param name="CuentaBancariaId">La cuenta propia por la que se cobra o se paga. Null = la predeterminada.</param>
/// <param name="Remesa">El número de la remesa sin cobrar en la que está incluido.</param>
public sealed record LineaCartera(TipoDocumentoTesoreria Tipo, Guid DocumentoId, string Numero, string? Registro, string? Concepto, Guid? TerceroId, string Tercero, DateOnly Emision, int? Vencimiento, int Plazos,
    DateOnly Vence, decimal Importe, decimal Pendiente, string Divisa, decimal? PendienteDivisa, int DiasVencido, string? FormaPago, string? Medio, Guid? CuentaBancariaId, int? Remesa);

/// <param name="Pendiente">Lo que falta por cobrar o por pagar, sin descontar los saldos a favor.</param>
/// <param name="AFavor">Los saldos a favor, en positivo.</param>
/// <param name="HayMas">Hay más documentos pendientes de los que se han leído.</param>
public sealed record CarteraDto(DateOnly ALaFecha, decimal Pendiente, decimal Vencido, decimal AFavor, IReadOnlyList<LineaCartera> Lineas, bool HayMas);

/// <param name="Hasta">Solo lo que vence hasta ese día.</param>
/// <param name="Texto">En el número, el tercero, el concepto o la referencia.</param>
public sealed record FiltroCartera(SentidoMovimiento Sentido, Guid? TerceroId = null, DateOnly? Hasta = null, string? Texto = null);

/// <summary>Un documento con importe pendiente, como sale de su módulo.</summary>
public sealed record DocumentoEnCartera(TipoDocumentoTesoreria Tipo, Guid Id, string Numero, string? Registro, string? Concepto, Guid? TerceroId, string Tercero, DateOnly Emision, DateOnly Vence, decimal Total,
    string Divisa, decimal? TotalDivisa, string? FormaPago, string? Medio, Guid? CuentaBancariaId, decimal Liquidado, decimal LiquidadoDivisa)
{
    /// <summary>Sus plazos. Vacío si vence de una vez.</summary>
    public IReadOnlyList<PlazoEnCartera> Plazos { get; init; } = [];
}

public sealed record PlazoEnCartera(int Numero, DateOnly Fecha, decimal Importe, decimal? ImporteDivisa);

/// <summary>Los documentos vigentes con importe pendiente o a favor.</summary>
public interface ILectorCartera
{
    /// <summary>Por orden de vencimiento, hasta el máximo.</summary>
    Task<IReadOnlyList<DocumentoEnCartera>> LeerAsync(Guid empresaId, FiltroCartera filtro, int maximo, CancellationToken ct = default);
}

/// <summary>Caso de uso: los vencimientos pendientes de cobro o de pago, con los saldos a favor que se pueden descontar.</summary>
public sealed class ConsultarCartera
{
    public const int MaximoDocumentos = 5000;

    private readonly ILectorCartera _lector;
    private readonly IConsultaTesoreria _saldos;
    private readonly IRepositorioRemesas _remesas;
    private readonly IReloj _reloj;

    public ConsultarCartera(ILectorCartera lector, IConsultaTesoreria saldos, IRepositorioRemesas remesas, IReloj reloj) => (_lector, _saldos, _remesas, _reloj) = (lector, saldos, remesas, reloj);

    public async Task<CarteraDto> EjecutarAsync(Guid empresaId, FiltroCartera filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var hoy = _reloj.Hoy;
        var leidos = await _lector.LeerAsync(empresaId, filtro, MaximoDocumentos + 1, ct).ConfigureAwait(false);
        var documentos = leidos.Take(MaximoDocumentos).ToList();

        var asignado = new Dictionary<Guid, PagadoPorPlazo>();
        foreach (var grupo in documentos.Where(d => d.Liquidado != 0m && d.Plazos.Count > 1).GroupBy(d => d.Tipo))
        {
            foreach (var (id, pagado) in await _saldos.AsignadoPorVencimientoAsync(grupo.Key, grupo.Select(d => d.Id).ToList(), ct).ConfigureAwait(false))
            {
                asignado[id] = pagado;
            }
        }

        var enRemesa = filtro.Sentido == SentidoMovimiento.Pago || documentos.Count == 0 ? []
            : (await _remesas.LineasVivasAsync(empresaId, documentos.ConvertAll(d => d.Id), ct).ConfigureAwait(false))
                .Where(l => l.MovimientoId is null && l.EstadoRemesa == EstadoRemesa.Generada).GroupBy(l => (l.DocumentoId, l.NumeroVencimiento)).ToDictionary(g => g.Key, g => g.First().RemesaNumero);

        var lineas = documentos.SelectMany(d => Lineas(d, asignado.GetValueOrDefault(d.Id), enRemesa, hoy)).Where(l => filtro.Hasta is null || l.Vence <= filtro.Hasta)
            .OrderBy(l => l.Vence).ThenBy(l => l.Tercero, StringComparer.CurrentCultureIgnoreCase).ThenBy(l => l.Numero, StringComparer.Ordinal).ToList();
        var debe = lineas.Where(l => l.Pendiente > 0m).ToList();
        return new CarteraDto(hoy, Redondeo.Dos(debe.Sum(l => l.Pendiente)), Redondeo.Dos(debe.Where(l => l.DiasVencido > 0).Sum(l => l.Pendiente)), Redondeo.Dos(-lineas.Where(l => l.Pendiente < 0m).Sum(l => l.Pendiente)),
            lineas, leidos.Count > MaximoDocumentos);
    }

    private static IEnumerable<LineaCartera> Lineas(DocumentoEnCartera d, PagadoPorPlazo? asignado, Dictionary<(Guid DocumentoId, int NumeroVencimiento), int> enRemesa, DateOnly hoy)
    {
        // Lo que está a favor es del documento entero, y se puede descontar desde que se emite.
        if (Redondeo.Dos(d.Total - d.Liquidado) is < 0m and var aFavor)
        {
            yield return Linea(null, 1, d.Emision, d.Total, aFavor, d.TotalDivisa is { } suyo ? Redondeo.Dos(suyo - d.LiquidadoDivisa) : null, null);
            yield break;
        }

        var plazos = d.Plazos.Count > 0 ? d.Plazos : [new PlazoEnCartera(1, d.Vence, d.Total, d.TotalDivisa)];
        var queda = RepartoPlazos.Pendiente(plazos.Select(p => new PlazoPendiente(p.Numero, p.Fecha, p.Importe)), d.Liquidado, asignado?.Euros);
        var enSuMoneda = d.TotalDivisa is null ? null
            : RepartoPlazos.Pendiente(plazos.Select(p => new PlazoPendiente(p.Numero, p.Fecha, p.ImporteDivisa ?? d.TotalDivisa.Value)), d.LiquidadoDivisa, asignado?.EnDivisa).ToDictionary(p => p.Numero, p => p.Importe);
        foreach (var p in queda.Where(p => p.Importe != 0m))
        {
            yield return Linea(p.Numero, plazos.Count, p.Fecha, plazos.First(x => x.Numero == p.Numero).Importe, p.Importe, enSuMoneda?[p.Numero], enRemesa.TryGetValue((d.Id, p.Numero), out var remesa) ? remesa : null);
        }

        LineaCartera Linea(int? numero, int cuantos, DateOnly vence, decimal importe, decimal pendiente, decimal? pendienteDivisa, int? remesa) =>
            new(d.Tipo, d.Id, d.Numero, d.Registro, d.Concepto, d.TerceroId, d.Tercero, d.Emision, numero, cuantos, vence, importe, pendiente, d.Divisa, pendienteDivisa,
                pendiente > 0m ? Math.Max(0, hoy.DayNumber - vence.DayNumber) : 0, d.FormaPago, d.Medio, d.CuentaBancariaId, remesa);
    }
}
