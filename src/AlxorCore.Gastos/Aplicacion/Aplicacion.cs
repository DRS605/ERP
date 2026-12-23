using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Gastos.Aplicacion;

/// <summary>Un vencimiento (plazo de pago) de un gasto.</summary>
public sealed record VencimientoGastoDto(int Numero, DateOnly Fecha, decimal Importe);

/// <summary>Un vencimiento de un gasto con lo que queda por pagar de él.</summary>
public sealed record VencimientoGastoPendiente(int Numero, DateOnly Fecha, decimal Importe, decimal Pendiente);

/// <summary>
/// Vista de un gasto. <paramref name="FormaPagoId"/>, <paramref name="FechaVencimiento"/> y
/// <paramref name="Vencimientos"/> dicen cómo y cuándo se paga: la forma de pago, la fecha del último plazo y
/// los plazos (uno solo si es al contado).
/// </summary>
public sealed record GastoDto(
    Guid Id, Guid? ProveedorId, string? ProveedorTexto, string Concepto, DateOnly Fecha,
    decimal BaseImponible, string CodigoIva, decimal PorcentajeIva, decimal CuotaIva,
    decimal PorcentajeIrpf, decimal RetencionIrpf, decimal Total, string Estado, string? AvisoRiesgo = null,
    Guid? ActividadNegocioId = null, Guid? CentroCosteId = null,
    string? NumeroFacturaProveedor = null, string? ProveedorNif = null, string? ClaveRetencion = null,
    Guid? FormaPagoId = null, DateOnly? FechaVencimiento = null, IReadOnlyList<VencimientoGastoDto>? Vencimientos = null,
    string? DocumentoExpedido = null, string? LugarOperacion = null, DateOnly? FirmadoEn = null,
    IReadOnlyList<ImporteCentroDto>? CentrosCoste = null)
{
    public static GastoDto Desde(Gasto g) => new(
        g.Id, g.ProveedorId, g.ProveedorTexto, g.Concepto, g.Fecha, g.BaseImponible, g.CodigoIva, g.PorcentajeIva, g.CuotaIva,
        g.PorcentajeIrpf, g.RetencionIrpf, g.Total, g.Estado.ToString(), ActividadNegocioId: g.ActividadNegocioId, CentroCosteId: g.CentroCosteId,
        NumeroFacturaProveedor: g.NumeroFacturaProveedor, ProveedorNif: g.ProveedorNif, ClaveRetencion: g.ClaveRetencion,
        FormaPagoId: g.FormaPagoId, FechaVencimiento: g.FechaVencimiento,
        Vencimientos: g.Vencimientos.OrderBy(v => v.Numero).Select(v => new VencimientoGastoDto(v.Numero, v.Fecha, v.Importe)).ToList(),
        DocumentoExpedido: g.DocumentoExpedido?.ToString(), LugarOperacion: g.LugarOperacion, FirmadoEn: g.FirmadoEn,
        CentrosCoste: RepartoCentros.Partes(g.CentroCosteId, g.RepartoCentros, g.BaseImponible));

    /// <summary>
    /// Plazos del gasto con lo que queda por pagar de cada uno: lo ya <paramref name="pagado"/> salda primero
    /// los que vencen antes. Un gasto sin plazos guardados vence entero en su fecha de vencimiento (o en la del gasto).
    /// </summary>
    public IReadOnlyList<VencimientoGastoPendiente> PendientePorVencimiento(decimal pagado)
    {
        IReadOnlyList<VencimientoGastoDto> plazos = Vencimientos is { Count: > 0 } vs ? vs : [new VencimientoGastoDto(1, FechaVencimiento ?? Fecha, Total)];
        var restante = pagado;
        var resultado = new List<VencimientoGastoPendiente>(plazos.Count);
        foreach (var v in plazos.OrderBy(v => v.Fecha).ThenBy(v => v.Numero))
        {
            var aplicado = Math.Max(0m, Math.Min(restante, v.Importe));
            restante -= aplicado;
            resultado.Add(new VencimientoGastoPendiente(v.Numero, v.Fecha, v.Importe, Redondeo.Dos(v.Importe - aplicado)));
        }

        return resultado;
    }

    /// <summary>
    /// Referencia del gasto en la contabilidad: «Fra. {nº del proveedor} · {concepto}» si tiene factura («Recibo …» o
    /// «Autofra. …» si el documento lo expidió la empresa); si no, el concepto.
    /// </summary>
    public static string Referencia(string? numeroFacturaProveedor, string concepto, DocumentoExpedido? documento = null) =>
        string.IsNullOrWhiteSpace(numeroFacturaProveedor) ? concepto
        : documento switch
        {
            Dominio.DocumentoExpedido.ReciboCompensacion => $"Recibo {numeroFacturaProveedor} · {concepto}",
            Dominio.DocumentoExpedido.Autofactura => $"Autofra. {numeroFacturaProveedor} · {concepto}",
            _ => $"Fra. {numeroFacturaProveedor} · {concepto}",
        };
}

/// <summary>Repositorio de gastos (escritura).</summary>
public interface IRepositorioGastos
{
    Task<Gasto?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    void Agregar(Gasto gasto);

    /// <summary>Borra el gasto (solo permitido por el caso de uso cuando no tiene efectos vivos).</summary>
    void Eliminar(Gasto gasto);
}

/// <summary>
/// Filtros de búsqueda de gastos en servidor (todos opcionales). <paramref name="Texto"/> busca en el
/// concepto, en el nombre del proveedor, en el nº de su factura y en su NIF. <paramref name="Documento"/> deja los que
/// llevan un documento expedido por la empresa («ReciboCompensacion», «Autofactura» o «Expedido» para cualquiera de los
/// dos) y <paramref name="SinFirmar"/>, los de esos que aún no constan firmados.
/// </summary>
public sealed record FiltroGastos(
    string? Texto = null,
    string? Estado = null,
    DateOnly? Desde = null,
    DateOnly? Hasta = null,
    decimal? ImporteMin = null,
    decimal? ImporteMax = null,
    Guid? ProveedorId = null,
    string? Documento = null,
    bool? SinFirmar = null);

/// <summary>Suma (base imponible) de gastos imputados a un centro de coste (null = sin centro) en un periodo.</summary>
public sealed record TotalCentroGasto(Guid? CentroCosteId, decimal Base);

/// <summary>Consultas de lectura de gastos (las usan la API, Tesorería e Informes).</summary>
public interface IConsultaGastos
{
    Task<GastoDto?> ObtenerAsync(Guid gastoId, CancellationToken ct = default);

    Task<IReadOnlyList<GastoDto>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Búsqueda paginada y filtrada de gastos (el filtrado ocurre en la base de datos).</summary>
    Task<PaginaResultado<GastoDto>> BuscarAsync(Guid empresaId, FiltroGastos filtro, Paginacion paginacion, CancellationToken ct = default);

    /// <summary>Suma de gastos computables (registrados) por centro de coste en un periodo, para el informe analítico.</summary>
    Task<IReadOnlyList<TotalCentroGasto>> TotalesPorCentroAsync(Guid empresaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default);
}

/// <summary>Las fechas de unas facturas recibidas, sin leerlas enteras.</summary>
public interface IConsultaFechasGasto
{
    /// <summary>La fecha de cada una; no salen las que no existen ni las anuladas.</summary>
    Task<IReadOnlyDictionary<Guid, DateOnly>> FechasAsync(Guid empresaId, IReadOnlyCollection<Guid> gastoIds, CancellationToken ct = default);
}

/// <summary>
/// Criterio único de qué gasto computa en impuestos (303, 390, 347, 349, 111/190, SII), libros de IVA
/// e informes: solo el <b>registrado</b>. Un gasto anulado no existe a efectos fiscales y uno pendiente
/// de aprobación todavía no se ha aceptado (ni se contabiliza ni se paga). Centralizado para que todos
/// los consumidores apliquen exactamente el mismo filtro, igual que <c>EstadosVentaFactura</c> en ventas.
/// </summary>
public static class EstadosGasto
{
    public static bool Computa(string estado) =>
        string.Equals(estado, nameof(EstadoGasto.Registrado), StringComparison.OrdinalIgnoreCase);
}

/// <summary>Unidad de trabajo del módulo Gastos.</summary>
public interface IUnidadDeTrabajoGastos : IUnidadDeTrabajo;

/// <summary>Datos para registrar un gasto.</summary>
public sealed record RegistrarGastoComando(
    string Concepto,
    decimal BaseImponible,
    Guid? ProveedorId = null,
    string? ProveedorTexto = null,
    string? CodigoIva = null,
    decimal? PorcentajeIrpf = null,
    DateOnly? Fecha = null,
    Guid? FormaPagoId = null,
    Guid? ActividadNegocioId = null,
    Guid? CentroCosteId = null,
    string? NumeroFacturaProveedor = null,
    string? ProveedorNif = null,
    string? ClaveRetencion = null,
    string? LugarOperacion = null,
    IReadOnlyList<LineaContabilizable>? Lineas = null);

/// <summary>
/// Qué documento expide la propia empresa por una compra: al agricultor del REAGP, el recibo de compensación (no
/// factura); al proveedor con acuerdo de autofacturación vigente en la fecha, la autofactura. A los demás no se les
/// expide nada: la factura la hace el proveedor.
/// </summary>
public static class DocumentosDeCompra
{
    /// <summary>Prefijo de la serie de recibos de compensación cuando la empresa no ha asignado otro.</summary>
    public const string PrefijoRecibos = "RC";

    /// <summary>Prefijo de la serie de autofacturas cuando la empresa no ha asignado otro.</summary>
    public const string PrefijoAutofacturas = "AF";

    /// <summary>El documento que expide la empresa por una compra del <paramref name="proveedor"/> en <paramref name="fecha"/> (null = ninguno).</summary>
    public static DocumentoExpedido? Para(ProveedorDto? proveedor, DateOnly fecha) =>
        proveedor is null ? null
        : proveedor.RegimenIva == RegimenIvaProveedor.Agricultura ? DocumentoExpedido.ReciboCompensacion
        : proveedor.AutofacturacionDesde is { } desde && desde <= fecha ? DocumentoExpedido.Autofactura
        : null;

    /// <summary>Tipo de documento de la serie que numera el documento.</summary>
    public static AlxorCore.Organizacion.Dominio.TipoDocumento Serie(DocumentoExpedido documento) =>
        documento == DocumentoExpedido.ReciboCompensacion
            ? AlxorCore.Organizacion.Dominio.TipoDocumento.ReciboCompensacion
            : AlxorCore.Organizacion.Dominio.TipoDocumento.Autofactura;

    /// <summary>Prefijo por defecto de la serie del documento.</summary>
    public static string PrefijoPorDefecto(DocumentoExpedido documento) =>
        documento == DocumentoExpedido.ReciboCompensacion ? PrefijoRecibos : PrefijoAutofacturas;

    /// <summary>
    /// Lo que el documento necesita para expedirse: que no se indique el nº de una factura del proveedor (el número lo
    /// pone la serie) y el NIF y el domicilio del titular, que figuran en él.
    /// </summary>
    public static Error? Validar(DocumentoExpedido documento, ProveedorDto proveedor, string? numeroIndicado, string? nif)
    {
        ArgumentNullException.ThrowIfNull(proveedor);
        var nombre = Gasto.Nombre(documento);
        if (!string.IsNullOrWhiteSpace(numeroIndicado))
        {
            return Error.Validacion("gasto.numero_documento_expedido", documento == DocumentoExpedido.ReciboCompensacion
                ? $"«{proveedor.Nombre}» está en el régimen especial de la agricultura (REAGP) y no factura: la empresa le expide el recibo de compensación con su serie al registrar la compra. Deja vacío el nº de factura."
                : $"Con «{proveedor.Nombre}» hay acuerdo de autofacturación: la empresa expide su factura con la serie de autofacturas al registrar la compra. Deja vacío el nº de factura.");
        }

        if (string.IsNullOrWhiteSpace(nif))
        {
            return Error.Validacion("gasto.documento_sin_nif", $"Para expedir {nombre} a «{proveedor.Nombre}» hace falta su NIF: complétalo en su ficha.");
        }

        if (string.IsNullOrWhiteSpace(proveedor.Calle) || string.IsNullOrWhiteSpace(proveedor.Poblacion))
        {
            return Error.Validacion("gasto.documento_sin_domicilio",
                $"Para expedir {nombre} a «{proveedor.Nombre}» hace falta su domicilio (calle y población): complétalo en su ficha.");
        }

        return null;
    }
}

/// <summary>
/// Caso de uso: registrar un gasto. Si se indica un proveedor de la ficha, se copian su nombre, su NIF y
/// su clave de retención, y lo que el comando deja sin indicar lo pone la ficha: el IVA (el de la clase de
/// su régimen de IVA o su IVA por defecto) y la retención de IRPF. Lo indicado en el comando prevalece.
/// </summary>
public sealed class RegistrarGasto
{
    private readonly IRepositorioGastos _gastos;
    private readonly IConsultaProveedores _proveedores;
    private readonly IUnidadDeTrabajoGastos _unidadDeTrabajo;
    private readonly EncolarSalidaGastos _encolarSalida;
    private readonly DespacharSalidaGastos _despacharSalida;
    private readonly IConsultaFormasPago _formasPago;
    private readonly IPagosAutomaticos _pagos;
    private readonly IConsultaRiesgo _riesgo;
    private readonly IConsultaEmpresas _empresas;
    private readonly IFlujoAprobaciones _aprobaciones;
    private readonly IResolverIvaBasico? _resolverIva;
    private readonly IIvaPorClase? _ivaPorClase;
    private readonly IResolverIvaEmpresa? _ivaEmpresa;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly ICondicionesTerceros? _condiciones;
    private readonly IServicioNumeracion? _numeracion;
    private readonly IResolverSerie? _resolverSerie;
    private readonly IReloj _reloj;

    /// <summary>Código de tipo de documento usado en las reglas de aprobación de gastos.</summary>
    public const string TipoDocumentoAprobacion = "Gasto";

    private readonly ImputacionCentros? _centros;

    public RegistrarGasto(
        IRepositorioGastos gastos,
        IConsultaProveedores proveedores,
        IUnidadDeTrabajoGastos unidadDeTrabajo,
        EncolarSalidaGastos encolarSalida,
        DespacharSalidaGastos despacharSalida,
        IConsultaFormasPago formasPago,
        IPagosAutomaticos pagos,
        IConsultaRiesgo riesgo,
        IConsultaEmpresas empresas,
        IFlujoAprobaciones aprobaciones,
        ControlBloqueosTercero bloqueos,
        IReloj reloj,
        IResolverIvaBasico? resolverIva = null,
        IIvaPorClase? ivaPorClase = null,
        IResolverIvaEmpresa? ivaEmpresa = null,
        ICondicionesTerceros? condiciones = null,
        IServicioNumeracion? numeracion = null,
        IResolverSerie? resolverSerie = null,
        ImputacionCentros? centros = null)
    {
        _centros = centros;
        _bloqueos = bloqueos;
        _condiciones = condiciones;
        _numeracion = numeracion;
        _resolverSerie = resolverSerie;
        _ivaPorClase = ivaPorClase;
        _ivaEmpresa = ivaEmpresa;
        _gastos = gastos;
        _proveedores = proveedores;
        _unidadDeTrabajo = unidadDeTrabajo;
        _encolarSalida = encolarSalida;
        _despacharSalida = despacharSalida;
        _formasPago = formasPago;
        _pagos = pagos;
        _riesgo = riesgo;
        _empresas = empresas;
        _aprobaciones = aprobaciones;
        _reloj = reloj;
        _resolverIva = resolverIva;
    }

    public async Task<Resultado<GastoDto>> EjecutarAsync(Guid empresaId, RegistrarGastoComando comando, CancellationToken ct = default)
        => await EjecutarAsync(empresaId, comando, Guid.Empty, ct).ConfigureAwait(false);

    /// <summary>
    /// Registra un gasto. Si <paramref name="solicitanteUsuarioId"/> no es vacío (alta iniciada por un
    /// usuario) y el importe supera el umbral de aprobación configurado, el gasto queda <b>pendiente
    /// de aprobación</b> (sin contabilizar ni pagar) y se abre una solicitud; en otro caso se registra
    /// normalmente. Los gastos generados por otros flujos (recepción, contabilización) pasan
    /// <c>Guid.Empty</c> y no pasan por el control de aprobación.
    /// </summary>
    public async Task<Resultado<GastoDto>> EjecutarAsync(Guid empresaId, RegistrarGastoComando comando, Guid solicitanteUsuarioId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        // El centro que elige quien registra el gasto ha de existir y estar activo; el del pedido que se factura ya se comprobó.
        if (_centros is not null && solicitanteUsuarioId != Guid.Empty
            && await _centros.ComprobarAsync(empresaId, comando.CentroCosteId, ct: ct).ConfigureAwait(false) is { } centroNoValido)
        {
            return Resultado.Fallo<GastoDto>(centroNoValido);
        }

        var proveedorTexto = comando.ProveedorTexto;
        string? tipoTercero = null;
        Guid? formaPagoDefectoId = null;
        decimal? limiteRiesgo = null;
        Guid? proveedorRiesgoId = null;
        Guid? actividadNegocioId = null;
        var proveedorNif = comando.ProveedorNif;
        var claveRetencion = comando.ClaveRetencion;
        var codigoIva = comando.CodigoIva;
        var porcentajeIrpf = comando.PorcentajeIrpf;
        ProveedorDto? ficha = null;
        if (comando.ProveedorId is { } provId)
        {
            var proveedor = await _proveedores.ObtenerAsync(provId, ct).ConfigureAwait(false);
            if (proveedor is null)
            {
                return Resultado.Fallo<GastoDto>(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
            }

            if (!proveedor.Activo)
            {
                return Resultado.Fallo<GastoDto>(TerceroDeBaja.Proveedor(proveedor.Nombre));
            }

            // Bloqueado para facturas de compra (o para compras): no se le registran facturas ni gastos,
            // tampoco los que factura un pedido de compra o llegan por el buzón.
            if (await _bloqueos.ProveedorAsync(proveedor, ProcesoBloqueado.FacturasCompra, comando.Fecha, ct).ConfigureAwait(false) is { } bloqueo)
            {
                return Resultado.Fallo<GastoDto>(bloqueo);
            }

            ficha = proveedor;

            if (string.IsNullOrWhiteSpace(codigoIva))
            {
                var propuesto = await IvaDeCompra.ProponerAsync(empresaId, proveedor, _ivaPorClase, _ivaEmpresa, ct).ConfigureAwait(false);
                if (propuesto.EsFallo)
                {
                    return Resultado.Fallo<GastoDto>(propuesto.Error);
                }

                codigoIva = propuesto.Valor;
            }

            porcentajeIrpf ??= proveedor.PorcentajeIrpfDefecto;

            proveedorTexto = proveedor.Nombre;
            proveedorNif = NifDeFicha(proveedor) ?? proveedorNif;
            claveRetencion = string.IsNullOrWhiteSpace(claveRetencion) ? proveedor.ClaveRetencion : claveRetencion;
            tipoTercero = proveedor.Tipo;
            formaPagoDefectoId = proveedor.FormaPagoDefectoId;
            limiteRiesgo = proveedor.LimiteRiesgo;
            proveedorRiesgoId = provId;
            actividadNegocioId = proveedor.ActividadNegocioId;
        }

        // Forma de pago: la indicada, la de las condiciones del proveedor en esta empresa o su habitual. Con
        // las condiciones (plazo y días de pago del mes) da los vencimientos del gasto.
        var condiciones = comando.ProveedorId is { } provCond && _condiciones is not null
            ? await _condiciones.ProveedorAsync(empresaId, provCond, ct).ConfigureAwait(false)
            : null;
        var formaPagoId = comando.FormaPagoId ?? condiciones?.FormaPagoId ?? formaPagoDefectoId;
        FormaPagoDto? formaPago = formaPagoId is { } fpid
            ? await _formasPago.ObtenerAsync(fpid, ct).ConfigureAwait(false)
            : null;
        if (comando.FormaPagoId is not null && formaPago is null)
        {
            return Resultado.Fallo<GastoDto>(Error.NoEncontrado("forma_pago.no_encontrada", "La forma de pago no existe."));
        }

        var usoFormaPago = FormaDePago(formaPago, comando.FormaPagoId is not null);
        if (usoFormaPago.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(usoFormaPago.Error);
        }

        formaPago = usoFormaPago.Valor;
        var plazos = PlazosDelGasto(formaPago, condiciones);

        var fecha = comando.Fecha ?? _reloj.Hoy;

        // Al agricultor del REAGP la empresa le expide el recibo de compensación; con acuerdo de autofacturación, la
        // factura. Su número lo pone una serie de la empresa: el comando no trae el de una factura del proveedor.
        var documento = DocumentosDeCompra.Para(ficha, fecha);
        if (documento is { } doc && DocumentosDeCompra.Validar(doc, ficha!, comando.NumeroFacturaProveedor, proveedorNif) is { } faltaDato)
        {
            return Resultado.Fallo<GastoDto>(faltaDato);
        }

        // El IVA sale del catálogo editable de la empresa (con respaldo estatal), igual que al facturar.
        var iva = await ResolucionIva.ResolverAsync(_resolverIva, empresaId, codigoIva, ct: ct).ConfigureAwait(false);
        if (iva.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(iva.Error);
        }

        // En el recibo se paga la compensación a tanto alzado (REAGP12 o REAGP105), no IVA.
        if (documento == DocumentoExpedido.ReciboCompensacion && _ivaEmpresa is not null
            && await _ivaEmpresa.ResolverAsync(empresaId, iva.Valor.Codigo, ct).ConfigureAwait(false) is { } tipoIva
            && tipoIva.Clase != AlxorCore.Catalogo.Dominio.ClaseIva.AgriculturaCompensacion)
        {
            return Resultado.Fallo<GastoDto>(Error.Validacion("gasto.recibo_sin_compensacion",
                $"A «{ficha!.Nombre}» (REAGP) se le paga la compensación a tanto alzado, no IVA: elige un tipo de compensación (REAGP12 o REAGP105) o deja que lo proponga su ficha."));
        }

        var gasto = Gasto.RegistrarConTipo(empresaId, comando.ProveedorId, proveedorTexto, comando.Concepto, fecha, comando.BaseImponible, iva.Valor.Codigo, iva.Valor.Porcentaje, porcentajeIrpf ?? 0m, _reloj);
        if (gasto.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(gasto.Error);
        }

        var factura = gasto.Valor.EstablecerFacturaProveedor(documento is null ? comando.NumeroFacturaProveedor : null, proveedorNif);
        if (factura.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(factura.Error);
        }

        var lugar = gasto.Valor.EstablecerLugarOperacion(comando.LugarOperacion);
        if (lugar.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(lugar.Error);
        }

        var clave = gasto.Valor.EstablecerClaveRetencion(claveRetencion);
        if (clave.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(clave.Error);
        }

        // La actividad se hereda del proveedor, salvo que se indique una en el comando (el acceso del
        // usuario a esa actividad lo valida la capa de API antes de llegar aquí).
        gasto.Valor.EstablecerActividad(comando.ActividadNegocioId ?? actividadNegocioId);
        var reparto = gasto.Valor.EstablecerReparto(comando.Lineas);
        if (reparto.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(reparto.Error);
        }

        // Todo al centro indicado o, sin él, cada artículo al suyo.
        gasto.Valor.EstablecerCentros(_centros is null
            ? new CentrosDeDocumento(comando.CentroCosteId, [])
            : await _centros.ResolverAsync(empresaId, comando.CentroCosteId, gasto.Valor.RepartoContable, gasto.Valor.BaseImponible, ct).ConfigureAwait(false));

        gasto.Valor.GenerarVencimientos(formaPago?.Id, plazos.GeneraVencimiento, plazos.DiasPrimerPlazo, plazos.NumeroPlazos, plazos.DiasEntrePlazos, plazos.DiasPago, plazos.FinDeMes, plazos.Tramos);

        // Control de riesgo del proveedor (antes de guardar). Configurable por empresa: avisar o bloquear.
        string? avisoRiesgo = null;
        if (limiteRiesgo is { } limite && proveedorRiesgoId is { } provRiesgoId)
        {
            var riesgoVivo = await _riesgo.RiesgoVivoProveedorAsync(empresaId, provRiesgoId, ct).ConfigureAwait(false);
            var total = gasto.Valor.Total;
            if (riesgoVivo + total > limite)
            {
                var emp = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
                if ((emp?.ControlRiesgo ?? ControlRiesgo.Aviso) == ControlRiesgo.Bloqueo)
                {
                    return Resultado.Fallo<GastoDto>(Error.Conflicto("riesgo.superado",
                        $"El proveedor supera su límite de riesgo ({limite:F2} €): riesgo vivo {riesgoVivo:F2} € + este gasto {total:F2} €."));
                }

                avisoRiesgo = $"El proveedor supera su límite de riesgo ({limite:F2} €). Riesgo tras este gasto: {riesgoVivo + total:F2} €.";
            }
        }

        // Bandeja de salida (outbox): la contabilización del gasto se encola en la MISMA transacción que
        // el gasto, garantizando atomicidad (ni gasto sin contabilizar, ni al revés).
        var g = gasto.Valor;

        // Numeración del recibo o la autofactura: lo último antes de guardar (minimiza huecos), con la serie del
        // proveedor si tiene una asignada, la de la empresa o la de por defecto (RC / AF) del ejercicio.
        if (documento is { } expedir)
        {
            var expedido = await ExpedirAsync(empresaId, g, expedir, ficha!, proveedorNif, comando.LugarOperacion, ct).ConfigureAwait(false);
            if (expedido.EsFallo)
            {
                return Resultado.Fallo<GastoDto>(expedido.Error);
            }
        }

        // Control de aprobación por umbral (solo en altas iniciadas por un usuario). Si el importe
        // supera el umbral configurado, el gasto queda PENDIENTE: no se contabiliza ni se paga hasta
        // que un aprobador lo valide, y se abre una solicitud de aprobación.
        if (solicitanteUsuarioId != Guid.Empty
            && await _aprobaciones.RequiereAprobacionAsync(empresaId, TipoDocumentoAprobacion, g.Total, ct).ConfigureAwait(false))
        {
            g.MarcarPendienteAprobacion(_reloj);
            _gastos.Agregar(g);
            await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
            await _aprobaciones.AbrirSolicitudAsync(empresaId, TipoDocumentoAprobacion, g.Id, g.Concepto, g.Total, solicitanteUsuarioId, ct).ConfigureAwait(false);
            return Resultado.Ok(GastoDto.Desde(g) with { AvisoRiesgo = "Gasto pendiente de aprobación: supera el umbral configurado." });
        }

        _encolarSalida.Contabilizacion(empresaId, DocumentoContable(g, tipoTercero, condiciones?.CuentaGasto));

        _gastos.Agregar(g);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _despacharSalida.EjecutarAsync(ct: ct).ConfigureAwait(false);

        // Forma de pago «ya pagada»: registra el pago total en el acto (no genera vencimiento abierto). Si el
        // proveedor tiene los pagos bloqueados, el gasto queda pendiente de pago y se dice por qué.
        if (formaPago?.RegistrarPagoAutomatico == true)
        {
            if (ficha is not null && await _bloqueos.ProveedorAsync(ficha, ProcesoBloqueado.Pagos, g.Fecha, ct).ConfigureAwait(false) is { } vetoPago)
            {
                avisoRiesgo = string.Join(" ", new[] { avisoRiesgo, $"No se ha registrado el pago al contado: {vetoPago.Mensaje}" }.Where(t => !string.IsNullOrEmpty(t)));
            }
            else
            {
                await _pagos.RegistrarPagoTotalAsync(empresaId, g.Id, g.Total, g.Fecha, MetodoPagoAutomatico(formaPago), ct).ConfigureAwait(false);
            }
        }

        return Resultado.Ok(GastoDto.Desde(g) with { AvisoRiesgo = avisoRiesgo });
    }

    /// <summary>
    /// Lo que Contabilidad necesita del gasto: sus importes, el reparto por artículos (con lo que ya se reconoció al
    /// recibir) y la cuenta de gasto del proveedor en la empresa, para lo que no tenga cuenta propia.
    /// </summary>
    internal static DocumentoContabilizable DocumentoContable(Gasto g, string? tipoTercero, string? cuentaGasto) => new(
        SentidoContable.Compra, OrigenesContabilizacion.Gasto, g.Id, GastoDto.Referencia(g.NumeroFacturaProveedor, g.Concepto, g.DocumentoExpedido), g.ProveedorId, g.ProveedorTexto ?? g.Concepto,
        g.Fecha, g.BaseImponible, g.CodigoIva, g.CuotaIva, g.PorcentajeIrpf, g.RetencionIrpf, g.Total, TipoTercero: tipoTercero,
        CuentaResultado: cuentaGasto, Lineas: g.RepartoContable,
        CuotaIgic: AlxorCore.Nucleo.Comun.Impuesto.EsIgic(g.CodigoIva) ? g.CuotaIva : 0m);

    /// <summary>
    /// Expide el recibo de compensación o la autofactura del gasto: toma el siguiente número de su serie (la asignada
    /// al proveedor, la de la empresa o la de por defecto) en el ejercicio de la fecha del gasto. El lugar de la
    /// operación, si no se indica, es la población del proveedor.
    /// </summary>
    private async Task<Resultado> ExpedirAsync(Guid empresaId, Gasto gasto, DocumentoExpedido documento, ProveedorDto proveedor, string? nif, string? lugar,
        CancellationToken ct)
    {
        if (_numeracion is null)
        {
            return Resultado.Fallo(Error.Conflicto("gasto.sin_numeracion", $"No se puede numerar {Gasto.Nombre(documento)}: falta el servicio de series."));
        }

        var tipo = DocumentosDeCompra.Serie(documento);
        var prefijo = (_resolverSerie is null ? null : await _resolverSerie.ResolverPrefijoAsync(empresaId, tipo, proveedor.Id, ct).ConfigureAwait(false))
            ?? DocumentosDeCompra.PrefijoPorDefecto(documento);
        var numero = await _numeracion.SiguienteAsync(empresaId, tipo, gasto.Fecha.Year, prefijo, ct).ConfigureAwait(false);
        if (numero.EsFallo)
        {
            return Resultado.Fallo(numero.Error);
        }

        var lugarOperacion = string.IsNullOrWhiteSpace(lugar) ? proveedor.Poblacion : lugar;
        return gasto.ExpedirDocumento(documento, numero.Valor.Formateado, nif, lugarOperacion);
    }

    /// <summary>
    /// Plazos de pago de un gasto: los de la forma de pago y las condiciones del proveedor en la empresa
    /// (<see cref="PlazosPago.Resolver"/>, igual que al facturar). Una forma «ya pagada» vence al contado: el
    /// pago se registra en el acto.
    /// </summary>
    internal static PlazosPago PlazosDelGasto(FormaPagoDto? formaPago, CondicionesTerceroEnEmpresa? condiciones) =>
        formaPago?.RegistrarPagoAutomatico == true ? PlazosPago.Contado : PlazosPago.Resolver(formaPago, condiciones);

    /// <summary>
    /// La forma de pago que vale para un gasto: una solo de cobros no se puede indicar (error si se eligió a mano) y,
    /// si viene de la ficha o de las condiciones del proveedor, se ignora.
    /// </summary>
    internal static Resultado<FormaPagoDto?> FormaDePago(FormaPagoDto? formaPago, bool indicada)
    {
        if (formaPago is null || MediosPago.ValeParaPagos(formaPago.Uso))
        {
            return Resultado.Ok(formaPago);
        }

        return indicada
            ? Resultado.Fallo<FormaPagoDto?>(Error.Validacion("forma_pago.uso_incompatible", $"La forma de pago «{formaPago.Nombre}» es solo para cobros a clientes; elige una de pago."))
            : Resultado.Ok<FormaPagoDto?>(null);
    }

    /// <summary>Método del pago automático de una forma «ya pagada»: su medio (efectivo, tarjeta…) o «Contado».</summary>
    internal static string MetodoPagoAutomatico(FormaPagoDto? forma) =>
        forma is null || forma.Medio == MedioPago.NoIndicado ? "Contado" : MediosPago.Etiqueta(forma.Medio);

    /// <summary>NIF del proveedor de la ficha: el fiscal o, si no tiene, el NIF-IVA (proveedor extranjero).</summary>
    internal static string? NifDeFicha(ProveedorDto proveedor) =>
        !string.IsNullOrWhiteSpace(proveedor.NifFiscal) ? proveedor.NifFiscal
        : !string.IsNullOrWhiteSpace(proveedor.NifIva) ? proveedor.NifIva
        : null;
}

/// <summary>Caso de uso: listar los gastos de la empresa activa.</summary>
public sealed class ListarGastos
{
    private readonly IConsultaGastos _consulta;

    public ListarGastos(IConsultaGastos consulta) => _consulta = consulta;

    public Task<IReadOnlyList<GastoDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default) =>
        _consulta.ListarAsync(empresaId, ct);
}

/// <summary>Caso de uso: buscar gastos con filtros y paginación (en servidor).</summary>
public sealed class BuscarGastos
{
    private readonly IConsultaGastos _consulta;

    public BuscarGastos(IConsultaGastos consulta) => _consulta = consulta;

    public Task<PaginaResultado<GastoDto>> EjecutarAsync(Guid empresaId, FiltroGastos filtro, Paginacion paginacion, CancellationToken ct = default) =>
        _consulta.BuscarAsync(empresaId, filtro, paginacion, ct);
}

/// <summary>Caso de uso: obtener un gasto.</summary>
public sealed class ObtenerGasto
{
    private readonly IConsultaGastos _consulta;
    private readonly ImputacionCentros? _centros;
    private readonly AlxorCore.Nucleo.Multiempresa.IContextoEmpresa? _contexto;

    public ObtenerGasto(IConsultaGastos consulta, ImputacionCentros? centros = null, AlxorCore.Nucleo.Multiempresa.IContextoEmpresa? contexto = null)
    {
        _consulta = consulta;
        _centros = centros;
        _contexto = contexto;
    }

    public async Task<Resultado<GastoDto>> EjecutarAsync(Guid gastoId, CancellationToken ct = default)
    {
        var gasto = await _consulta.ObtenerAsync(gastoId, ct).ConfigureAwait(false);
        if (gasto is null)
        {
            return Resultado.Fallo<GastoDto>(Error.NoEncontrado("gasto.no_encontrado", "El gasto no existe."));
        }

        return Resultado.Ok(_centros is not null && _contexto?.EmpresaId is { } empresaId
            ? gasto with { CentrosCoste = await _centros.ConNombresAsync(empresaId, gasto.CentrosCoste, ct).ConfigureAwait(false) }
            : gasto);
    }
}

/// <summary>
/// Aplica al gasto la resolución de su solicitud de aprobación. Al aprobar, el gasto pasa a
/// registrado y se contabiliza (lo que no se hizo al crearlo pendiente); al rechazar, queda anulado.
/// Es idempotente: si el gasto ya no está pendiente, no hace nada. Lo invoca el módulo Aprobaciones
/// a través del puerto <see cref="IAplicadorResolucionAprobacion"/>.
/// </summary>
public sealed class AplicadorResolucionGastos : IAplicadorResolucionAprobacion
{
    private readonly IRepositorioGastos _gastos;
    private readonly IUnidadDeTrabajoGastos _unidadDeTrabajo;
    private readonly EncolarSalidaGastos _encolarSalida;
    private readonly DespacharSalidaGastos _despacharSalida;
    private readonly IConsultaProveedores _proveedores;
    private readonly IReloj _reloj;
    private readonly ICondicionesTerceros? _condiciones;

    public AplicadorResolucionGastos(
        IRepositorioGastos gastos,
        IUnidadDeTrabajoGastos unidadDeTrabajo,
        EncolarSalidaGastos encolarSalida,
        DespacharSalidaGastos despacharSalida,
        IConsultaProveedores proveedores,
        IReloj reloj,
        ICondicionesTerceros? condiciones = null)
    {
        _gastos = gastos;
        _unidadDeTrabajo = unidadDeTrabajo;
        _encolarSalida = encolarSalida;
        _despacharSalida = despacharSalida;
        _proveedores = proveedores;
        _reloj = reloj;
        _condiciones = condiciones;
    }

    public async Task AplicarAsync(Guid empresaId, string tipoDocumento, Guid documentoId, bool aprobada, CancellationToken ct = default)
    {
        if (!string.Equals(tipoDocumento, RegistrarGasto.TipoDocumentoAprobacion, StringComparison.OrdinalIgnoreCase) || documentoId == Guid.Empty)
        {
            return;
        }

        var gasto = await _gastos.ObtenerPorIdAsync(documentoId, ct).ConfigureAwait(false);
        if (gasto is null || gasto.Estado != EstadoGasto.PendienteAprobacion)
        {
            return;
        }

        if (!aprobada)
        {
            gasto.RechazarAprobacion(_reloj);
            await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
            return;
        }

        var r = gasto.Aprobar(_reloj);
        if (r.EsFallo)
        {
            return;
        }

        // Ahora sí es efectivo: se contabiliza (en la misma transacción que el cambio de estado), con el reparto por
        // artículos que se guardó al registrarlo y la cuenta de gasto de las condiciones del proveedor si la fijan.
        string? tipoTercero = null;
        string? cuentaGasto = null;
        if (gasto.ProveedorId is { } pid)
        {
            var proveedor = await _proveedores.ObtenerAsync(pid, ct).ConfigureAwait(false);
            tipoTercero = proveedor?.Tipo;
            cuentaGasto = _condiciones is null ? null : (await _condiciones.ProveedorAsync(empresaId, pid, ct).ConfigureAwait(false))?.CuentaGasto;
        }

        _encolarSalida.Contabilizacion(empresaId, RegistrarGasto.DocumentoContable(gasto, tipoTercero, cuentaGasto));

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _despacharSalida.EjecutarAsync(ct: ct).ConfigureAwait(false);
    }
}

/// <summary>
/// Datos no contables de un gasto. La API los recibe como actualización parcial: lo que no llega en el
/// cuerpo conserva su valor actual.
/// </summary>
public sealed record ModificarGastoComando(
    string Concepto, DateOnly Fecha, Guid? ProveedorId = null, string? ProveedorTexto = null,
    string? NumeroFacturaProveedor = null, string? ProveedorNif = null, string? ClaveRetencion = null,
    Guid? FormaPagoId = null, string? LugarOperacion = null);

/// <summary>
/// Caso de uso: <b>anular</b> un gasto. Bloquea si el gasto ya tiene pagos registrados (hay que
/// reversarlos antes). Marca el gasto como anulado y revierte su contabilización (contrasiento si ya
/// estaba contabilizado) a través del puerto <see cref="IReversionContable"/>. Idempotente.
/// </summary>
public sealed class AnularGasto
{
    private readonly IRepositorioGastos _gastos;
    private readonly IUnidadDeTrabajoGastos _unidad;
    private readonly IReversionContable _reversion;
    private readonly IConsultaPagosDocumento _pagos;
    private readonly IEnumerable<IOrigenGasto> _origenes;
    private readonly IReloj _reloj;

    /// <summary>Tipo de documento de origen usado al contabilizar un gasto (para revertirlo).</summary>
    public const string TipoDocumentoContable = "Gasto";

    public AnularGasto(IRepositorioGastos gastos, IUnidadDeTrabajoGastos unidad, IReversionContable reversion, IConsultaPagosDocumento pagos,
        IEnumerable<IOrigenGasto> origenes, IReloj reloj)
    {
        _gastos = gastos;
        _unidad = unidad;
        _reversion = reversion;
        _pagos = pagos;
        _origenes = origenes;
        _reloj = reloj;
    }

    public async Task<Resultado<GastoDto>> EjecutarAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default)
    {
        var gasto = await _gastos.ObtenerPorIdAsync(gastoId, ct).ConfigureAwait(false);
        if (gasto is null)
        {
            return Resultado.Fallo<GastoDto>(Error.NoEncontrado("gasto.no_encontrado", "El gasto no existe."));
        }

        if (gasto.Estado == EstadoGasto.Anulado)
        {
            return Resultado.Ok(GastoDto.Desde(gasto)); // idempotente
        }

        var pagado = await _pagos.TotalPagadoGastoAsync(empresaId, gastoId, ct).ConfigureAwait(false);
        if (pagado > 0m)
        {
            return Resultado.Fallo<GastoDto>(Error.Conflicto("gasto.con_pagos",
                "El gasto tiene pagos registrados. Revierte los pagos antes de anularlo."));
        }

        gasto.Anular(_reloj);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);

        // Revierte la contabilización (si la hubo): contrasiento o cancelación del pendiente.
        await _reversion.RevertirAsync(empresaId, TipoDocumentoContable, gastoId, ct).ConfigureAwait(false);

        // El documento que generó el gasto (pedido de compra facturado) vuelve a tener pendiente lo que facturó.
        foreach (var origen in _origenes)
        {
            await origen.LiberarGastoAsync(empresaId, gastoId, ct).ConfigureAwait(false);
        }

        return Resultado.Ok(GastoDto.Desde(gasto));
    }
}

/// <summary>
/// Caso de uso: <b>eliminar</b> un gasto. Solo se borra un gasto ya anulado o pendiente de aprobación
/// (nunca uno registrado: anúlalo antes para dejar la contabilidad cuadrada) y sin pagos.
/// </summary>
public sealed class EliminarGasto
{
    private readonly IRepositorioGastos _gastos;
    private readonly IUnidadDeTrabajoGastos _unidad;
    private readonly IConsultaPagosDocumento _pagos;

    public EliminarGasto(IRepositorioGastos gastos, IUnidadDeTrabajoGastos unidad, IConsultaPagosDocumento pagos)
    {
        _gastos = gastos;
        _unidad = unidad;
        _pagos = pagos;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default)
    {
        var gasto = await _gastos.ObtenerPorIdAsync(gastoId, ct).ConfigureAwait(false);
        if (gasto is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("gasto.no_encontrado", "El gasto no existe."));
        }

        if (gasto.Estado == EstadoGasto.Registrado)
        {
            return Resultado.Fallo(Error.Conflicto("gasto.eliminar_registrado",
                "No se elimina un gasto registrado: anúlalo primero (así se revierte su contabilización)."));
        }

        var pagado = await _pagos.TotalPagadoGastoAsync(empresaId, gastoId, ct).ConfigureAwait(false);
        if (pagado > 0m)
        {
            return Resultado.Fallo(Error.Conflicto("gasto.con_pagos", "El gasto tiene pagos registrados."));
        }

        _gastos.Eliminar(gasto);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>
/// Caso de uso: modificar los datos no contables de un gasto (concepto, fecha, proveedor, forma de pago).
/// Si cambia la fecha, el proveedor o la forma de pago, los vencimientos se vuelven a calcular; al pasarlo a
/// otro proveedor sin elegir otra forma de pago, se toma la de ese proveedor.
/// </summary>
public sealed class ModificarGasto
{
    private readonly IRepositorioGastos _gastos;
    private readonly IConsultaProveedores _proveedores;
    private readonly IUnidadDeTrabajoGastos _unidad;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly IConsultaFormasPago _formasPago;
    private readonly ICondicionesTerceros? _condiciones;
    private readonly IReloj _reloj;

    public ModificarGasto(
        IRepositorioGastos gastos, IConsultaProveedores proveedores, IUnidadDeTrabajoGastos unidad, ControlBloqueosTercero bloqueos,
        IConsultaFormasPago formasPago, IReloj reloj, ICondicionesTerceros? condiciones = null)
    {
        _formasPago = formasPago;
        _condiciones = condiciones;
        _bloqueos = bloqueos;
        _gastos = gastos;
        _proveedores = proveedores;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<GastoDto>> EjecutarAsync(Guid empresaId, Guid gastoId, ModificarGastoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var gasto = await _gastos.ObtenerPorIdAsync(gastoId, ct).ConfigureAwait(false);
        if (gasto is null)
        {
            return Resultado.Fallo<GastoDto>(Error.NoEncontrado("gasto.no_encontrado", "El gasto no existe."));
        }

        var proveedorTexto = comando.ProveedorTexto;
        var proveedorNif = comando.ProveedorNif;
        var fechaAnterior = gasto.Fecha;
        var proveedorAnterior = gasto.ProveedorId;
        var formaAnterior = gasto.FormaPagoId;
        ProveedorDto? ficha = null;
        if (comando.ProveedorId is { } provId)
        {
            var proveedor = await _proveedores.ObtenerAsync(provId, ct).ConfigureAwait(false);
            if (proveedor is null)
            {
                return Resultado.Fallo<GastoDto>(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
            }

            // Pasar el gasto a otro proveedor es como registrarle una factura: ni de baja ni bloqueado.
            if (provId != gasto.ProveedorId)
            {
                if (!proveedor.Activo)
                {
                    return Resultado.Fallo<GastoDto>(TerceroDeBaja.Proveedor(proveedor.Nombre));
                }

                if (await _bloqueos.ProveedorAsync(proveedor, ProcesoBloqueado.FacturasCompra, comando.Fecha, ct).ConfigureAwait(false) is { } bloqueo)
                {
                    return Resultado.Fallo<GastoDto>(bloqueo);
                }
            }

            proveedorTexto = proveedor.Nombre;
            proveedorNif = RegistrarGasto.NifDeFicha(proveedor) ?? proveedorNif;
            ficha = proveedor;
        }

        // Forma de pago: la del comando; si el gasto pasa a otro proveedor y no se ha elegido otra, la de ese
        // proveedor (sus condiciones en la empresa o su habitual).
        var cambiaProveedor = comando.ProveedorId != proveedorAnterior;
        var condiciones = comando.ProveedorId is { } provCond && _condiciones is not null
            ? await _condiciones.ProveedorAsync(empresaId, provCond, ct).ConfigureAwait(false)
            : null;
        var formaPagoId = cambiaProveedor && comando.FormaPagoId == formaAnterior
            ? condiciones?.FormaPagoId ?? ficha?.FormaPagoDefectoId
            : comando.FormaPagoId;
        FormaPagoDto? formaPago = formaPagoId is { } fpid
            ? await _formasPago.ObtenerAsync(fpid, ct).ConfigureAwait(false)
            : null;
        if (comando.FormaPagoId != formaAnterior && comando.FormaPagoId is not null && formaPago is null)
        {
            return Resultado.Fallo<GastoDto>(Error.NoEncontrado("forma_pago.no_encontrada", "La forma de pago no existe."));
        }

        var usoFormaPago = RegistrarGasto.FormaDePago(formaPago, comando.FormaPagoId is not null && comando.FormaPagoId != formaAnterior);
        if (usoFormaPago.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(usoFormaPago.Error);
        }

        formaPago = usoFormaPago.Valor ?? (formaPago is not null && formaPago.Id == formaAnterior ? formaPago : null);

        // Pasar a un proveedor (o a una fecha) en que la empresa expide el recibo de compensación o la autofactura es
        // expedir ese documento: se registra la compra de nuevo, no se reconvierte este gasto.
        if (gasto.DocumentoExpedido is null && (cambiaProveedor || comando.Fecha != fechaAnterior)
            && DocumentosDeCompra.Para(ficha, comando.Fecha) is { } requerido)
        {
            return Resultado.Fallo<GastoDto>(Error.Conflicto("gasto.requiere_documento",
                $"A «{ficha!.Nombre}» la empresa le expide {Gasto.Nombre(requerido)} con su serie: anula este gasto y registra la compra de nuevo a su nombre."));
        }

        var r = gasto.Modificar(comando.Concepto, comando.Fecha, comando.ProveedorId, proveedorTexto, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(r.Error);
        }

        // Los vencimientos se rehacen solo si cambia algo de lo que dependen: editar el concepto no mueve los plazos.
        if (gasto.Fecha != fechaAnterior || cambiaProveedor || formaPago?.Id != formaAnterior)
        {
            var plazos = RegistrarGasto.PlazosDelGasto(formaPago, condiciones);
            gasto.GenerarVencimientos(formaPago?.Id, plazos.GeneraVencimiento, plazos.DiasPrimerPlazo, plazos.NumeroPlazos, plazos.DiasEntrePlazos, plazos.DiasPago, plazos.FinDeMes, plazos.Tramos);
        }

        var factura = gasto.EstablecerFacturaProveedor(comando.NumeroFacturaProveedor, proveedorNif);
        if (factura.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(factura.Error);
        }

        var clave = gasto.EstablecerClaveRetencion(comando.ClaveRetencion);
        if (clave.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(clave.Error);
        }

        var lugar = gasto.EstablecerLugarOperacion(comando.LugarOperacion);
        if (lugar.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(lugar.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(GastoDto.Desde(gasto));
    }
}

/// <summary>
/// Caso de uso: dejar constancia de que el titular firmó el recibo de compensación (o el proveedor aceptó la
/// autofactura), o quitarla si se anotó por error. Sin fecha, la de hoy.
/// </summary>
public sealed class FirmaDocumentoGasto
{
    private readonly IRepositorioGastos _gastos;
    private readonly IUnidadDeTrabajoGastos _unidad;
    private readonly IReloj _reloj;

    public FirmaDocumentoGasto(IRepositorioGastos gastos, IUnidadDeTrabajoGastos unidad, IReloj reloj)
    {
        _gastos = gastos;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<GastoDto>> FirmarAsync(Guid empresaId, Guid gastoId, DateOnly? fecha, CancellationToken ct = default)
    {
        var gasto = await _gastos.ObtenerPorIdAsync(gastoId, ct).ConfigureAwait(false);
        if (gasto is null || gasto.EmpresaId != empresaId)
        {
            return Resultado.Fallo<GastoDto>(Error.NoEncontrado("gasto.no_encontrado", "El gasto no existe."));
        }

        var r = gasto.MarcarFirmado(fecha ?? _reloj.Hoy, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(GastoDto.Desde(gasto));
    }

    public async Task<Resultado<GastoDto>> QuitarAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default)
    {
        var gasto = await _gastos.ObtenerPorIdAsync(gastoId, ct).ConfigureAwait(false);
        if (gasto is null || gasto.EmpresaId != empresaId)
        {
            return Resultado.Fallo<GastoDto>(Error.NoEncontrado("gasto.no_encontrado", "El gasto no existe."));
        }

        var r = gasto.QuitarFirma(_reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(GastoDto.Desde(gasto));
    }
}
