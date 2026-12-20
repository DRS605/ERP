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
    private readonly IConsultaClientes _clientes;
    private readonly EncolarSalida _encolarSalida;
    private readonly DespacharSalida _despacharSalida;
    private readonly IStockVentas _stock;
    private readonly IReasignacionCobros _cobros;
    private readonly IReloj _reloj;
    private readonly IRepositorioComerciales? _comerciales;
    private readonly AlxorCore.Catalogo.Aplicacion.IConsultaFamilias? _familias;

    public EmitirRectificativa(
        IConsultaProductos productos,
        IServicioNumeracion numeracion,
        IResolverSerie resolverSerie,
        IRepositorioFacturas facturas,
        IConsultaEmpresas empresas,
        IUnidadDeTrabajoFacturacion unidadDeTrabajo,
        IResolverIvaEmpresa resolverIva,
        IConsultaClientes clientes,
        EncolarSalida encolarSalida,
        DespacharSalida despacharSalida,
        IStockVentas stock,
        IReasignacionCobros cobros,
        IReloj reloj,
        IRepositorioComerciales? comerciales = null,
        AlxorCore.Catalogo.Aplicacion.IConsultaFamilias? familias = null)
    {
        _comerciales = comerciales;
        _familias = familias;
        _productos = productos;
        _numeracion = numeracion;
        _resolverSerie = resolverSerie;
        _facturas = facturas;
        _empresas = empresas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _resolverIva = resolverIva;
        _clientes = clientes;
        _encolarSalida = encolarSalida;
        _despacharSalida = despacharSalida;
        _stock = stock;
        _cobros = cobros;
        _reloj = reloj;
    }

    public async Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, Guid facturaOriginalId, EmitirRectificativaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        if (comando.Lineas is null || comando.Lineas.Count == 0)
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
        var recargoEquivalencia = original.RecargoEquivalencia;
        if (!recargoEquivalencia && original.ClienteId is { } clienteId)
        {
            var ficha = await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false);
            recargoEquivalencia = ficha?.RecargoEquivalencia ?? false;
        }

        var resolucion = await ResolucionLineasFactura.ResolverAsync(comando.Lineas, _productos, ct, recargoEquivalencia, empresaId, _resolverIva).ConfigureAwait(false);
        if (resolucion.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(resolucion.Error);
        }

        var mencionFiscal = await ResolucionLineasFactura.MencionFiscalAsync(empresaId, resolucion.Valor, _resolverIva, ct).ConfigureAwait(false);
        var cliente = new ClienteFacturado(
            original.ClienteId, original.ClienteNombre, original.ClienteNif,
            original.ClienteCalle, original.ClienteCodigoPostal, original.ClientePoblacion, original.ClienteProvincia, original.Pais, original.ActividadNegocioId);

        var hoy = DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);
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
            empresaId, numeroFactura, fecha, cliente, resolucion.Valor, porcentajeIrpf, facturaOriginalId, comando.Motivo, _reloj);
        if (rectificativa.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(rectificativa.Error);
        }

        var r = rectificativa.Valor;
        r.EstablecerMencionFiscal(mencionFiscal);
        r.EstablecerFormaPago(original.FormaPagoId, original.FormaPagoNombre);

        // La rectificativa es de la misma venta: lleva el comercial de la original y sus comisiones por artículo.
        r.EstablecerComercial(original.ComercialId, original.ComercialNombre);
        var comercial = original.ComercialId is { } cmid && _comerciales is not null
            ? await _comerciales.ObtenerPorIdAsync(cmid, ct).ConfigureAwait(false)
            : null;
        await ComisionesFactura.FijarComoAsync(r, original, comercial, _productos, _familias, ct).ConfigureAwait(false);
        r.GenerarVencimientosComo(original.Vencimientos, original.Total);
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
        var baseImponible = r.BaseImponible - original.BaseImponible;
        var cuotaIva = r.CuotaIva - original.CuotaIva;
        var recargo = r.RecargoTotal - original.RecargoTotal;
        var retencion = r.RetencionIrpf - original.RetencionIrpf;
        var total = r.Total - original.Total;
        if (baseImponible == 0m && cuotaIva == 0m && recargo == 0m && retencion == 0m && total == 0m)
        {
            return null;
        }

        var codigoIva = r.Lineas.Count > 0 ? r.Lineas[0].CodigoIva : "IVA21";
        var productoId = r.Lineas.FirstOrDefault(l => l.ProductoId is not null)?.ProductoId;
        string? familia = null;
        if (productoId is { } pid)
        {
            familia = (await _productos.ObtenerAsync(pid, ct).ConfigureAwait(false))?.Familia;
        }

        string? tipoCliente = null;
        if (r.ClienteId is { } cid)
        {
            tipoCliente = (await _clientes.ObtenerAsync(cid, ct).ConfigureAwait(false))?.Tipo;
        }

        return new DocumentoContabilizable(
            SentidoContable.Venta, OrigenesContabilizacion.FacturaVenta, r.Id,
            $"{r.NumeroCompleto} (rect. {original.NumeroCompleto})", r.ClienteId, r.ClienteNombre, r.FechaEmision,
            baseImponible, codigoIva, cuotaIva, r.PorcentajeIrpf, retencion, total, productoId, familia, tipoCliente,
            CuotaRecargo: recargo);
    }

    /// <summary>Mueve el stock por la diferencia de cantidades de cada artículo entre la rectificativa y la original.</summary>
    private async Task AjustarStockAsync(Guid empresaId, Factura r, Factura original, CancellationToken ct)
    {
        // Como al emitir: solo cuentan las líneas que venden mercancía de un artículo (no los abonos).
        static Dictionary<Guid, decimal> Cantidades(Factura f) => f.Lineas
            .Where(l => l.EsVentaDeMercancia)
            .GroupBy(l => l.ProductoId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Cantidad));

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
        if (salida.Count > 0)
        {
            await _stock.DescontarVentaAsync(empresaId, salida, original.AlmacenId, original.NumeroCompleto, ct).ConfigureAwait(false);
        }

        if (devolucion.Count > 0)
        {
            await _stock.ReponerVentaAsync(empresaId, devolucion, $"Rectificativa {r.NumeroCompleto} de {original.NumeroCompleto}",
                original.AlmacenId, original.NumeroCompleto, ct).ConfigureAwait(false);
        }
    }
}
