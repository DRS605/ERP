using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// Caso de uso: emitir una <b>factura rectificativa</b>. Congela los datos del cliente de la original (los de la ficha, si lo que se corrige son esos datos),
/// numera en su serie (por defecto <c>R</c>) y genera su registro VeriFactu (de R1 a R5 según la causa, encadenado). De dos maneras:
/// <list type="bullet">
/// <item><b>Por sustitución</b>: lleva la factura entera como debe quedar y ocupa el lugar de la original, que queda rectificada. Fuera de la factura cuenta por la
/// diferencia: es lo que se <b>contabiliza</b> y lo que se mueve de <b>stock</b>, reparte su total en los <b>plazos</b> de la original y se queda con sus <b>cobros</b>.</item>
/// <item><b>Por diferencias</b>: lleva solo lo que cambia, en negativo si baja, de una o de varias facturas del mismo cliente, que siguen valiendo. Se contabiliza y
/// mueve stock por lo que lleva, y lo que quita se <b>descuenta</b> de lo que falte por cobrar de ellas.</item>
/// </list>
/// </summary>
public sealed class EmitirRectificativa
{
    private readonly IConsultaProductos _productos;
    private readonly NumeracionFacturas _numeracion;
    private readonly IRepositorioFacturas _facturas;
    private readonly RegistradorFacturas _registrador;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly IResolverIvaEmpresa _resolverIva;
    private readonly IIvaPorClase _ivaPorClase;
    private readonly LineasDeVenta _lineasDeVenta;
    private readonly PlasticoEnVentas _plastico;
    private readonly IConsultaClientes _clientes;
    private readonly EncolarSalida _encolarSalida;
    private readonly DespacharSalida _despacharSalida;
    private readonly IStockVentas _stock;
    private readonly IReasignacionCobros _cobros;
    private readonly ICompensacionAbonos _compensacion;
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly IRepositorioDevolucionesVenta _devoluciones;
    private readonly IConsultaDevolucionesVenta _enDevoluciones;
    private readonly IControlBloqueoDocumentos _control;
    private readonly IAvisosPeticion _avisos;
    private readonly IReloj _reloj;
    private readonly IRepositorioComerciales? _comerciales;
    private readonly IConsultaFamilias? _familias;
    private readonly ImputacionCentros? _centros;
    private readonly TraduccionDocumentos? _traduccion;
    private readonly IEjecutorAislado? _aislado;

    public EmitirRectificativa(
        IConsultaProductos productos,
        NumeracionFacturas numeracion,
        IRepositorioFacturas facturas,
        RegistradorFacturas registrador,
        IUnidadDeTrabajoFacturacion unidadDeTrabajo,
        IResolverIvaEmpresa resolverIva,
        IIvaPorClase ivaPorClase,
        LineasDeVenta lineasDeVenta,
        PlasticoEnVentas plastico,
        IConsultaClientes clientes,
        EncolarSalida encolarSalida,
        DespacharSalida despacharSalida,
        IStockVentas stock,
        IReasignacionCobros cobros,
        ICompensacionAbonos compensacion,
        IRepositorioAlbaranesVenta albaranes,
        IRepositorioDevolucionesVenta devoluciones,
        IConsultaDevolucionesVenta enDevoluciones,
        IControlBloqueoDocumentos control,
        IAvisosPeticion avisos,
        IReloj reloj,
        IRepositorioComerciales? comerciales = null,
        IConsultaFamilias? familias = null,
        ImputacionCentros? centros = null,
        TraduccionDocumentos? traduccion = null,
        IEjecutorAislado? aislado = null)
    {
        _aislado = aislado;
        _traduccion = traduccion;
        _centros = centros;
        _comerciales = comerciales;
        _familias = familias;
        _productos = productos;
        _numeracion = numeracion;
        _facturas = facturas;
        _registrador = registrador;
        _unidadDeTrabajo = unidadDeTrabajo;
        _resolverIva = resolverIva;
        _ivaPorClase = ivaPorClase;
        _lineasDeVenta = lineasDeVenta;
        _plastico = plastico;
        _clientes = clientes;
        _encolarSalida = encolarSalida;
        _despacharSalida = despacharSalida;
        _stock = stock;
        _cobros = cobros;
        _compensacion = compensacion;
        _albaranes = albaranes;
        _devoluciones = devoluciones;
        _enDevoluciones = enDevoluciones;
        _control = control;
        _avisos = avisos;
        _reloj = reloj;
    }

    /// <summary>Emite la que ocupa el lugar de una factura, con todas sus líneas como deben quedar.</summary>
    public async Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, Guid facturaOriginalId, EmitirRectificativaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var leidas = await LeerAsync(empresaId, [facturaOriginalId], reservar: true, ct).ConfigureAwait(false);
        return leidas.EsFallo ? Resultado.Fallo<FacturaDto>(leidas.Error)
            : await EmitirAsync(empresaId, await PrepararEnteraAsync(empresaId, leidas.Valor[0], comando, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
    }

    /// <summary>Emite la que corrige una o varias facturas: las líneas que no se dicen se quedan como estaban.</summary>
    public async Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, RectificarFacturasComando comando, CancellationToken ct = default) =>
        await EmitirAsync(empresaId, await PrepararAsync(empresaId, comando, reservar: true, ct).ConfigureAwait(false), ct).ConfigureAwait(false);

    /// <summary>Emite la que abona una devolución. La mercancía ya entró con ella: aquí no se mueve nada.</summary>
    internal async Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, RectificarFacturasComando comando, AbonoAnotado devolucion, CancellationToken ct) =>
        await EmitirAsync(empresaId, await PrepararAsync(empresaId, comando, reservar: true, ct).ConfigureAwait(false), ct, devolucion).ConfigureAwait(false);

    /// <summary>Cómo están hoy unas facturas, para decir cómo han de quedar.</summary>
    public async Task<Resultado<RectificacionPropuesta>> ProponerAsync(Guid empresaId, IReadOnlyList<Guid> facturaIds, CancellationToken ct = default)
    {
        var leidas = await LeerAsync(empresaId, facturaIds, reservar: false, ct).ConfigureAwait(false);
        if (leidas.EsFallo)
        {
            return Resultado.Fallo<RectificacionPropuesta>(leidas.Error);
        }

        var facturas = leidas.Valor;
        if ((ReglasRectificacion.SePuedenCorregirJuntas(facturas.ConvertAll(f => f.Factura)) ?? await EnFacturasDistintasAsync(empresaId, facturas, ct).ConfigureAwait(false)) is { } noSePuede)
        {
            return Resultado.Fallo<RectificacionPropuesta>(noSePuede);
        }

        var ultima = facturas[^1].Factura;
        var serie = await _numeracion.SerieAsync(empresaId, TipoDocumento.Rectificativa, _reloj.Hoy, null, ultima.ClienteId, ultima.CentroCosteId, ct).ConfigureAwait(false);
        if (serie.EsFallo)
        {
            return Resultado.Fallo<RectificacionPropuesta>(serie.Error);
        }

        return Resultado.Ok(new RectificacionPropuesta(ultima.ClienteId, ultima.ClienteNombre, ultima.ClienteNif, ultima.Divisa, ultima.Moneda.PorEuro, ultima.PorcentajeIrpf, ReglasRectificacion.EsDeTicket(ultima),
            serie.Valor.Prefijo, NoSePuedeRehacer(facturas)?.Mensaje, facturas.ConvertAll(FacturaPorRectificar.De)));
    }

    /// <summary>Lo que saldría, sin emitirla.</summary>
    public async Task<Resultado<RectificativaPrevista>> PreverAsync(Guid empresaId, RectificarFacturasComando comando, CancellationToken ct = default)
    {
        var preparada = await PrepararAsync(empresaId, comando, reservar: false, ct).ConfigureAwait(false);
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<RectificativaPrevista>(preparada.Error);
        }

        var p = preparada.Valor;
        var provisional = Provisional(p);
        if (provisional.EsFallo)
        {
            return Resultado.Fallo<RectificativaPrevista>(provisional.Error);
        }

        var r = provisional.Valor;
        var vista = FacturaDto.Desde(r).EnSuMoneda();
        var antes = p.Corrige.Aggregate(ImportesFactura.Cero, (suma, f) => suma.Mas(f.ImportesDocumento));
        var suyos = r.ImportesDivisa ?? r.Importes;
        var avisos = Avisos(p, r).ToList();
        if (await _registrador.RevisarAsync(empresaId, r, ct).ConfigureAwait(false) is { } rechazo)
        {
            avisos.Add(rechazo.Mensaje);
        }

        return Resultado.Ok(new RectificativaPrevista(p.Serie.Prefijo, r.CodigoTipo, r.FechaEmision, r.FechaOperacion, r.FechaDevengo,
            vista.Lineas.Select(l => new LineaRectificativaPrevista(l.Descripcion, l.Cantidad, l.PrecioUnitario, l.UnidadPrecio, l.PrecioEnUnidadPrecio, l.PorcentajeDescuento, l.PorcentajeIva, l.Base, l.RectificaNumero)).ToList(),
            suyos, antes, p.Sustituye ? suyos : antes.Mas(suyos), vista.Impuestos, await QuitaMercanciaAsync(p, r, ct).ConfigureAwait(false), r.Divisa, avisos) { Suplidos = vista.Suplidos });
    }

    /// <summary>Una rectificativa con todo resuelto y comprobado, a falta de su número.</summary>
    /// <param name="Corrige">De la más antigua a la más reciente.</param>
    private sealed record Preparada(IReadOnlyList<FacturaVigente> Corrige, bool Sustituye, ClienteDto? Ficha, DateOnly Fecha, NumeracionSerie Serie, string? MencionFiscal, string? MencionPlastico, bool VuelveMercancia,
        Func<NumeroFactura, Resultado<Factura>> Emitir)
    {
        public Factura Ultima => Corrige[^1].Factura;

        /// <summary>El comercial de todas. Null si no tienen o si son de varios.</summary>
        public Guid? ComercialId => Corrige.Select(f => f.Factura.ComercialId).Distinct().ToList() is [{ } uno] ? uno : null;

        public bool DeVariosComerciales => Corrige.Select(f => f.Factura.ComercialId).Distinct().Skip(1).Any();
    }

    /// <summary>Las facturas con lo que ya les han corregido, de la más antigua a la más reciente.</summary>
    /// <param name="reservar">Nadie más las corrige ni las anula hasta que se guarde esta.</param>
    private async Task<Resultado<List<FacturaVigente>>> LeerAsync(Guid empresaId, IReadOnlyList<Guid>? facturaIds, bool reservar, CancellationToken ct)
    {
        var ids = (facturaIds ?? []).Distinct().Order().ToList();
        if (ids.Count == 0)
        {
            return Resultado.Fallo<List<FacturaVigente>>(Error.Validacion("rectificativa.sin_facturas", "Indica la factura a rectificar."));
        }

        var facturas = new List<Factura>();
        foreach (var id in ids)
        {
            if (reservar)
            {
                await _unidadDeTrabajo.BloquearAsync(Turnos.De("rectificar", id), ct).ConfigureAwait(false);
            }

            if (await _facturas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } factura || factura.EmpresaId != empresaId)
            {
                return Resultado.Fallo<List<FacturaVigente>>(Error.NoEncontrado("factura.no_encontrada", "La factura original no existe."));
            }

            facturas.Add(factura);
        }

        var correcciones = await _facturas.ListarDiferenciasAsync(empresaId, ids, ct).ConfigureAwait(false);
        var vigentes = facturas.OrderBy(f => f.FechaEmision).ThenBy(f => f.CreadoEn).Select(f => new FacturaVigente(f, correcciones)).ToList();
        return vigentes.Find(f => f.BaseRecuperada != 0m) is { } recuperada
            ? Resultado.Fallo<List<FacturaVigente>>(Error.Conflicto("rectificativa.iva_recuperado",
                $"El IVA de la {recuperada.Factura.NumeroCompleto} se recuperó por impago con la {recuperada.DeImpago[^1].NumeroCompleto}: antes de rectificarla, vuelve a repercutirlo desde «IVA de impagados»."))
            : Resultado.Ok(vigentes);
    }

    /// <summary>
    /// Lo que se corrige de unos tickets que ya se han cambiado por una factura va también en otra para el mismo cliente. Null si todos están en la misma situación.
    /// </summary>
    private async Task<Error?> EnFacturasDistintasAsync(Guid empresaId, IReadOnlyList<FacturaVigente> facturas, CancellationToken ct)
    {
        var suyas = facturas.Select(f => f.Factura.CanjeadaEnId).Distinct().ToList();
        if (suyas.Count < 2)
        {
            return null;
        }

        var ids = suyas.OfType<Guid>().ToList();
        return ids.Count < suyas.Count || (await _facturas.ListarPorIdsAsync(empresaId, ids, ct).ConfigureAwait(false)).Select(f => f.ClienteId).Distinct().Skip(1).Any()
            ? Error.Validacion("rectificativa.canje_mezclado", "Unos tickets están en una factura y otros no, o están en facturas de clientes distintos: corrígelos por separado.") : null;
    }

    private static Error? NoSePuedeRehacer(IReadOnlyList<FacturaVigente> facturas) => facturas switch
    {
        [{ Factura: { CanjeadaEnNumero: { } factura } ticket }] => Error.Conflicto("rectificativa.ticket_canjeado",
            $"{(ticket.TipoFactura == TipoFactura.Simplificada ? "El ticket" : "La")} {ticket.NumeroCompleto} ya está en la factura {factura}: solo admite rectificación por diferencias."),
        [{ Correcciones.Count: 0 }] => null,
        [var una] => Error.Conflicto("rectificativa.ya_corregida",
            $"La {una.Factura.NumeroCompleto} ya está corregida por diferencias por la {una.Correcciones[^1].NumeroCompleto}: las siguientes correcciones deben ser también por diferencias."),
        _ => Error.Validacion("rectificativa.varias_enteras", "La rectificativa de varias facturas solo puede ser por diferencias."),
    };

    private Task<Error?> PeriodoCerradoAsync(Guid empresaId, DateOnly fecha, CancellationToken ct) =>
        _control.NoAdmiteAsync(empresaId, TipoDocumento.Rectificativa, fecha, "rectificativa", ct);

    private async Task<Resultado<Preparada>> PrepararAsync(Guid empresaId, RectificarFacturasComando comando, bool reservar, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var leidas = await LeerAsync(empresaId, comando.FacturaIds, reservar, ct).ConfigureAwait(false);
        if (leidas.EsFallo)
        {
            return Resultado.Fallo<Preparada>(leidas.Error);
        }

        var facturas = leidas.Valor;
        if (facturas.Select(f => ReglasRectificacion.SePuedeCorregir(f.Factura)).FirstOrDefault(e => e is not null) is { } noVale)
        {
            return Resultado.Fallo<Preparada>(noVale);
        }

        var cambios = (comando.Lineas ?? []).Where(l => l.LineaId is not null || l.Cantidad != 0m).ToList();
        if (cambios.Exists(l => l.Cantidad < 0m))
        {
            return Resultado.Fallo<Preparada>(Error.Validacion("rectificativa.cantidad", "La cantidad corregida no puede ser negativa."));
        }

        var suyas = facturas.SelectMany(f => f.Lineas).Select(l => l.Id).ToHashSet();
        if (cambios.Exists(l => l.LineaId is { } id && !suyas.Contains(id)) || cambios.Exists(l => l.FacturaId is { } id && !facturas.Exists(f => f.Factura.Id == id))
            || cambios.Where(l => l.LineaId is not null).GroupBy(l => l.LineaId).Any(g => g.Skip(1).Any()))
        {
            return Resultado.Fallo<Preparada>(Error.Validacion("rectificativa.linea_no_existe", "Una de las líneas no corresponde a las facturas rectificadas o está duplicada."));
        }

        if (comando.Metodo == MetodoRectificacion.Diferencias)
        {
            return await PrepararDiferenciasAsync(empresaId, facturas, cambios, comando, ct).ConfigureAwait(false);
        }

        if (NoSePuedeRehacer(facturas) is { } noSePuede)
        {
            return Resultado.Fallo<Preparada>(noSePuede);
        }

        var porLinea = cambios.Where(l => l.LineaId is not null).ToDictionary(l => l.LineaId!.Value);
        var enteras = facturas[0].Lineas.Select(l => ComoQueda(l.Linea, porLinea.GetValueOrDefault(l.Id))).Concat(cambios.Where(l => l.LineaId is null).Select(l => Nueva(l, facturas[0].Factura)))
            .Where(l => l.Cantidad != 0m).ToList();
        return await PrepararEnteraAsync(empresaId, facturas[0],
            new EmitirRectificativaComando(comando.Motivo, enteras, comando.FechaEmision, comando.PorcentajeIrpf, comando.Serie, comando.Causa, comando.Tipo, comando.VuelveMercancia) { Suplidos = comando.Suplidos }, ct).ConfigureAwait(false);
    }

    /// <summary>Lo que se dice de los suplidos, comprobado: cada uno ha de ser de las facturas que se corrigen y solo una vez.</summary>
    private static Resultado<Dictionary<Guid, decimal>> SuplidosPedidos(IReadOnlyList<FacturaVigente> facturas, IReadOnlyList<SuplidoRectificarComando>? pedidos)
    {
        var cambian = (pedidos ?? []).Where(s => s.SuplidoId is not null).ToList();
        var suyos = facturas.SelectMany(f => f.Suplidos).Select(s => s.Suplido.Id).ToHashSet();
        return cambian.Exists(s => !suyos.Contains(s.SuplidoId!.Value)) || cambian.DistinctBy(s => s.SuplidoId).Count() < cambian.Count
                ? Resultado.Fallo<Dictionary<Guid, decimal>>(Error.Validacion("rectificativa.suplido_no_encontrado", "Uno de los suplidos no corresponde a las facturas rectificadas o está duplicado."))
            : (pedidos ?? []).Any(s => s.Importe < 0m) ? Resultado.Fallo<Dictionary<Guid, decimal>>(Error.Validacion("cargo.valor_invalido", "El importe corregido de un suplido no puede ser negativo."))
            : Resultado.Ok(cambian.ToDictionary(s => s.SuplidoId!.Value, s => Redondeo.Dos(s.Importe)));
    }

    /// <summary>La línea de la original con lo que se le cambia.</summary>
    private static LineaComando ComoQueda(LineaFactura l, LineaRectificarComando? cambio)
    {
        var (precio, enUnidad) = Precio(l, cambio);
        return new LineaComando(cambio?.Cantidad ?? l.Cantidad, string.IsNullOrWhiteSpace(cambio?.Descripcion) ? l.Descripcion : cambio.Descripcion, precio, cambio?.CodigoIva ?? l.CodigoIva, cambio?.PorcentajeDescuento ?? l.PorcentajeDescuento, l.ProductoId,
            UnidadPrecio: enUnidad is null ? null : l.UnidadPrecio, PrecioEnUnidadPrecio: enUnidad, FactorPrecio: enUnidad is null ? 1m : l.FactorPrecio) { LineaFacturaId = l.Id };
    }

    private static LineaComando Nueva(LineaRectificarComando l, Factura factura) =>
        new(l.Cantidad, l.Descripcion, l.PrecioUnitario, l.CodigoIva ?? (l.ProductoId is null ? factura.Lineas[0].CodigoIva : null), l.PorcentajeDescuento, l.ProductoId, Servicio: l.Servicio && l.ProductoId is null);

    /// <summary>El precio que ha de quedar, y en la unidad en la que se pactó si es que se pactó en otra.</summary>
    private static (decimal Precio, decimal? EnUnidad) Precio(LineaFactura l, LineaRectificarComando? cambio) =>
        cambio?.PrecioEnUnidadPrecio is { } pactado && l.UnidadPrecio is not null ? (Redondeo.PrecioLinea(pactado * l.FactorPrecio), pactado)
        : cambio?.PrecioUnitario is { } precio && Redondeo.PrecioLinea(precio) != l.PrecioDocumento ? (Redondeo.PrecioLinea(precio), null)
        : (l.PrecioDocumento, l.PrecioEnUnidadPrecio);

    private async Task<Resultado<Preparada>> PrepararEnteraAsync(Guid empresaId, FacturaVigente vigente, EmitirRectificativaComando comando, CancellationToken ct)
    {
        var original = vigente.Factura;
        var ficha = original.ClienteId is { } clienteId ? await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false) : null;
        var pedidas = await ConSuIvaAsync(empresaId, PlasticoEnVentas.SinImpuesto(comando.Lineas ?? []), ficha, ct).ConfigureAwait(false);
        if (pedidas.EsFallo)
        {
            return Resultado.Fallo<Preparada>(pedidas.Error);
        }

        comando = comando with { Lineas = pedidas.Valor };
        if (comando.Lineas.Count == 0)
        {
            return Resultado.Fallo<Preparada>(Error.Validacion("factura.sin_lineas", "La rectificativa debe tener al menos una línea."));
        }

        var fecha = comando.FechaEmision ?? _reloj.Hoy;
        if ((ReglasRectificacion.SePuedeCorregir(original) ?? NoSePuedeRehacer([vigente]) ?? await PeriodoCerradoAsync(empresaId, fecha, ct).ConfigureAwait(false)) is { } noSePuede)
        {
            return Resultado.Fallo<Preparada>(noSePuede);
        }

        var pedidos = SuplidosPedidos([vigente], comando.Suplidos);
        if (pedidos.EsFallo)
        {
            return Resultado.Fallo<Preparada>(pedidos.Error);
        }

        // Los suplidos siguen como estaban, salvo los que se digan.
        var suplidos = vigente.Suplidos.Select(s => s.Suplido.Copia(pedidos.Valor.TryGetValue(s.Suplido.Id, out var queda) ? queda : s.Importe))
            .Concat((comando.Suplidos ?? []).Where(s => s.SuplidoId is null).Select(s => new NuevoSuplido(s.Concepto ?? string.Empty, s.Importe,
                new DetalleCargo { Justificante = string.IsNullOrWhiteSpace(s.Justificante) ? null : s.Justificante.Trim() })))
            .Where(s => s.Importe != 0m).ToList();

        // La rectificativa corrige la original en sus mismos términos fiscales: lleva recargo de
        // equivalencia si lo llevaba la original o si el cliente está en el régimen según su ficha.
        var recargoEquivalencia = original.RecargoEquivalencia || ficha?.RecargoEquivalencia == true;

        // El impuesto de los envases de plástico, con lo que ahora se factura y como iba en la original: en su línea o dentro del precio.
        var plasticoOriginal = original.Lineas.Where(l => l.ProductoId is not null && l.Plastico.Count > 0).GroupBy(l => l.ProductoId!.Value).ToDictionary(g => g.Key, g => g.First().Plastico);
        var aparte = ImpuestoAparte(original);

        // Una línea sin precio lleva el que le tocaba al cliente el día de la original; corregir el precio es justo a lo que viene.
        // Las de la original van como entonces: con lo que llevaba un kit, que es lo que se devuelve, lo que costó y quien lo recibió.
        var venta = _lineasDeVenta.Venta(original.ClienteId, original.FechaEmision, aMano: false, original.Moneda);
        var porId = original.Lineas.ToDictionary(l => l.Id);
        var porArticulo = original.Lineas.Where(l => l.ProductoId is not null).ToLookup(l => l.ProductoId!.Value);
        if (comando.Lineas.Any(l => l.LineaFacturaId is { } id && !porId.ContainsKey(id)))
        {
            return Resultado.Fallo<Preparada>(Error.Validacion("rectificativa.linea_no_existe", "Una de las líneas no corresponde a la factura rectificada."));
        }

        var lineas = comando.Lineas.Select(l =>
        {
            var exacta = l.LineaFacturaId is { } id && porId[id].ProductoId == l.ProductoId ? porId[id] : l.ProductoId is { } p && porArticulo[p].ToList() is [var unica] ? unica : null;
            return (exacta ?? (l.ProductoId is { } articulo ? porArticulo[articulo].FirstOrDefault() : null)) is not { } suya ? l
                : ComoEntonces(l, suya, exacta is null ? null : new LineaRectificada(original.Id, suya.Id), original, aparte);
        }).ToList();
        var resolucion = await _lineasDeVenta.ResolverAsync(empresaId, lineas, venta, recargoEquivalencia: recargoEquivalencia, preciosConIvaIncluido: vigente.ConIvaIncluido, ct: ct).ConfigureAwait(false);
        if (resolucion.EsFallo)
        {
            return Resultado.Fallo<Preparada>(resolucion.Error);
        }

        // Un descuento o un abono de la factura van en negativo; el precio de un artículo, no.
        var resueltas = ConSusCargos(resolucion.Valor.ConvertAll(l => l with { PermiteImporteNegativo = l.ProductoId is null, Rectifica = l.Rectifica ?? new LineaRectificada(original.Id, null) }), original.Lineas);
        var conPlastico = await _plastico.EnFacturaAsync(empresaId, resueltas, ficha, original.FechaEmision, aparte, plasticoOriginal, ct).ConfigureAwait(false);
        var cliente = Cliente(original, comando.Causa == CausaRectificacion.ErrorDatosCliente ? ficha : null, ficha);
        var porcentajeIrpf = comando.PorcentajeIrpf ?? original.PorcentajeIrpf;
        var datos = new DatosRectificacion(comando.Motivo, comando.Causa ?? CausaRectificacion.Otra, comando.Tipo);
        var serie = await _numeracion.SerieAsync(empresaId, TipoDocumento.Rectificativa, fecha, comando.Serie, original.ClienteId, original.CentroCosteId, ct).ConfigureAwait(false);
        if (serie.EsFallo)
        {
            return Resultado.Fallo<Preparada>(serie.Error);
        }

        return Resultado.Ok(new Preparada([vigente], true, ficha, fecha, serie.Valor,
            await ResolucionLineasFactura.MencionFiscalAsync(empresaId, conPlastico.Lineas, _resolverIva, ct).ConfigureAwait(false), conPlastico.Mencion, comando.VuelveMercancia,
            numero => Factura.EmitirRectificativa(empresaId, numero, fecha, cliente, conPlastico.Lineas, porcentajeIrpf, original, datos, _reloj, suplidos)));
    }

    /// <summary>Lo que corrige el cargo o el abono de una línea va con lo que la corrige a ella, si está.</summary>
    private static List<NuevaLinea> ConSusCargos(List<NuevaLinea> lineas, IEnumerable<LineaFactura> corregidas)
    {
        var antes = corregidas.ToDictionary(l => l.Id);
        lineas = lineas.ConvertAll(l => l with { Id = l.Id ?? Guid.NewGuid() });
        var ahora = lineas.Where(l => l.Rectifica?.LineaId is not null).GroupBy(l => l.Rectifica!.LineaId!.Value).ToDictionary(g => g.Key, g => g.Last().Id);
        return lineas.ConvertAll(l => l.Rectifica?.LineaId is { } id && antes.TryGetValue(id, out var suya)
            ? l with { Calculo = suya.CalculoCargo, CargoDeLineaId = suya.CargoDeLineaId is { } de ? ahora.GetValueOrDefault(de) : null } : l);
    }

    /// <summary>Si el impuesto de los envases iba en su línea, dentro del precio o, si no lo repercutía, como diga el ajuste.</summary>
    private static bool? ImpuestoAparte(Factura original) => original.ImpuestoPlasticoAparte ? true
        : original.PreciosConIvaIncluido || original.Lineas.Any(l => PlasticoDocumento.KgRepercutidos(l.Plastico) > 0m) ? false
        : null;

    private static LineaComando ComoEntonces(LineaComando l, LineaFactura suya, LineaRectificada? rectifica, Factura original, bool? impuestoAparte)
    {
        var mismoPrecio = l.PrecioUnitario is { } precio && Redondeo.PrecioLinea(precio) == suya.PrecioDocumento;
        l = l with { Instantanea = mismoPrecio ? suya.Instantanea() : suya.Instantanea().ConPrecioCorregido() };
        if (rectifica is null)
        {
            return l;
        }

        // Su coste, sin lo que se le vuelve a sumar al hacer la línea: los cargos que lleva dentro y el impuesto de los envases.
        var copia = suya.Copia(1m, original.Moneda, false, rectifica);
        return l with
        {
            Rectifica = rectifica,
            Origen = copia.Origen,
            Cargo = copia.Cargo,
            CosteUnitario = copia.CosteUnitario - (impuestoAparte == false ? PlasticoDocumento.KgRepercutidos(suya.Plastico) * ImpuestoPlastico.EurosPorKg : 0m),
            Servicio = l.Servicio || (suya.ProductoId is null && (suya.EsServicio || (original.RecargoEquivalencia && suya.PorcentajeRecargo == 0m))),
        };
    }

    private async Task<Resultado<Preparada>> PrepararDiferenciasAsync(Guid empresaId, List<FacturaVigente> facturas, List<LineaRectificarComando> cambios, RectificarFacturasComando comando, CancellationToken ct)
    {
        var fecha = comando.FechaEmision ?? _reloj.Hoy;
        var corrige = facturas.ConvertAll(f => f.Factura);
        if ((ReglasRectificacion.SePuedenCorregirJuntas(corrige) ?? await EnFacturasDistintasAsync(empresaId, facturas, ct).ConfigureAwait(false) ?? await PeriodoCerradoAsync(empresaId, fecha, ct).ConfigureAwait(false)) is { } noSePuede)
        {
            return Resultado.Fallo<Preparada>(noSePuede);
        }

        if (facturas.Count > 1 && cambios.Exists(l => l is { LineaId: null, ProductoId: not null, FacturaId: null }))
        {
            return Resultado.Fallo<Preparada>(Error.Validacion("rectificativa.articulo_sin_factura", "Indica la factura de cada artículo añadido."));
        }

        if ((comando.Suplidos ?? []).Any(s => s.SuplidoId is null && s.Importe != 0m))
        {
            return Resultado.Fallo<Preparada>(Error.Validacion("rectificativa.suplido_nuevo", "Un suplido nuevo no corrige la factura: inclúyelo en otra o usa la rectificativa por sustitución."));
        }

        var pedidos = SuplidosPedidos(facturas, comando.Suplidos);
        if (pedidos.EsFallo)
        {
            return Resultado.Fallo<Preparada>(pedidos.Error);
        }

        var suplidos = facturas.SelectMany(f => f.Suplidos.Where(s => pedidos.Valor.ContainsKey(s.Suplido.Id))
            .Select(s => s.Suplido.Copia(pedidos.Valor[s.Suplido.Id] - s.Importe, new LineaRectificada(f.Factura.Id, s.Suplido.Id)))).ToList();
        var ultima = corrige[^1];
        var ficha = ultima.ClienteId is { } clienteId ? await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false) : null;
        var lineas = new List<NuevaLinea>();
        foreach (var vigente in facturas)
        {
            var suyas = await DiferenciasDeAsync(empresaId, vigente, cambios, facturas.Count == 1, ficha, ct).ConfigureAwait(false);
            if (suyas.EsFallo)
            {
                return Resultado.Fallo<Preparada>(suyas.Error);
            }

            lineas.AddRange(suyas.Valor);
        }

        if (facturas.Count > 1 && cambios.Where(l => l is { LineaId: null, FacturaId: null }).ToList() is { Count: > 0 } deTodas)
        {
            var resueltas = await NuevasAsync(empresaId, facturas, ultima, deTodas, null, ficha, ct).ConfigureAwait(false);
            if (resueltas.EsFallo)
            {
                return Resultado.Fallo<Preparada>(resueltas.Error);
            }

            lineas.AddRange(resueltas.Valor);
        }

        lineas = ConSusCargos(lineas, facturas.SelectMany(f => f.Lineas).Select(l => l.Linea));
        var cliente = Cliente(ultima, null, ficha);
        var datos = new DatosRectificacion(comando.Motivo, comando.Causa ?? CausaRectificacion.Otra, comando.Tipo);
        var serie = await _numeracion.SerieAsync(empresaId, TipoDocumento.Rectificativa, fecha, comando.Serie, ultima.ClienteId, ultima.CentroCosteId, ct).ConfigureAwait(false);
        if (serie.EsFallo)
        {
            return Resultado.Fallo<Preparada>(serie.Error);
        }

        return Resultado.Ok(new Preparada(facturas, false, ficha, fecha, serie.Valor,
            await ResolucionLineasFactura.MencionFiscalAsync(empresaId, lineas, _resolverIva, ct).ConfigureAwait(false), null, comando.VuelveMercancia,
            numero => Factura.EmitirPorDiferencias(empresaId, numero, fecha, cliente, lineas, facturas, datos, _reloj, suplidos)));
    }

    /// <summary>Lo que cambia en una factura: sus líneas corregidas, las que se le añaden y el impuesto de los envases que lleva todo ello.</summary>
    private async Task<Resultado<List<NuevaLinea>>> DiferenciasDeAsync(Guid empresaId, FacturaVigente vigente, List<LineaRectificarComando> cambios, bool unica, ClienteDto? ficha, CancellationToken ct)
    {
        var factura = vigente.Factura;
        var porLinea = cambios.Where(l => l.LineaId is not null).ToDictionary(l => l.LineaId!.Value);
        var lineas = new List<NuevaLinea>();
        foreach (var linea in vigente.Lineas.Where(l => porLinea.ContainsKey(l.Id)))
        {
            var cambio = porLinea[linea.Id];
            var corregida = await CorregidaAsync(empresaId, factura, vigente.ConIvaIncluido, linea.Linea, cambio, ct).ConfigureAwait(false);
            if (corregida.EsFallo)
            {
                return Resultado.Fallo<List<NuevaLinea>>(corregida.Error);
            }

            lineas.AddRange(vigente.Diferencia(linea, cambio.Cantidad, corregida.Valor));
        }

        var aparte = ImpuestoAparte(factura);
        if (cambios.Where(l => l.LineaId is null && (l.FacturaId == factura.Id || (unica && l.FacturaId is null))).ToList() is { Count: > 0 } nuevas)
        {
            var resueltas = await NuevasAsync(empresaId, [vigente], factura, nuevas, factura.Id, ficha, ct).ConfigureAwait(false);
            if (resueltas.EsFallo)
            {
                return Resultado.Fallo<List<NuevaLinea>>(resueltas.Error);
            }

            lineas.AddRange((await _plastico.EnFacturaAsync(empresaId, resueltas.Valor, ficha, factura.FechaEmision, aparte, null, ct).ConfigureAwait(false)).Lineas.Where(l => !l.ImpuestoPlastico));
        }

        return Resultado.Ok(aparte == false ? lineas
            : PlasticoDocumento.ConLineaDeImpuesto(lineas).ConvertAll(l => l.ImpuestoPlastico ? l with { Rectifica = new LineaRectificada(factura.Id, null) } : l));
    }

    /// <summary>La línea con el precio, el descuento o el IVA buenos. Null si no cambian.</summary>
    private async Task<Resultado<NuevaLinea?>> CorregidaAsync(Guid empresaId, Factura factura, bool conIvaIncluido, LineaFactura linea, LineaRectificarComando cambio, CancellationToken ct)
    {
        var (precio, enUnidad) = Precio(linea, cambio);
        var descuento = cambio.PorcentajeDescuento ?? linea.PorcentajeDescuento;
        var otroIva = !string.IsNullOrWhiteSpace(cambio.CodigoIva) && !string.Equals(cambio.CodigoIva.Trim(), linea.CodigoIva, StringComparison.OrdinalIgnoreCase);
        if (precio == linea.PrecioDocumento && descuento == linea.PorcentajeDescuento && !otroIva)
        {
            return Resultado.Ok<NuevaLinea?>(null);
        }

        var copia = linea.Copia(1m, factura.Moneda, conIvaIncluido, new LineaRectificada(factura.Id, linea.Id));
        var corregida = copia with
        {
            PrecioUnitario = precio,
            PrecioEnUnidadPrecio = enUnidad,
            UnidadPrecio = enUnidad is null ? null : copia.UnidadPrecio,
            FactorPrecio = enUnidad is null ? 1m : copia.FactorPrecio,
            PorcentajeDescuento = descuento,
            Instantanea = precio == linea.PrecioDocumento ? copia.Instantanea : copia.Instantanea?.ConPrecioCorregido(),
        };
        if (!otroIva)
        {
            return Resultado.Ok<NuevaLinea?>(corregida);
        }

        var resuelta = await _lineasDeVenta.ResolverAsync(empresaId, [new LineaComando(1m, linea.Descripcion, precio, cambio.CodigoIva!.Trim(), descuento, linea.ProductoId)],
            _lineasDeVenta.Venta(factura.ClienteId, factura.FechaEmision, aMano: false, factura.Moneda), recargoEquivalencia: factura.RecargoEquivalencia, ct: ct).ConfigureAwait(false);
        return resuelta.EsFallo ? Resultado.Fallo<NuevaLinea?>(resuelta.Error)
            : Resultado.Ok<NuevaLinea?>(corregida with { CodigoIva = resuelta.Valor[0].CodigoIva, PorcentajeIva = resuelta.Valor[0].PorcentajeIva, PorcentajeRecargo = resuelta.Valor[0].PorcentajeRecargo });
    }

    /// <summary>Las líneas que no estaban en las facturas: un artículo que se olvidó, o un descuento por lo que suman.</summary>
    /// <param name="facturaId">Null si son de todas.</param>
    private async Task<Resultado<List<NuevaLinea>>> NuevasAsync(Guid empresaId, IReadOnlyList<FacturaVigente> facturas, Factura como, List<LineaRectificarComando> nuevas, Guid? facturaId, ClienteDto? ficha, CancellationToken ct)
    {
        var pedidas = await ConSuIvaAsync(empresaId, nuevas.ConvertAll(l => Nueva(l, como)), ficha, ct).ConfigureAwait(false);
        if (pedidas.EsFallo)
        {
            return Resultado.Fallo<List<NuevaLinea>>(pedidas.Error);
        }

        var resueltas = await _lineasDeVenta.ResolverAsync(empresaId, pedidas.Valor, _lineasDeVenta.Venta(como.ClienteId, como.FechaEmision, aMano: false, como.Moneda), recargoEquivalencia: como.RecargoEquivalencia,
            preciosConIvaIncluido: como.PreciosConIvaIncluido, ct: ct).ConfigureAwait(false);
        if (resueltas.EsFallo)
        {
            return resueltas;
        }

        // Un descuento baja la base con el IVA con el que se facturó: con otro, se devolvería un impuesto que no se cobró.
        var facturados = facturas.SelectMany(f => f.Lineas).Where(l => l.Cantidad != 0m).Select(l => l.Linea.CodigoIva).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return resueltas.Valor.Find(l => l.PrecioUnitario < 0m && !facturados.Contains(l.CodigoIva)) is { } ajena
            ? Resultado.Fallo<List<NuevaLinea>>(Error.Validacion("rectificativa.iva_no_facturado", $"«{ajena.Descripcion}» tiene un IVA del {ajena.PorcentajeIva.EnEspanol()} %, que no figura en lo facturado."))
            : Resultado.Ok(resueltas.Valor.ConvertAll(l => l with { PermiteImporteNegativo = l.ProductoId is null, Rectifica = new LineaRectificada(facturaId, null) }));
    }

    /// <summary>Los artículos que no dicen su IVA van con el del régimen del cliente, como al facturarlos.</summary>
    private async Task<Resultado<IReadOnlyList<LineaComando>>> ConSuIvaAsync(Guid empresaId, IReadOnlyList<LineaComando> lineas, ClienteDto? ficha, CancellationToken ct)
    {
        var sinDecirlo = lineas.Where(l => l.ProductoId is not null && l.CodigoIva is null).Select(l => l.ProductoId!.Value).Distinct().ToList();
        var regimen = ficha is null || sinDecirlo.Count == 0 ? Resultado.Ok<IvaResuelto?>(null) : await RegimenIvaVenta.ResolverAsync(empresaId, ficha, _ivaPorClase, ct).ConfigureAwait(false);
        if (regimen.EsFallo || regimen.Valor is null)
        {
            return regimen.EsFallo ? Resultado.Fallo<IReadOnlyList<LineaComando>>(regimen.Error) : Resultado.Ok(lineas);
        }

        var suyos = new Dictionary<Guid, string>();
        foreach (var articulo in (await _productos.ObtenerVariosAsync(sinDecirlo, ct).ConfigureAwait(false)).Values)
        {
            suyos[articulo.Id] = await RegimenIvaVenta.CodigoLineaAsync(empresaId, articulo.CodigoIva, regimen.Valor, _resolverIva, ct).ConfigureAwait(false);
        }

        return Resultado.Ok<IReadOnlyList<LineaComando>>(lineas.Select(l => l.CodigoIva is null && l.ProductoId is { } p && suyos.TryGetValue(p, out var codigo) ? l with { CodigoIva = codigo } : l).ToList());
    }

    /// <summary>La rectificativa con el número 0, para comprobar que se puede emitir antes de gastar un número y dejar un hueco en la serie.</summary>
    private static Resultado<Factura> Provisional(Preparada p) => p.Emitir(new NumeroFactura(p.Serie.Prefijo, p.Serie.Ejercicio, 0));

    /// <summary>
    /// Una devolución por abonar con lo que se quita. Si se quita aquí diciendo que vuelve, la mercancía entraría dos veces y se abonaría dos veces. Null si no la hay.
    /// </summary>
    private async Task<Error?> DevolucionPorAbonarAsync(Guid empresaId, Preparada p, Factura r, CancellationToken ct)
    {
        var quita = p.Corrige.SelectMany(f => r.Lineas.Concat(p.Sustituye ? f.Factura.Lineas : [])).Select(l => l.ProductoId).OfType<Guid>().Distinct().ToList();
        var facturas = await _enDevoluciones.CadenaDeFacturasAsync(empresaId, p.Corrige.Select(f => f.Factura.Id).ToList(), ct).ConfigureAwait(false);
        var albaranes = await _enDevoluciones.AlbaranesDeFacturasAsync(empresaId, facturas, ct).ConfigureAwait(false);
        return quita.Count > 0 && await _devoluciones.PorAbonarAsync(empresaId, facturas, albaranes, quita, ct).ConfigureAwait(false) is { } numero
            ? Error.Conflicto("rectificativa.devolucion_pendiente", $"La devolución {numero} está pendiente de abonar y su mercancía ya ha entrado en almacén: abónala desde ella o indica que la cantidad eliminada aquí no vuelve al almacén.")
            : null;
    }

    private async Task<Resultado<FacturaDto>> EmitirAsync(Guid empresaId, Resultado<Preparada> preparada, CancellationToken ct, AbonoAnotado? devolucion = null)
    {
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(preparada.Error);
        }

        var p = preparada.Valor;
        var provisional = Provisional(p);
        if (provisional.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(provisional.Error);
        }

        var quitaMercancia = devolucion is null && await QuitaMercanciaAsync(p, provisional.Valor, ct).ConfigureAwait(false);
        if (quitaMercancia && p.VuelveMercancia && await DevolucionPorAbonarAsync(empresaId, p, provisional.Valor, ct).ConfigureAwait(false) is { } porAbonar)
        {
            return Resultado.Fallo<FacturaDto>(porAbonar);
        }

        var rectificativa = p.Emitir(await _numeracion.SiguienteAsync(empresaId, p.Serie, p.Fecha, ct).ConfigureAwait(false));
        if (rectificativa.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(rectificativa.Error);
        }

        var (r, ultima) = (rectificativa.Valor, p.Ultima);
        if (p.Sustituye && ultima.MarcarRectificada() is { EsFallo: true } noVale)
        {
            return Resultado.Fallo<FacturaDto>(noVale.Error);
        }

        r.EstablecerMencionFiscal(p.MencionFiscal);
        r.EstablecerMencionPlastico(p.MencionPlastico);
        r.EstablecerFormaPago(ultima.FormaPagoId, ultima.FormaPagoNombre);
        // Si lo que hace es quitar, el cliente no tiene que ingresar nada.
        r.EstablecerCuentaCobro(ultima.CuentaCobro is { } cuenta && (p.Sustituye || r.TotalDocumento > 0m) ? cuenta with { } : null);
        if (quitaMercancia)
        {
            r.AnotarSiVuelveMercancia(p.VuelveMercancia);
        }

        await FijarCentrosAsync(empresaId, p, r, ct).ConfigureAwait(false);

        // La rectificativa es de la misma venta: lleva el comercial de la original y sus comisiones por artículo.
        r.EstablecerComercial(p.ComercialId, p.ComercialId is null ? null : ultima.ComercialNombre);
        var comercial = p.ComercialId is { } cmid && _comerciales is not null
            ? await _comerciales.ObtenerPorIdAsync(cmid, ct).ConfigureAwait(false)
            : null;
        await ComisionesFactura.FijarComoAsync(r, p.Corrige.SelectMany(f => f.Correcciones.Prepend(f.Factura)).ToList(), comercial, _productos, _familias, ct).ConfigureAwait(false);
        r.GenerarVencimientosComo(p.Corrige.Count == 1 ? ultima.Vencimientos : [], ultima.Total);
        if (_traduccion is not null)
        {
            await _traduccion.FijarAsync(r, p.Ficha is null ? ultima.Idioma : p.Ficha.Idioma, ct).ConfigureAwait(false);
        }

        if (devolucion?.Anotar(r) is { EsFallo: true } noAbona)
        {
            return Resultado.Fallo<FacturaDto>(noAbona.Error);
        }

        if (await _registrador.AltaAsync(empresaId, r, ct).ConfigureAwait(false) is { EsFallo: true } sinRegistro)
        {
            return Resultado.Fallo<FacturaDto>(sinRegistro.Error);
        }

        _facturas.Agregar(r);

        // Contabilidad, en la misma transacción (bandeja de salida): las corregidas ya están (o estarán) contabilizadas, así que va solo lo
        // que cambia. Si no cambia ningún importe (solo el texto), no hay asiento.
        var tipoCliente = r.ClienteId is null ? null : p.Ficha?.Tipo;
        if ((p.Sustituye ? DocumentoContableVenta.DeRectificativa(r, ultima, tipoCliente) : DocumentoContableVenta.DeDiferencias(r, tipoCliente)) is { } contable)
        {
            _encolarSalida.Contabilizacion(empresaId, contable);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _despacharSalida.EjecutarAsync(ct: ct).ConfigureAwait(false);

        // Existencias: se mueve solo la diferencia de cantidades por artículo (mejor esfuerzo, como al emitir).
        foreach (var vigente in devolucion is null ? p.Corrige : [])
        {
            await AjustarStockAsync(empresaId, r, p, vigente.Factura, ct).ConfigureAwait(false);
        }

        // Cartera: lo cobrado de la que se sustituye se aplica a la rectificativa. Lo que quita una por diferencias se descuenta de lo que falte por cobrar.
        if (p.Sustituye)
        {
            await _cobros.ReasignarCobrosFacturaAsync(empresaId, ultima.Id, r.Id, ct).ConfigureAwait(false);
        }
        else if (r.TotalDocumento < 0m)
        {
            var descontado = await _compensacion.DescontarAbonoAsync(empresaId, r.Id, r.Rectificadas.Select(f => new ParteDeAbono(f.Id, -((f.CambiaEnDivisa ?? f.Cambia)?.Total ?? 0m))).ToList(), ct).ConfigureAwait(false);
            var queda = -r.TotalDocumento - descontado;
            _avisos.Avisar((descontado, queda) switch
            {
                ( > 0m, 0m) => $"Se han descontado {r.Moneda.Formatear(descontado)} del importe pendiente de cobro.",
                ( > 0m, _) => $"Se han descontado {r.Moneda.Formatear(descontado)} del importe pendiente de cobro. Los otros {r.Moneda.Formatear(queda)} quedan a favor del cliente.",
                _ => $"Saldo de {r.Moneda.Formatear(queda)} a favor del cliente: devuélvelo o compénsalo con otra factura.",
            });
        }

        foreach (var aviso in Avisos(p, r))
        {
            _avisos.Avisar(aviso);
        }

        return Resultado.Ok(ultima.CanjeadaEnNumero is { } factura ? await EnFacturaAsync(empresaId, r, factura, ct).ConfigureAwait(false) : FacturaDto.Desde(r));
    }

    /// <summary>
    /// Lo que se corrige de un ticket que ya se cambió por una factura se cambia también por otra, que es la que le dice al cliente lo que cambia en la suya. Va aparte: la rectificativa
    /// ya vale, y si no se puede hacer ahora se hace después desde su ficha.
    /// </summary>
    private async Task<FacturaDto> EnFacturaAsync(Guid empresaId, Factura r, string anterior, CancellationToken ct)
    {
        var hecha = _aislado is null ? null
            : await _aislado.EjecutarAsync<CanjearTickets, FacturaDto>(empresaId, caso => caso.EjecutarAsync(empresaId, new CanjearTicketsComando([r.Id]), ct)).ConfigureAwait(false);
        if (hecha is not { EsCorrecto: true, Valor: { } factura })
        {
            _avisos.Avisar($"El cliente tiene la factura {anterior} y no se ha podido emitir su rectificativa{(hecha is null ? string.Empty : $": {hecha.Error.Mensaje}")} Créala desde la ficha de la {r.NumeroCompleto}.");
            return FacturaDto.Desde(r);
        }

        _avisos.Avisar($"La factura {anterior} ya estaba en poder del cliente: se ha emitido también la {factura.NumeroCompleto}, por {Redondeo.Formatear(factura.Total)} €, para su entrega.");
        return FacturaDto.Desde(r) with { CanjeadaEnId = factura.Id, CanjeadaEnNumero = factura.NumeroCompleto };
    }

    /// <summary>A quién va: al de la original y como estaba, salvo que lo que se corrija sean sus datos. Si se hizo sin su NIF, lleva el que tenga ahora.</summary>
    private static ClienteFacturado Cliente(Factura original, ClienteDto? corregido, ClienteDto? ficha) => corregido is null
        ? new ClienteFacturado(
            original.ClienteId, original.ClienteNombre, original.ClienteNif ?? ficha?.NifEnDocumentos(),
            original.ClienteCalle, original.ClienteCodigoPostal, original.ClientePoblacion, original.ClienteProvincia, original.Pais, original.ActividadNegocioId)
        : new ClienteFacturado(
            corregido.Id, corregido.Nombre, corregido.NifEnDocumentos(),
            corregido.Calle, corregido.CodigoPostal, corregido.Poblacion, corregido.Provincia, corregido.Pais, original.ActividadNegocioId);

    private IEnumerable<string> Avisos(Preparada p, Factura r)
    {
        foreach (var original in p.Corrige.Select(f => f.Factura).Where(f => f.FechaDevengo.AddYears(ReglasRectificacion.AniosParaRectificar) < r.FechaEmision))
        {
            yield return $"Han pasado más de cuatro años desde la {original.NumeroCompleto}: el IVA ya no se puede rectificar (artículo 89 de la Ley del IVA). Consúltalo con tu asesoría.";
        }

        // Un error de hecho que sube la cuota va en la declaración de la original, no en la de hoy.
        var antes = p.Sustituye ? p.Ultima : null;
        var cuotaIgic = CuotaIgic(r) - CuotaIgic(antes);
        if (r.FechaDevengo == p.Ultima.FechaDevengo && r.FechaDevengo != r.FechaEmision
            && DevengoIva.AvisoFueraDePlazo(r.FechaDevengo, r.CuotaIva - (antes?.CuotaIva ?? 0m) - cuotaIgic, cuotaIgic, _reloj.Hoy) is { } fueraDePlazo)
        {
            yield return fueraDePlazo;
        }

        if (p.DeVariosComerciales)
        {
            yield return "Las facturas son de comerciales distintos: la rectificativa no reduce la comisión de ninguno. Para que se aplique, rectifica por separado las de cada uno.";
        }

        static decimal CuotaIgic(Factura? f) => f?.Lineas.Where(l => Impuesto.EsIgic(l.CodigoIva)).Sum(l => l.CuotaIva) ?? 0m;
    }

    /// <summary>
    /// Va a los mismos centros de coste que las que corrige: el de toda la factura, si lo tenían, o el de cada artículo.
    /// </summary>
    private async Task FijarCentrosAsync(Guid empresaId, Preparada p, Factura r, CancellationToken ct)
    {
        if (p.Corrige.Select(f => f.Factura.CentroCosteId).Distinct().ToList() is [var uno])
        {
            await CentrosFactura.FijarAsync(empresaId, r, uno, _centros, ct).ConfigureAwait(false);
            return;
        }

        var centroDe = p.Corrige.ToDictionary(f => f.Factura.Id, f => f.Factura.CentroCosteId);
        Guid? Suyo(LineaFactura l) => l.RectificaFacturaId is { } id ? centroDe.GetValueOrDefault(id) : null;
        var partes = r.Lineas.Where(l => Suyo(l) is not null).GroupBy(Suyo).Select(g => new ImporteCentro(g.Key, g.Sum(l => l.Base))).ToList();
        if (r.Lineas.Where(l => Suyo(l) is null).Sum(l => l.Base) is not 0m and var resto)
        {
            var deArticulos = _centros is null ? CentrosDeDocumento.Ninguno
                : await _centros.ResolverAsync(empresaId, null, DocumentoContableVenta.Lineas(r, l => Suyo(l) is null), resto, ct).ConfigureAwait(false);
            partes.AddRange(deArticulos.Reparto.Count > 0 ? deArticulos.Reparto : [new ImporteCentro(null, resto)]);
        }

        r.EstablecerCentros(new CentrosDeDocumento(null, partes.GroupBy(c => c.CentroCosteId).Select(g => new ImporteCentro(g.Key, g.Sum(c => c.Base))).Where(c => c.Base != 0m).ToList()));
    }

    /// <summary>Lo que cambia la cantidad vendida de cada artículo de una de las facturas: positivo si se vende más.</summary>
    private static Dictionary<Guid, decimal> CambioDeMercancia(Preparada p, Factura r, Factura original)
    {
        return (p.Sustituye
                ? Vendido(r).Concat(Vendido(original).Select(m => (m.ProductoId, Cantidad: -m.Cantidad)))
                : r.Lineas.Where(l => l.RectificaFacturaId == original.Id).SelectMany(l => l.MercanciaQueCambia))
            .GroupBy(m => m.ProductoId).ToDictionary(g => g.Key, g => g.Sum(m => m.Cantidad));

        // Como al emitir: solo cuentan las líneas que venden mercancía de un artículo (no los abonos).
        static IEnumerable<(Guid ProductoId, decimal Cantidad)> Vendido(Factura f) =>
            f.Lineas.Where(l => l.EsVentaDeMercancia).SelectMany(l => MercanciaDeLinea.De(l.ProductoId, l.Kit, l.Cantidad));
    }

    /// <summary>¿Se vende de menos algún artículo que no sea un servicio?</summary>
    private async Task<bool> QuitaMercanciaAsync(Preparada p, Factura r, CancellationToken ct)
    {
        var quita = p.Corrige.SelectMany(f => CambioDeMercancia(p, r, f.Factura)).Where(m => m.Value < 0m).Select(m => m.Key).Distinct().ToList();
        return quita.Count > 0 && (await _productos.ObtenerVariosAsync(quita, ct).ConfigureAwait(false)).Values.Any(a => a.Tipo != TipoProducto.Servicio);
    }

    /// <summary>Mueve el stock por la diferencia de cantidades de cada artículo de una de las facturas que corrige.</summary>
    private async Task AjustarStockAsync(Guid empresaId, Factura r, Preparada p, Factura original, CancellationToken ct)
    {
        var cambios = CambioDeMercancia(p, r, original);
        var salida = cambios.Where(c => c.Value > 0m).Select(c => new LineaVenta(c.Key, c.Value)).ToList();
        var devolucion = p.VuelveMercancia ? cambios.Where(c => c.Value < 0m).Select(c => new LineaVenta(c.Key, -c.Value)).ToList() : [];

        // Los movimientos llevan la referencia de la factura original: así una devolución vuelve al hueco
        // (almacén, ubicación, lote) del que salió la venta.
        var documento = new DocumentoOrigen(OrigenesMovimiento.Factura, r.Id);
        if (salida.Count > 0)
        {
            await _stock.DescontarVentaAsync(empresaId, salida, original.AlmacenId, original.NumeroCompleto, r.FechaEmision, documento, ct: ct).ConfigureAwait(false);
        }

        if (devolucion.Count > 0)
        {
            await _stock.ReponerVentaAsync(empresaId, devolucion, $"Rectificativa {r.NumeroCompleto} de {original.NumeroCompleto}",
                original.AlmacenId, original.NumeroCompleto, r.FechaEmision, await EntregasAsync(empresaId, original, ct).ConfigureAwait(false), documento, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Los albaranes de lo que se facturó, los últimos primero: si la mercancía salió con ellos, vuelve a los lotes de donde salió. Si lo que
    /// se rectifica ya es una rectificativa, los de la factura con la que empezó.
    /// </summary>
    private async Task<IReadOnlyList<EntregaAnterior>> EntregasAsync(Guid empresaId, Factura original, CancellationToken ct)
    {
        var entregas = new List<(DateTimeOffset Hecho, EntregaAnterior Entrega)>();
        var vistas = new HashSet<Guid>();
        for (var factura = original; factura is not null && vistas.Add(factura.Id);)
        {
            entregas.AddRange((await _albaranes.ListarPorFacturaAsync(empresaId, factura.Id, ct).ConfigureAwait(false))
                .Select(a => (a.CreadoEn, EntregaDeAlbaran.De(a, _reloj))));

            factura = factura.RectificaFacturaId is { } anterior ? await _facturas.ObtenerPorIdAsync(anterior, ct).ConfigureAwait(false) : null;
        }

        return entregas.OrderByDescending(e => e.Hecho).Select(e => e.Entrega).Distinct().ToList();
    }
}
