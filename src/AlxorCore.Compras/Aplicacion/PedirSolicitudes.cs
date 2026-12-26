using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Las líneas de un pedido que piden lo de una solicitud: comprueba que se pueda pedir y que nadie lo haya pedido ya.</summary>
public sealed class LineasSolicitadas
{
    private readonly IRepositorioSolicitudes _solicitudes;
    private readonly IUnidadDeTrabajoCompras _unidad;

    public LineasSolicitadas(IRepositorioSolicitudes solicitudes, IUnidadDeTrabajoCompras unidad)
    {
        _solicitudes = solicitudes;
        _unidad = unidad;
    }

    /// <param name="solicitudId">La que se pide entera: las líneas que no digan a cuál corresponden se ligan por el artículo o la descripción. Null = solo cuentan las que lo digan.</param>
    internal async Task<Resultado<IReadOnlyList<LineaPedidoComando>>> LigarAsync(Guid empresaId, Guid? solicitudId, IReadOnlyList<LineaPedidoComando> lineas, CancellationToken ct)
    {
        var dichas = lineas.Where(l => l.Id is null).Select(l => l.LineaSolicitudId).OfType<Guid>().ToHashSet();
        if (solicitudId is null && dichas.Count == 0)
        {
            return Resultado.Ok(lineas);
        }

        // Que otro no esté pidiendo lo mismo a la vez.
        await _unidad.BloquearAsync(Turnos.Compras(empresaId), ct).ConfigureAwait(false);
        var entera = solicitudId is { } id ? await _solicitudes.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) : null;
        if (solicitudId is not null && entera is null)
        {
            return No(ConsultarSolicitudes.NoExiste());
        }

        var solicitudes = dichas.Count == 0 ? [] : await _solicitudes.DeLineasAsync(empresaId, dichas, ct).ConfigureAwait(false);
        var suyas = (entera is null ? solicitudes : [entera, .. solicitudes.Where(s => s.Id != entera.Id)]).SelectMany(s => s.Lineas.Select(l => (Solicitud: s, Linea: l))).ToDictionary(x => x.Linea.Id);
        var pedidas = (await _solicitudes.PedidosDeLineasAsync(empresaId, suyas.Keys, ct).ConfigureAwait(false)).ToLookup(p => p.LineaSolicitudId, p => p.EnStock);
        decimal Pendiente(LineaSolicitud l) => l.Pendiente(pedidas[l.Id].Sum());

        var libres = (entera?.Lineas ?? []).Where(l => !dichas.Contains(l.Id) && Pendiente(l) > 0m).ToList();
        if (entera is not null && (entera.NoSePuedePedir(Guid.Empty) ?? (dichas.Count == 0 && libres.Count == 0 ? YaPedida(entera, null) : null)) is { } noSePide)
        {
            return No(noSePide);
        }

        var quedan = new List<LineaPedidoComando>(lineas.Count);
        foreach (var l in lineas)
        {
            if (l.Id is not null)
            {
                quedan.Add(l);
                continue;
            }

            var ligada = l.LineaSolicitudId is { } dicha ? suyas.GetValueOrDefault(dicha).Linea : libres.Find(x => EsLaDe(l, x));
            if (l.LineaSolicitudId is { } pedida)
            {
                if (ligada is null)
                {
                    return No(Error.NoEncontrado("solicitud.linea_desconocida", "Una de las líneas solicitadas no existe."));
                }

                var solicitud = suyas[pedida].Solicitud;
                if ((solicitud.NoSePuedePedir(pedida) ?? (Pendiente(ligada) > 0m ? null : YaPedida(solicitud, ligada))) is { } error)
                {
                    return No(error);
                }
            }
            else if (ligada is not null)
            {
                libres.Remove(ligada);
            }

            quedan.Add(ligada is null ? l : l with { LineaSolicitudId = ligada.Id, PrecioEstimado = l.Unidad is null || string.Equals(l.Unidad.Trim(), ligada.Unidad, StringComparison.OrdinalIgnoreCase) ? ligada.PrecioEstimado : null });
        }

        return Resultado.Ok<IReadOnlyList<LineaPedidoComando>>(quedan);
    }

    private static bool EsLaDe(LineaPedidoComando l, LineaSolicitud solicitada) =>
        l.ProductoId is not null ? l.ProductoId == solicitada.ProductoId : string.Equals(l.Descripcion?.Trim(), solicitada.Descripcion, StringComparison.OrdinalIgnoreCase);

    private static Error YaPedida(SolicitudCompra solicitud, LineaSolicitud? linea) =>
        Error.Conflicto("solicitud.ya_pedida", linea is null ? $"La solicitud {solicitud.NumeroCompleto} no tiene nada pendiente de pedir." : $"«{linea.Descripcion}» ya está pedida en la solicitud {solicitud.NumeroCompleto}.");

    private static Resultado<IReadOnlyList<LineaPedidoComando>> No(Error error) => Resultado.Fallo<IReadOnlyList<LineaPedidoComando>>(error);
}

/// <summary>Convierte lo solicitado y aprobado en pedidos: uno por proveedor y centro de coste, aunque venga de varias solicitudes.</summary>
public sealed class PedirSolicitudes
{
    private readonly IRepositorioSolicitudes _solicitudes;
    private readonly CabecerasDePedido _cabeceras;
    private readonly IEjecutorAislado _aislado;
    private readonly IReloj _reloj;

    public PedirSolicitudes(IRepositorioSolicitudes solicitudes, CabecerasDePedido cabeceras, IEjecutorAislado aislado, IReloj reloj)
    {
        _solicitudes = solicitudes;
        _cabeceras = cabeceras;
        _aislado = aislado;
        _reloj = reloj;
    }

    /// <summary>Un proveedor al que no se le puede pedir no impide los pedidos a los demás. Si no se puede hacer ninguno, falla.</summary>
    public async Task<Resultado<IReadOnlyList<PedidoDeSolicitudesDto>>> EjecutarAsync(Guid empresaId, PedirSolicitudesComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var pedidas = comando.Lineas ?? [];
        if (pedidas.Count == 0)
        {
            return No(Error.Validacion("solicitud.sin_lineas", "Selecciona las líneas que se piden."));
        }

        if (pedidas.GroupBy(l => l.LineaId).Any(g => g.Count() > 1 && g.Select(l => (l.ProveedorId, l.ProveedorTexto)).Distinct().Count() < g.Count()))
        {
            return No(Error.Validacion("solicitud.linea_repetida", "Una de las líneas está dos veces para el mismo proveedor."));
        }

        var suyas = (await _solicitudes.DeLineasAsync(empresaId, pedidas.Select(l => l.LineaId).Distinct().ToList(), ct).ConfigureAwait(false))
            .SelectMany(s => s.Lineas.Select(l => (Solicitud: s, Linea: l))).ToDictionary(x => x.Linea.Id);
        var porPedir = new List<PorPedir>(pedidas.Count);
        foreach (var l in pedidas)
        {
            if (!suyas.TryGetValue(l.LineaId, out var suya))
            {
                return No(Error.NoEncontrado("solicitud.linea_desconocida", "Una de las líneas solicitadas no existe."));
            }

            var (proveedorId, texto) = l.ProveedorId is not null || !string.IsNullOrWhiteSpace(l.ProveedorTexto) ? (l.ProveedorId, l.ProveedorTexto?.Trim()) : (suya.Linea.ProveedorId, suya.Linea.ProveedorTexto);
            if (proveedorId is null && string.IsNullOrWhiteSpace(texto))
            {
                return No(Error.Validacion("solicitud.sin_proveedor", $"Indica el proveedor de «{suya.Linea.Descripcion}»."));
            }

            porPedir.Add(new PorPedir(suya.Solicitud, suya.Linea, l.Cantidad, proveedorId, proveedorId is null ? texto : null));
        }

        // Lo que no diga cuánto, todo lo que falte.
        var yaPedidas = (await _solicitudes.PedidosDeLineasAsync(empresaId, porPedir.Select(p => p.Linea.Id).Distinct().ToList(), ct).ConfigureAwait(false)).ToLookup(p => p.LineaSolicitudId, p => p.EnStock);
        var hechos = new List<PedidoDeSolicitudesDto>();
        Error? primero = null;
        foreach (var grupo in porPedir.GroupBy(p => (p.ProveedorId, Texto: p.ProveedorTexto?.ToUpperInvariant(), p.Solicitud.CentroCosteId)))
        {
            var nombre = grupo.Key.ProveedorId is { } id ? (await _cabeceras.ProveedorAsync(id, ct).ConfigureAwait(false))?.Nombre ?? "—" : grupo.First().ProveedorTexto!;
            var hecho = await _aislado.EjecutarAsync<CrearPedido, PedidoDto>(empresaId, caso => caso.EjecutarAsync(empresaId, Pedido([.. grupo], comando.Confirmar, l => l.Pendiente(yaPedidas[l.Id].Sum())), ct)).ConfigureAwait(false);
            primero ??= hecho.EsFallo ? hecho.Error : null;
            hechos.Add(hecho.EsFallo ? new(nombre, null, null, null, null, null, hecho.Error.Mensaje)
                : new(nombre, hecho.Valor.Id, hecho.Valor.NumeroCompleto, hecho.Valor.Situacion, hecho.Valor.Total, hecho.Valor.Divisa, null));
        }

        return hechos.TrueForAll(h => h.PedidoId is null) ? No(primero!) : Resultado.Ok<IReadOnlyList<PedidoDeSolicitudesDto>>(hechos);
    }

    private CrearPedidoComando Pedido(IReadOnlyList<PorPedir> lineas, bool confirmar, Func<LineaSolicitud, decimal> pendiente)
    {
        // Lo que es igual en todas va en la cabecera del pedido; lo demás, en cada línea.
        var hoy = _reloj.Hoy;
        var almacenes = lineas.Select(l => l.Solicitud.AlmacenId).Distinct().ToList();
        var fechas = lineas.Select(l => l.Necesaria(hoy)).Distinct().ToList();
        return new CrearPedidoComando(lineas[0].ProveedorTexto, lineas.Select(l => new LineaPedidoComando(l.Linea.Descripcion, l.Cantidad ?? pendiente(l.Linea), null, l.Linea.ProductoId, l.Linea.Unidad)
        {
            LineaSolicitudId = l.Linea.Id,
            AlmacenId = almacenes.Count > 1 ? l.Solicitud.AlmacenId : null,
            FechaPrevista = fechas.Count > 1 ? l.Necesaria(hoy) : null,
        }).ToList(), lineas[0].ProveedorId, hoy, AlmacenId: almacenes.Count == 1 ? almacenes[0] : null, CentroCosteId: lineas[0].Solicitud.CentroCosteId)
        {
            FechaPrevista = fechas.Count == 1 ? fechas[0] : null,
            Confirmar = confirmar,
        };
    }

    private static Resultado<IReadOnlyList<PedidoDeSolicitudesDto>> No(Error error) => Resultado.Fallo<IReadOnlyList<PedidoDeSolicitudesDto>>(error);

    private sealed record PorPedir(SolicitudCompra Solicitud, LineaSolicitud Linea, decimal? Cantidad, Guid? ProveedorId, string? ProveedorTexto)
    {
        /// <summary>Cuándo hace falta. Si ya ha pasado, lo que tarde el proveedor.</summary>
        public DateOnly? Necesaria(DateOnly hoy) => (Linea.FechaNecesaria ?? Solicitud.FechaNecesaria) is { } fecha && fecha >= hoy ? fecha : null;
    }
}
