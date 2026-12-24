using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Datos para emitir un ticket (factura simplificada) desde el TPV.</summary>
public sealed record EmitirTicketComando(
    IReadOnlyList<LineaComando> Lineas,
    Guid? ClienteId = null,
    string? Serie = null,
    DateOnly? FechaEmision = null,
    Guid? FormaPagoId = null);

/// <summary>
/// Caso de uso del TPV: emite un <b>ticket</b> (factura simplificada). Reutiliza la resolución de
/// líneas y la numeración correlativa; el destinatario es opcional (cliente de contado) y el importe
/// no puede superar el tope de la factura simplificada. Por defecto usa la serie <c>T</c>.
/// </summary>
public sealed class EmitirTicket
{
    /// <summary>Serie por defecto de los tickets.</summary>
    public const string SeriePorDefecto = "T";

    private readonly IConsultaClientes _clientes;
    private readonly IConsultaProductos _productos;
    private readonly IServicioNumeracion _numeracion;
    private readonly IResolverSerie _resolverSerie;
    private readonly IRepositorioFacturas _facturas;
    private readonly IConsultaEmpresas _empresas;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly IStockVentas _stock;
    private readonly EncolarSalida _encolarSalida;
    private readonly DespacharSalida _despacharSalida;
    private readonly IConsultaFormasPago _formasPago;
    private readonly IPagosAutomaticos _pagos;
    private readonly IResolverIvaEmpresa _resolverIva;
    private readonly LineasDeVenta _lineasDeVenta;
    private readonly PlasticoEnVentas _plastico;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly IReloj _reloj;

    private readonly AlxorCore.Nucleo.Aplicacion.ImputacionCentros? _centros;

    public EmitirTicket(
        IConsultaClientes clientes,
        IConsultaProductos productos,
        IServicioNumeracion numeracion,
        IResolverSerie resolverSerie,
        IRepositorioFacturas facturas,
        IConsultaEmpresas empresas,
        IUnidadDeTrabajoFacturacion unidadDeTrabajo,
        IStockVentas stock,
        EncolarSalida encolarSalida,
        DespacharSalida despacharSalida,
        IConsultaFormasPago formasPago,
        IPagosAutomaticos pagos,
        IResolverIvaEmpresa resolverIva,
        LineasDeVenta lineasDeVenta,
        PlasticoEnVentas plastico,
        ControlBloqueosTercero bloqueos,
        IReloj reloj,
        AlxorCore.Nucleo.Aplicacion.ImputacionCentros? centros = null)
    {
        _centros = centros;
        _bloqueos = bloqueos;
        _clientes = clientes;
        _productos = productos;
        _numeracion = numeracion;
        _resolverSerie = resolverSerie;
        _facturas = facturas;
        _empresas = empresas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _stock = stock;
        _encolarSalida = encolarSalida;
        _despacharSalida = despacharSalida;
        _formasPago = formasPago;
        _pagos = pagos;
        _resolverIva = resolverIva;
        _lineasDeVenta = lineasDeVenta;
        _plastico = plastico;
        _reloj = reloj;
    }

    public async Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, EmitirTicketComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        comando = comando with { Lineas = PlasticoEnVentas.SinImpuesto(comando.Lineas ?? []) };
        if (comando.Lineas.Count == 0)
        {
            return Resultado.Fallo<FacturaDto>(Error.Validacion("ticket.sin_lineas", "El ticket debe tener al menos una línea."));
        }

        // Destinatario opcional: si se indica cliente se congelan sus datos; si no, "cliente de contado".
        var cliente = ClienteFacturado.Contado;
        ClienteDto? ficha = null;
        string? tipoTercero = null;
        Guid? formaPagoDefectoId = null;
        var recargoEquivalencia = false;
        if (comando.ClienteId is not null)
        {
            var datos = await _clientes.ObtenerAsync(comando.ClienteId.Value, ct).ConfigureAwait(false);
            if (datos is null)
            {
                return Resultado.Fallo<FacturaDto>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
            }

            if (!datos.Activo)
            {
                return Resultado.Fallo<FacturaDto>(TerceroDeBaja.Cliente(datos.Nombre));
            }

            if (datos.EsPotencial)
            {
                return Resultado.Fallo<FacturaDto>(CondicionesVentaCliente.ErrorPotencial(datos));
            }

            if (await _bloqueos.ClienteAsync(datos, ProcesoBloqueado.FacturasVenta, null, ct).ConfigureAwait(false) is { } bloqueo)
            {
                return Resultado.Fallo<FacturaDto>(bloqueo);
            }

            cliente = new ClienteFacturado(
                datos.Id, datos.Nombre, datos.NifEnDocumentos(), datos.Calle, datos.CodigoPostal, datos.Poblacion, datos.Provincia, datos.Pais, datos.ActividadNegocioId);
            ficha = datos;
            tipoTercero = datos.Tipo;
            formaPagoDefectoId = datos.FormaPagoDefectoId;
            recargoEquivalencia = datos.RecargoEquivalencia;
        }

        var formaPagoId = comando.FormaPagoId ?? formaPagoDefectoId;
        FormaPagoDto? formaPago = formaPagoId is { } fpid
            ? await _formasPago.ObtenerAsync(fpid, ct).ConfigureAwait(false)
            : null;
        if (formaPago is not null && !MediosPago.ValeParaCobros(formaPago.Uso))
        {
            if (comando.FormaPagoId is not null)
            {
                return Resultado.Fallo<FacturaDto>(Error.Validacion("forma_pago.uso_incompatible",
                    $"La forma de pago «{formaPago.Nombre}» es solo para pagos a proveedores; elige una de cobro."));
            }

            formaPago = null;
        }

        // En el TPV los precios de venta son CON IVA incluido (precio de estantería): el ticket se
        // calcula desglosando hacia atrás para que el total cuadre al céntimo con lo que paga el cliente.
        // A un minorista en recargo de equivalencia se le repercute además el recargo (art. 154 LIVA),
        // sobre la base desglosada: su ticket suma el recargo al precio de estantería.
        if (await AlxorCore.Catalogo.Aplicacion.ArticuloEnDocumento.ComprobarVentaAsync(_productos, comando.Lineas.Select(l => l.ProductoId), ct).ConfigureAwait(false) is { } articulo)
        {
            return Resultado.Fallo<FacturaDto>(articulo);
        }

        var hoy = _reloj.Hoy;
        var fecha = comando.FechaEmision ?? hoy;
        var resolucion = await _lineasDeVenta.ResolverAsync(empresaId, comando.Lineas, _lineasDeVenta.Venta(comando.ClienteId, fecha, aMano: true, MonedaDocumento.Euro),
            recargoEquivalencia: recargoEquivalencia, preciosConIvaIncluido: true, ct: ct).ConfigureAwait(false);
        if (resolucion.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(resolucion.Error);
        }

        // El precio de estantería ya lleva el impuesto de los envases de plástico: el ticket solo dice cuánto es.
        var conPlastico = await _plastico.EnFacturaAsync(empresaId, resolucion.Valor, ficha, fecha, aparte: false, ct: ct).ConfigureAwait(false);
        var lineas = conPlastico.Lineas;
        var mencionFiscal = await ResolucionLineasFactura.MencionFiscalAsync(empresaId, lineas, _resolverIva, ct).ConfigureAwait(false);
        var serie = comando.Serie;
        if (string.IsNullOrWhiteSpace(serie))
        {
            serie = await _resolverSerie.ResolverPrefijoAsync(empresaId, TipoDocumento.Ticket, comando.ClienteId, ct).ConfigureAwait(false);
        }

        serie = string.IsNullOrWhiteSpace(serie) ? SeriePorDefecto : serie;

        var numero = await _numeracion.SiguienteAsync(empresaId, TipoDocumento.Factura, fecha.Year, serie, ct).ConfigureAwait(false);
        if (numero.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(numero.Error);
        }

        var numeroFactura = new NumeroFactura(numero.Valor.Prefijo, numero.Valor.Ejercicio, numero.Valor.Numero);
        var ticket = Factura.EmitirSimplificada(empresaId, numeroFactura, fecha, cliente, lineas, _reloj);
        if (ticket.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(ticket.Error);
        }

        ticket.Valor.EstablecerMencionFiscal(mencionFiscal);
        ticket.Valor.EstablecerMencionPlastico(conPlastico.Mencion);
        ticket.Valor.EstablecerFormaPago(formaPago?.Id, formaPago?.Nombre);
        await CentrosFactura.FijarAsync(empresaId, ticket.Valor, null, _centros, ct).ConfigureAwait(false);
        await RegistroVerifactu.AplicarAsync(empresaId, ticket.Valor, _empresas, _facturas, _reloj, ct).ConfigureAwait(false);
        _facturas.Agregar(ticket.Valor);

        // Bandeja de salida (outbox): la contabilización del ticket se encola en la MISMA transacción
        // que el ticket, garantizando atomicidad (igual que una factura ordinaria).
        var t = ticket.Valor;
        _encolarSalida.Contabilizacion(empresaId, DocumentoContableVenta.DeFactura(t, "Ticket", comando.ClienteId, tipoTercero));

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _despacharSalida.EjecutarAsync(ct: ct).ConfigureAwait(false);

        // El ticket es entrega en mostrador: sale del almacén en el acto (del por defecto, por FEFO).
        var lineasVenta = t.Lineas
            .SelectMany(l => l.MercanciaQueMueve)
            .Select(m => new LineaVenta(m.ProductoId, m.Cantidad))
            .ToList();
        if (lineasVenta.Count > 0)
        {
            await _stock.DescontarVentaAsync(empresaId, lineasVenta, t.AlmacenId, t.NumeroCompleto, t.FechaOperacion, new DocumentoOrigen(OrigenesMovimiento.Ticket, t.Id), ct: ct).ConfigureAwait(false);
        }

        if (formaPago?.RegistrarPagoAutomatico == true)
        {
            await _pagos.RegistrarCobroTotalAsync(empresaId, t.Id, t.Total, t.FechaEmision, EmitirFactura.MetodoPagoAutomatico(formaPago), ct).ConfigureAwait(false);
        }

        return Resultado.Ok(FacturaDto.Desde(t));
    }
}
