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

/// <summary>Vista de un gasto.</summary>
public sealed record GastoDto(
    Guid Id, Guid? ProveedorId, string? ProveedorTexto, string Concepto, DateOnly Fecha,
    decimal BaseImponible, string CodigoIva, decimal PorcentajeIva, decimal CuotaIva,
    decimal PorcentajeIrpf, decimal RetencionIrpf, decimal Total, string Estado, string? AvisoRiesgo = null,
    Guid? ActividadNegocioId = null, Guid? CentroCosteId = null,
    string? NumeroFacturaProveedor = null, string? ProveedorNif = null, string? ClaveRetencion = null)
{
    public static GastoDto Desde(Gasto g) => new(
        g.Id, g.ProveedorId, g.ProveedorTexto, g.Concepto, g.Fecha, g.BaseImponible, g.CodigoIva, g.PorcentajeIva, g.CuotaIva,
        g.PorcentajeIrpf, g.RetencionIrpf, g.Total, g.Estado.ToString(), ActividadNegocioId: g.ActividadNegocioId, CentroCosteId: g.CentroCosteId,
        NumeroFacturaProveedor: g.NumeroFacturaProveedor, ProveedorNif: g.ProveedorNif, ClaveRetencion: g.ClaveRetencion);

    /// <summary>
    /// Referencia del gasto en la contabilidad: «Fra. {nº del proveedor} · {concepto}» si tiene factura;
    /// si no, el concepto.
    /// </summary>
    public static string Referencia(string? numeroFacturaProveedor, string concepto) =>
        string.IsNullOrWhiteSpace(numeroFacturaProveedor) ? concepto : $"Fra. {numeroFacturaProveedor} · {concepto}";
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
/// concepto, en el nombre del proveedor, en el nº de su factura y en su NIF.
/// </summary>
public sealed record FiltroGastos(
    string? Texto = null,
    string? Estado = null,
    DateOnly? Desde = null,
    DateOnly? Hasta = null,
    decimal? ImporteMin = null,
    decimal? ImporteMax = null,
    Guid? ProveedorId = null);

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
    decimal BaseReconocidaPendiente = 0m,
    string? NumeroFacturaProveedor = null,
    string? ProveedorNif = null,
    string? ClaveRetencion = null);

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
    private readonly IReloj _reloj;

    /// <summary>Código de tipo de documento usado en las reglas de aprobación de gastos.</summary>
    public const string TipoDocumentoAprobacion = "Gasto";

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
        IResolverIvaEmpresa? ivaEmpresa = null)
    {
        _bloqueos = bloqueos;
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

        var formaPagoId = comando.FormaPagoId ?? formaPagoDefectoId;
        FormaPagoDto? formaPago = formaPagoId is { } fpid
            ? await _formasPago.ObtenerAsync(fpid, ct).ConfigureAwait(false)
            : null;

        var fecha = comando.Fecha ?? DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);

        // El IVA sale del catálogo editable de la empresa (con respaldo estatal), igual que al facturar.
        var iva = await ResolucionIva.ResolverAsync(_resolverIva, empresaId, codigoIva, ct: ct).ConfigureAwait(false);
        if (iva.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(iva.Error);
        }

        var gasto = Gasto.RegistrarConTipo(empresaId, comando.ProveedorId, proveedorTexto, comando.Concepto, fecha, comando.BaseImponible, iva.Valor.Codigo, iva.Valor.Porcentaje, porcentajeIrpf ?? 0m, _reloj);
        if (gasto.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(gasto.Error);
        }

        var factura = gasto.Valor.EstablecerFacturaProveedor(comando.NumeroFacturaProveedor, proveedorNif);
        if (factura.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(factura.Error);
        }

        var clave = gasto.Valor.EstablecerClaveRetencion(claveRetencion);
        if (clave.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(clave.Error);
        }

        // La actividad se hereda del proveedor, salvo que se indique una en el comando (el acceso del
        // usuario a esa actividad lo valida la capa de API antes de llegar aquí).
        gasto.Valor.EstablecerActividad(comando.ActividadNegocioId ?? actividadNegocioId);
        gasto.Valor.EstablecerCentroCoste(comando.CentroCosteId);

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

        _encolarSalida.Contabilizacion(empresaId, new DocumentoContabilizable(
            SentidoContable.Compra, OrigenesContabilizacion.Gasto, g.Id, GastoDto.Referencia(g.NumeroFacturaProveedor, g.Concepto), g.ProveedorId, g.ProveedorTexto ?? g.Concepto,
            g.Fecha, g.BaseImponible, g.CodigoIva, g.CuotaIva, g.PorcentajeIrpf, g.RetencionIrpf, g.Total, TipoTercero: tipoTercero,
            BaseReconocidaPendiente: comando.BaseReconocidaPendiente));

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
                await _pagos.RegistrarPagoTotalAsync(empresaId, g.Id, g.Total, g.Fecha, ct).ConfigureAwait(false);
            }
        }

        return Resultado.Ok(GastoDto.Desde(g) with { AvisoRiesgo = avisoRiesgo });
    }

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

    public ObtenerGasto(IConsultaGastos consulta) => _consulta = consulta;

    public async Task<Resultado<GastoDto>> EjecutarAsync(Guid gastoId, CancellationToken ct = default)
    {
        var gasto = await _consulta.ObtenerAsync(gastoId, ct).ConfigureAwait(false);
        return gasto is null
            ? Resultado.Fallo<GastoDto>(Error.NoEncontrado("gasto.no_encontrado", "El gasto no existe."))
            : Resultado.Ok(gasto);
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

    public AplicadorResolucionGastos(
        IRepositorioGastos gastos,
        IUnidadDeTrabajoGastos unidadDeTrabajo,
        EncolarSalidaGastos encolarSalida,
        DespacharSalidaGastos despacharSalida,
        IConsultaProveedores proveedores,
        IReloj reloj)
    {
        _gastos = gastos;
        _unidadDeTrabajo = unidadDeTrabajo;
        _encolarSalida = encolarSalida;
        _despacharSalida = despacharSalida;
        _proveedores = proveedores;
        _reloj = reloj;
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

        // Ahora sí es efectivo: se contabiliza (en la misma transacción que el cambio de estado).
        string? tipoTercero = null;
        if (gasto.ProveedorId is { } pid)
        {
            var proveedor = await _proveedores.ObtenerAsync(pid, ct).ConfigureAwait(false);
            tipoTercero = proveedor?.Tipo;
        }

        _encolarSalida.Contabilizacion(empresaId, new DocumentoContabilizable(
            SentidoContable.Compra, OrigenesContabilizacion.Gasto, gasto.Id, GastoDto.Referencia(gasto.NumeroFacturaProveedor, gasto.Concepto), gasto.ProveedorId, gasto.ProveedorTexto ?? gasto.Concepto,
            gasto.Fecha, gasto.BaseImponible, gasto.CodigoIva, gasto.CuotaIva, gasto.PorcentajeIrpf, gasto.RetencionIrpf, gasto.Total, TipoTercero: tipoTercero));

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
    string? NumeroFacturaProveedor = null, string? ProveedorNif = null, string? ClaveRetencion = null);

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

/// <summary>Caso de uso: modificar los datos no contables de un gasto (concepto, fecha, proveedor).</summary>
public sealed class ModificarGasto
{
    private readonly IRepositorioGastos _gastos;
    private readonly IConsultaProveedores _proveedores;
    private readonly IUnidadDeTrabajoGastos _unidad;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly IReloj _reloj;

    public ModificarGasto(IRepositorioGastos gastos, IConsultaProveedores proveedores, IUnidadDeTrabajoGastos unidad, ControlBloqueosTercero bloqueos, IReloj reloj)
    {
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
        }

        var r = gasto.Modificar(comando.Concepto, comando.Fecha, comando.ProveedorId, proveedorTexto, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(r.Error);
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

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(GastoDto.Desde(gasto));
    }
}
