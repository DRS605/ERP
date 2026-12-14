using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Gastos.Aplicacion;

/// <summary>Vista de un gasto.</summary>
public sealed record GastoDto(
    Guid Id, Guid? ProveedorId, string? ProveedorTexto, string Concepto, DateOnly Fecha,
    decimal BaseImponible, string CodigoIva, decimal PorcentajeIva, decimal CuotaIva,
    decimal PorcentajeIrpf, decimal RetencionIrpf, decimal Total, string Estado, string? AvisoRiesgo = null,
    Guid? ActividadNegocioId = null, Guid? CentroCosteId = null)
{
    public static GastoDto Desde(Gasto g) => new(
        g.Id, g.ProveedorId, g.ProveedorTexto, g.Concepto, g.Fecha, g.BaseImponible, g.CodigoIva, g.PorcentajeIva, g.CuotaIva,
        g.PorcentajeIrpf, g.RetencionIrpf, g.Total, g.Estado.ToString(), ActividadNegocioId: g.ActividadNegocioId, CentroCosteId: g.CentroCosteId);
}

/// <summary>Repositorio de gastos (escritura).</summary>
public interface IRepositorioGastos
{
    Task<Gasto?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    void Agregar(Gasto gasto);
}

/// <summary>
/// Filtros de búsqueda de gastos en servidor (todos opcionales). <paramref name="Texto"/> busca en el
/// concepto y en el texto libre del proveedor.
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

    /// <summary>Suma de gastos (no anulados) por centro de coste en un periodo, para el informe analítico.</summary>
    Task<IReadOnlyList<TotalCentroGasto>> TotalesPorCentroAsync(Guid empresaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default);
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
    decimal PorcentajeIrpf = 0m,
    DateOnly? Fecha = null,
    Guid? FormaPagoId = null,
    Guid? ActividadNegocioId = null,
    Guid? CentroCosteId = null);

/// <summary>Caso de uso: registrar un gasto. Si se indica un proveedor, se copia su nombre.</summary>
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
        IReloj reloj,
        IResolverIvaBasico? resolverIva = null)
    {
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
        if (comando.ProveedorId is { } provId)
        {
            var proveedor = await _proveedores.ObtenerAsync(provId, ct).ConfigureAwait(false);
            if (proveedor is null)
            {
                return Resultado.Fallo<GastoDto>(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
            }

            proveedorTexto = proveedor.Nombre;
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
        var iva = await ResolucionIva.ResolverAsync(_resolverIva, empresaId, comando.CodigoIva, ct: ct).ConfigureAwait(false);
        if (iva.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(iva.Error);
        }

        var gasto = Gasto.RegistrarConTipo(empresaId, comando.ProveedorId, proveedorTexto, comando.Concepto, fecha, comando.BaseImponible, iva.Valor.Codigo, iva.Valor.Porcentaje, comando.PorcentajeIrpf, _reloj);
        if (gasto.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(gasto.Error);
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
            SentidoContable.Compra, "Gasto", g.Id, g.Concepto, g.ProveedorId, g.ProveedorTexto ?? g.Concepto,
            g.Fecha, g.BaseImponible, g.CodigoIva, g.CuotaIva, g.PorcentajeIrpf, g.RetencionIrpf, g.Total, TipoTercero: tipoTercero));

        _gastos.Agregar(g);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _despacharSalida.EjecutarAsync(ct: ct).ConfigureAwait(false);

        // Forma de pago «ya pagada»: registra el pago total en el acto (no genera vencimiento abierto).
        if (formaPago?.RegistrarPagoAutomatico == true)
        {
            await _pagos.RegistrarPagoTotalAsync(empresaId, g.Id, g.Total, g.Fecha, ct).ConfigureAwait(false);
        }

        return Resultado.Ok(GastoDto.Desde(g) with { AvisoRiesgo = avisoRiesgo });
    }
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
            SentidoContable.Compra, "Gasto", gasto.Id, gasto.Concepto, gasto.ProveedorId, gasto.ProveedorTexto ?? gasto.Concepto,
            gasto.Fecha, gasto.BaseImponible, gasto.CodigoIva, gasto.CuotaIva, gasto.PorcentajeIrpf, gasto.RetencionIrpf, gasto.Total, TipoTercero: tipoTercero));

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _despacharSalida.EjecutarAsync(ct: ct).ConfigureAwait(false);
    }
}
