using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Lo que se le quita a una factura para abonar una devolución.</summary>
/// <param name="Entregadas">Las líneas de la factura que salieron con un albarán.</param>
/// <param name="Lineas">Cuánto de cada una de sus líneas, y de qué línea de la devolución.</param>
internal sealed record AbonoEnFactura(FacturaVigente Factura, IReadOnlySet<Guid> Entregadas, IReadOnlyList<(LineaVigente Linea, Guid LineaDevolucionId, decimal Cantidad)> Lineas);

/// <summary>De qué facturas se abona una devolución.</summary>
/// <param name="Grupos">Las facturas que se corrigen juntas, con una sola rectificativa cada grupo.</param>
/// <param name="SinFacturar">Lo que ya no está en ninguna factura.</param>
internal sealed record PlanDeAbono(IReadOnlyList<IReadOnlyList<AbonoEnFactura>> Grupos, IReadOnlyList<LineaSinAbonar> SinFacturar)
{
    /// <param name="pedidas">Cuánto se abona de cada línea.</param>
    public static PlanDeAbono De(DevolucionVenta devolucion, DocumentosDevueltos documentos, IReadOnlyDictionary<Guid, decimal> pedidas)
    {
        var quedan = documentos.Facturas.Lineas.Where(l => l.Linea is { Cantidad: > 0m, Linea.PrecioDocumento: >= 0m }).ToDictionary(l => (l.Factura.Factura.Id, l.Linea.Id), l => l.Linea.Cantidad);
        var (partes, faltan) = (new List<(LineaFacturada Linea, Guid LineaDevolucionId, decimal Cantidad)>(), new List<LineaSinAbonar>());
        foreach (var linea in devolucion.Lineas.Where(l => pedidas.GetValueOrDefault(l.Id) > 0m))
        {
            var suyas = linea.LineaAlbaranId is { } id ? documentos.LineaDeAlbaran(id) is var (a, l) ? documentos.Facturas.De(a, l) : [] : documentos.Facturas.Lineas.Where(f => f.Origen.Id == linea.LineaFacturaId);
            var falta = pedidas[linea.Id];

            // Antes de la factura que se haya dicho y, si no, de la última: es la que más probablemente está por cobrar.
            foreach (var f in suyas.Reverse().OrderBy(f => linea.FacturaId is { } preferida && (f.DeOrigen.Id == preferida || f.Factura.Factura.Id == preferida) ? 0 : 1))
            {
                var clave = (f.Factura.Factura.Id, f.Linea.Id);
                var de = Math.Min(falta, quedan.GetValueOrDefault(clave));
                if (de > 0m)
                {
                    quedan[clave] -= de;
                    falta -= de;
                    partes.Add((f, linea.Id, de));
                }
            }

            if (falta > 0m)
            {
                faltan.Add(new LineaSinAbonar(linea.Id, linea.Descripcion, falta));
            }
        }

        var grupos = new List<List<AbonoEnFactura>>();
        foreach (var suyas in partes.GroupBy(p => p.Linea.Factura).OrderBy(g => g.Key.Factura.FechaEmision).ThenBy(g => g.Key.Factura.CreadoEn))
        {
            var entregadas = documentos.Facturas.Lineas.Where(l => l.Factura == suyas.Key && l.Origen.AlbaranId is not null).Select(l => l.Linea.Id).ToHashSet();
            var abono = new AbonoEnFactura(suyas.Key, entregadas, suyas.Select(p => (p.Linea.Linea, p.LineaDevolucionId, p.Cantidad)).ToList());
            if (grupos.Find(g => ReglasRectificacion.SePuedenCorregirJuntas(g.Select(x => x.Factura.Factura).Append(suyas.Key.Factura).ToList()) is null) is { } caben)
            {
                caben.Add(abono);
            }
            else
            {
                grupos.Add([abono]);
            }
        }

        return new PlanDeAbono(grupos, faltan);
    }
}

/// <summary>Lo que hay que anotar al guardar la rectificativa que abona una devolución o una reclamación. No mueve la mercancía.</summary>
internal sealed record AbonoAnotado(Func<Factura, Resultado> Anotar);

/// <summary>Una de las rectificativas que abonan una devolución.</summary>
/// <param name="Faltan">Lo que queda por abonar con otras.</param>
/// <param name="Lineas">Cuánto abona de cada línea.</param>
public sealed record AbonoHecho(AbonoDeDevolucionDto Abono, IReadOnlyList<LineaAbonarComando> Faltan, IReadOnlyList<LineaSinAbonar> SinFacturar, IReadOnlyList<string> Avisos);

/// <summary>
/// Abona una devolución: quita lo devuelto de las facturas en las que va, con una rectificativa por diferencias. Si son de monedas, cambios o retenciones distintas,
/// hace una para cada grupo, cada una por su cuenta: si una no se puede hacer, las demás quedan hechas y se dice por qué.
/// </summary>
public sealed class AbonarDevolucion
{
    private readonly IEjecutorAislado _aislado;
    private readonly EmitirAbonoDevolucion _abono;
    private readonly GestionDevoluciones _devoluciones;
    private readonly IAvisosPeticion _avisos;

    public AbonarDevolucion(IEjecutorAislado aislado, EmitirAbonoDevolucion abono, GestionDevoluciones devoluciones, IAvisosPeticion avisos)
    {
        _aislado = aislado;
        _abono = abono;
        _devoluciones = devoluciones;
        _avisos = avisos;
    }

    public Task<Resultado<AbonoPrevisto>> PreverAsync(Guid empresaId, Guid devolucionId, AbonarDevolucionComando d, CancellationToken ct = default) =>
        _abono.PreverAsync(empresaId, devolucionId, d, ct);

    /// <summary>Lo que se abonaría de algo que el cliente trae ahora, sin hacer la devolución, y de quién es. Null el cliente si no se sabe.</summary>
    public async Task<Resultado<(AbonoPrevisto Abono, Guid? ClienteId)>> PreverNuevaAsync(Guid empresaId, DevolucionVentaComando d, CancellationToken ct = default)
    {
        var provisional = await _devoluciones.ProvisionalAsync(empresaId, d, ct).ConfigureAwait(false);
        if (provisional.EsFallo)
        {
            return Resultado.Fallo<(AbonoPrevisto, Guid?)>(provisional.Error);
        }

        var (devolucion, documentos) = provisional.Valor;
        var previsto = await _abono.PreverAsync(empresaId, devolucion, documentos, new AbonarDevolucionComando(), ct).ConfigureAwait(false);
        return previsto.EsFallo ? Resultado.Fallo<(AbonoPrevisto, Guid?)>(previsto.Error) : Resultado.Ok((previsto.Valor, devolucion.FacturarAId ?? devolucion.ClienteId));
    }

    public async Task<Resultado<DevolucionAbonada>> EjecutarAsync(Guid empresaId, Guid devolucionId, AbonarDevolucionComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        var (abonos, error, faltan) = (new List<AbonoDeDevolucionDto>(), (Error?)null, d.Lineas);
        var sinFacturar = new Dictionary<Guid, LineaSinAbonar>();
        while (faltan is null or { Count: > 0 } && error is null)
        {
            // Los gastos se descuentan una vez, de la primera.
            var suyo = d with { Lineas = faltan, Gastos = abonos.Count == 0 ? d.Gastos : 0m };
            var hecho = await _aislado.EjecutarAsync<EmitirAbonoDevolucion, AbonoHecho>(empresaId, caso => caso.EjecutarAsync(empresaId, devolucionId, suyo, CancellationToken.None)).ConfigureAwait(false);
            if (hecho.EsFallo)
            {
                error = hecho.Error;
                continue;
            }

            abonos.Add(hecho.Valor.Abono);
            faltan = hecho.Valor.Faltan;
            foreach (var linea in hecho.Valor.SinFacturar)
            {
                sinFacturar[linea.LineaId] = linea;
            }

            foreach (var aviso in hecho.Valor.Avisos)
            {
                _avisos.Avisar(aviso);
            }
        }

        if (error is not null && abonos.Count == 0)
        {
            return Resultado.Fallo<DevolucionAbonada>(error);
        }

        foreach (var linea in sinFacturar.Values)
        {
            _avisos.Avisar($"{linea.Cantidad.EnEspanol()} de «{linea.Descripcion}» no figuran en ninguna factura: no se han abonado.");
        }

        var ficha = await _devoluciones.ObtenerAsync(empresaId, devolucionId, ct).ConfigureAwait(false);
        return ficha.EsFallo ? Resultado.Fallo<DevolucionAbonada>(ficha.Error) : Resultado.Ok(new DevolucionAbonada(ficha.Valor, abonos, error?.Mensaje));
    }
}

/// <summary>Prepara y emite cada una de las rectificativas que abonan una devolución.</summary>
public sealed class EmitirAbonoDevolucion
{
    private const string ConceptoGastos = "Gastos de la devolución";

    private readonly GestionDevoluciones _devoluciones;
    private readonly OrigenesDeDevolucion _origenes;
    private readonly IRepositorioDevolucionesVenta _repositorio;
    private readonly EmitirRectificativa _rectificativas;
    private readonly IAvisosPeticion _avisos;

    public EmitirAbonoDevolucion(GestionDevoluciones devoluciones, OrigenesDeDevolucion origenes, IRepositorioDevolucionesVenta repositorio, EmitirRectificativa rectificativas, IAvisosPeticion avisos)
    {
        _devoluciones = devoluciones;
        _origenes = origenes;
        _repositorio = repositorio;
        _rectificativas = rectificativas;
        _avisos = avisos;
    }

    /// <summary>Lo que se abonaría, sin hacer nada.</summary>
    internal async Task<Resultado<AbonoPrevisto>> PreverAsync(Guid empresaId, Guid devolucionId, AbonarDevolucionComando d, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(d);
        if (await _repositorio.ObtenerAsync(empresaId, devolucionId, ct).ConfigureAwait(false) is not { } devolucion || await _repositorio.OrigenesAsync(empresaId, devolucionId, ct).ConfigureAwait(false) is not { } cuales)
        {
            return Resultado.Fallo<AbonoPrevisto>(Error.NoEncontrado("devolucion.no_encontrada", "La devolución no existe."));
        }

        return await PreverAsync(empresaId, devolucion, await _origenes.LeerAsync(empresaId, cuales, ct).ConfigureAwait(false), d, ct).ConfigureAwait(false);
    }

    internal async Task<Resultado<AbonoPrevisto>> PreverAsync(Guid empresaId, DevolucionVenta devolucion, DocumentosDevueltos documentos, AbonarDevolucionComando d, CancellationToken ct)
    {
        var plan = Planear(devolucion, documentos, d);
        if (plan.EsFallo)
        {
            return Resultado.Fallo<AbonoPrevisto>(plan.Error);
        }

        var previstas = new List<RectificativaDeDevolucion>();
        foreach (var grupo in plan.Valor.Grupos)
        {
            var comando = Comando(devolucion, grupo, previstas.Count == 0 ? d : d with { Gastos = 0m });
            var prevista = comando.EsFallo ? Resultado.Fallo<RectificativaPrevista>(comando.Error) : await _rectificativas.PreverAsync(empresaId, comando.Valor, ct).ConfigureAwait(false);
            if (prevista.EsFallo)
            {
                return Resultado.Fallo<AbonoPrevisto>(prevista.Error);
            }

            previstas.Add(new RectificativaDeDevolucion(grupo.Select(a => a.Factura.Factura.NumeroCompleto).ToList(), prevista.Valor) { FacturaIds = grupo.Select(a => a.Factura.Factura.Id).ToList() });
        }

        return Resultado.Ok(new AbonoPrevisto(previstas, plan.Valor.SinFacturar));
    }

    /// <summary>Emite la primera rectificativa de las que hacen falta, y dice lo que queda para las demás.</summary>
    public async Task<Resultado<AbonoHecho>> EjecutarAsync(Guid empresaId, Guid devolucionId, AbonarDevolucionComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        var leida = await _devoluciones.LeerAsync(empresaId, devolucionId, null, ct).ConfigureAwait(false);
        if (leida.EsFallo)
        {
            return Resultado.Fallo<AbonoHecho>(leida.Error);
        }

        var (devolucion, documentos) = leida.Valor;
        var plan = Planear(devolucion, documentos, d);
        if (plan.EsFallo)
        {
            return Resultado.Fallo<AbonoHecho>(plan.Error);
        }

        var grupo = plan.Valor.Grupos[0];
        var comando = Comando(devolucion, grupo, d);
        if (comando.EsFallo)
        {
            return Resultado.Fallo<AbonoHecho>(comando.Error);
        }

        var emitida = await _rectificativas.EjecutarAsync(empresaId, comando.Valor, new AbonoAnotado(f => Anotar(f, devolucion, documentos, grupo)), ct).ConfigureAwait(false);
        if (emitida.EsFallo)
        {
            return Resultado.Fallo<AbonoHecho>(emitida.Error);
        }

        var faltan = plan.Valor.Grupos.Skip(1).SelectMany(g => g).SelectMany(a => a.Lineas).GroupBy(l => l.LineaDevolucionId).Select(g => new LineaAbonarComando(g.Key, g.Sum(l => l.Cantidad))).ToList();
        var f = emitida.Valor;
        return Resultado.Ok(new AbonoHecho(new AbonoDeDevolucionDto(f.Id, f.NumeroCompleto, f.FechaEmision, f.EnDivisa?.Total ?? f.Total, f.Divisa), faltan, plan.Valor.SinFacturar, _avisos.Recoger()));
    }

    private static Resultado Anotar(Factura rectificativa, DevolucionVenta devolucion, DocumentosDevueltos documentos, IReadOnlyList<AbonoEnFactura> grupo)
    {
        var abonado = grupo.SelectMany(a => a.Lineas).GroupBy(l => l.LineaDevolucionId).Select(g => (LineaId: g.Key, Cantidad: g.Sum(l => l.Cantidad))).ToList();
        if (devolucion.Abonar(rectificativa.Id, rectificativa.NumeroCompleto, abonado) is { EsFallo: true } no)
        {
            return no;
        }

        foreach (var albaran in documentos.Albaranes.Where(a => devolucion.AlbaranIds.Contains(a.Id)))
        {
            albaran.AbonarDevolucion(abonado);
        }

        rectificativa.AnotarDevolucion(devolucion);
        return Resultado.Ok();
    }

    private static Resultado<PlanDeAbono> Planear(DevolucionVenta devolucion, DocumentosDevueltos documentos, AbonarDevolucionComando d)
    {
        if (devolucion.PuedeAbonarse() is { EsFallo: true } no)
        {
            return Resultado.Fallo<PlanDeAbono>(no.Error);
        }

        var porAbonar = devolucion.Lineas.Where(l => l.PorAbonar > 0m).ToDictionary(l => l.Id, l => l.PorAbonar);
        var pedidas = d.Lineas is null ? porAbonar
            : d.Lineas.Where(l => l.Cantidad != 0m).GroupBy(l => l.LineaId).ToDictionary(g => g.Key, g => Math.Round(g.Sum(l => l.Cantidad), 3, MidpointRounding.AwayFromZero));
        if (pedidas.Count == 0)
        {
            return Resultado.Fallo<PlanDeAbono>(Error.Validacion("devolucion.sin_lineas", "Indica las líneas a abonar."));
        }

        if (pedidas.Any(l => l.Value < 0m || l.Value > porAbonar.GetValueOrDefault(l.Key)))
        {
            return Resultado.Fallo<PlanDeAbono>(Error.Validacion("devolucion.abono_de_mas", $"La cantidad a abonar supera la pendiente de la devolución {devolucion.NumeroCompleto}."));
        }

        var plan = PlanDeAbono.De(devolucion, documentos, pedidas);
        return plan.Grupos.Count > 0 ? Resultado.Ok(plan)
            : Resultado.Fallo<PlanDeAbono>(Error.Conflicto("devolucion.sin_facturado", "Las líneas devueltas no figuran en ninguna factura vigente: no procede abono. Cierra la devolución sin abono."));
    }

    private static Resultado<RectificarFacturasComando> Comando(DevolucionVenta devolucion, IReadOnlyList<AbonoEnFactura> grupo, AbonarDevolucionComando d)
    {
        var lineas = grupo.SelectMany(a => a.Lineas.GroupBy(l => l.Linea).Select(g => new LineaRectificarComando(g.Key.Cantidad - g.Sum(l => l.Cantidad), g.Key.Id)).Concat(Descuentos(a).Select(x => x.Linea))).ToList();
        var gastos = Redondeo.Dos(d.Gastos);
        if (gastos < 0m)
        {
            return Resultado.Fallo<RectificarFacturasComando>(Error.Validacion("devolucion.gastos", "Los gastos descontados del abono no pueden ser negativos."));
        }

        if (gastos > 0m)
        {
            // Van en la factura de la que más se abona, con su IVA: así ninguna sube.
            var mayor = grupo.OrderByDescending(Abonado).First();
            var iva = mayor.Lineas.GroupBy(l => l.Linea.Linea.CodigoIva).Select(g => (Codigo: g.Key, Base: g.Sum(BaseDe) - Descuentos(mayor).Where(x => x.CodigoIva == g.Key).Sum(x => x.Baja))).MaxBy(g => g.Base);
            if (gastos > iva.Base)
            {
                return Resultado.Fallo<RectificarFacturasComando>(Error.Validacion("devolucion.gastos_de_mas", $"No se pueden descontar {devolucion.Moneda.Formatear(gastos)} de un abono de {devolucion.Moneda.Formatear(iva.Base)}, sin impuestos."));
            }

            lineas.Add(new LineaRectificarComando(1m, FacturaId: mayor.Factura.Factura.Id, Descripcion: string.IsNullOrWhiteSpace(d.ConceptoGastos) ? ConceptoGastos : d.ConceptoGastos.Trim(), PrecioUnitario: gastos,
                CodigoIva: iva.Codigo, Servicio: true));
        }

        var motivo = !string.IsNullOrWhiteSpace(d.Motivo) ? d.Motivo.Trim()
            : $"{(devolucion.EsFalta && devolucion.ReclamacionNumero is { } reclamacion ? $"Reclamación {reclamacion}" : $"Devolución {devolucion.NumeroCompleto}")} del {devolucion.Fecha:dd/MM/yyyy}: {devolucion.MotivoNombre}";
        return Resultado.Ok(new RectificarFacturasComando(grupo.Select(a => a.Factura.Factura.Id).ToList(), MetodoRectificacion.Diferencias, lineas,
            devolucion.EsDeEnvases ? CausaRectificacion.DevolucionEnvases : devolucion.EsFalta ? CausaRectificacion.OperacionSinEfecto : CausaRectificacion.DevolucionMercancia, null, motivo, d.FechaEmision, d.Serie, VuelveMercancia: false));
    }

    private static decimal BaseDe((LineaVigente Linea, Guid LineaDevolucionId, decimal Cantidad) l) => (l.Linea with { Cantidad = l.Cantidad }).Base;

    private static decimal Abonado(AbonoEnFactura abono) => abono.Lineas.Sum(BaseDe);

    /// <summary>
    /// Los descuentos que se le hicieron a toda la factura bajan en proporción a lo que se devuelve: lo devuelto se había vendido con ellos. Los cargos que iban
    /// aparte, como los portes, se quedan. De los de una sola línea vuelven los descuentos y lo que va por unidad, por kilo o en porcentaje; lo de importe fijo, no.
    /// </summary>
    /// <returns>De cada uno, lo que quita al abono: con signo menos si lo que vuelve es un cargo.</returns>
    private static IEnumerable<(string CodigoIva, decimal Baja, LineaRectificarComando Linea)> Descuentos(AbonoEnFactura abono)
    {
        foreach (var devuelto in abono.Lineas.GroupBy(l => l.Linea))
        {
            var parte = 1m - (devuelto.Sum(l => l.Cantidad) / devuelto.Key.Cantidad);
            foreach (var cargo in abono.Factura.Lineas.Where(l => l.Linea.CargoDeLineaId == devuelto.Key.Id && l.Cantidad > 0m && (l.Base < 0m || l.Linea.CalculoCargo is not (null or CalculoCargo.Importe))))
            {
                if (cargo.Linea.CalculoCargo is null or CalculoCargo.Importe or CalculoCargo.Porcentaje)
                {
                    yield return Rebajado(cargo, Redondeo.Dos(cargo.Base * parte));
                    continue;
                }

                var quedan = Math.Round(cargo.Cantidad * parte, 3, MidpointRounding.AwayFromZero);
                yield return (cargo.Linea.CodigoIva, (cargo with { Cantidad = quedan }).Base - cargo.Base, new LineaRectificarComando(quedan, cargo.Id));
            }
        }

        foreach (var devuelto in abono.Lineas.GroupBy(l => l.Linea.Linea.CodigoIva))
        {
            var suyas = abono.Factura.Lineas.Where(l => l.Linea.CodigoIva == devuelto.Key && l.Linea.CargoDeLineaId is null).ToList();
            var vendido = suyas.Where(l => l.Base > 0m && (l.Linea.ProductoId is not null || abono.Entregadas.Contains(l.Id))).Sum(l => l.Base);
            var quita = devuelto.Sum(BaseDe);
            foreach (var descuento in suyas.Where(l => l is { Base: < 0m, Cantidad: > 0m, Linea.ProductoId: null }))
            {
                yield return Rebajado(descuento, quita >= vendido ? 0m : Redondeo.Dos(descuento.Base * (1m - (quita / vendido))));
            }
        }
    }

    /// <summary>La línea de un cargo o de un descuento, con lo que ha de quedar de él.</summary>
    private static (string CodigoIva, decimal Baja, LineaRectificarComando Linea) Rebajado(LineaVigente linea, decimal queda)
    {
        var bruto = linea.Cantidad * (1m - (linea.Linea.PorcentajeDescuento / 100m));
        return (linea.Linea.CodigoIva, queda - linea.Base, queda == 0m || bruto == 0m ? new LineaRectificarComando(0m, linea.Id)
            : new LineaRectificarComando(linea.Cantidad, linea.Id, PrecioUnitario: Redondeo.PrecioLinea(queda / bruto)));
    }
}
