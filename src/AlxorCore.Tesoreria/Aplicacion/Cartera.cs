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
/// <param name="Remesa">El número de la remesa, de adeudos o de pagos, en la que está incluido y que el banco aún no ha liquidado.</param>
public sealed record LineaCartera(TipoDocumentoTesoreria Tipo, Guid DocumentoId, string Numero, string? Registro, string? Concepto, Guid? TerceroId, string Tercero, DateOnly Emision, int? Vencimiento, int Plazos,
    DateOnly Vence, decimal Importe, decimal Pendiente, string Divisa, decimal? PendienteDivisa, int DiasVencido, string? FormaPago, string? Medio, Guid? CuentaBancariaId, int? Remesa)
{
    public Guid? RemesaId { get; init; }

    /// <summary>El banco ya ha anticipado su importe.</summary>
    public bool Descontado { get; init; }

    /// <summary>El pagaré, el cheque o la letra que lo documenta. Lo que queda del vencimiento va en otra línea.</summary>
    public EfectoDeVencimiento? Efecto { get; init; }

    /// <summary>Se puede cobrar o pagar por otro medio: no está en una remesa ni documentado en un efecto.</summary>
    public bool Libre => Remesa is null && Efecto is null;

    /// <summary>Las veces que lo ha devuelto el banco.</summary>
    public int Devoluciones { get; init; }

    public DateOnly? Devuelto { get; init; }

    /// <summary>El código y el motivo de la última devolución.</summary>
    public string? MotivoDevolucion { get; init; }
}

/// <param name="Pendiente">Lo que falta por cobrar o por pagar, sin descontar los saldos a favor.</param>
/// <param name="AFavor">Los saldos a favor, en positivo.</param>
/// <param name="HayMas">Hay más documentos pendientes de los que se han leído.</param>
public sealed record CarteraDto(DateOnly ALaFecha, decimal Pendiente, decimal Vencido, decimal AFavor, IReadOnlyList<LineaCartera> Lineas, bool HayMas);

/// <param name="Hasta">Solo lo que vence hasta ese día.</param>
/// <param name="Texto">En el número, el tercero, el concepto o la referencia.</param>
public sealed record FiltroCartera(SentidoMovimiento Sentido, Guid? TerceroId = null, DateOnly? Hasta = null, string? Texto = null)
{
    /// <summary>Solo estos documentos. Null = todos.</summary>
    public IReadOnlyCollection<Guid>? Documentos { get; init; }
}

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

        var efectos = new Dictionary<(Guid, int), List<EfectoDeVencimiento>>();
        var (enRemesa, devueltos) = (new Dictionary<(Guid, int), LineaRemesaViva>(), new Dictionary<(Guid, int), List<DevolucionAnterior>>());
        if (documentos.ConvertAll(d => d.Id) is { Count: > 0 } ids)
        {
            var vivas = (await _remesas.LineasVivasAsync(empresaId, ids, ct).ConfigureAwait(false)).Where(l => l.PorCargar).ToList();
            efectos = vivas.Where(l => l.Efecto is not null).GroupBy(l => (l.DocumentoId, l.NumeroVencimiento)).ToDictionary(g => g.Key, g => g.Select(l => l.Efecto!).OrderBy(e => e.Vencimiento).ToList());
            enRemesa = vivas.Where(l => l.Efecto is null).GroupBy(l => (l.DocumentoId, l.NumeroVencimiento)).ToDictionary(g => g.Key, g => g.First());
            devueltos = (await _remesas.DevolucionesAsync(empresaId, ids, ct).ConfigureAwait(false)).GroupBy(d => (d.DocumentoId, d.NumeroVencimiento)).ToDictionary(g => g.Key, g => g.OrderBy(d => d.Fecha).ThenBy(d => d.RemesaNumero).ToList());
        }

        var lineas = documentos.SelectMany(d => Lineas(d, asignado.GetValueOrDefault(d.Id), hoy)).SelectMany(PorEfecto).Where(l => filtro.Hasta is null || l.Vence <= filtro.Hasta).Select(EnBanco)
            .OrderBy(l => l.Vence).ThenBy(l => l.Tercero, StringComparer.CurrentCultureIgnoreCase).ThenBy(l => l.Numero, StringComparer.Ordinal).ToList();
        var debe = lineas.Where(l => l.Pendiente > 0m).ToList();
        return new CarteraDto(hoy, Redondeo.Dos(debe.Sum(l => l.Pendiente)), Redondeo.Dos(debe.Where(l => l.DiasVencido > 0).Sum(l => l.Pendiente)), Redondeo.Dos(-lineas.Where(l => l.Pendiente < 0m).Sum(l => l.Pendiente)),
            lineas, leidos.Count > MaximoDocumentos);

        // Lo documentado vence cuando el efecto, y se cobra o se paga con él.
        IEnumerable<LineaCartera> PorEfecto(LineaCartera l)
        {
            var queda = l.Pendiente;
            foreach (var e in efectos.GetValueOrDefault((l.DocumentoId, l.Vencimiento ?? 1)) ?? [])
            {
                queda = Redondeo.Dos(queda - e.Importe);
                yield return l with { Efecto = e, Vence = e.Vencimiento, Pendiente = e.Importe, DiasVencido = e.Importe > 0m ? Math.Max(0, hoy.DayNumber - e.Vencimiento.DayNumber) : 0 };
            }

            if (queda != 0m)
            {
                yield return queda == l.Pendiente ? l : l with { Pendiente = queda };
            }
        }

        LineaCartera EnBanco(LineaCartera l)
        {
            if (l.Efecto is not null)
            {
                return l;
            }

            // Un abono va entero, como si tuviera un solo vencimiento.
            var plazo = l.Vencimiento ?? 1;
            var con = enRemesa.TryGetValue((l.DocumentoId, plazo), out var suya) ? l with { Remesa = suya.RemesaNumero, RemesaId = suya.RemesaId, Descontado = suya.Anticipada } : l;
            return devueltos.TryGetValue((l.DocumentoId, plazo), out var veces) && veces[^1] is var ultima
                ? con with { Devoluciones = veces.Count, Devuelto = ultima.Fecha, MotivoDevolucion = ultima.Codigo is null || ultima.Motivo is null ? ultima.Motivo ?? ultima.Codigo : $"{ultima.Codigo} · {ultima.Motivo}" } : con;
        }
    }

    private static IEnumerable<LineaCartera> Lineas(DocumentoEnCartera d, PagadoPorPlazo? asignado, DateOnly hoy)
    {
        // Lo que está a favor es del documento entero, y se puede descontar desde que se emite.
        if (Redondeo.Dos(d.Total - d.Liquidado) is < 0m and var aFavor)
        {
            yield return Linea(null, 1, d.Emision, d.Total, aFavor, d.TotalDivisa is { } suyo ? Redondeo.Dos(suyo - d.LiquidadoDivisa) : null);
            yield break;
        }

        var plazos = d.Plazos.Count > 0 ? d.Plazos : [new PlazoEnCartera(1, d.Vence, d.Total, d.TotalDivisa)];
        var queda = RepartoPlazos.Pendiente(plazos.Select(p => new PlazoPendiente(p.Numero, p.Fecha, p.Importe)), d.Liquidado, asignado?.Euros);
        var enSuMoneda = d.TotalDivisa is null ? null
            : RepartoPlazos.Pendiente(plazos.Select(p => new PlazoPendiente(p.Numero, p.Fecha, p.ImporteDivisa ?? d.TotalDivisa.Value)), d.LiquidadoDivisa, asignado?.EnDivisa).ToDictionary(p => p.Numero, p => p.Importe);
        foreach (var p in queda.Where(p => p.Importe != 0m))
        {
            yield return Linea(p.Numero, plazos.Count, p.Fecha, plazos.First(x => x.Numero == p.Numero).Importe, p.Importe, enSuMoneda?[p.Numero]);
        }

        LineaCartera Linea(int? numero, int cuantos, DateOnly vence, decimal importe, decimal pendiente, decimal? pendienteDivisa) =>
            new(d.Tipo, d.Id, d.Numero, d.Registro, d.Concepto, d.TerceroId, d.Tercero, d.Emision, numero, cuantos, vence, importe, pendiente, d.Divisa, pendienteDivisa,
                pendiente > 0m ? Math.Max(0, hoy.DayNumber - vence.DayNumber) : 0, d.FormaPago, d.Medio, d.CuentaBancariaId, null);
    }
}
