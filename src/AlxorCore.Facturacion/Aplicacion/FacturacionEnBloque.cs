using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Qué albaranes se quieren facturar a la vez y cómo.</summary>
/// <param name="Hasta">Null = hasta la fecha de las facturas.</param>
/// <param name="ClienteId">Lo que se le ha entregado y lo que se le factura, aunque lo recibiera otro.</param>
/// <param name="TipoCliente">El de aquel al que se factura.</param>
/// <param name="ZonaId">La del que lo recibió.</param>
/// <param name="Periodicidad">Solo los clientes que se facturan así.</param>
/// <param name="Agrupacion">Null = la de la ficha de cada cliente.</param>
/// <param name="FechaEmision">Null = hoy.</param>
/// <param name="Serie">Null = la de cada cliente.</param>
/// <param name="FormaPagoId">Null = la de cada albarán o, si no la dice, la de su cliente: los que se cobran de otra manera van en otra factura.</param>
/// <param name="AlbaranesFuera">Los que se dejan para otra vez.</param>
/// <param name="AlbaranIds">Solo estos, elegidos a mano: van juntos los de un mismo mes, se le facture al cliente cada cuanto se le facture.</param>
public sealed record PrepararFacturacionComando(DateOnly? Desde = null, DateOnly? Hasta = null, Guid? ClienteId = null, string? TipoCliente = null, Guid? ZonaId = null,
    Guid? ComercialId = null, Guid? AlmacenId = null, PeriodicidadFactura? Periodicidad = null, AgrupacionFactura? Agrupacion = null, DateOnly? FechaEmision = null,
    string? Serie = null, Guid? FormaPagoId = null, IReadOnlyList<Guid>? AlbaranesFuera = null, IReadOnlyList<Guid>? AlbaranIds = null);

/// <summary>Un albarán que entra en una factura.</summary>
/// <param name="Base">Lo que aporta a la factura, sin IVA y en euros.</param>
/// <param name="Parte">Le queda algo que va en otra factura.</param>
/// <param name="EntregadoA">El cliente que lo recibió, si no es al que se factura.</param>
public sealed record AlbaranPropuesto(Guid Id, string NumeroCompleto, DateOnly Fecha, string? Referencia, decimal Base, bool Parte, string? EntregadoA = null);

/// <summary>Una factura que se propone.</summary>
/// <param name="Detalle">Qué la distingue de las demás del cliente: su dirección, su pedido, su referencia o su comercial.</param>
/// <param name="PeriodoTerminado">Falso si el periodo del cliente aún no ha acabado: puede haber más entregas que irían en la misma factura.</param>
/// <param name="Factura">Null si no se puede emitir.</param>
/// <param name="Impedimento">Por qué no se puede emitir.</param>
/// <param name="Peticion">Lo que hay que enviar para emitirla. Null si no se puede.</param>
public sealed record FacturaPropuesta(string Clave, Guid ClienteId, string ClienteNombre, string? Detalle, DateOnly PeriodoDesde, DateOnly PeriodoHasta, bool PeriodoTerminado,
    IReadOnlyList<AlbaranPropuesto> Albaranes, FacturaPrevista? Factura, string? Impedimento, string? CodigoImpedimento, IReadOnlyList<string> Avisos, FacturarAlbaranesComando? Peticion);

/// <summary>Un albarán que no entra en ninguna factura, y por qué.</summary>
/// <param name="ClienteNombre">Aquel al que se factura.</param>
/// <param name="Elegido">Se ha dejado fuera a propósito.</param>
/// <param name="EntregadoA">El cliente que lo recibió, si es otro.</param>
public sealed record AlbaranFuera(Guid Id, string NumeroCompleto, DateOnly Fecha, string ClienteNombre, string Motivo, bool Elegido, string? EntregadoA = null);

/// <param name="SinPreparar">Cuántas facturas más saldrían después de estas: se preparan cuando estas estén emitidas.</param>
/// <param name="Avisos">Lo que afecta a todas.</param>
public sealed record PropuestaFacturacion(DateOnly FechaEmision, IReadOnlyList<FacturaPropuesta> Facturas, IReadOnlyList<AlbaranFuera> Fuera, int SinPreparar, IReadOnlyList<string> Avisos);

/// <summary>
/// Prepara las facturas de todos los albaranes pendientes: qué entregas van juntas según la ficha de cada cliente y cuánto sumará cada factura, calculada
/// igual que al emitirla. No guarda nada. Nunca junta entregas de meses distintos ni de comerciales distintos.
/// </summary>
public sealed class PrepararFacturacion
{
    /// <summary>Cuántas facturas se preparan de una vez.</summary>
    public const int Maximo = 300;

    /// <summary>En cuántas partes se calculan a la vez, y a partir de cuántas facturas por parte compensa.</summary>
    private const int Partes = 4;
    private const int PorParte = 8;

    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly IRepositorioFacturas _facturas;
    private readonly IConsultaClientes _clientes;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly IEjecutorAislado _aislado;
    private readonly IReloj _reloj;

    public PrepararFacturacion(IRepositorioAlbaranesVenta albaranes, IRepositorioPedidosVenta pedidos, IRepositorioFacturas facturas, IConsultaClientes clientes, CabecerasDeVenta cabeceras,
        IEjecutorAislado aislado, IReloj reloj)
    {
        _albaranes = albaranes;
        _pedidos = pedidos;
        _facturas = facturas;
        _clientes = clientes;
        _cabeceras = cabeceras;
        _aislado = aislado;
        _reloj = reloj;
    }

    /// <summary>Unas líneas que van en la misma factura.</summary>
    /// <param name="Cliente">Aquel al que se factura.</param>
    private sealed record Grupo(ClienteDto Cliente, (DateOnly Desde, DateOnly Hasta) Periodo, AgrupacionFactura Agrupacion, List<(AlbaranVenta Albaran, LineaAlbaranVenta Linea)> Lineas)
    {
        public List<AlbaranVenta> Albaranes { get; } = Lineas.Select(l => l.Albaran).Distinct().ToList();
    }

    public async Task<Resultado<PropuestaFacturacion>> EjecutarAsync(Guid empresaId, Guid grupoId, PrepararFacturacionComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var hoy = _reloj.Hoy;
        var fecha = comando.FechaEmision ?? hoy;
        if (fecha > hoy)
        {
            return Resultado.Fallo<PropuestaFacturacion>(Error.Validacion("facturacion.fecha_futura", "La fecha de las facturas no puede ser posterior a hoy."));
        }

        var hasta = comando.Hasta is { } h && h < fecha ? h : fecha;
        var clientes = (await _clientes.ListarAsync(grupoId, incluirInactivos: true, ct: ct).ConfigureAwait(false)).ToDictionary(c => c.Id);
        var dejados = (comando.AlbaranesFuera ?? []).ToHashSet();
        var solo = comando.AlbaranIds?.ToHashSet();
        var fuera = new List<AlbaranFuera>();
        var elegidos = new List<(AlbaranVenta Albaran, ClienteDto Cliente)>();
        foreach (var a in await _albaranes.ListarPendientesAsync(empresaId, comando.ClienteId, PapelCliente.Cualquiera, ct).ConfigureAwait(false))
        {
            if (solo?.Contains(a.Id) == false)
            {
                continue;
            }

            if (solo is not null && a.Fecha > hasta)
            {
                fuera.Add(Fuera(a, "Se entregó después de la fecha de las facturas."));
                continue;
            }

            if (a.Fecha > hasta || a.Fecha < comando.Desde || !clientes.TryGetValue(a.PagadorId, out var cliente) || !Entra(comando, a, cliente, clientes.GetValueOrDefault(a.ClienteId)))
            {
                continue;
            }

            if (dejados.Contains(a.Id))
            {
                fuera.Add(Fuera(a, "Lo has dejado fuera.", elegido: true));
            }
            else if (a.PuedeFacturarse() is { EsFallo: true })
            {
                fuera.Add(Fuera(a, "Tiene líneas sin precio."));
            }
            else
            {
                elegidos.Add((a, cliente));
            }
        }

        var pedidos = await PedidosAsync(empresaId, elegidos, comando.Agrupacion, ct).ConfigureAwait(false);
        var habituales = comando.FormaPagoId is not null || elegidos.TrueForAll(e => e.Albaran.FormaPagoId is null) ? null
            : await _cabeceras.HabitualesAsync(empresaId, elegidos.ConvertAll(e => e.Cliente), ct).ConfigureAwait(false);
        var grupos = Agrupar(elegidos, comando.Agrupacion, solo is null ? null : PeriodicidadFactura.Mensual, pedidos, habituales);
        var variosComerciales = grupos.GroupBy(g => (g.Cliente.Id, g.Periodo)).Where(x => x.Select(g => g.Albaranes[0].ComercialId).Distinct().Count() > 1).Select(x => x.Key).ToHashSet();
        var variasFormas = habituales is null ? [] : grupos.GroupBy(g => (g.Cliente.Id, g.Periodo)).Where(x => x.Select(Forma).Distinct().Count() > 1).Select(x => x.Key).ToHashSet();
        var variasMonedas = grupos.GroupBy(g => (g.Cliente.Id, g.Periodo)).Where(x => x.Select(g => g.Albaranes[0].Divisa).Distinct().Count() > 1).Select(x => x.Key).ToHashSet();
        var porCalcular = grupos.Take(Maximo).ToList();
        var calculadas = await CalcularAsync(empresaId, porCalcular.ConvertAll(g => new FacturaPorCalcular(g.Cliente.Id, g.Albaranes,
            new FacturarAlbaranesComando(g.Albaranes.ConvertAll(a => a.Id), fecha, FormaPagoId: comando.FormaPagoId,
                Lineas: g.Lineas.ConvertAll(l => new LineaAlbaranAFacturar(l.Linea.Id, l.Linea.PendienteFacturar)), Serie: comando.Serie),
            g.Lineas.SelectMany(l => new[] { l.Linea.PedidoId ?? l.Linea.PresupuestoId, l.Albaran.Id }).OfType<Guid>().Distinct().ToList())), ct).ConfigureAwait(false);
        if (calculadas.EsFallo)
        {
            return Resultado.Fallo<PropuestaFacturacion>(calculadas.Error);
        }

        var facturas = new List<FacturaPropuesta>();
        foreach (var (g, (peticion, prevista, suyos)) in porCalcular.Zip(calculadas.Valor))
        {
            var avisos = new List<string>(suyos);
            if (prevista is { EsCorrecto: true, Valor.AvisoRiesgo: { } riesgo })
            {
                avisos.Add(riesgo);
            }

            if (prevista is { EsCorrecto: true, Valor.AvisoIva: { } iva })
            {
                avisos.Add(iva);
            }

            if (prevista is { EsCorrecto: true, Valor.AvisoNif: { } nif })
            {
                avisos.Add(nif);
            }

            if (PeriodosFactura.UltimoDia(g.Periodo.Hasta) is var limite && fecha > limite)
            {
                avisos.Add($"Estas entregas había que facturarlas como muy tarde el {limite:dd/MM/yyyy}.");
            }

            facturas.Add(new FacturaPropuesta(Clave(g), g.Cliente.Id, g.Albaranes[0].PagadorNombre, Detalle(g, pedidos, variosComerciales.Contains((g.Cliente.Id, g.Periodo)), variasFormas.Contains((g.Cliente.Id, g.Periodo)), variasMonedas.Contains((g.Cliente.Id, g.Periodo))),
                g.Periodo.Desde, g.Periodo.Hasta, g.Periodo.Hasta <= hasta,
                g.Albaranes.ConvertAll(a =>
                {
                    var suyas = g.Lineas.Where(l => l.Albaran == a).Select(l => l.Linea).ToList();
                    return new AlbaranPropuesto(a.Id, a.NumeroCompleto, a.Fecha, a.Referencia, a.Moneda.AEuros(Redondeo.Dos(suyas.Sum(l => l.BaseDe(l.PendienteFacturar)))), a.Lineas.Any(l => l.PendienteFacturar > 0m && !suyas.Contains(l)),
                        a.FacturarAId is null ? null : a.ClienteNombre);
                }),
                prevista.EsCorrecto ? prevista.Valor : null, prevista.EsFallo ? prevista.Error.Mensaje : null, prevista.EsFallo ? prevista.Error.Codigo : null, avisos,
                prevista.EsCorrecto ? peticion with { TotalPrevisto = prevista.Valor.TotalDivisa ?? prevista.Valor.Total } : null));
        }

        return Resultado.Ok(new PropuestaFacturacion(fecha, facturas, fuera.OrderBy(a => a.ClienteNombre, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Fecha).ToList(),
            Math.Max(0, grupos.Count - Maximo), await AvisosAsync(empresaId, fecha, facturas, ct).ConfigureAwait(false)));

        static AlbaranFuera Fuera(AlbaranVenta a, string motivo, bool elegido = false) =>
            new(a.Id, a.NumeroCompleto, a.Fecha, a.PagadorNombre, motivo, elegido, a.FacturarAId is null ? null : a.ClienteNombre);

        Guid? Forma(Grupo g) => g.Albaranes[0].FormaPagoId ?? (habituales!.TryGetValue(g.Cliente.Id, out var suya) ? suya : null);
    }

    /// <summary>
    /// Calcula las facturas en varias partes a la vez, cada una con su conexión: con cientos de clientes, una detrás de otra se hace esperar. Las de un
    /// cliente van siempre en la misma parte y en su orden. Así, además, los avisos de cada ficha van en sus facturas y no en la cabecera de la respuesta.
    /// </summary>
    private async Task<Resultado<IReadOnlyList<FacturaCalculada>>> CalcularAsync(Guid empresaId, List<FacturaPorCalcular> facturas, CancellationToken ct)
    {
        var partes = Enumerable.Range(0, Math.Clamp(facturas.Count / PorParte, 1, Partes)).Select(_ => new List<int>()).ToList();
        foreach (var delCliente in Enumerable.Range(0, facturas.Count).GroupBy(i => facturas[i].ClienteId))
        {
            partes.MinBy(p => p.Count)!.AddRange(delCliente);
        }

        var hechas = await Task.WhenAll(partes.Select(parte => _aislado.EjecutarAsync<CalcularFacturasDeAlbaranes, IReadOnlyList<FacturaCalculada>>(empresaId,
            caso => caso.EjecutarAsync(empresaId, parte.ConvertAll(i => facturas[i]), ct)))).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (Array.Find(hechas, h => h.EsFallo) is { } fallo)
        {
            return fallo;
        }

        var enOrden = new FacturaCalculada[facturas.Count];
        for (var p = 0; p < partes.Count; p++)
        {
            for (var i = 0; i < partes[p].Count; i++)
            {
                enOrden[partes[p][i]] = hechas[p].Valor[i];
            }
        }

        return Resultado.Ok<IReadOnlyList<FacturaCalculada>>(enOrden);
    }

    /// <param name="cliente">Aquel al que se factura.</param>
    /// <param name="recibe">El que lo recibió.</param>
    private static bool Entra(PrepararFacturacionComando c, AlbaranVenta a, ClienteDto cliente, ClienteDto? recibe) =>
        (c.AlmacenId is null || a.AlmacenId == c.AlmacenId)
        && (c.ComercialId is null || a.ComercialId == c.ComercialId)
        && (c.ZonaId is null || recibe?.ZonaRepartoId == c.ZonaId)
        && (c.Periodicidad is null || cliente.PeriodicidadFactura == c.Periodicidad)
        && (string.IsNullOrWhiteSpace(c.TipoCliente) || string.Equals(cliente.Tipo?.Trim(), c.TipoCliente.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Reparte las líneas en facturas: por cliente, periodo, moneda, comercial y forma de pago, y además por lo que diga la ficha. Van por orden de cliente y de fecha.</summary>
    /// <param name="habituales">Cómo paga cada cliente. Null = no se separan por forma de pago.</param>
    private static List<Grupo> Agrupar(IEnumerable<(AlbaranVenta Albaran, ClienteDto Cliente)> albaranes, AgrupacionFactura? agrupacion, PeriodicidadFactura? periodicidad,
        Dictionary<Guid, PedidoVenta> pedidos, IReadOnlyDictionary<Guid, Guid>? habituales) => albaranes
        .SelectMany(x => x.Albaran.Lineas.Where(l => l.PendienteFacturar > 0m).Select(l => (x.Albaran, x.Cliente, Linea: l)))
        .GroupBy(x =>
        {
            var como = agrupacion ?? x.Cliente.AgrupacionFactura;
            var separa = como switch
            {
                AgrupacionFactura.PorDireccion => $"{x.Albaran.ClienteId:N}{Texto(x.Albaran.DireccionEnvio)}",
                AgrupacionFactura.PorPedido => (x.Linea.PedidoId ?? x.Albaran.Id).ToString("N"),
                AgrupacionFactura.PorReferencia => Texto(SuReferencia(x.Albaran, x.Linea, pedidos)),
                AgrupacionFactura.PorAlbaran => x.Albaran.Id.ToString("N"),
                _ => string.Empty,
            };
            return (x.Cliente.Id, Periodo: PeriodosFactura.De(x.Albaran.Fecha, periodicidad ?? x.Cliente.PeriodicidadFactura), x.Albaran.Divisa, x.Albaran.ComercialId, como, separa,
                Forma: habituales is null ? null : x.Albaran.FormaPagoId ?? (habituales.TryGetValue(x.Cliente.Id, out var suya) ? suya : (Guid?)null));
        })
        .Select(g => new Grupo(g.First().Cliente, g.Key.Periodo, g.Key.como,
            g.OrderBy(x => x.Albaran.Fecha).ThenBy(x => x.Albaran.Numero).ThenBy(x => x.Linea.Orden).Select(x => (x.Albaran, x.Linea)).ToList()))
        .OrderBy(g => g.Albaranes[0].PagadorNombre, StringComparer.CurrentCultureIgnoreCase).ThenBy(g => g.Cliente.Id).ThenBy(g => g.Periodo.Desde)
        .ThenBy(g => g.Albaranes[0].Fecha).ThenBy(g => g.Albaranes[0].Numero)
        .ToList();

    private static string Texto(string? texto) => (texto ?? string.Empty).Trim().ToUpperInvariant();

    /// <summary>La misma factura tiene la misma clave cada vez que se prepara, mientras empiece por la misma línea.</summary>
    private static string Clave(Grupo g) => g.Lineas[0].Linea.Id.ToString("N");

    private static string? SuReferencia(AlbaranVenta a, LineaAlbaranVenta l, Dictionary<Guid, PedidoVenta> pedidos) =>
        FacturarAlbaranesVenta.SuReferencia(a, l.PedidoId is { } id ? pedidos.GetValueOrDefault(id) : null);

    private static string? Detalle(Grupo g, Dictionary<Guid, PedidoVenta> pedidos, bool conComercial, bool conForma, bool conMoneda)
    {
        var a = g.Albaranes[0];
        var distingue = g.Agrupacion switch
        {
            AgrupacionFactura.PorDireccion => string.IsNullOrWhiteSpace(a.DireccionEnvio) ? "En su domicilio" : a.DireccionEnvio,
            AgrupacionFactura.PorPedido when g.Lineas[0].Linea.PedidoId is { } id && pedidos.TryGetValue(id, out var p) => $"Pedido {p.NumeroCompleto}{(p.Referencia is { } suya ? $" · Su ref. {suya}" : "")}",
            AgrupacionFactura.PorPedido => "Sin pedido",
            AgrupacionFactura.PorReferencia => SuReferencia(a, g.Lineas[0].Linea, pedidos) is { Length: > 0 } suya ? $"Referencia {suya}" : "Sin referencia",
            _ => null,
        };
        var recibe = g.Albaranes.Exists(x => x.FacturarAId is not null) && g.Albaranes.TrueForAll(x => x.ClienteId == a.ClienteId) ? $"Entregado a {a.ClienteNombre}" : null;
        var detalle = string.Join(" · ", new[] { recibe, distingue, conComercial ? a.ComercialNombre ?? "Sin comercial" : null, conForma ? a.FormaPagoNombre ?? "Forma de pago del cliente" : null,
            conMoneda ? $"En {(a.Moneda.EsEuro ? "euros" : a.Divisa)}" : null }.OfType<string>());
        return detalle.Length == 0 ? null : detalle;
    }

    /// <summary>Los pedidos de lo que se separa por pedido o por referencia.</summary>
    private async Task<Dictionary<Guid, PedidoVenta>> PedidosAsync(Guid empresaId, List<(AlbaranVenta Albaran, ClienteDto Cliente)> albaranes, AgrupacionFactura? agrupacion, CancellationToken ct)
    {
        var ids = albaranes.Where(x => (agrupacion ?? x.Cliente.AgrupacionFactura) is AgrupacionFactura.PorPedido or AgrupacionFactura.PorReferencia)
            .SelectMany(x => x.Albaran.Lineas.Where(l => l.PendienteFacturar > 0m)).Select(l => l.PedidoId).OfType<Guid>().Distinct().ToList();
        return ids.Count == 0 ? [] : (await _pedidos.ListarPorIdsAsync(empresaId, ids, ct).ConfigureAwait(false)).ToDictionary(p => p.Id);
    }

    /// <summary>Las series que ya tienen facturas con una fecha posterior: los números dejarían de ir en el orden de las fechas.</summary>
    private async Task<IReadOnlyList<string>> AvisosAsync(Guid empresaId, DateOnly fecha, List<FacturaPropuesta> facturas, CancellationToken ct)
    {
        var avisos = new List<string>();
        foreach (var serie in facturas.Where(f => f.Factura is not null)
            .Select(f => string.IsNullOrWhiteSpace(f.Factura!.Serie) ? SerieNumeracion.PrefijoFacturaPorDefecto : f.Factura.Serie.Trim().ToUpperInvariant()).Distinct(StringComparer.Ordinal))
        {
            if (await _facturas.UltimaFechaAsync(empresaId, serie, fecha.Year, ct).ConfigureAwait(false) is { } ultima && ultima > fecha)
            {
                avisos.Add($"La serie {serie} ya tiene facturas del {ultima:dd/MM/yyyy}. Con fecha {fecha:dd/MM/yyyy}, estas llevarían un número mayor y una fecha anterior.");
            }
        }

        return avisos;
    }
}

/// <param name="Documentos">De qué pedidos, presupuestos y albaranes lleva algo.</param>
internal sealed record FacturaPorCalcular(Guid ClienteId, IReadOnlyList<AlbaranVenta> Albaranes, FacturarAlbaranesComando Peticion, IReadOnlyList<Guid> Documentos);

/// <param name="Peticion">Con la que hay que emitirla.</param>
/// <param name="Avisos">Los de su cliente: un bloqueo que solo avisa, por ejemplo.</param>
internal sealed record FacturaCalculada(FacturarAlbaranesComando Peticion, Resultado<FacturaPrevista> Factura, IReadOnlyList<string> Avisos);

/// <summary>Calcula cómo saldrían varias facturas de albaranes, una detrás de otra. No guarda nada.</summary>
public sealed class CalcularFacturasDeAlbaranes
{
    private readonly FacturarAlbaranesVenta _facturar;
    private readonly IAvisosPeticion _avisos;

    public CalcularFacturasDeAlbaranes(FacturarAlbaranesVenta facturar, IAvisosPeticion avisos)
    {
        _facturar = facturar;
        _avisos = avisos;
    }

    internal async Task<Resultado<IReadOnlyList<FacturaCalculada>>> EjecutarAsync(Guid empresaId, IReadOnlyList<FacturaPorCalcular> facturas, CancellationToken ct)
    {
        var calculadas = new List<FacturaCalculada>(facturas.Count);
        var avisosDelCliente = new Dictionary<Guid, List<string>>();
        var vistos = new HashSet<Guid>();
        foreach (var f in facturas)
        {
            // Quien lo pidió ya no espera. No se le pasa el corte a cada cálculo: sería un error en el registro.
            if (ct.IsCancellationRequested)
            {
                break;
            }

            // Si un pedido, un presupuesto o un albarán se reparte en varias facturas, sus cargos de importe fijo van solo en la primera.
            var peticion = f.Documentos.Where(vistos.Contains).ToList() is { Count: > 0 } enOtra ? f.Peticion with { SinCargosFijosDe = enOtra } : f.Peticion;
            var yaAvisado = _avisos.Avisos.Count;
            var prevista = await _facturar.PreverAsync(empresaId, f.Albaranes, peticion, CancellationToken.None).ConfigureAwait(false);
            if (prevista.EsCorrecto)
            {
                vistos.UnionWith(f.Documentos);
            }

            if (!avisosDelCliente.TryGetValue(f.ClienteId, out var suyos))
            {
                avisosDelCliente[f.ClienteId] = suyos = [.. _avisos.Avisos.Skip(yaAvisado)];
            }

            calculadas.Add(new FacturaCalculada(peticion, prevista, suyos));
        }

        return Resultado.Ok<IReadOnlyList<FacturaCalculada>>(calculadas);
    }
}

/// <summary>Cómo ha ido una de las facturas de un bloque: la factura hecha o por qué no se ha hecho.</summary>
public sealed record FacturaDeBloque(Guid? FacturaId, string? NumeroCompleto, decimal? Total, string? AvisoRiesgo, string? Error, string? CodigoError);

/// <summary>
/// Emite varias facturas de albaranes seguidas, cada una por su cuenta: si una no se puede hacer, se dice por qué y se sigue con la siguiente. Los números se
/// dan en el orden en que se piden.
/// </summary>
public sealed class FacturarEnBloque
{
    /// <summary>Cuántas facturas se emiten en una petición. La pantalla envía las que haya de pocas en pocas, y así puede enseñar por dónde va y parar.</summary>
    public const int Maximo = 25;

    private readonly IEjecutorAislado _aislado;

    public FacturarEnBloque(IEjecutorAislado aislado) => _aislado = aislado;

    public async Task<Resultado<IReadOnlyList<FacturaDeBloque>>> EjecutarAsync(Guid empresaId, IReadOnlyList<FacturarAlbaranesComando>? facturas, CancellationToken ct = default)
    {
        if (facturas is not { Count: > 0 and <= Maximo })
        {
            return Resultado.Fallo<IReadOnlyList<FacturaDeBloque>>(Error.Validacion("facturacion.cuantas", $"Envía entre 1 y {Maximo} facturas cada vez."));
        }

        var hechas = new List<FacturaDeBloque>();
        foreach (var f in facturas)
        {
            // Si quien lo pidió ya no espera, no se empieza otra; la que esté a medias se termina.
            if (ct.IsCancellationRequested)
            {
                break;
            }

            var r = await _aislado.EjecutarAsync<FacturarAlbaranesVenta, FacturaDto>(empresaId, caso => caso.EjecutarAsync(empresaId, f, CancellationToken.None)).ConfigureAwait(false);
            hechas.Add(r.EsCorrecto
                ? new FacturaDeBloque(r.Valor.Id, r.Valor.NumeroCompleto, r.Valor.Total, r.Valor.AvisoRiesgo, null, null)
                : new FacturaDeBloque(null, null, null, null, r.Error.Mensaje, r.Error.Codigo));
        }

        return Resultado.Ok<IReadOnlyList<FacturaDeBloque>>(hechas);
    }
}
