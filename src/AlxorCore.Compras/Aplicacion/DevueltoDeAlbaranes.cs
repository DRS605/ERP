using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>
/// Mantiene de acuerdo los albaranes de compra y las devoluciones de su mercancía: lo devuelto que el proveedor no había facturado deja de esperarse en una factura, y lo que sí, queda por
/// abonar. Cambia al salir una devolución, al anularla y al facturar o dejar de facturar el albarán. Quien lo pide guarda los cambios.
/// </summary>
public sealed class DevueltoDeAlbaranes
{
    private readonly IRepositorioDevolucionesCompra _devoluciones;
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly IRepositorioPedidos _pedidos;
    private readonly ContabilidadAlbaranesCompra _contabilidad;

    public DevueltoDeAlbaranes(IRepositorioDevolucionesCompra devoluciones, IRepositorioAlbaranes albaranes, IRepositorioPedidos pedidos, ContabilidadAlbaranesCompra contabilidad) =>
        (_devoluciones, _albaranes, _pedidos, _contabilidad) = (devoluciones, albaranes, pedidos, contabilidad);

    /// <param name="nueva">Una devolución de su mercancía que puede no estar guardada aún.</param>
    internal async Task PonerAlDiaAsync(AlbaranCompra albaran, DevolucionCompra? nueva, CancellationToken ct)
    {
        var guardadas = await _devoluciones.DeAlbaranesAsync(albaran.EmpresaId, [albaran.Id], ct).ConfigureAwait(false);
        var suyas = (nueva is null || guardadas.Any(d => d.Id == nueva.Id) ? guardadas : guardadas.Append(nueva)).Where(d => d.HaSalido).OrderBy(d => d.FechaSalida).ThenBy(d => d.CreadoEn).ToList();
        if (suyas.Count == 0 && albaran.Lineas.All(l => l.CantidadDevuelta == 0m))
        {
            return;
        }

        var lineas = suyas.SelectMany(d => d.Lineas.Where(l => l.AlbaranId == albaran.Id).Select(l => (Devolucion: d, Linea: l))).ToLookup(x => x.Linea.LineaAlbaranId!.Value);
        var pedidos = await PedidosDeAlbaranCompra.LeerAsync(_pedidos, albaran, ct).ConfigureAwait(false);
        PedidosDeAlbaranCompra.Cambiar(albaran, pedidos, () =>
        {
            albaran.AnotarDevuelto(lineas.ToDictionary(g => g.Key, g => g.Sum(x => x.Devolucion.NoSeFactura(x.Linea))));
            return true;
        });

        // Se descuenta primero lo que se devolvió antes. De una reposición, nada: su valor está en la factura de la mercancía a la que sustituye.
        var alDia = new List<(DevolucionCompra Devolucion, LineaDevueltaAlDia Linea)>();
        foreach (var recibida in albaran.Lineas)
        {
            var quedan = albaran.DevolucionId is null ? recibida.CantidadDescontada : 0m;
            foreach (var (devolucion, linea) in lineas[recibida.Id])
            {
                var descontada = Math.Min(quedan, Math.Max(0m, devolucion.NoSeFactura(linea) - linea.CantidadAbonada));
                quedan -= descontada;
                var datos = DevolucionCompra.DatosDe(linea);
                alDia.Add((devolucion, devolucion.Abonos.Count > 0 ? new(linea.Id, descontada, datos, linea.SinValorar) : new(linea.Id, descontada, ConSuPrecio(datos, albaran, recibida), recibida.SinValorar)));
            }
        }

        foreach (var devolucion in suyas)
        {
            devolucion.PonerAlDia(alDia.Where(x => x.Devolucion == devolucion).Select(x => x.Linea).ToList());
        }
    }

    /// <summary>Lo que vale lo devuelto: a cuánto se recibió o, si reponía otra mercancía, lo que costó aquella.</summary>
    internal static DatosLineaCompra ConSuPrecio(DatosLineaCompra datos, AlbaranCompra albaran, LineaAlbaran recibida) =>
        recibida.CosteRepuesto is { } repuesto ? datos with { Precio = albaran.Moneda.PrecioDeEuros(repuesto), Descuento = 0m, Descuento2 = 0m }
            : datos with { Precio = recibida.PrecioUnitario, Descuento = recibida.Descuento, Descuento2 = recibida.Descuento2 };

    /// <summary>Lo que costó, en euros, cada unidad de las líneas de una devolución que se recibieron con esos albaranes.</summary>
    internal static Dictionary<Guid, decimal?> Costes(DevolucionCompra devolucion, IReadOnlyCollection<AlbaranCompra> albaranes)
    {
        var recibidas = albaranes.SelectMany(a => a.Lineas.Select(l => (Albaran: a, Linea: l))).ToDictionary(x => x.Linea.Id);
        return devolucion.Lineas.Where(l => l.LineaAlbaranId is { } id && recibidas.ContainsKey(id)).ToDictionary(l => l.Id, l => recibidas[l.LineaAlbaranId!.Value] is var r ? r.Albaran.CosteDeEntrada(r.Linea) : null);
    }

    /// <summary>Lo que se contabiliza de cada albarán, para saber después cuáles han cambiado.</summary>
    internal static Dictionary<Guid, string> QueSeContabiliza(IEnumerable<AlbaranCompra> albaranes) => albaranes.DistinctBy(a => a.Id).ToDictionary(a => a.Id, ContabilidadAlbaranesCompra.QueSeContabiliza);

    /// <summary>Prepara el asiento de los albaranes que valen otra cosa que antes.</summary>
    /// <returns>Lo que hay que deshacer después de guardar.</returns>
    internal async Task<IReadOnlyList<Guid>> RenovarAsync(IEnumerable<AlbaranCompra> albaranes, IReadOnlyDictionary<Guid, string> antes, CancellationToken ct)
    {
        var anteriores = new List<Guid>();
        foreach (var albaran in albaranes.DistinctBy(a => a.Id))
        {
            if (!string.Equals(antes[albaran.Id], ContabilidadAlbaranesCompra.QueSeContabiliza(albaran), StringComparison.Ordinal))
            {
                anteriores.Add(await _contabilidad.RenovarAsync(albaran, ct).ConfigureAwait(false));
            }
        }

        return anteriores;
    }

    /// <summary>Los albaranes de una devolución, con seguimiento.</summary>
    internal async Task<IReadOnlyList<AlbaranCompra>> AlbaranesDeAsync(DevolucionCompra devolucion, CancellationToken ct) =>
        devolucion.Lineas.Select(l => l.LineaAlbaranId).OfType<Guid>().Distinct().ToList() is { Count: > 0 } lineas
            ? await _albaranes.DeLineasAsync(devolucion.EmpresaId, lineas, [], ct).ConfigureAwait(false) : [];

    /// <summary>Por qué no se puede tocar la mercancía de un albarán: hay devoluciones suyas.</summary>
    internal async Task<Error?> ConDevolucionesAsync(AlbaranCompra albaran, string paraQue, CancellationToken ct) =>
        (await _devoluciones.DeAlbaranesAsync(albaran.EmpresaId, [albaran.Id], ct).ConfigureAwait(false)).FirstOrDefault(d => d.Estado is not EstadoDevolucionCompra.Anulada) is { } suya
            ? Error.Conflicto("albaran.con_devoluciones", $"El albarán {albaran.NumeroCompleto} tiene mercancía en la devolución {suya.NumeroCompleto}: anúlala antes de {paraQue}.")
            : null;

    /// <summary>Una factura rectificativa que se anula, se rechaza o se elimina deja de abonar sus devoluciones.</summary>
    internal async Task DeshacerAbonoAsync(Guid empresaId, Guid facturaId, CancellationToken ct)
    {
        foreach (var devolucion in await _devoluciones.DeFacturaAsync(empresaId, facturaId, ct).ConfigureAwait(false))
        {
            devolucion.DeshacerAbono(facturaId);
        }
    }

    /// <summary>Se anula un albarán que reponía una devolución: vuelve a estar pendiente, y con ella lo que se espera de sus albaranes.</summary>
    /// <returns>Lo que hay que deshacer en contabilidad después de guardar.</returns>
    internal async Task<IReadOnlyList<Guid>> DeshacerReposicionAsync(AlbaranCompra albaran, CancellationToken ct)
    {
        if (albaran.DevolucionId is not { } id || await _devoluciones.ObtenerAsync(albaran.EmpresaId, id, ct).ConfigureAwait(false) is not { } devolucion)
        {
            return [];
        }

        var suyos = await AlbaranesDeAsync(devolucion, ct).ConfigureAwait(false);
        var antes = QueSeContabiliza(suyos);
        devolucion.DeshacerReposicion(albaran.Id);
        foreach (var suyo in suyos)
        {
            await PonerAlDiaAsync(suyo, devolucion, ct).ConfigureAwait(false);
        }

        return await RenovarAsync(suyos, antes, ct).ConfigureAwait(false);
    }
}
