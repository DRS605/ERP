using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Datos para emitir una factura rectificativa que corrige a otra.</summary>
public sealed record EmitirRectificativaComando(
    string Motivo,
    IReadOnlyList<LineaComando> Lineas,
    DateOnly? FechaEmision = null,
    decimal? PorcentajeIrpf = null,
    string? Serie = null);

/// <summary>
/// Caso de uso: emitir una <b>factura rectificativa</b> (por sustitución). Referencia a la factura
/// original (que debe estar emitida), congela sus datos de cliente, numera en su serie (por defecto
/// <c>R</c>), genera su registro VeriFactu (tipo R1, encadenado) y marca la original como rectificada.
/// Como la sustituye, también toma su lugar fuera de la factura: se <b>contabiliza la diferencia</b> con
/// la original, el <b>stock</b> se ajusta a la diferencia de cantidades, la rectificativa reparte su
/// total en los <b>plazos</b> de la original y los <b>cobros</b> de la original pasan a ella.
/// </summary>
public sealed class EmitirRectificativa
{
    /// <summary>Serie por defecto de las rectificativas.</summary>
    public const string SeriePorDefecto = "R";

    private readonly IConsultaProductos _productos;
    private readonly IServicioNumeracion _numeracion;
    private readonly IResolverSerie _resolverSerie;
    private readonly IRepositorioFacturas _facturas;
    private readonly IConsultaEmpresas _empresas;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly IResolverIvaEmpresa _resolverIva;
    private readonly LineasDeVenta _lineasDeVenta;
    private readonly PlasticoEnVentas _plastico;
    private readonly IConsultaClientes _clientes;
    private readonly EncolarSalida _encolarSalida;
    private readonly DespacharSalida _despacharSalida;
    private readonly IStockVentas _stock;
    private readonly IReasignacionCobros _cobros;
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly IReloj _reloj;
    private readonly IRepositorioComerciales? _comerciales;
    private readonly AlxorCore.Catalogo.Aplicacion.IConsultaFamilias? _familias;

    private readonly ImputacionCentros? _centros;
    private readonly TraduccionDocumentos? _traduccion;

    public EmitirRectificativa(
        IConsultaProductos productos,
        IServicioNumeracion numeracion,
        IResolverSerie resolverSerie,
        IRepositorioFacturas facturas,
        IConsultaEmpresas empresas,
        IUnidadDeTrabajoFacturacion unidadDeTrabajo,
        IResolverIvaEmpresa resolverIva,
        LineasDeVenta lineasDeVenta,
        PlasticoEnVentas plastico,
        IConsultaClientes clientes,
        EncolarSalida encolarSalida,
        DespacharSalida despacharSalida,
        IStockVentas stock,
        IReasignacionCobros cobros,
        IRepositorioAlbaranesVenta albaranes,
        IReloj reloj,
        IRepositorioComerciales? comerciales = null,
        AlxorCore.Catalogo.Aplicacion.IConsultaFamilias? familias = null,
        ImputacionCentros? centros = null,
        TraduccionDocumentos? traduccion = null)
    {
        _traduccion = traduccion;
        _centros = centros;
        _comerciales = comerciales;
        _familias = familias;
        _productos = productos;
        _numeracion = numeracion;
        _resolverSerie = resolverSerie;
        _facturas = facturas;
        _empresas = empresas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _resolverIva = resolverIva;
        _lineasDeVenta = lineasDeVenta;
        _plastico = plastico;
        _clientes = clientes;
        _encolarSalida = encolarSalida;
        _despacharSalida = despacharSalida;
        _stock = stock;
        _cobros = cobros;
        _albaranes = albaranes;
        _reloj = reloj;
    }

    public async Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, Guid facturaOriginalId, EmitirRectificativaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        comando = comando with { Lineas = PlasticoEnVentas.SinImpuesto(comando.Lineas ?? []) };
        if (comando.Lineas.Count == 0)
        {
            return Resultado.Fallo<FacturaDto>(Error.Validacion("factura.sin_lineas", "La rectificativa debe tener al menos una línea."));
        }

        var original = await _facturas.ObtenerPorIdAsync(facturaOriginalId, ct).ConfigureAwait(false);
        if (original is null)
        {
            return Resultado.Fallo<FacturaDto>(Error.NoEncontrado("factura.no_encontrada", "La factura original no existe."));
        }

        // F6: solo se rectifica una factura emitida (no una ya anulada/rectificada).
        var marcado = original.MarcarRectificada();
        if (marcado.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(marcado.Error);
        }

        // La rectificativa corrige la original en sus mismos términos fiscales: lleva recargo de
        // equivalencia si lo llevaba la original o si el cliente está en el régimen según su ficha.
        var ficha = original.ClienteId is { } clienteId ? await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false) : null;
        var recargoEquivalencia = original.RecargoEquivalencia || ficha?.RecargoEquivalencia == true;

        // Una línea sin precio lleva el que le tocaba al cliente el día de la original; corregir el precio es justo a lo que viene.
        var venta = _lineasDeVenta.Venta(original.ClienteId, original.FechaEmision, aMano: false, original.Moneda);
        // Los artículos de la original van como entonces: un kit con lo que llevaba, que es lo que se devuelve.
        var deLaOriginal = original.Lineas.Where(l => l.ProductoId is not null).GroupBy(l => l.ProductoId!.Value).ToDictionary(g => g.Key, g => g.First());
        var lineas = comando.Lineas.Select(l => l.ProductoId is { } id && deLaOriginal.TryGetValue(id, out var suya)
            ? l with { Instantanea = l.PrecioUnitario is { } precio && Redondeo.PrecioLinea(precio) == suya.PrecioDocumento ? suya.Instantanea() : suya.Instantanea().ConOtroPrecio() } : l).ToList();
        var resolucion = await _lineasDeVenta.ResolverAsync(empresaId, lineas, venta, recargoEquivalencia: recargoEquivalencia, ct: ct).ConfigureAwait(false);
        if (resolucion.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(resolucion.Error);
        }

        // El impuesto de los envases de plástico, con lo que ahora se factura y como iba en la original: en su línea o dentro del precio.
        var plasticoOriginal = original.Lineas.Where(l => l.ProductoId is not null && l.Plastico.Count > 0).GroupBy(l => l.ProductoId!.Value).ToDictionary(g => g.Key, g => g.First().Plastico);
        bool? aparte = original.ImpuestoPlasticoAparte ? true
            : original.TipoFactura == TipoFactura.Simplificada || original.Lineas.Any(l => PlasticoDocumento.KgRepercutidos(l.Plastico) > 0m) ? false
            : null;
        var conPlastico = await _plastico.EnFacturaAsync(empresaId, resolucion.Valor, ficha, original.FechaEmision, aparte, plasticoOriginal, ct).ConfigureAwait(false);
        var lineasNuevas = conPlastico.Lineas;
        var mencionFiscal = await ResolucionLineasFactura.MencionFiscalAsync(empresaId, lineasNuevas, _resolverIva, ct).ConfigureAwait(false);
        // Si la original se hizo sin el NIF del cliente, la rectificativa lleva el que tenga ahora: es una de las cosas que se corrigen así.
        var cliente = new ClienteFacturado(
            original.ClienteId, original.ClienteNombre, original.ClienteNif ?? ficha?.NifEnDocumentos(),
            original.ClienteCalle, original.ClienteCodigoPostal, original.ClientePoblacion, original.ClienteProvincia, original.Pais, original.ActividadNegocioId);

        var hoy = _reloj.Hoy;
        var fecha = comando.FechaEmision ?? hoy;
        var porcentajeIrpf = comando.PorcentajeIrpf ?? original.PorcentajeIrpf;
        var serie = comando.Serie;
        if (string.IsNullOrWhiteSpace(serie))
        {
            serie = await _resolverSerie.ResolverPrefijoAsync(empresaId, TipoDocumento.Rectificativa, original.ClienteId, ct).ConfigureAwait(false);
        }

        serie = string.IsNullOrWhiteSpace(serie) ? SeriePorDefecto : serie;

        var numero = await _numeracion.SiguienteAsync(empresaId, TipoDocumento.Factura, fecha.Year, serie, ct).ConfigureAwait(false);
        if (numero.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(numero.Error);
        }

        var numeroFactura = new NumeroFactura(numero.Valor.Prefijo, numero.Valor.Ejercicio, numero.Valor.Numero);
        var rectificativa = Factura.EmitirRectificativa(
            empresaId, numeroFactura, fecha, cliente, lineasNuevas, porcentajeIrpf, facturaOriginalId, comando.Motivo, _reloj, original.Moneda);
        if (rectificativa.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(rectificativa.Error);
        }

        var r = rectificativa.Valor;
        r.EstablecerMencionFiscal(mencionFiscal);
        r.EstablecerMencionPlastico(conPlastico.Mencion);
        r.EstablecerFormaPago(original.FormaPagoId, original.FormaPagoNombre);
        r.EstablecerCuentaCobro(original.CuentaCobro is { } cuenta ? cuenta with { } : null);

        // Ocupa el lugar de la original también en los centros de coste: el mismo si lo tenía para toda ella; si no, el de
        // cada artículo.
        await CentrosFactura.FijarAsync(empresaId, r, original.CentroCosteId, _centros, ct).ConfigureAwait(false);

        // La rectificativa es de la misma venta: lleva el comercial de la original y sus comisiones por artículo.
        r.EstablecerComercial(original.ComercialId, original.ComercialNombre);
        var comercial = original.ComercialId is { } cmid && _comerciales is not null
            ? await _comerciales.ObtenerPorIdAsync(cmid, ct).ConfigureAwait(false)
            : null;
        await ComisionesFactura.FijarComoAsync(r, original, comercial, _productos, _familias, ct).ConfigureAwait(false);
        r.GenerarVencimientosComo(original.Vencimientos, original.Total);
        if (_traduccion is not null)
        {
            await _traduccion.FijarAsync(r, ficha is null ? original.Idioma : ficha.Idioma, ct).ConfigureAwait(false);
        }

        await RegistroVerifactu.AplicarAsync(empresaId, r, _empresas, _facturas, _reloj, ct).ConfigureAwait(false);
        _facturas.Agregar(r);

        // Contabilidad: la original ya está (o estará) contabilizada; la rectificativa contabiliza solo la
        // diferencia, en la misma transacción (bandeja de salida). Si la diferencia es nula (cambia solo el
        // texto), no hay asiento.
        var diferencia = await DocumentoDiferenciaAsync(r, original, ct).ConfigureAwait(false);
        if (diferencia is not null)
        {
            _encolarSalida.Contabilizacion(empresaId, diferencia);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _despacharSalida.EjecutarAsync(ct: ct).ConfigureAwait(false);

        // Existencias: se mueve solo la diferencia de cantidades por artículo (mejor esfuerzo, como al emitir).
        await AjustarStockAsync(empresaId, r, original, ct).ConfigureAwait(false);

        // Cartera: lo cobrado de la original se aplica a la rectificativa que la sustituye.
        await _cobros.ReasignarCobrosFacturaAsync(empresaId, original.Id, r.Id, ct).ConfigureAwait(false);

        return Resultado.Ok(FacturaDto.Desde(r) with
        {
            RectificaNumero = original.NumeroCompleto,
            RectificaFecha = original.FechaEmision,
        });
    }

    /// <summary>Documento contable con la diferencia rectificativa − original (null si no cambia ningún importe).</summary>
    private async Task<DocumentoContabilizable?> DocumentoDiferenciaAsync(Factura r, Factura original, CancellationToken ct)
    {
        var tipoCliente = r.ClienteId is { } cid ? (await _clientes.ObtenerAsync(cid, ct).ConfigureAwait(false))?.Tipo : null;
        return DocumentoContableVenta.DeRectificativa(r, original, tipoCliente);
    }

    /// <summary>Mueve el stock por la diferencia de cantidades de cada artículo entre la rectificativa y la original.</summary>
    private async Task AjustarStockAsync(Guid empresaId, Factura r, Factura original, CancellationToken ct)
    {
        // Como al emitir: solo cuentan las líneas que venden mercancía de un artículo (no los abonos).
        static Dictionary<Guid, decimal> Cantidades(Factura f) => f.Lineas
            .Where(l => l.EsVentaDeMercancia)
            .SelectMany(l => MercanciaDeLinea.De(l.ProductoId, l.Kit, l.Cantidad))
            .GroupBy(m => m.ProductoId)
            .ToDictionary(g => g.Key, g => g.Sum(m => m.Cantidad));

        var nuevas = Cantidades(r);
        var antiguas = Cantidades(original);
        var salida = new List<LineaVenta>();
        var devolucion = new List<LineaVenta>();
        foreach (var productoId in nuevas.Keys.Union(antiguas.Keys))
        {
            var delta = nuevas.GetValueOrDefault(productoId) - antiguas.GetValueOrDefault(productoId);
            if (delta > 0m)
            {
                salida.Add(new LineaVenta(productoId, delta));
            }
            else if (delta < 0m)
            {
                devolucion.Add(new LineaVenta(productoId, -delta));
            }
        }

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
