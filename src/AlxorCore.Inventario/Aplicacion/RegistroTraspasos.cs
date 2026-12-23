using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

/// <summary>Los movimientos que ha dejado una línea de un documento al sacarla.</summary>
public sealed record LineaSacada(LineaDocumentoAlmacen Linea, IReadOnlyList<MovimientoInventario> Movimientos);

/// <summary>Lo que hacen igual todos los documentos de almacén: sacar sus líneas y valorar lo que se mueve. No guarda.</summary>
public sealed class MovimientosDeDocumento
{
    private readonly IRepositorioExistencias _existencias;
    private readonly SalidasStock _salidas;
    private readonly StockPorLotes _stock;
    private readonly IValoracionArticulos _valoracion;

    public MovimientosDeDocumento(IRepositorioExistencias existencias, SalidasStock salidas, StockPorLotes stock, IValoracionArticulos valoracion)
    {
        _existencias = existencias;
        _salidas = salidas;
        _stock = stock;
        _valoracion = valoracion;
    }

    /// <summary>Saca del almacén del documento todas sus líneas: justo de donde dice cada una o, si no lo dice, de donde toque.</summary>
    public async Task<Resultado<List<LineaSacada>>> SacarAsync(DocumentoAlmacen d, TipoMovimientoInventario tipo, string numero, DocumentoOrigen origen, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        var hechas = new List<LineaSacada>(d.Lineas.Count);

        // Primero lo que se ha elegido a mano, para que lo demás no se lleve justo eso.
        foreach (var l in d.Lineas.OrderByDescending(l => l.Exacta).ThenByDescending(l => l.Lote is not null || l.UbicacionId is not null).ThenBy(l => l.Orden))
        {
            var orden = new OrdenSalida(l.ProductoId, l.Cantidad, tipo, d.Motivo, numero, d.AlmacenId, l.UbicacionId, l.Lote,
                Fecha: d.Fecha, Lotes: l.Lote is null ? QueLotes.SinCaducar : QueLotes.Todos, Documento: origen);
            if (l.Exacta)
            {
                if (await _salidas.SacarDeAsync(d.EmpresaId, d.AlmacenId, orden, ct).ConfigureAwait(false) is not { } movimiento)
                {
                    var hay = await _existencias.ObtenerAsync(d.EmpresaId, l.ProductoId, d.AlmacenId, l.UbicacionId, l.Lote, ct).ConfigureAwait(false);
                    return Resultado.Fallo<List<LineaSacada>>(De(l, await _stock.FaltaAsync(d.EmpresaId, l.ProductoId, d.AlmacenId, l.UbicacionId, l.Lote, hay, ct).ConfigureAwait(false), conArticulo: false));
                }

                hechas.Add(new LineaSacada(l, [movimiento]));
                continue;
            }

            var salida = await _salidas.SacarTramosAsync(d.EmpresaId, orden, ct).ConfigureAwait(false);
            if (salida.EsFallo)
            {
                return Resultado.Fallo<List<LineaSacada>>(De(l, salida.Error));
            }

            hechas.Add(new LineaSacada(l, salida.Valor.Movimientos));
        }

        return Resultado.Ok(hechas);
    }

    /// <summary>Lo que sale vale lo que diga la valoración para toda la cantidad del artículo; lo que aparece, lo que vale una unidad.</summary>
    public async Task ValorarAsync(Guid empresaId, IReadOnlyCollection<MovimientoInventario> movimientos, CancellationToken ct)
    {
        foreach (var grupo in movimientos.GroupBy(m => (m.ProductoId, Sale: m.Cantidad < 0m)))
        {
            var coste = grupo.Key.Sale
                ? await _valoracion.CosteDeSalidaAsync(empresaId, grupo.Key.ProductoId, -grupo.Sum(m => m.Cantidad), ct).ConfigureAwait(false)
                : await _valoracion.ValorUnitarioAsync(empresaId, grupo.Key.ProductoId, ct: ct).ConfigureAwait(false);
            foreach (var m in grupo)
            {
                m.Valorar(coste);
            }
        }
    }

    internal static DatosLineaAlmacen Datos(LineaDocumentoAlmacen l) => new(l.ProductoId, l.Articulo, l.CodigoArticulo, l.Unidad, l.Cantidad, l.UbicacionId, l.Lote, l.Caducidad, l.FechaFabricacion,
        l.LoteProveedor, l.CosteUnitario, l.Observaciones, l.Exacta) { UbicacionDestinoId = l.UbicacionDestinoId };

    internal static Resultado<List<LineaMovida>> EnLinea(LineaDocumentoAlmacen l, Error error, bool conArticulo = true) => Resultado.Fallo<List<LineaMovida>>(De(l, error, conArticulo));

    /// <summary>El mismo error, diciendo en qué línea es.</summary>
    internal static Error De(LineaDocumentoAlmacen l, Error error, bool conArticulo = true) => error with
    {
        Mensaje = $"Línea {l.Orden}{(conArticulo && !error.Mensaje.Contains(l.Articulo, StringComparison.Ordinal) ? $", «{l.Articulo}»" : string.Empty)}: {error.Mensaje}",
    };
}

/// <summary>Lo que llega de un traspaso.</summary>
/// <param name="Lineas">Lo que ha llegado de cada una. Null = todo lo que estaba en camino.</param>
/// <param name="MotivoId">Por qué se da de baja lo que no llega. Solo si hay algo que dar de baja.</param>
/// <param name="Fecha">Null = hoy.</param>
public sealed record RecibirTraspaso(IReadOnlyList<RecibirLineaTraspaso>? Lineas = null, DateOnly? Fecha = null, string? Persona = null, string? Observaciones = null, Guid? MotivoId = null);

/// <param name="UbicacionId">Dónde se deja. Null = donde decía el traspaso o, si no lo decía, en la ubicación del artículo en ese almacén.</param>
/// <param name="Falta">Qué pasa con lo que se envió y no ha llegado.</param>
public sealed record RecibirLineaTraspaso(Guid LineaId, decimal Cantidad, Guid? UbicacionId = null, LoQueFalta Falta = LoQueFalta.SigueEnCamino);

/// <summary>
/// Lleva la mercancía de un traspaso: del origen al destino o, si se recibe aparte, al almacén de tránsito, y de ahí al destino cuando llega. Así lo que
/// está de camino sigue siendo stock de la empresa, con su valor, pero ni se sirve ni está en ninguno de los dos almacenes. No guarda.
/// </summary>
public sealed class RegistroTraspasos
{
    public const string NombreTransito = "En tránsito";

    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioLotes _lotes;
    private readonly IRepositorioAlmacenes _almacenes;
    private readonly UbicacionHabitual _ubicaciones;
    private readonly LugaresStock _lugares;
    private readonly MovimientosDeDocumento _comun;
    private readonly IContextoEmpresa _contexto;
    private readonly IReloj _reloj;

    public RegistroTraspasos(IRepositorioMovimientos movimientos, IRepositorioExistencias existencias, IRepositorioLotes lotes, IRepositorioAlmacenes almacenes, UbicacionHabitual ubicaciones,
        LugaresStock lugares, MovimientosDeDocumento comun, IContextoEmpresa contexto, IReloj reloj)
    {
        _movimientos = movimientos;
        _existencias = existencias;
        _lotes = lotes;
        _almacenes = almacenes;
        _ubicaciones = ubicaciones;
        _lugares = lugares;
        _comun = comun;
        _contexto = contexto;
        _reloj = reloj;
    }

    /// <summary>El almacén de tránsito de la empresa. Si no tiene ninguno en uso se da de alta «En tránsito». Quien lo llama ya espera su turno para la numeración.</summary>
    public async Task<Guid> TransitoAsync(DocumentoAlmacen d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        var suyo = (await _almacenes.ListarAsync(ct).ConfigureAwait(false))
            .Where(a => a.EmpresaId == d.EmpresaId && a is { Tipo: TipoAlmacen.Transito, Activo: true, Bloqueado: false }).MinBy(a => a.Codigo, StringComparer.OrdinalIgnoreCase);
        if (suyo is not null)
        {
            return suyo.Id;
        }

        var codigo = "TRAN-" + d.EmpresaId.ToString("N")[..6].ToUpperInvariant();
        if (await _almacenes.ExisteCodigoAsync(codigo, null, ct).ConfigureAwait(false))
        {
            codigo = "TRAN-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        }

        var nuevo = Almacen.Crear(d.EmpresaId, _contexto.GrupoId ?? d.EmpresaId, new DatosAlmacen(codigo, NombreTransito) { Tipo = TipoAlmacen.Transito }).Valor;
        _almacenes.Agregar(nuevo);
        return nuevo.Id;
    }

    /// <summary>Null si se puede traspasar entre esos almacenes.</summary>
    public async Task<Error?> RevisarAsync(Guid origenId, Guid destinoId, CancellationToken ct = default)
    {
        if (await _lugares.AdmiteEntradaAsync(destinoId, deFuera: false, ct: ct).ConfigureAwait(false) is { } noEntra)
        {
            return noEntra;
        }

        var almacenes = (await _almacenes.ListarAsync(ct).ConfigureAwait(false)).ToDictionary(a => a.Id);
        return almacenes.GetValueOrDefault(origenId) is { Tipo: TipoAlmacen.Transito } o
                ? Error.Validacion("documento_almacen.sale_de_transito", $"Lo que hay en {o.Nombre} está de camino: recibe el traspaso con el que salió.")
            : almacenes.GetValueOrDefault(destinoId) is { Tipo: TipoAlmacen.Transito } t
                ? Error.Validacion("documento_almacen.va_a_transito", $"Elige a qué almacén llega. Por {t.Nombre} pasa solo, mientras está de camino.")
            : null;
    }

    /// <summary>Saca la mercancía del origen y la deja en el destino o, si se recibe aparte, en el almacén de tránsito.</summary>
    public async Task<Resultado<List<LineaMovida>>> MoverAsync(DocumentoAlmacen d, Guid? transitoId, string numero, DocumentoOrigen origen, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        var destinoId = d.AlmacenDestinoId!.Value;
        if (await RevisarAsync(d.AlmacenId, destinoId, ct).ConfigureAwait(false) is { } error)
        {
            return Resultado.Fallo<List<LineaMovida>>(error);
        }

        foreach (var l in d.Lineas.Where(l => l.UbicacionDestinoId is not null || destinoId == d.AlmacenId))
        {
            if (l.UbicacionDestinoId is null)
            {
                return MovimientosDeDocumento.EnLinea(l, Error.Validacion("documento_almacen.sin_sitio", "di a qué ubicación va, porque no cambia de almacén."));
            }

            if (await _lugares.AdmiteEntradaAsync(destinoId, l.UbicacionDestinoId, deFuera: false, ct: ct).ConfigureAwait(false) is { } noEntra)
            {
                return MovimientosDeDocumento.EnLinea(l, noEntra);
            }
        }

        var sacadas = await _comun.SacarAsync(d, TipoMovimientoInventario.TraspasoSalida, numero, origen, ct).ConfigureAwait(false);
        if (sacadas.EsFallo)
        {
            return Resultado.Fallo<List<LineaMovida>>(sacadas.Error);
        }

        var salidas = sacadas.Valor.SelectMany(h => h.Movimientos).ToList();
        await _comun.ValorarAsync(d.EmpresaId, salidas, ct).ConfigureAwait(false);
        var fichas = await _lotes.PorCodigosAsync(d.EmpresaId, salidas.Where(m => m.Lote is not null).Select(m => (m.ProductoId, m.Lote!)).Distinct().ToList(), ct).ConfigureAwait(false);
        var movidas = new List<LineaMovida>(salidas.Count);
        foreach (var h in sacadas.Valor.OrderBy(h => h.Linea.Orden))
        {
            var sitio = transitoId is not null ? h.Linea.UbicacionDestinoId
                : h.Linea.UbicacionDestinoId ?? await _ubicaciones.ResolverAsync(d.EmpresaId, h.Linea.ProductoId, destinoId, ct: ct).ConfigureAwait(false);
            foreach (var m in h.Movimientos)
            {
                if (destinoId == d.AlmacenId && m.UbicacionId == sitio)
                {
                    return MovimientosDeDocumento.EnLinea(h.Linea, Error.Validacion("inventario.mismo_sitio", "la mercancía ya está en ese sitio: elige otra ubicación."));
                }

                await DejarAsync(d, m, transitoId ?? destinoId, transitoId is null ? sitio : null, -m.Cantidad, d.Fecha, d.Motivo, ct).ConfigureAwait(false);
                movidas.Add(new LineaMovida(MovimientosDeDocumento.Datos(h.Linea) with
                {
                    Cantidad = -m.Cantidad,
                    UbicacionId = m.UbicacionId,
                    UbicacionDestinoId = sitio,
                    Lote = m.Lote,
                    Caducidad = m.Lote is { } lote ? fichas.GetValueOrDefault((m.ProductoId, lote))?.Caducidad : null,
                    CosteUnitario = m.CosteUnitario,
                    Exacta = true,
                }));
            }
        }

        return Resultado.Ok(movidas);
    }

    /// <summary>Recibe lo que ha llegado de un traspaso y dice qué pasa con lo que falta. Null si ha ido bien.</summary>
    /// <param name="motivo">El de <see cref="RecibirTraspaso.MotivoId"/>, si existe.</param>
    public async Task<Error?> RecibirAsync(DocumentoAlmacen d, RecibirTraspaso r, MotivoAlmacen? motivo, Guid? usuarioId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        ArgumentNullException.ThrowIfNull(r);
        var fecha = r.Fecha ?? _reloj.Hoy;
        if (d.PorQueNoSeRecibe(fecha, r.Persona, r.Observaciones, _reloj) is { } error)
        {
            return error;
        }

        var lineas = d.Lineas.ToDictionary(l => l.Id);
        var pedidas = (r.Lineas ?? lineas.Values.Where(l => l.EnCamino > 0m).Select(l => new RecibirLineaTraspaso(l.Id, l.EnCamino)).ToList())
            .Select(p => p with { Cantidad = ReglaReparto.Redondear(p.Cantidad) }).ToList();
        if (pedidas.GroupBy(p => p.LineaId).Any(g => g.Skip(1).Any()) || pedidas.Exists(p => !lineas.ContainsKey(p.LineaId) || !Enum.IsDefined(p.Falta)))
        {
            return Error.Validacion("documento_almacen.linea_no_valida", "Las líneas no son las de este traspaso.");
        }

        var recibidas = pedidas.ConvertAll(p =>
        {
            var falta = lineas[p.LineaId].EnCamino - p.Cantidad;
            return new LineaRecibida(p.LineaId, p.Cantidad, p.UbicacionId ?? lineas[p.LineaId].UbicacionDestinoId,
                Perdida: p.Falta == LoQueFalta.SeDaDeBaja && falta > 0m ? falta : 0m, Devuelta: p.Falta == LoQueFalta.VuelveAlOrigen && falta > 0m ? falta : 0m);
        });

        var hayBajas = recibidas.Exists(l => l.Perdida > 0m);
        if (hayBajas && motivo?.Vale(TipoDocumentoAlmacen.Salida) != true)
        {
            return Error.Validacion("documento_almacen.sin_motivo", "Di por qué se da de baja lo que no ha llegado.");
        }

        if (hayBajas && motivo!.PideExplicacion && string.IsNullOrWhiteSpace(r.Observaciones))
        {
            return Error.Validacion("documento_almacen.sin_explicacion", $"Con el motivo «{motivo.Nombre}» hay que explicar en las observaciones qué ha pasado.");
        }

        var destinoId = d.AlmacenDestinoId!.Value;
        for (var i = 0; i < recibidas.Count; i++)
        {
            if (recibidas[i] is { Recibida: > 0m } l)
            {
                var sitio = l.UbicacionId ?? await _ubicaciones.ResolverAsync(d.EmpresaId, lineas[l.LineaId].ProductoId, destinoId, ct: ct).ConfigureAwait(false);
                if (await _lugares.AdmiteEntradaAsync(destinoId, sitio, deFuera: false, ct: ct).ConfigureAwait(false) is { } noEntra)
                {
                    return MovimientosDeDocumento.De(lineas[l.LineaId], noEntra);
                }

                recibidas[i] = l with { UbicacionId = sitio };
            }
        }

        // El documento comprueba que no llegue más de lo que salió antes de mover nada.
        var apuntado = d.Recibir(fecha, r.Persona, r.Observaciones, motivo?.Nombre, recibidas, usuarioId, _reloj);
        if (apuntado.EsFallo)
        {
            return apuntado.Error;
        }

        foreach (var l in recibidas)
        {
            var linea = lineas[l.LineaId];
            if (l.Devuelta > 0m && await _lugares.AdmiteEntradaAsync(d.AlmacenId, linea.UbicacionId, deFuera: false, ct: ct).ConfigureAwait(false) is { } noVuelve)
            {
                return MovimientosDeDocumento.De(linea, noVuelve);
            }

            foreach (var (cuanto, almacen, ubicacion) in new[] { (l.Recibida, destinoId, l.UbicacionId), (l.Devuelta, d.AlmacenId, linea.UbicacionId) })
            {
                if (cuanto <= 0m)
                {
                    continue;
                }

                if (await SalirDeTransitoAsync(d, linea, cuanto, TipoMovimientoInventario.TraspasoSalida, fecha, d.Motivo, ct).ConfigureAwait(false) is not { } sale)
                {
                    return NoEsta(linea);
                }

                await DejarAsync(d, sale, almacen, ubicacion, cuanto, fecha, d.Motivo, ct).ConfigureAwait(false);
            }

            // Lo perdido se da de baja a lo que valía al salir, que es lo que dice el documento.
            if (l.Perdida > 0m && await SalirDeTransitoAsync(d, linea, l.Perdida, TipoMovimientoInventario.Salida, fecha, motivo!.Nombre, ct).ConfigureAwait(false) is null)
            {
                return NoEsta(linea);
            }
        }

        return null;
    }

    private async Task<MovimientoInventario?> SalirDeTransitoAsync(DocumentoAlmacen d, LineaDocumentoAlmacen l, decimal cantidad, TipoMovimientoInventario tipo, DateOnly fecha, string motivo, CancellationToken ct)
    {
        var transito = d.AlmacenTransitoId!.Value;
        var hay = await _existencias.ObtenerAsync(d.EmpresaId, l.ProductoId, transito, null, l.Lote, ct).ConfigureAwait(false);
        if (hay is null || hay.Disminuir(cantidad).EsFallo)
        {
            return null;
        }

        var movimiento = MovimientoInventario.Registrar(d.EmpresaId, l.ProductoId, transito, null, tipo, -cantidad, fecha, motivo, d.NumeroCompleto, _reloj, l.Lote, l.CosteUnitario, origen: Origen(d), costeEstimado: true);
        _movimientos.Agregar(movimiento);
        return movimiento;
    }

    /// <summary>Deja en un sitio lo que ha salido de otro, con su lote y su coste.</summary>
    private async Task DejarAsync(DocumentoAlmacen d, MovimientoInventario sale, Guid almacenId, Guid? ubicacionId, decimal cantidad, DateOnly fecha, string motivo, CancellationToken ct)
    {
        var existencia = await _existencias.ObtenerAsync(d.EmpresaId, sale.ProductoId, almacenId, ubicacionId, sale.Lote, ct).ConfigureAwait(false);
        if (existencia is null)
        {
            existencia = Existencia.Nueva(d.EmpresaId, sale.ProductoId, almacenId, ubicacionId, sale.Lote);
            _existencias.Agregar(existencia);
        }

        existencia.Aumentar(cantidad);
        _movimientos.Agregar(MovimientoInventario.Registrar(d.EmpresaId, sale.ProductoId, almacenId, ubicacionId, TipoMovimientoInventario.TraspasoEntrada, cantidad, fecha, motivo, sale.Referencia, _reloj, sale.Lote,
            sale.CosteUnitario, origen: Origen(d), costeEstimado: true));
    }

    private static DocumentoOrigen Origen(DocumentoAlmacen d) => new(OrigenesMovimiento.DocumentoAlmacen, d.Id);

    private static Error NoEsta(LineaDocumentoAlmacen l) => MovimientosDeDocumento.De(l, Error.Conflicto("documento_almacen.no_esta_en_transito",
        "ya no está en el almacén de tránsito: alguien lo ha movido a mano."));
}
