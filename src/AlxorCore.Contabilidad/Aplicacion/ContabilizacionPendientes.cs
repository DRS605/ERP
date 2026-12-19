using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Contabilidad.Aplicacion;

/// <summary>Vista de un documento pendiente de contabilizar (panel del contable).</summary>
public sealed record DocumentoPendienteDto(
    Guid Id, string Sentido, string OrigenTipo, Guid OrigenId, string Referencia,
    Guid? TerceroId, string TerceroNombre, DateOnly FechaDocumento, DateOnly FechaRegistro,
    decimal BaseImponible, decimal CuotaIva, decimal RetencionIrpf, decimal Total,
    string? Familia, string? TipoTercero, string Estado, Guid? AsientoId,
    decimal CuotaRecargo = 0m, string? UltimoError = null)
{
    public static DocumentoPendienteDto Desde(DocumentoPendiente d) => new(
        d.Id, d.Sentido.ToString(), d.OrigenTipo, d.OrigenId, d.Referencia, d.TerceroId, d.TerceroNombre,
        d.FechaDocumento, d.FechaRegistro, d.BaseImponible, d.CuotaIva, d.RetencionIrpf, d.Total,
        d.Familia, d.TipoTercero, d.Estado.ToString(), d.AsientoId, d.CuotaRecargo, d.UltimoError);
}

/// <summary>Un documento del lote que no se pudo contabilizar y por qué.</summary>
public sealed record ErrorContabilizacion(Guid Id, string Referencia, string Codigo, string Mensaje);

/// <summary>
/// Resultado de contabilizar un lote: cuántos se contabilizaron y cuáles no (con el motivo). Un
/// documento que falla no impide contabilizar los demás.
/// </summary>
public sealed record ResultadoLoteContabilizacion(int Contabilizados, IReadOnlyList<ErrorContabilizacion> Errores);

/// <summary>Repositorio de la cola de documentos pendientes de contabilizar.</summary>
public interface IRepositorioDocumentosPendientes
{
    void Agregar(DocumentoPendiente documento);
    Task<DocumentoPendiente?> ObtenerAsync(Guid id, CancellationToken ct = default);

    /// <summary>¿Ya existe un pendiente para este documento de origen? (idempotencia de la cola/outbox).</summary>
    Task<bool> ExistePorOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default);

    /// <summary>El documento pendiente de un origen concreto (para revertir su contabilización al anularlo).</summary>
    Task<DocumentoPendiente?> ObtenerPorOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default);
    Task<IReadOnlyList<DocumentoPendiente>> ListarPendientesAsync(Guid empresaId, CancellationToken ct = default);
    Task<IReadOnlyList<DocumentoPendiente>> ListarAsync(Guid empresaId, CancellationToken ct = default);
}

/// <summary>
/// Resuelve la cuenta de resultado (ingreso 7xx en ventas, gasto 6xx en compras) según la familia
/// del artículo y el tipo de tercero. Implementación básica devuelve la cuenta genérica; el módulo
/// de reglas la sustituye por una que aplica las reglas configuradas.
/// </summary>
public interface IResolverCuentas
{
    Task<string> CuentaResultadoAsync(Guid empresaId, SentidoContable sentido, string? familia, string? tipoTercero, CancellationToken ct = default);
}

/// <summary>Resolutor básico: cuenta genérica de ingresos/gastos, sin reglas.</summary>
public sealed class ResolverCuentasBasico : IResolverCuentas
{
    public Task<string> CuentaResultadoAsync(Guid empresaId, SentidoContable sentido, string? familia, string? tipoTercero, CancellationToken ct = default)
        => Task.FromResult(sentido == SentidoContable.Venta ? PlanBasico.CuentaVentas : PlanBasico.CuentaCompras);
}

/// <summary>Construye y guarda el asiento de partida doble de un documento pendiente.</summary>
public sealed class PosterDocumento
{
    private readonly IRepositorioAsientos _asientos;
    private readonly IRepositorioCuentas _cuentas;
    private readonly IResolverCuentas _resolver;
    private readonly IRepositorioConfigContabilidad _config;
    private readonly IUnidadDeTrabajoContabilidad _unidad;
    private readonly IReloj _reloj;

    public PosterDocumento(IRepositorioAsientos asientos, IRepositorioCuentas cuentas, IResolverCuentas resolver, IRepositorioConfigContabilidad config, IUnidadDeTrabajoContabilidad unidad, IReloj reloj)
    {
        _asientos = asientos; _cuentas = cuentas; _resolver = resolver; _config = config; _unidad = unidad; _reloj = reloj;
    }

    /// <summary>Genera el asiento del documento con su fecha de registro. No guarda (lo hace el llamador).</summary>
    public async Task<Resultado<Asiento>> ConstruirAsync(DocumentoPendiente doc, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(doc);

        // No se contabiliza un documento dentro de un periodo cerrado: queda pendiente hasta que se
        // reabra el periodo o se ajuste su fecha de registro a un periodo abierto.
        var periodo = await GuardaPeriodo.VerificarAsync(doc.EmpresaId, doc.FechaRegistro, _config, ct).ConfigureAwait(false);
        if (periodo.EsFallo)
        {
            return Resultado.Fallo<Asiento>(periodo.Error);
        }

        var cuentaResultado = await _resolver.CuentaResultadoAsync(doc.EmpresaId, doc.Sentido, doc.Familia, doc.TipoTercero, ct).ConfigureAwait(false);
        var concepto = doc.Referencia + (string.IsNullOrWhiteSpace(doc.TerceroNombre) ? "" : " · " + doc.TerceroNombre);

        // Cuenta del tercero: su subcuenta individual si la tiene asignada; si no, la raíz genérica
        // (430 clientes / 400 proveedores). Así el mayor y el balance muestran el saldo por tercero.
        var cuentaGenerica = doc.Sentido == SentidoContable.Venta ? PlanBasico.CuentaClientes : PlanBasico.CuentaProveedores;
        var cuentaTercero = cuentaGenerica;
        if (doc.TerceroId is Guid terceroId)
        {
            var sub = await _cuentas.ObtenerPorTerceroAsync(doc.EmpresaId, terceroId, ct).ConfigureAwait(false);
            if (sub is not null)
            {
                cuentaTercero = sub.Codigo;
            }
        }

        var lineas = doc.Sentido == SentidoContable.Venta
            ? LineasVenta(doc, cuentaResultado, cuentaTercero, concepto)
            : LineasCompra(doc, cuentaResultado, cuentaTercero, concepto);

        await SembradorPlan.AsegurarAsync(doc.EmpresaId, _cuentas, ct).ConfigureAwait(false);
        var ejercicio = doc.FechaRegistro.Year;
        var numero = await _asientos.SiguienteNumeroAsync(doc.EmpresaId, ejercicio, ct).ConfigureAwait(false);
        var origen = doc.Sentido == SentidoContable.Venta ? "Venta" : "Compra";
        return Asiento.Crear(doc.EmpresaId, ejercicio, numero, doc.FechaRegistro, concepto, origen, lineas, _reloj);
    }

    public void Agregar(Asiento asiento) => _asientos.Agregar(asiento);

    public Task GuardarAsync(CancellationToken ct) => _unidad.GuardarCambiosAsync(ct);

    private static List<LineaAsiento> LineasVenta(DocumentoPendiente d, string cuentaIngreso, string cuentaCliente, string concepto)
    {
        // Albarán de venta contabilizado (devengo anticipado): Debe 4309 «facturas pendientes de
        // formalizar» / Haber ingreso, por la base, sin IVA ni cuenta de cliente.
        if (d.OrigenTipo == OrigenesContabilizacion.AlbaranVenta)
        {
            return new List<LineaAsiento>
            {
                new(PlanBasico.CuentaClientesPendienteFacturar, d.BaseImponible, 0m, concepto),
                new(cuentaIngreso, 0m, d.BaseImponible, concepto),
            };
        }

        // Factura. Debe: cliente (total a cobrar) + retención soportada. Haber: 4309 (base ya reconocida
        // en albaranes), ingreso (base restante), IVA repercutido y recargo de equivalencia repercutido.
        // Los importes pueden ser negativos (rectificativa que rebaja la factura: se contabiliza la
        // diferencia): cada apunte negativo pasa a la columna contraria, y el asiento sigue cuadrando.
        var lineas = new List<LineaAsiento> { new(cuentaCliente, d.Total, 0m, concepto) };
        if (d.RetencionIrpf != 0m)
        {
            lineas.Add(new LineaAsiento(PlanBasico.CuentaRetencionVenta, d.RetencionIrpf, 0m, "Retención IRPF"));
        }

        var pendiente = d.BaseImponible > 0m ? Math.Clamp(d.BaseReconocidaPendiente, 0m, d.BaseImponible) : 0m;
        if (pendiente > 0m)
        {
            lineas.Add(new LineaAsiento(PlanBasico.CuentaClientesPendienteFacturar, 0m, pendiente, "Regulariza facturas pendientes de formalizar"));
        }

        var ingreso = d.BaseImponible - pendiente;
        if (ingreso != 0m)
        {
            lineas.Add(new LineaAsiento(cuentaIngreso, 0m, ingreso, concepto));
        }

        if (d.CuotaIva != 0m)
        {
            lineas.Add(new LineaAsiento(PlanBasico.CuentaIvaRepercutido, 0m, d.CuotaIva, "IVA repercutido"));
        }

        if (d.CuotaRecargo != 0m)
        {
            lineas.Add(new LineaAsiento(PlanBasico.CuentaRecargoRepercutido, 0m, d.CuotaRecargo, "Recargo de equivalencia repercutido"));
        }

        return Normalizar(lineas);
    }

    /// <summary>
    /// Pasa a la columna contraria los apuntes con importe negativo (un debe de −10 es un haber de 10) y
    /// quita los que quedan a cero. El asiento cuadra igual: la suma de cada lado cambia en lo mismo.
    /// </summary>
    public static List<LineaAsiento> Normalizar(IEnumerable<LineaAsiento> lineas) =>
        lineas
            .Select(l => l.Debe < 0m || l.Haber < 0m
                ? l with { Debe = Math.Max(l.Debe, 0m) - Math.Min(l.Haber, 0m), Haber = Math.Max(l.Haber, 0m) - Math.Min(l.Debe, 0m) }
                : l)
            .Where(l => l.Debe != 0m || l.Haber != 0m)
            .ToList();

    private static List<LineaAsiento> LineasCompra(DocumentoPendiente d, string cuentaGasto, string cuentaProveedor, string concepto)
    {
        // Albarán de compra contabilizado (devengo anticipado): Debe gasto / Haber 4009 «proveedores,
        // facturas pendientes de recibir», por la base, sin IVA ni cuenta de proveedor.
        if (d.OrigenTipo == OrigenesContabilizacion.AlbaranCompra)
        {
            return new List<LineaAsiento>
            {
                new(cuentaGasto, d.BaseImponible, 0m, concepto),
                new(PlanBasico.CuentaProveedoresPendienteRecibir, 0m, d.BaseImponible, concepto),
            };
        }

        // Factura. Debe: 4009 (base ya recibida en albaranes), gasto (base restante) e IVA soportado.
        // Haber: retención + proveedores (total).
        var pendiente = Math.Clamp(d.BaseReconocidaPendiente, 0m, d.BaseImponible);
        var lineas = new List<LineaAsiento>();
        if (pendiente > 0m)
        {
            lineas.Add(new LineaAsiento(PlanBasico.CuentaProveedoresPendienteRecibir, pendiente, 0m, "Regulariza facturas pendientes de recibir"));
        }

        var gasto = d.BaseImponible - pendiente;
        if (gasto > 0m)
        {
            lineas.Add(new LineaAsiento(cuentaGasto, gasto, 0m, concepto));
        }

        if (d.CuotaIva > 0m)
        {
            lineas.Add(new LineaAsiento(PlanBasico.CuentaIvaSoportado, d.CuotaIva, 0m, "IVA soportado"));
        }

        if (d.RetencionIrpf > 0m)
        {
            lineas.Add(new LineaAsiento(PlanBasico.CuentaRetencion, 0m, d.RetencionIrpf, "Retención IRPF"));
        }

        lineas.Add(new LineaAsiento(cuentaProveedor, 0m, d.Total, concepto));
        return lineas;
    }
}

/// <summary>
/// Encola un documento contabilizable. Lo deja <b>pendiente</b>; si la empresa tiene activada la
/// contabilización automática, genera su asiento en el acto. Implementa el puerto compartido.
/// </summary>
public sealed class EncolarDocumento : IColaContabilizacion
{
    private readonly IRepositorioDocumentosPendientes _pendientes;
    private readonly IRepositorioConfigContabilidad _config;
    private readonly PosterDocumento _poster;
    private readonly IUnidadDeTrabajoContabilidad _unidad;
    private readonly IReloj _reloj;

    public EncolarDocumento(IRepositorioDocumentosPendientes pendientes, IRepositorioConfigContabilidad config, PosterDocumento poster, IUnidadDeTrabajoContabilidad unidad, IReloj reloj)
    {
        _pendientes = pendientes; _config = config; _poster = poster; _unidad = unidad; _reloj = reloj;
    }

    public async Task EncolarAsync(Guid empresaId, DocumentoContabilizable documento, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(documento);

        // La cola de contabilización (partida doble) solo aplica en modo Completo. En modo Simple la
        // empresa solo lleva Libro de IVA (el gasto/factura ya lo alimentan): no hay asientos ni panel.
        var config = await _config.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if ((config?.Modo ?? ModoContabilidad.Simple) != ModoContabilidad.Completo)
        {
            return;
        }

        // Contabilización del albarán (devengo anticipado): solo si la empresa lo tiene activado. Si no,
        // el albarán no genera asiento y la factura contabiliza el ingreso como siempre (sin tocar 4309).
        var contabilizarAlbaranes = config?.ContabilizarAlbaranes == true;
        var esAlbaran = documento.OrigenTipo is OrigenesContabilizacion.AlbaranVenta or OrigenesContabilizacion.AlbaranCompra;
        if (esAlbaran && !contabilizarAlbaranes)
        {
            return;
        }

        if (!contabilizarAlbaranes && documento.BaseReconocidaPendiente != 0m)
        {
            documento = documento with { BaseReconocidaPendiente = 0m };
        }

        // Idempotencia: si este documento de origen ya se encoló, no lo dupliques (la bandeja de salida
        // garantiza entrega «al menos una vez», así que el mismo mensaje puede reintentarse).
        if (await _pendientes.ExistePorOrigenAsync(empresaId, documento.OrigenTipo, documento.OrigenId, ct).ConfigureAwait(false))
        {
            return;
        }

        var pendiente = DocumentoPendiente.Crear(empresaId, documento, _reloj.AhoraUtc);
        _pendientes.Agregar(pendiente);

        if (config?.ContabilizacionAutomatica == true)
        {
            var asiento = await _poster.ConstruirAsync(pendiente, ct).ConfigureAwait(false);
            if (asiento.EsCorrecto)
            {
                _poster.Agregar(asiento.Valor);
                pendiente.MarcarContabilizado(asiento.Valor.Id);
            }
            else
            {
                // Queda pendiente con el motivo a la vista del contable (periodo cerrado, descuadre…).
                pendiente.RegistrarError(asiento.Error.Mensaje);
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }
}

/// <summary>Configuración contable de la empresa: modo, contabilización automática y longitud de subcuenta.</summary>
public sealed record ConfigContabilidadDto(
    string Modo,
    bool ContabilizacionAutomatica,
    int LongitudSubcuenta,
    bool PermitirAsientosDescuadrados,
    string RaizClientes,
    string RaizProveedores,
    string RaizAcreedores,
    string RaizTrabajadores,
    bool ContabilizarAlbaranes = false);

/// <summary>Lee la configuración contable de la empresa (por defecto: Simple, sin automática).</summary>
public sealed class ObtenerConfigContabilidad
{
    private readonly IRepositorioConfigContabilidad _config;
    public ObtenerConfigContabilidad(IRepositorioConfigContabilidad config) => _config = config;

    public async Task<ConfigContabilidadDto> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var c = await _config.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        return new ConfigContabilidadDto(
            (c?.Modo ?? ModoContabilidad.Simple).ToString(),
            c?.ContabilizacionAutomatica ?? false,
            c?.LongitudSubcuenta ?? ConfiguracionContabilidad.LongitudSubcuentaDefecto,
            c?.PermitirAsientosDescuadrados ?? false,
            SubcuentasTerceros.RaizDe(c, TipoTerceroContable.Cliente),
            SubcuentasTerceros.RaizDe(c, TipoTerceroContable.Proveedor),
            SubcuentasTerceros.RaizDe(c, TipoTerceroContable.Acreedor),
            SubcuentasTerceros.RaizDe(c, TipoTerceroContable.Trabajador),
            c?.ContabilizarAlbaranes ?? false);
    }
}

/// <summary>Datos para personalizar las raíces contables de los tipos de tercero.</summary>
public sealed record RaicesTerceroComando(string? Clientes, string? Proveedores, string? Acreedores, string? Trabajadores);

/// <summary>
/// Personaliza las raíces contables de cliente/proveedor/acreedor/trabajador de la empresa. Cada raíz
/// debe empezar por su raíz estándar del PGC (430/400/410/465) para no romper los informes. No se permite
/// cambiar la raíz de un tipo que ya tiene subcuentas individuales asignadas (evita dejarlas huérfanas):
/// es una decisión de implantación, antes de operar.
/// </summary>
public sealed class CambiarRaicesTercero
{
    private readonly IRepositorioConfigContabilidad _config;
    private readonly IRepositorioCuentas _cuentas;
    private readonly IUnidadDeTrabajoContabilidad _unidad;

    public CambiarRaicesTercero(IRepositorioConfigContabilidad config, IRepositorioCuentas cuentas, IUnidadDeTrabajoContabilidad unidad)
    {
        _config = config;
        _cuentas = cuentas;
        _unidad = unidad;
    }

    public async Task<Resultado<ConfigContabilidadDto>> EjecutarAsync(Guid empresaId, RaicesTerceroComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var config = await _config.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        var nueva = config is null;
        config ??= new ConfiguracionContabilidad(empresaId, ModoContabilidad.Simple);

        // Guard: una raíz no se cambia si ya hay subcuentas individuales de ese tipo (quedarían huérfanas).
        var cambios = new (TipoTerceroContable Tipo, string? Nuevo)[]
        {
            (TipoTerceroContable.Cliente, comando.Clientes),
            (TipoTerceroContable.Proveedor, comando.Proveedores),
            (TipoTerceroContable.Acreedor, comando.Acreedores),
            (TipoTerceroContable.Trabajador, comando.Trabajadores),
        };
        foreach (var (tipo, nuevo) in cambios)
        {
            var efectivaActual = SubcuentasTerceros.RaizDe(config, tipo);
            var efectivaNueva = string.IsNullOrWhiteSpace(nuevo) || nuevo!.Trim() == SubcuentasTerceros.Raiz(tipo)
                ? SubcuentasTerceros.Raiz(tipo)
                : nuevo!.Trim();
            if (efectivaNueva != efectivaActual)
            {
                var subcuentas = await _cuentas.SubcuentasPorTipoAsync(empresaId, tipo.ToString(), ct).ConfigureAwait(false);
                if (subcuentas.Count > 0)
                {
                    return Resultado.Fallo<ConfigContabilidadDto>(Error.Conflicto(
                        "contabilidad.raiz_en_uso",
                        $"No se puede cambiar la raíz de {tipo.ToString().ToLowerInvariant()}: ya hay subcuentas individuales asignadas. Es un ajuste de implantación."));
                }
            }
        }

        var resultado = config.CambiarRaices(
            (comando.Clientes, SubcuentasTerceros.Raiz(TipoTerceroContable.Cliente)),
            (comando.Proveedores, SubcuentasTerceros.Raiz(TipoTerceroContable.Proveedor)),
            (comando.Acreedores, SubcuentasTerceros.Raiz(TipoTerceroContable.Acreedor)),
            (comando.Trabajadores, SubcuentasTerceros.Raiz(TipoTerceroContable.Trabajador)));
        if (resultado.EsFallo)
        {
            return Resultado.Fallo<ConfigContabilidadDto>(resultado.Error);
        }

        if (nueva)
        {
            _config.Agregar(config);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new ConfigContabilidadDto(
            config.Modo.ToString(),
            config.ContabilizacionAutomatica,
            config.LongitudSubcuenta,
            config.PermitirAsientosDescuadrados,
            SubcuentasTerceros.RaizDe(config, TipoTerceroContable.Cliente),
            SubcuentasTerceros.RaizDe(config, TipoTerceroContable.Proveedor),
            SubcuentasTerceros.RaizDe(config, TipoTerceroContable.Acreedor),
            SubcuentasTerceros.RaizDe(config, TipoTerceroContable.Trabajador),
            config.ContabilizarAlbaranes));
    }
}

/// <summary>Activa o desactiva los asientos descuadrados en la entrada manual.</summary>
public sealed class CambiarPermitirDescuadres
{
    private readonly IRepositorioConfigContabilidad _config;
    private readonly IUnidadDeTrabajoContabilidad _unidad;

    public CambiarPermitirDescuadres(IRepositorioConfigContabilidad config, IUnidadDeTrabajoContabilidad unidad)
    {
        _config = config;
        _unidad = unidad;
    }

    public async Task EjecutarAsync(Guid empresaId, bool permitir, CancellationToken ct = default)
    {
        var config = await _config.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (config is null)
        {
            config = new ConfiguracionContabilidad(empresaId, ModoContabilidad.Simple);
            config.CambiarPermitirDescuadres(permitir);
            _config.Agregar(config);
        }
        else
        {
            config.CambiarPermitirDescuadres(permitir);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }
}

/// <summary>Cambia la longitud de las subcuentas de tercero de la empresa.</summary>
public sealed class CambiarLongitudSubcuenta
{
    private readonly IRepositorioConfigContabilidad _config;
    private readonly IUnidadDeTrabajoContabilidad _unidad;

    public CambiarLongitudSubcuenta(IRepositorioConfigContabilidad config, IUnidadDeTrabajoContabilidad unidad)
    {
        _config = config;
        _unidad = unidad;
    }

    public async Task<int> EjecutarAsync(Guid empresaId, int longitud, CancellationToken ct = default)
    {
        var config = await _config.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (config is null)
        {
            config = new ConfiguracionContabilidad(empresaId, ModoContabilidad.Simple);
            config.CambiarLongitudSubcuenta(longitud);
            _config.Agregar(config);
        }
        else
        {
            config.CambiarLongitudSubcuenta(longitud);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return config.LongitudSubcuenta;
    }
}

/// <summary>Activa o desactiva la contabilización automática de la empresa.</summary>
public sealed class CambiarContabilizacionAutomatica
{
    private readonly IRepositorioConfigContabilidad _config;
    private readonly IUnidadDeTrabajoContabilidad _unidad;

    public CambiarContabilizacionAutomatica(IRepositorioConfigContabilidad config, IUnidadDeTrabajoContabilidad unidad)
    {
        _config = config; _unidad = unidad;
    }

    public async Task EjecutarAsync(Guid empresaId, bool automatica, CancellationToken ct = default)
    {
        var config = await _config.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (config is null)
        {
            config = new ConfiguracionContabilidad(empresaId, ModoContabilidad.Simple);
            config.CambiarContabilizacionAutomatica(automatica);
            _config.Agregar(config);
        }
        else
        {
            config.CambiarContabilizacionAutomatica(automatica);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }
}

/// <summary>Activa o desactiva la contabilización del albarán de venta (devengo anticipado vía 4309).</summary>
public sealed class CambiarContabilizarAlbaranes
{
    private readonly IRepositorioConfigContabilidad _config;
    private readonly IUnidadDeTrabajoContabilidad _unidad;

    public CambiarContabilizarAlbaranes(IRepositorioConfigContabilidad config, IUnidadDeTrabajoContabilidad unidad)
    {
        _config = config; _unidad = unidad;
    }

    public async Task EjecutarAsync(Guid empresaId, bool contabilizar, CancellationToken ct = default)
    {
        var config = await _config.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (config is null)
        {
            config = new ConfiguracionContabilidad(empresaId, ModoContabilidad.Simple);
            config.CambiarContabilizarAlbaranes(contabilizar);
            _config.Agregar(config);
        }
        else
        {
            config.CambiarContabilizarAlbaranes(contabilizar);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }
}

/// <summary>Estado del bloqueo contable: hasta qué fecha (inclusive) está cerrado el periodo; null = sin bloqueo.</summary>
public sealed record BloqueoContableDto(DateOnly? FechaBloqueo, DateTimeOffset? ActualizadoEn);

/// <summary>Lee el bloqueo de periodos contables de la empresa.</summary>
public sealed class ObtenerBloqueoContable
{
    private readonly IRepositorioConfigContabilidad _config;
    public ObtenerBloqueoContable(IRepositorioConfigContabilidad config) => _config = config;

    public async Task<BloqueoContableDto> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var c = await _config.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        return new BloqueoContableDto(c?.FechaBloqueo, c?.BloqueoActualizadoEn);
    }
}

/// <summary>
/// Fija o retira la fecha de bloqueo contable (cerrar/reabrir periodos). Avanzar la fecha cierra más
/// meses; retirarla (null) o retrocederla reabre periodos. Es una acción de administrador y queda en
/// el registro de auditoría.
/// </summary>
public sealed class EstablecerBloqueoContable
{
    private readonly IRepositorioConfigContabilidad _config;
    private readonly IUnidadDeTrabajoContabilidad _unidad;
    private readonly IReloj _reloj;

    public EstablecerBloqueoContable(IRepositorioConfigContabilidad config, IUnidadDeTrabajoContabilidad unidad, IReloj reloj)
    {
        _config = config; _unidad = unidad; _reloj = reloj;
    }

    public async Task<BloqueoContableDto> EjecutarAsync(Guid empresaId, DateOnly? fecha, CancellationToken ct = default)
    {
        var config = await _config.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (config is null)
        {
            config = new ConfiguracionContabilidad(empresaId, ModoContabilidad.Simple);
            config.EstablecerBloqueo(fecha, _reloj);
            _config.Agregar(config);
        }
        else
        {
            config.EstablecerBloqueo(fecha, _reloj);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return new BloqueoContableDto(config.FechaBloqueo, config.BloqueoActualizadoEn);
    }
}

/// <summary>Lista los documentos pendientes de contabilizar (panel del contable).</summary>
public sealed class ListarPendientesContabilizar
{
    private readonly IRepositorioDocumentosPendientes _pendientes;
    public ListarPendientesContabilizar(IRepositorioDocumentosPendientes pendientes) => _pendientes = pendientes;

    public async Task<IReadOnlyList<DocumentoPendienteDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var lista = await _pendientes.ListarPendientesAsync(empresaId, ct).ConfigureAwait(false);
        return lista.Select(DocumentoPendienteDto.Desde).ToList();
    }
}

/// <summary>Cambia la fecha de registro de un documento pendiente (típico en facturas recibidas).</summary>
public sealed class CambiarFechaRegistro
{
    private readonly IRepositorioDocumentosPendientes _pendientes;
    private readonly IUnidadDeTrabajoContabilidad _unidad;

    public CambiarFechaRegistro(IRepositorioDocumentosPendientes pendientes, IUnidadDeTrabajoContabilidad unidad)
    {
        _pendientes = pendientes; _unidad = unidad;
    }

    public async Task<Resultado> EjecutarAsync(Guid id, DateOnly fecha, CancellationToken ct = default)
    {
        var doc = await _pendientes.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (doc is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("pendiente.no_encontrado", "No se encontró el documento pendiente."));
        }

        var r = doc.CambiarFechaRegistro(fecha);
        if (r.EsFallo)
        {
            return r;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>
/// Contabiliza uno o varios documentos pendientes (genera su asiento con la fecha de registro). Es
/// tolerante: un documento que no se puede contabilizar (periodo cerrado, asiento descuadrado…) se
/// queda pendiente con su motivo y los demás se contabilizan igualmente.
/// </summary>
public sealed class ContabilizarPendientes
{
    private readonly IRepositorioDocumentosPendientes _pendientes;
    private readonly PosterDocumento _poster;
    private readonly IUnidadDeTrabajoContabilidad _unidad;

    public ContabilizarPendientes(IRepositorioDocumentosPendientes pendientes, PosterDocumento poster, IUnidadDeTrabajoContabilidad unidad)
    {
        _pendientes = pendientes; _poster = poster; _unidad = unidad;
    }

    public async Task<ResultadoLoteContabilizacion> EjecutarAsync(Guid empresaId, IReadOnlyList<Guid> ids, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var contabilizados = 0;
        var errores = new List<ErrorContabilizacion>();
        foreach (var id in ids.Distinct())
        {
            var doc = await _pendientes.ObtenerAsync(id, ct).ConfigureAwait(false);
            if (doc is null || doc.EmpresaId != empresaId || doc.Estado != EstadoContabilizacion.Pendiente)
            {
                continue;
            }

            var asiento = await _poster.ConstruirAsync(doc, ct).ConfigureAwait(false);
            if (asiento.EsFallo)
            {
                doc.RegistrarError(asiento.Error.Mensaje);
                errores.Add(new ErrorContabilizacion(doc.Id, doc.Referencia, asiento.Error.Codigo, asiento.Error.Mensaje));
                continue;
            }

            _poster.Agregar(asiento.Valor);
            doc.MarcarContabilizado(asiento.Valor.Id);
            contabilizados++;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return new ResultadoLoteContabilizacion(contabilizados, errores);
    }
}
