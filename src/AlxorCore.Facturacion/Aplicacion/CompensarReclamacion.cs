using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// Lo que cambia en una reclamación cuando se hace, se cambia o se anula un documento que la compensa. Los documentos —facturas y albaranes— se reservan antes
/// que la reclamación, siempre en ese orden.
/// </summary>
public sealed class CompensacionesDeReclamacion
{
    private readonly IRepositorioReclamacionesVenta _reclamaciones;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IReloj _reloj;

    public CompensacionesDeReclamacion(IRepositorioReclamacionesVenta reclamaciones, IUsuariosDeEmpresa usuarios, IReloj reloj)
    {
        _reclamaciones = reclamaciones;
        _usuarios = usuarios;
        _reloj = reloj;
    }

    /// <summary>La reclamación, reservada y tal como está ahora.</summary>
    internal async Task<Resultado<ReclamacionVenta>> LeerAsync(Guid empresaId, Guid id, CancellationToken ct)
    {
        await _reclamaciones.BloquearAsync(id, ct).ConfigureAwait(false);
        return await _reclamaciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } reclamacion ? Resultado.Ok(reclamacion) : Resultado.Fallo<ReclamacionVenta>(GestionReclamaciones.NoExiste);
    }

    internal async Task<Resultado> AnotarAsync(ReclamacionVenta reclamacion, DocumentoCompensacion documento, Guid documentoId, string numero, DateOnly fecha, IReadOnlyList<ParteCompensada> partes, CancellationToken ct) =>
        reclamacion.Compensar(documento, documentoId, numero, fecha, partes, await _usuarios.ActualAsync(ct).ConfigureAwait(false), _reloj.AhoraUtc);

    /// <summary>Lo que una devolución cubre de lo que falta: de cada línea reclamada, lo que lleva de la misma línea de albarán o de factura.</summary>
    internal async Task<Resultado> PonerDevolucionAsync(ReclamacionVenta reclamacion, DevolucionVenta devolucion, bool nueva, CancellationToken ct)
    {
        var (partes, quien) = (Cubre(reclamacion, devolucion), await _usuarios.ActualAsync(ct).ConfigureAwait(false));
        return nueva ? reclamacion.Compensar(DocumentoCompensacion.Devolucion, devolucion.Id, devolucion.NumeroCompleto, devolucion.Fecha, partes, quien, _reloj.AhoraUtc)
            : reclamacion.CambiarCompensacion(DocumentoCompensacion.Devolucion, devolucion.Id, devolucion.NumeroCompleto, devolucion.Fecha, partes, quien, _reloj.AhoraUtc);
    }

    /// <summary>Por qué una devolución nueva no compensa la reclamación. Null si sí.</summary>
    internal static Error? NoCubre(ReclamacionVenta reclamacion, DevolucionVenta devolucion) =>
        reclamacion.PuedeCompensarse() is { EsFallo: true } no ? no.Error
        : Cubre(reclamacion, devolucion).Count > 0 ? null
        : Error.Validacion("devolucion.no_es_lo_reclamado", $"Nada de lo que lleva es lo que falta por descontar en la reclamación {reclamacion.NumeroCompleto}.");

    private static List<ParteCompensada> Cubre(ReclamacionVenta reclamacion, DevolucionVenta devolucion)
    {
        var lleva = devolucion.Lineas.GroupBy(l => l.LineaAlbaranId ?? l.LineaFacturaId ?? Guid.Empty).ToDictionary(g => g.Key, g => g.Sum(l => l.Cantidad));
        var cubiertas = reclamacion.Compensaciones.Where(c => c.DocumentoId == devolucion.Id).ToLookup(c => c.LineaReclamacionId, c => c.Cantidad);
        var partes = new List<ParteCompensada>();
        foreach (var linea in reclamacion.Lineas.Where(l => l.Compensacion is CompensacionReclamacion.Devolucion))
        {
            var clave = linea.LineaAlbaranId ?? linea.LineaFacturaId ?? Guid.Empty;
            var cubre = Math.Min(lleva.GetValueOrDefault(clave), linea.CantidadPendiente + cubiertas[linea.Id].Sum());
            if (cubre > 0m)
            {
                lleva[clave] -= cubre;
                partes.Add(new ParteCompensada(linea.Id, cubre, linea.BaseDe(cubre)));
            }
        }

        return partes;
    }

    /// <summary>Un documento se ha anulado: lo que compensaba vuelve a faltar.</summary>
    internal async Task QuitarAsync(Guid empresaId, Guid documentoId, CancellationToken ct)
    {
        foreach (var reclamacion in await ConAsync(empresaId, documentoId, ct).ConfigureAwait(false))
        {
            reclamacion.QuitarCompensacion(documentoId, await _usuarios.ActualAsync(ct).ConfigureAwait(false), _reloj.AhoraUtc);
        }
    }

    /// <summary>Se han cambiado los cargos y abonos de un albarán. Si ya no lleva el abono de una reclamación, vuelve a faltar.</summary>
    /// <returns>Por qué no se puede guardar. Null si sí.</returns>
    internal async Task<Error?> CargosCambiadosAsync(AlbaranVenta albaran, CancellationToken ct)
    {
        foreach (var reclamacion in await ConAsync(albaran.EmpresaId, albaran.Id, ct).ConfigureAwait(false))
        {
            var abonado = reclamacion.Compensaciones.Where(c => c.DocumentoId == albaran.Id && c.Documento is DocumentoCompensacion.AbonoEnAlbaran).Sum(c => c.Importe);
            var lleva = albaran.Cargos.Where(c => c.EsAbono && c.Concepto.StartsWith(EmitirAbonoReclamacion.Empieza(reclamacion), StringComparison.Ordinal)).Sum(c => c.Valor);
            if (abonado == 0m || lleva == abonado)
            {
                continue;
            }

            if (lleva != 0m)
            {
                return Error.Conflicto("albaranventa.abono_de_reclamacion",
                    $"El abono de la reclamación {reclamacion.NumeroCompleto} es de {albaran.Moneda.Formatear(abonado)}: déjalo como está o quítalo del todo, y vuelve a quedar por compensar.");
            }

            reclamacion.QuitarCompensacion(albaran.Id, await _usuarios.ActualAsync(ct).ConfigureAwait(false), _reloj.AhoraUtc);
        }

        return null;
    }

    /// <summary>El número de la reclamación que se repuso con un albarán. Null si no se hizo para eso.</summary>
    internal async Task<string?> QueReponeAsync(Guid empresaId, Guid albaranId, CancellationToken ct) =>
        (await ConAsync(empresaId, albaranId, ct).ConfigureAwait(false)).FirstOrDefault(r => r.Compensaciones.Any(c => c.DocumentoId == albaranId && c.Documento is DocumentoCompensacion.Reposicion))?.NumeroCompleto;

    private async Task<IReadOnlyList<ReclamacionVenta>> ConAsync(Guid empresaId, Guid documentoId, CancellationToken ct)
    {
        var suyas = new List<ReclamacionVenta>();
        foreach (var id in (await _reclamaciones.CompensadasConAsync(empresaId, documentoId, ct).ConfigureAwait(false)).Order())
        {
            if (await LeerAsync(empresaId, id, ct).ConfigureAwait(false) is { EsCorrecto: true, Valor: var reclamacion })
            {
                suyas.Add(reclamacion);
            }
        }

        return suyas;
    }
}

/// <summary>Lo que se le quita a una factura por una línea reclamada.</summary>
internal sealed record AbonoPorReclamacion(LineaReclamacionVenta Linea, LineaFacturada EnFactura, decimal Importe);

/// <summary>Dónde se le abona al cliente lo que se le ha reconocido.</summary>
/// <param name="EnAlbaranes">Lo que aún no se le ha facturado.</param>
/// <param name="Grupos">Lo que va en facturas que se corrigen juntas, con una sola rectificativa cada grupo.</param>
internal sealed record PlanDeCompensacion(IReadOnlyList<(AlbaranVenta Albaran, LineaReclamacionVenta Linea, decimal Importe)> EnAlbaranes, IReadOnlyList<IReadOnlyList<AbonoPorReclamacion>> Grupos)
{
    public static Resultado<PlanDeCompensacion> De(ReclamacionVenta reclamacion, DocumentosDevueltos documentos, IReadOnlyList<LineaAbonoReclamacion>? pedidas)
    {
        static Resultado<PlanDeCompensacion> No(Error error) => Resultado.Fallo<PlanDeCompensacion>(error);
        if (reclamacion.PuedeCompensarse() is { EsFallo: true } no)
        {
            return No(no.Error);
        }

        var lineas = reclamacion.Lineas.ToDictionary(l => l.Id);
        var estas = pedidas?.Where(l => l.Importe != 0m).Select(l => l with { Importe = Redondeo.Dos(l.Importe) }).ToList()
            ?? reclamacion.Lineas.Where(l => l.ImportePendiente > 0m).Select(l => new LineaAbonoReclamacion(l.Id, l.ImportePendiente)).ToList();
        if (estas.Count == 0)
        {
            return No(Error.Validacion("reclamacion.nada_que_abonar", $"En la reclamación {reclamacion.NumeroCompleto} no hay nada por abonar."));
        }

        if (estas.GroupBy(l => l.LineaId).Any(g => g.Any(l => l.Importe < 0m) || g.Sum(l => l.Importe) > (lineas.GetValueOrDefault(g.Key)?.ImportePendiente ?? 0m)))
        {
            return No(Error.Validacion("reclamacion.compensa_de_mas", $"Se quiere abonar más de lo que falta de la reclamación {reclamacion.NumeroCompleto}."));
        }

        var (enAlbaranes, enFacturas) = (new List<(AlbaranVenta, LineaReclamacionVenta, decimal)>(), new List<AbonoPorReclamacion>());
        foreach (var pedida in estas)
        {
            var linea = lineas[pedida.LineaId];
            var delAlbaran = linea.LineaAlbaranId is { } id ? documentos.LineaDeAlbaran(id) : null;
            var suyas = (linea.LineaAlbaranId is null ? documentos.Facturas.Lineas.Where(f => f.Origen.Id == linea.LineaFacturaId) : delAlbaran is var (a, l) ? documentos.Facturas.De(a, l) : [])
                .Where(f => f.Linea.Cantidad > 0m && (pedida.FacturaId is null || f.Factura.Factura.Id == pedida.FacturaId)).ToList();
            var (falta, ya) = (pedida.Importe, pedida.FacturaId is null ? linea.ImporteCompensado : 0m);
            foreach (var f in Enumerable.Reverse(suyas))
            {
                // Lo que ya se le abonó antes se quitó también empezando por la última.
                var cabe = Math.Max(0m, f.Linea.Base - ya);
                ya = Math.Max(0m, ya - f.Linea.Base);
                var de = Math.Min(falta, cabe);
                if (de > 0m)
                {
                    falta -= de;
                    enFacturas.Add(new AbonoPorReclamacion(linea, f, de));
                }
            }

            if (falta == 0m)
            {
                continue;
            }

            // De un albarán, lo que aún no va en ninguna factura ni se ha devuelto.
            if (delAlbaran is not { Albaran: var albaran, Linea: var entregada } || entregada.Cantidad <= entregada.CantidadFacturada + entregada.CantidadDescontada)
            {
                return No(Error.Conflicto("reclamacion.ya_no_se_cobra", $"Por «{linea.Descripcion}» ya no se le cobra tanto: se le ha quitado de la factura. Cierra la reclamación sin compensar lo que falta o ábrela de nuevo para contestar otra cosa."));
            }

            if (NoSeAbona(albaran, linea) is { } noSePuede)
            {
                return No(noSePuede);
            }

            enAlbaranes.Add((albaran, linea, falta));
        }

        var grupos = new List<List<AbonoPorReclamacion>>();
        foreach (var suyas in enFacturas.GroupBy(x => x.EnFactura.Factura).OrderBy(g => g.Key.Factura.FechaEmision).ThenBy(g => g.Key.Factura.CreadoEn))
        {
            if (grupos.Find(g => ReglasRectificacion.SePuedenCorregirJuntas(g.Select(x => x.EnFactura.Factura.Factura).Distinct().Append(suyas.Key.Factura).ToList()) is null) is { } caben)
            {
                caben.AddRange(suyas);
            }
            else
            {
                grupos.Add(suyas.ToList());
            }
        }

        return Resultado.Ok(new PlanDeCompensacion(enAlbaranes, grupos));
    }

    /// <summary>Por qué no se le puede descontar en el albarán. Null si sí.</summary>
    private static Error? NoSeAbona(AlbaranVenta albaran, LineaReclamacionVenta linea) =>
        albaran.Estado is EstadoAlbaranVenta.Anulado ? Error.Conflicto("reclamacion.albaran_anulado", $"El albarán {albaran.NumeroCompleto} está anulado: por «{linea.Descripcion}» no se le va a cobrar nada.")
        : albaran.Estado is EstadoAlbaranVenta.SinFactura ? Error.Conflicto("reclamacion.no_se_cobro", $"El albarán {albaran.NumeroCompleto} se cerró sin factura: por «{linea.Descripcion}» no se le cobra nada que se le pueda abonar.")
        : albaran.ConAlgoFacturado ? Error.Conflicto("reclamacion.facturado_en_parte", $"«{linea.Descripcion}» aún no se ha facturado, y el albarán {albaran.NumeroCompleto} ya lo está en parte: factura antes lo que falta y abónaselo después.")
        : null;
}

/// <summary>Uno de los documentos con los que se le abona una reclamación.</summary>
/// <param name="Faltan">Lo que queda por abonar con otros.</param>
public sealed record AbonoReclamacionHecho(IReadOnlyList<CompensacionDto> Hechas, IReadOnlyList<LineaAbonoReclamacion> Faltan, IReadOnlyList<string> Avisos);

/// <summary>
/// Compensa a un cliente lo que se le reconoció en una reclamación. Lo que se le abona sale de las facturas en las que va, con una rectificativa por diferencias
/// (o varias, si no se pueden corregir juntas), o se descuenta en su albarán si aún no se ha facturado. Lo que se le repone va en un albarán que no se factura.
/// Lo que se le quita porque lo devuelve o no le llegó se hace con una devolución.
/// </summary>
public sealed class CompensarReclamacion
{
    private readonly IEjecutorAislado _aislado;
    private readonly EmitirAbonoReclamacion _abono;
    private readonly GestionReclamaciones _reclamaciones;
    private readonly CompensacionesDeReclamacion _compensaciones;
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly CrearAlbaranVenta _entregar;
    private readonly IAvisosPeticion _avisos;

    public CompensarReclamacion(IEjecutorAislado aislado, EmitirAbonoReclamacion abono, GestionReclamaciones reclamaciones, CompensacionesDeReclamacion compensaciones, IRepositorioAlbaranesVenta albaranes,
        CrearAlbaranVenta entregar, IAvisosPeticion avisos)
    {
        _aislado = aislado;
        _abono = abono;
        _reclamaciones = reclamaciones;
        _compensaciones = compensaciones;
        _albaranes = albaranes;
        _entregar = entregar;
        _avisos = avisos;
    }

    public Task<Resultado<AbonoReclamacionPrevisto>> PreverAbonoAsync(Guid empresaId, Guid id, AbonarReclamacionComando d, CancellationToken ct = default) => _abono.PreverAsync(empresaId, id, d, ct);

    /// <summary>Abona lo que falta, cada documento por su cuenta: si uno no se puede hacer, los demás quedan hechos y se dice por qué.</summary>
    public async Task<Resultado<ReclamacionCompensada>> AbonarAsync(Guid empresaId, Guid id, AbonarReclamacionComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        var (hechas, error, faltan) = (new List<CompensacionDto>(), (Error?)null, d.Lineas);
        while (faltan is null or { Count: > 0 } && error is null)
        {
            var suyo = d with { Lineas = faltan };
            var hecho = await _aislado.EjecutarAsync<EmitirAbonoReclamacion, AbonoReclamacionHecho>(empresaId, caso => caso.EjecutarAsync(empresaId, id, suyo, CancellationToken.None)).ConfigureAwait(false);
            if (hecho.EsFallo)
            {
                error = hecho.Error;
                continue;
            }

            hechas.AddRange(hecho.Valor.Hechas);
            faltan = hecho.Valor.Faltan;
            foreach (var aviso in hecho.Valor.Avisos)
            {
                _avisos.Avisar(aviso);
            }
        }

        return error is not null && hechas.Count == 0 ? Resultado.Fallo<ReclamacionCompensada>(error) : await HechaAsync(empresaId, id, hechas, error?.Mensaje, ct).ConfigureAwait(false);
    }

    /// <summary>Le vuelve a mandar lo que se le reconoció, con un albarán que no se factura.</summary>
    public async Task<Resultado<ReclamacionCompensada>> ReponerAsync(Guid empresaId, Guid id, ReponerReclamacionComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        static Resultado<ReclamacionCompensada> No(Error error) => Resultado.Fallo<ReclamacionCompensada>(error);
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        var leida = await _compensaciones.LeerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (leida.EsFallo)
        {
            return No(leida.Error);
        }

        var r = leida.Valor;
        if (r.PuedeCompensarse() is { EsFallo: true } no)
        {
            return No(no.Error);
        }

        var lineas = r.Lineas.Where(l => l.Compensacion is CompensacionReclamacion.Reposicion).ToDictionary(l => l.Id);
        var pedidas = d.Lineas?.Where(l => l.Cantidad != 0m).Select(l => l with { Cantidad = Math.Round(l.Cantidad, 3, MidpointRounding.AwayFromZero) }).ToList()
            ?? lineas.Values.Where(l => l.CantidadPendiente > 0m).OrderBy(l => l.Orden).Select(l => new LineaReponer(l.Id, l.CantidadPendiente)).ToList();
        if (pedidas.Count == 0 || r.ClienteId is not { } cliente)
        {
            return No(Error.Validacion("reclamacion.nada_que_reponer", $"En la reclamación {r.NumeroCompleto} no hay nada por reponer."));
        }

        if (pedidas.GroupBy(l => l.LineaId).Any(g => g.Any(l => l.Cantidad < 0m) || g.Sum(l => l.Cantidad) > (lineas.GetValueOrDefault(g.Key)?.CantidadPendiente ?? 0m)))
        {
            return No(Error.Validacion("reclamacion.compensa_de_mas", $"Se quiere reponer más de lo que falta de la reclamación {r.NumeroCompleto}."));
        }

        var motivo = $"Reposición de la reclamación {r.NumeroCompleto}";
        var comando = new CrearAlbaranVentaComando(cliente, pedidas.ConvertAll(l => new LineaAlbaranComando(l.Cantidad, ProductoId: lineas[l.LineaId].ProductoId, Descripcion: lineas[l.LineaId].Descripcion, Lote: l.Lote, SinPrecio: true)),
            d.Fecha, r.Referencia, AlmacenId: d.AlmacenId, TransportistaId: d.TransportistaId, Observaciones: d.Observaciones ?? $"{motivo}. Sin cargo.", SoloSiHay: d.SoloSiHay, OmitirCargosDefecto: true,
            FacturarAId: r.FacturarAId ?? Guid.Empty);
        var partes = pedidas.GroupBy(l => l.LineaId).Select(g => new ParteCompensada(g.Key, g.Sum(l => l.Cantidad), lineas[g.Key].BaseDe(g.Sum(l => l.Cantidad)))).ToList();
        var hecho = await _entregar.SinCobrarAsync(empresaId, comando, motivo, a => _compensaciones.AnotarAsync(r, DocumentoCompensacion.Reposicion, a.Id, a.NumeroCompleto, a.Fecha, partes, ct), ct).ConfigureAwait(false);
        return hecho.EsFallo ? No(hecho.Error)
            : await HechaAsync(empresaId, id, [new CompensacionDto(DocumentoCompensacion.Reposicion, hecho.Valor.Id, hecho.Valor.NumeroCompleto, hecho.Valor.Fecha, partes.Sum(p => p.Importe))], null, ct).ConfigureAwait(false);
    }

    private async Task<Resultado<ReclamacionCompensada>> HechaAsync(Guid empresaId, Guid id, IReadOnlyList<CompensacionDto> hechas, string? error, CancellationToken ct)
    {
        var ficha = await _reclamaciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        return ficha.EsFallo ? Resultado.Fallo<ReclamacionCompensada>(ficha.Error) : Resultado.Ok(new ReclamacionCompensada(ficha.Valor, hechas, error));
    }
}

/// <summary>Prepara y hace cada uno de los documentos con los que se abona una reclamación.</summary>
public sealed class EmitirAbonoReclamacion
{
    private readonly CompensacionesDeReclamacion _compensaciones;
    private readonly IRepositorioReclamacionesVenta _repositorio;
    private readonly OrigenesDeDevolucion _origenes;
    private readonly EmitirRectificativa _rectificativas;
    private readonly ContabilidadAlbaranes _contabilidad;
    private readonly DespacharSalida _despachar;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IAvisosPeticion _avisos;
    private readonly IReloj _reloj;

    public EmitirAbonoReclamacion(CompensacionesDeReclamacion compensaciones, IRepositorioReclamacionesVenta repositorio, OrigenesDeDevolucion origenes, EmitirRectificativa rectificativas,
        ContabilidadAlbaranes contabilidad, DespacharSalida despachar, IUsuariosDeEmpresa usuarios, IUnidadDeTrabajoFacturacion unidad, IAvisosPeticion avisos, IReloj reloj)
    {
        _compensaciones = compensaciones;
        _repositorio = repositorio;
        _origenes = origenes;
        _rectificativas = rectificativas;
        _contabilidad = contabilidad;
        _despachar = despachar;
        _usuarios = usuarios;
        _unidad = unidad;
        _avisos = avisos;
        _reloj = reloj;
    }

    /// <summary>Con qué empieza lo que se escribe en la factura o en el albarán: así se sabe de qué reclamación es.</summary>
    internal static string Empieza(ReclamacionVenta reclamacion) => $"Reclamación {reclamacion.NumeroCompleto}: ";

    private static string Concepto(ReclamacionVenta reclamacion, LineaReclamacionVenta linea) =>
        $"{Empieza(reclamacion)}{linea.Descripcion}" is var texto && texto.Length > DatosCargo.LongitudConcepto ? texto[..DatosCargo.LongitudConcepto].TrimEnd() : texto;

    /// <summary>Lo que se abonaría, sin hacer nada.</summary>
    internal async Task<Resultado<AbonoReclamacionPrevisto>> PreverAsync(Guid empresaId, Guid id, AbonarReclamacionComando d, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(d);
        if (await _repositorio.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } reclamacion || await _repositorio.OrigenesAsync(empresaId, id, ct).ConfigureAwait(false) is not { } cuales)
        {
            return Resultado.Fallo<AbonoReclamacionPrevisto>(GestionReclamaciones.NoExiste);
        }

        var plan = PlanDeCompensacion.De(reclamacion, await _origenes.LeerAsync(empresaId, cuales, ct).ConfigureAwait(false), d.Lineas);
        if (plan.EsFallo)
        {
            return Resultado.Fallo<AbonoReclamacionPrevisto>(plan.Error);
        }

        var previstas = new List<RectificativaDeDevolucion>();
        foreach (var grupo in plan.Valor.Grupos)
        {
            var prevista = await _rectificativas.PreverAsync(empresaId, Comando(reclamacion, grupo, d), ct).ConfigureAwait(false);
            if (prevista.EsFallo)
            {
                return Resultado.Fallo<AbonoReclamacionPrevisto>(prevista.Error);
            }

            previstas.Add(new RectificativaDeDevolucion(grupo.Select(a => a.EnFactura.Factura.Factura.NumeroCompleto).Distinct().ToList(), prevista.Valor));
        }

        return Resultado.Ok(new AbonoReclamacionPrevisto(previstas,
            plan.Valor.EnAlbaranes.GroupBy(x => x.Albaran.Id).Select(g => new AbonoEnAlbaranPrevisto(g.Key, g.First().Albaran.NumeroCompleto, g.Sum(x => x.Importe))).ToList()));
    }

    /// <summary>Hace los abonos en los albaranes o, si no los hay, la primera rectificativa de las que hacen falta, y dice lo que queda para las demás.</summary>
    public async Task<Resultado<AbonoReclamacionHecho>> EjecutarAsync(Guid empresaId, Guid id, AbonarReclamacionComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        static Resultado<AbonoReclamacionHecho> No(Error error) => Resultado.Fallo<AbonoReclamacionHecho>(error);
        var cuales = new OrigenesPedidos([], []);
        await _origenes.ReservarAsync(empresaId, async () => cuales = await _repositorio.OrigenesAsync(empresaId, id, ct).ConfigureAwait(false) ?? new OrigenesPedidos([], []), ct).ConfigureAwait(false);
        var leida = await _compensaciones.LeerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (leida.EsFallo)
        {
            return No(leida.Error);
        }

        var reclamacion = leida.Valor;
        var plan = PlanDeCompensacion.De(reclamacion, await _origenes.LeerAsync(empresaId, cuales, ct).ConfigureAwait(false), d.Lineas);
        if (plan.EsFallo)
        {
            return No(plan.Error);
        }

        var p = plan.Valor;
        var faltan = p.Grupos.Skip(p.EnAlbaranes.Count > 0 ? 0 : 1).SelectMany(g => g).Select(a => new LineaAbonoReclamacion(a.Linea.Id, a.Importe, a.EnFactura.Factura.Factura.Id)).ToList();
        if (p.EnAlbaranes.Count > 0)
        {
            var hechas = await EnAlbaranesAsync(reclamacion, p.EnAlbaranes, ct).ConfigureAwait(false);
            return hechas.EsFallo ? No(hechas.Error) : Resultado.Ok(new AbonoReclamacionHecho(hechas.Valor, faltan, _avisos.Recoger()));
        }

        var (grupo, quien) = (p.Grupos[0], await _usuarios.ActualAsync(ct).ConfigureAwait(false));
        var partes = grupo.GroupBy(a => a.Linea.Id).Select(g => new ParteCompensada(g.Key, 0m, g.Sum(a => a.Importe))).ToList();
        var emitida = await _rectificativas.EjecutarAsync(empresaId, Comando(reclamacion, grupo, d),
            new AbonoAnotado(f => reclamacion.Compensar(DocumentoCompensacion.Rectificativa, f.Id, f.NumeroCompleto, f.FechaEmision, partes, quien, _reloj.AhoraUtc)), ct).ConfigureAwait(false);
        return emitida.EsFallo ? No(emitida.Error)
            : Resultado.Ok(new AbonoReclamacionHecho([new CompensacionDto(DocumentoCompensacion.Rectificativa, emitida.Valor.Id, emitida.Valor.NumeroCompleto, emitida.Valor.FechaEmision, partes.Sum(x => x.Importe))],
                faltan, _avisos.Recoger()));
    }

    private static RectificarFacturasComando Comando(ReclamacionVenta reclamacion, IReadOnlyList<AbonoPorReclamacion> grupo, AbonarReclamacionComando d) =>
        new(grupo.Select(a => a.EnFactura.Factura.Factura.Id).Distinct().ToList(), MetodoRectificacion.Diferencias,
            grupo.Select(a => new LineaRectificarComando(1m, FacturaId: a.EnFactura.Factura.Factura.Id, Descripcion: Concepto(reclamacion, a.Linea), PrecioUnitario: -a.Importe,
                CodigoIva: a.EnFactura.Linea.Linea.CodigoIva, Servicio: !a.Linea.Mercancia)).ToList(),
            d.Causa ?? CausaRectificacion.CambioDePrecio, null, string.IsNullOrWhiteSpace(d.Motivo) ? $"Reclamación {reclamacion.NumeroCompleto} del {reclamacion.Fecha:dd/MM/yyyy}: {reclamacion.MotivoNombre}" : d.Motivo.Trim(),
            d.FechaEmision, d.Serie, VuelveMercancia: false);

    /// <summary>Lo que aún no se ha facturado se descuenta en su albarán, y va con él a la factura.</summary>
    private async Task<Resultado<IReadOnlyList<CompensacionDto>>> EnAlbaranesAsync(ReclamacionVenta reclamacion, IReadOnlyList<(AlbaranVenta Albaran, LineaReclamacionVenta Linea, decimal Importe)> abonos, CancellationToken ct)
    {
        var (hechas, deshacer) = (new List<CompensacionDto>(), new List<Guid>());
        foreach (var suyos in abonos.GroupBy(a => a.Albaran))
        {
            var albaran = suyos.Key;
            var cargos = albaran.Cargos.Select(c => c.Datos()).Concat(suyos.Select(a => new DatosCargo(Concepto(reclamacion, a.Linea), a.Importe, a.Linea.CodigoIva, EsAbono: true))).ToList();
            var partes = suyos.GroupBy(a => a.Linea.Id).Select(g => new ParteCompensada(g.Key, 0m, g.Sum(a => a.Importe))).ToList();
            var pone = albaran.EstablecerCargos(cargos);
            var anota = pone.EsFallo ? Resultado.Fallo(pone.Error)
                : await _compensaciones.AnotarAsync(reclamacion, DocumentoCompensacion.AbonoEnAlbaran, albaran.Id, albaran.NumeroCompleto, _reloj.Hoy, partes, ct).ConfigureAwait(false);
            if (anota.EsFallo)
            {
                return Resultado.Fallo<IReadOnlyList<CompensacionDto>>(anota.Error);
            }

            hechas.Add(new CompensacionDto(DocumentoCompensacion.AbonoEnAlbaran, albaran.Id, albaran.NumeroCompleto, _reloj.Hoy, partes.Sum(p => p.Importe)));
            deshacer.Add(await _contabilidad.RenovarAsync(albaran, ct).ConfigureAwait(false));
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _despachar.EjecutarAsync(ct: ct).ConfigureAwait(false);
        foreach (var anterior in deshacer)
        {
            await _contabilidad.DeshacerAsync(reclamacion.EmpresaId, anterior, ct).ConfigureAwait(false);
        }

        return Resultado.Ok<IReadOnlyList<CompensacionDto>>(hechas);
    }
}
