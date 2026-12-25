using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

/// <summary>
/// Mueve la mercancía de un documento de almacén al registrarlo y la devuelve a su sitio al anularlo. No guarda: lo hace quien lo usa, y así va todo o nada.
/// </summary>
public sealed class RegistroAlmacen
{
    private readonly IRepositorioDocumentosAlmacen _documentos;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioLotes _lotes;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly MovimientosInventario _ajustes;
    private readonly EntradasStock _entradas;
    private readonly StockPorLotes _stock;
    private readonly LugaresStock _lugares;
    private readonly IValoracionArticulos _valoracion;
    private readonly ImputacionCentros _imputacion;
    private readonly IImputacionesProyecto _proyectos;
    private readonly EncolarSalidaInventario _contabilidad;
    private readonly MovimientosDeDocumento _comun;
    private readonly RegistroTraspasos _traspasos;
    private readonly IReloj _reloj;

    public RegistroAlmacen(IRepositorioDocumentosAlmacen documentos, IRepositorioMovimientos movimientos, IRepositorioExistencias existencias, IRepositorioLotes lotes,
        IConsultaArticulosInventario articulos, MovimientosInventario ajustes, EntradasStock entradas, StockPorLotes stock, LugaresStock lugares, IValoracionArticulos valoracion, ImputacionCentros imputacion,
        IImputacionesProyecto proyectos, EncolarSalidaInventario contabilidad, MovimientosDeDocumento comun, RegistroTraspasos traspasos, IReloj reloj)
    {
        _comun = comun;
        _traspasos = traspasos;
        _documentos = documentos;
        _movimientos = movimientos;
        _existencias = existencias;
        _lotes = lotes;
        _articulos = articulos;
        _ajustes = ajustes;
        _entradas = entradas;
        _stock = stock;
        _lugares = lugares;
        _valoracion = valoracion;
        _imputacion = imputacion;
        _proyectos = proyectos;
        _contabilidad = contabilidad;
        _reloj = reloj;
    }

    public Task<IReadOnlyList<ExistenciaDto>> ExistenciasDeAsync(Guid empresaId, Guid almacenId, CancellationToken ct = default) =>
        _existencias.ListarPorAlmacenAsync(empresaId, almacenId, ct);

    /// <summary>Registra el documento. Null si ha ido bien.</summary>
    public async Task<Error?> RegistrarAsync(DocumentoAlmacen d, MotivoAlmacen? motivo, Guid? usuarioId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        if (d.Estado != EstadoDocumentoAlmacen.Borrador)
        {
            return Error.Conflicto("documento_almacen.no_es_borrador", "El documento ya está registrado.");
        }

        if (d.Lineas.Count == 0)
        {
            return Error.Validacion("documento_almacen.sin_lineas", "El documento no tiene líneas.");
        }

        if (motivo?.Vale(d.Tipo) != true)
        {
            return Error.Validacion("documento_almacen.motivo_no_vale", $"El motivo «{d.Motivo}» no se usa en {Plural(d.Tipo)}: selecciona otro.");
        }

        if (motivo.PideExplicacion && d.Observaciones is null)
        {
            return Error.Validacion("documento_almacen.sin_explicacion", $"El motivo «{d.Motivo}» requiere una explicación en las observaciones.");
        }

        var numero = await _documentos.SiguienteNumeroAsync(d.EmpresaId, d.Tipo, d.Fecha.Year, ct).ConfigureAwait(false);
        var suNumero = DocumentoAlmacen.Numeracion(d.Tipo, d.Fecha.Year, numero);
        var origen = new DocumentoOrigen(OrigenesMovimiento.DocumentoAlmacen, d.Id);
        Guid? transito = null;
        if (d is { Tipo: TipoDocumentoAlmacen.Traspaso, RecepcionAparte: true })
        {
            transito = await _traspasos.TransitoAsync(d, ct).ConfigureAwait(false);
        }

        var movidas = d.Tipo switch
        {
            TipoDocumentoAlmacen.Traspaso => await _traspasos.MoverAsync(d, transito, suNumero, origen, ct).ConfigureAwait(false),
            TipoDocumentoAlmacen.Entrada => await EntrarAsync(d, suNumero, origen, ct).ConfigureAwait(false),
            TipoDocumentoAlmacen.Regularizacion => await RegularizarAsync(d, suNumero, origen, ct).ConfigureAwait(false),
            _ => await SacarAsync(d, suNumero, origen, ct).ConfigureAwait(false),
        };
        if (movidas.EsFallo)
        {
            return movidas.Error;
        }

        var registro = d.Registrar(numero, movidas.Valor, usuarioId, _reloj, transito);
        return registro.EsFallo ? registro.Error : null;
    }

    /// <summary>Anula el documento: cada movimiento se deshace en su sitio y su lote. Null si ha ido bien.</summary>
    public async Task<Error?> AnularAsync(DocumentoAlmacen d, string? motivo, Guid? usuarioId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        if (d.PorQueNoSeAnula(motivo) is { } error)
        {
            return error;
        }

        // De lo último a lo primero: en un traspaso, lo que llegó deja el destino antes de volver al tránsito, y de ahí al origen.
        var movidos = (await _movimientos.DelDocumentoAsync(d.EmpresaId, new DocumentoOrigen(OrigenesMovimiento.DocumentoAlmacen, d.Id), ct).ConfigureAwait(false))
            .OrderBy(m => m.AlmacenId == d.AlmacenTransitoId ? (m.Cantidad < 0m ? 1 : 2) : m.Cantidad > 0m ? 0 : 3).ToList();
        foreach (var m in movidos)
        {
            var vuelta = m.Anular(_reloj);
            if (vuelta.Cantidad > 0m && await SerieRepetidaAsync(m, ct).ConfigureAwait(false) is { } repetida)
            {
                return repetida;
            }

            var e = await _existencias.ObtenerAsync(d.EmpresaId, m.ProductoId, m.AlmacenId, m.UbicacionId, m.Lote, ct).ConfigureAwait(false);
            if (vuelta.Cantidad < 0m)
            {
                if (e is null || e.Disminuir(-vuelta.Cantidad).EsFallo)
                {
                    var falta = await _stock.FaltaAsync(d.EmpresaId, m.ProductoId, m.AlmacenId, m.UbicacionId, m.Lote, e, ct).ConfigureAwait(false);
                    return Error.Conflicto("documento_almacen.ya_no_esta", $"No se puede anular: parte de la mercancía {(d.Tipo == TipoDocumentoAlmacen.Traspaso ? "recibida" : "de entrada")} ya no está en su ubicación. {falta.Mensaje}");
                }
            }
            else
            {
                if (e is null)
                {
                    e = Existencia.Nueva(d.EmpresaId, m.ProductoId, m.AlmacenId, m.UbicacionId, m.Lote);
                    _existencias.Agregar(e);
                }

                e.Aumentar(vuelta.Cantidad);
            }

            _movimientos.Agregar(vuelta);
        }

        foreach (var m in movidos)
        {
            if (m is { ProyectoId: { } proyecto, ImputacionId: { } imputacion } && (await _proyectos.RetirarAsync(d.EmpresaId, proyecto, imputacion, ct).ConfigureAwait(false)).EsFallo)
            {
                return Error.Conflicto("consumo.proyecto_cerrado", "El proyecto de este consumo no está abierto: reábrelo para poder anularlo.");
            }
        }

        if (d.Tipo == TipoDocumentoAlmacen.Consumo)
        {
            _contabilidad.Reversion(d.EmpresaId, d.Id);
        }

        var anulado = d.Anular(motivo, usuarioId, _reloj);
        return anulado.EsFallo ? anulado.Error : null;
    }

    // ------------------------------------------------------------------------------ Entradas

    private async Task<Resultado<List<LineaMovida>>> EntrarAsync(DocumentoAlmacen d, string numero, DocumentoOrigen origen, CancellationToken ct)
    {
        var movidas = new List<LineaMovida>(d.Lineas.Count);
        var series = new HashSet<(Guid, string)>();
        foreach (var l in d.Lineas.OrderBy(l => l.Orden))
        {
            IReadOnlyList<LoteEntrada>? lotes = l.Lote is { } codigo ? [new LoteEntrada(codigo, null, l.Caducidad, l.FechaFabricacion, l.LoteProveedor)] : null;
            var preparados = await _entradas.PrepararAsync(d.EmpresaId, l.ProductoId, l.Cantidad, d.Fecha, lotes, series, ct: ct).ConfigureAwait(false);
            if (preparados.EsFallo)
            {
                return MovimientosDeDocumento.EnLinea(l, preparados.Error);
            }

            // Sin precio entra a lo que vale ahora: queda escrito, pero no cambia la valoración.
            var estimado = l.CosteUnitario is null ? await _valoracion.ValorUnitarioAsync(d.EmpresaId, l.ProductoId, ct: ct).ConfigureAwait(false) : (decimal?)null;
            var entrada = await _entradas.EntrarAsync(d.EmpresaId, new OrdenEntrada(l.ProductoId, d.AlmacenId, l.Cantidad, TipoMovimientoInventario.Entrada, d.Fecha, d.Motivo, numero,
                l.UbicacionId, lotes, l.CosteUnitario, $"{d.Motivo} · {numero}", ProveedorId: d.ProveedorId, Documento: origen) { CosteEstimado = estimado }, ct).ConfigureAwait(false);
            if (entrada.EsFallo)
            {
                return MovimientosDeDocumento.EnLinea(l, entrada.Error);
            }

            var lote = preparados.Valor[0];
            movidas.Add(new LineaMovida(MovimientosDeDocumento.Datos(l) with
            {
                UbicacionId = entrada.Valor[0].UbicacionId,
                Caducidad = lote.Caducidad,
                FechaFabricacion = lote.FechaFabricacion,
                CosteUnitario = l.CosteUnitario ?? estimado,
            }, CosteEstimado: l.CosteUnitario is null));
        }

        return Resultado.Ok(movidas);
    }

    // ------------------------------------------------------------------------------ Salidas y consumos

    private async Task<Resultado<List<LineaMovida>>> SacarAsync(DocumentoAlmacen d, string numero, DocumentoOrigen origen, CancellationToken ct)
    {
        var consumo = d.Tipo == TipoDocumentoAlmacen.Consumo;
        var sacadas = await _comun.SacarAsync(d, consumo ? TipoMovimientoInventario.Consumo : TipoMovimientoInventario.Salida, numero, origen, ct).ConfigureAwait(false);
        if (sacadas.EsFallo)
        {
            return Resultado.Fallo<List<LineaMovida>>(sacadas.Error);
        }

        var hechas = sacadas.Valor;
        var movimientos = hechas.SelectMany(h => h.Movimientos).ToList();
        await _comun.ValorarAsync(d.EmpresaId, movimientos, ct).ConfigureAwait(false);
        if (consumo && await DestinarAsync(d, numero, movimientos, ct).ConfigureAwait(false) is { } error)
        {
            return Resultado.Fallo<List<LineaMovida>>(error);
        }

        var fichas = await _lotes.PorCodigosAsync(d.EmpresaId, movimientos.Where(m => m.Lote is not null).Select(m => (m.ProductoId, m.Lote!)).Distinct().ToList(), ct).ConfigureAwait(false);
        return Resultado.Ok(hechas.OrderBy(h => h.Linea.Orden).SelectMany(h => h.Movimientos.Select(m => new LineaMovida(MovimientosDeDocumento.Datos(h.Linea) with
        {
            Cantidad = -m.Cantidad,
            UbicacionId = m.UbicacionId,
            Lote = m.Lote,
            Caducidad = m.Lote is { } lote ? fichas.GetValueOrDefault((m.ProductoId, lote))?.Caducidad : null,
            CosteUnitario = m.CosteUnitario,
            Exacta = true,
        }, CentroCosteId: m.CentroCosteId))).ToList());
    }

    /// <summary>
    /// Lleva el coste de lo consumido a su centro (el del documento o, si no lo dice, el del artículo o el del almacén) y a su proyecto, y encarga su asiento: uno por
    /// documento. La imputación va lo último: si el proyecto no la admite, no se consume nada.
    /// </summary>
    private async Task<Error?> DestinarAsync(DocumentoAlmacen d, string numero, List<MovimientoInventario> movimientos, CancellationToken ct)
    {
        var delAlmacen = d.CentroCosteId is null ? await _lugares.CentroAsync(d.EmpresaId, d.AlmacenId, ct).ConfigureAwait(false) : null;
        var centros = new Dictionary<Guid, Guid?>();
        foreach (var m in movimientos)
        {
            if (!centros.TryGetValue(m.ProductoId, out var delArticulo))
            {
                centros[m.ProductoId] = delArticulo = await _imputacion.DeArticuloAsync(d.EmpresaId, m.ProductoId, ct).ConfigureAwait(false);
            }

            m.Destinar(d.CentroCosteId ?? delArticulo ?? delAlmacen, d.ProyectoId, delArticulo);
        }

        if (d.ProyectoId is { } proyecto)
        {
            var articulos = d.Lineas.GroupBy(l => l.ProductoId).ToDictionary(g => g.Key, g => g.First().Articulo);
            var hechas = new List<Guid>(movimientos.Count);
            foreach (var m in movimientos)
            {
                var imputada = await _proyectos.ImputarMaterialAsync(d.EmpresaId, proyecto, m.ProductoId, articulos[m.ProductoId], -m.Cantidad, m.CosteUnitario ?? 0m, d.Fecha, ct).ConfigureAwait(false);
                if (imputada.EsFallo)
                {
                    foreach (var hecha in hechas)
                    {
                        await _proyectos.RetirarAsync(d.EmpresaId, proyecto, hecha, ct).ConfigureAwait(false);
                    }

                    return imputada.Error;
                }

                m.Imputar(imputada.Valor);
                hechas.Add(imputada.Valor);
            }
        }

        var lineas = movimientos.GroupBy(m => m.ProductoId).Select(g => new LineaContabilizable(g.Key, g.Sum(m => m.Importe))).Where(l => l.Base != 0m).ToList();
        if (lineas.Count > 0)
        {
            var total = lineas.Sum(l => l.Base);
            _contabilidad.Contabilizacion(d.EmpresaId, new DocumentoContabilizable(SentidoContable.Interno, OrigenesContabilizacion.Consumo, d.Id, $"Consumo {numero}", null, d.Motivo,
                d.Fecha, total, string.Empty, 0m, 0m, 0m, total, Lineas: lineas));
        }

        return null;
    }

    // ------------------------------------------------------------------------------ Regularizaciones

    private async Task<Resultado<List<LineaMovida>>> RegularizarAsync(DocumentoAlmacen d, string numero, DocumentoOrigen origen, CancellationToken ct)
    {
        var hechas = new List<(LineaDocumentoAlmacen Linea, AjusteHecho Ajuste)>(d.Lineas.Count);
        foreach (var l in d.Lineas.OrderBy(l => l.Orden))
        {
            var ajuste = await _ajustes.FijarAsync(d.EmpresaId, new MovimientoComando(l.ProductoId, d.AlmacenId, l.Cantidad, l.UbicacionId, d.Fecha, d.Motivo, numero, l.Lote) { Documento = origen }, ct)
                .ConfigureAwait(false);
            if (ajuste.EsFallo)
            {
                return MovimientosDeDocumento.EnLinea(l, ajuste.Error);
            }

            hechas.Add((l, ajuste.Valor));
        }

        var movimientos = hechas.Where(h => h.Ajuste.Movimiento is not null).Select(h => h.Ajuste.Movimiento!).ToList();
        if (movimientos.Count == 0)
        {
            return Resultado.Fallo<List<LineaMovida>>(Error.Validacion("documento_almacen.sin_diferencias", "Las cantidades coinciden con las existencias: no hay nada que regularizar."));
        }

        await _comun.ValorarAsync(d.EmpresaId, movimientos, ct).ConfigureAwait(false);
        return Resultado.Ok(hechas.Select(h => new LineaMovida(MovimientosDeDocumento.Datos(h.Linea) with { CosteUnitario = h.Ajuste.Movimiento?.CosteUnitario, Exacta = true }, Habia: h.Ajuste.Habia)).ToList());
    }

    /// <summary>Lleva al stock las diferencias de un recuento, con su documento de regularización.</summary>
    /// <param name="correcciones">Cada línea con lo que hay que sumar o, en negativo, quitar.</param>
    internal async Task<Resultado<DocumentoAlmacen>> RegularizarRecuentoAsync(Recuento r, IReadOnlyList<(LineaRecuento Linea, decimal Diferencia)> correcciones, MotivoAlmacen motivo, DateOnly fecha, Guid? usuarioId,
        CancellationToken ct)
    {
        var id = Guid.NewGuid();
        var numero = await _documentos.SiguienteNumeroAsync(r.EmpresaId, TipoDocumentoAlmacen.Regularizacion, fecha.Year, ct).ConfigureAwait(false);
        var suNumero = DocumentoAlmacen.Numeracion(TipoDocumentoAlmacen.Regularizacion, fecha.Year, numero);
        var origen = new DocumentoOrigen(OrigenesMovimiento.DocumentoAlmacen, id);
        var hechos = new List<(LineaRecuento Linea, AjusteHecho Ajuste)>(correcciones.Count);
        foreach (var (linea, diferencia) in correcciones)
        {
            var ajuste = await _ajustes.SumarDiferenciaAsync(r.EmpresaId, new MovimientoComando(linea.ProductoId, r.AlmacenId, diferencia, linea.UbicacionId, fecha, motivo.Nombre, suNumero, linea.Lote) { Documento = origen },
                linea.Caducidad, ct).ConfigureAwait(false);
            if (ajuste.EsFallo)
            {
                return Resultado.Fallo<DocumentoAlmacen>(ajuste.Error with { Mensaje = $"Línea {linea.Orden}: {ajuste.Error.Mensaje}" });
            }

            hechos.Add((linea, ajuste.Valor));
        }

        await _comun.ValorarAsync(r.EmpresaId, hechos.Where(h => h.Ajuste.Movimiento is not null).Select(h => h.Ajuste.Movimiento!).ToList(), ct).ConfigureAwait(false);
        var articulos = await _articulos.PorIdsAsync(correcciones.Select(c => c.Linea.ProductoId).Distinct().ToList(), ct).ConfigureAwait(false);
        var movidas = hechos.Select(h =>
        {
            var a = articulos.GetValueOrDefault(h.Linea.ProductoId);
            return new LineaMovida(new DatosLineaAlmacen(h.Linea.ProductoId, a?.Nombre ?? "(artículo)", a?.Referencia, a?.Unidad, h.Ajuste.Existencia.Cantidad, h.Linea.UbicacionId, h.Linea.Lote, h.Linea.Caducidad,
                CosteUnitario: h.Ajuste.Movimiento?.CosteUnitario, Observaciones: h.Linea.Observaciones, Exacta: true), Habia: h.Ajuste.Habia);
        }).ToList();
        var documento = DocumentoAlmacen.DeRecuento(id, r.EmpresaId, new CabeceraDocumentoAlmacen(r.AlmacenId, fecha, motivo.Id, motivo.Nombre, Referencia: r.NumeroCompleto, Observaciones: r.Descripcion),
            numero, movidas, usuarioId, _reloj);
        if (documento.EsCorrecto)
        {
            _documentos.Agregar(documento.Valor);
        }

        return documento;
    }

    // ------------------------------------------------------------------------------ Apoyo

    /// <summary>De un número de serie solo puede haber una unidad: si ya ha vuelto a entrar, no se puede devolver otra vez.</summary>
    private async Task<Error?> SerieRepetidaAsync(MovimientoInventario m, CancellationToken ct)
    {
        if (m.Lote is null || (await _articulos.ObtenerAsync(m.ProductoId, ct).ConfigureAwait(false)) is not { Lotes.Trazabilidad: TrazabilidadArticulo.Serie } articulo)
        {
            return null;
        }

        return (await _existencias.CargarPorProductoAsync(m.EmpresaId, m.ProductoId, null, ct).ConfigureAwait(false)).Any(e => e.Cantidad > 0m && string.Equals(e.Lote, m.Lote, StringComparison.Ordinal))
            ? Error.Conflicto("documento_almacen.serie_en_almacen", $"No se puede anular: el número de serie «{m.Lote}» de «{articulo.Nombre}» ha vuelto a entrar después.")
            : null;
    }

    private static string Plural(TipoDocumentoAlmacen tipo) => tipo switch
    {
        TipoDocumentoAlmacen.Entrada => "entradas",
        TipoDocumentoAlmacen.Salida => "salidas",
        TipoDocumentoAlmacen.Regularizacion => "regularizaciones",
        TipoDocumentoAlmacen.Traspaso => "traspasos",
        _ => "consumos",
    };
}
