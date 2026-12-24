using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Condiciones de un tercero (cliente/proveedor) en la empresa activa.</summary>
/// <param name="Personalizadas">Si el tercero tiene condiciones propias en esta empresa (si no, todo vale lo de su ficha).</param>
public sealed record CondicionesTerceroDto(
    Guid TerceroId,
    TipoTercero Tipo,
    Guid? FormaPagoId,
    int DiasVencimiento,
    IReadOnlyList<int> DiasPago,
    Guid? CuentaBancariaSujetoId,
    Guid? CuentaBancariaEmpresaId,
    string? CuentaGasto,
    bool Personalizadas,
    Guid? TarifaId = null)
{
    public static CondicionesTerceroDto Desde(CondicionesTerceroEmpresa c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return new(c.TerceroId, c.Tipo, c.FormaPagoId, c.DiasVencimiento, c.DiasPago, c.CuentaBancariaSujetoId, c.CuentaBancariaEmpresaId, c.CuentaGasto, true, c.TarifaId);
    }

    /// <summary>Condiciones vacías (cuando el tercero aún no tiene overlay en esta empresa).</summary>
    public static CondicionesTerceroDto Vacias(TipoTercero tipo, Guid terceroId) =>
        new(terceroId, tipo, null, 0, [], null, null, null, false);
}

/// <summary>Datos para fijar las condiciones de un tercero en la empresa activa.</summary>
/// <param name="DiasPago">Días de pago del mes (hasta tres; los 0 se ignoran).</param>
/// <param name="CuentaBancariaSujetoId">Una cuenta de la pestaña Bancos del tercero (null = su predeterminada).</param>
/// <param name="CuentaBancariaEmpresaId">Un banco propio de la empresa (Tesorería → Cuentas bancarias).</param>
/// <param name="CuentaGasto">Solo proveedores: cuenta de gasto por defecto (grupos 6 o 2).</param>
/// <param name="TarifaId">Solo clientes: su tarifa de venta en esta empresa (null = la de su ficha).</param>
public sealed record DatosCondicionesTercero(
    Guid? FormaPagoId = null,
    int DiasVencimiento = 0,
    IReadOnlyList<int>? DiasPago = null,
    Guid? CuentaBancariaSujetoId = null,
    Guid? CuentaBancariaEmpresaId = null,
    string? CuentaGasto = null,
    Guid? TarifaId = null);

/// <summary>Repositorio de condiciones por empresa de terceros.</summary>
public interface IRepositorioCondicionesTercero
{
    /// <summary>Las condiciones del tercero en la empresa activa (con seguimiento).</summary>
    Task<CondicionesTerceroEmpresa?> ObtenerAsync(TipoTercero tipo, Guid terceroId, CancellationToken ct = default);

    /// <summary>Las condiciones de varios terceros en una empresa concreta (sin seguimiento).</summary>
    Task<IReadOnlyList<CondicionesTerceroEmpresa>> DeEmpresaAsync(Guid empresaId, TipoTercero tipo, IReadOnlyCollection<Guid> terceroIds, CancellationToken ct = default);

    /// <summary>Las condiciones, en cualquier empresa del grupo, que usan alguna de esas cuentas bancarias del tercero (con seguimiento).</summary>
    Task<IReadOnlyList<CondicionesTerceroEmpresa>> QueUsanCuentasAsync(IReadOnlyCollection<Guid> cuentaIds, CancellationToken ct = default);

    void Agregar(CondicionesTerceroEmpresa condiciones);

    /// <summary>Los clientes que tienen una tarifa de venta propia en la empresa activa.</summary>
    Task<IReadOnlyDictionary<Guid, Guid>> TarifasDeClientesAsync(CancellationToken ct = default);

    /// <summary>Quita las condiciones del tercero en todas las empresas del grupo (al eliminar el tercero).</summary>
    Task EliminarDeTerceroAsync(TipoTercero tipo, Guid terceroId, CancellationToken ct = default);
}

/// <summary>Caso de uso: obtener las condiciones de un tercero en la empresa activa (vacías si no existen).</summary>
public sealed class ObtenerCondicionesTercero
{
    private readonly IRepositorioCondicionesTercero _repo;

    public ObtenerCondicionesTercero(IRepositorioCondicionesTercero repo) => _repo = repo;

    public async Task<CondicionesTerceroDto> EjecutarAsync(TipoTercero tipo, Guid terceroId, CancellationToken ct = default)
    {
        var c = await _repo.ObtenerAsync(tipo, terceroId, ct).ConfigureAwait(false);
        return c is null ? CondicionesTerceroDto.Vacias(tipo, terceroId) : CondicionesTerceroDto.Desde(c);
    }
}

/// <summary>
/// Caso de uso: fijar (upsert) las condiciones de un tercero en la empresa activa. Comprueba que el tercero
/// existe, que la cuenta bancaria elegida es suya y está activa, y (si el host lo permite) que la forma de
/// cobro/pago y el banco propio existen en la empresa.
/// </summary>
public sealed class GuardarCondicionesTercero
{
    private readonly IRepositorioCondicionesTercero _repo;
    private readonly IUnidadDeTrabajoTerceros _unidadDeTrabajo;
    private readonly IReloj _reloj;
    private readonly IRepositorioClientes _clientes;
    private readonly IRepositorioProveedores _proveedores;
    private readonly IRepositorioContactabilidad _contactabilidad;
    private readonly IReferenciasCondicionesTercero? _referencias;

    public GuardarCondicionesTercero(IRepositorioCondicionesTercero repo, IUnidadDeTrabajoTerceros unidadDeTrabajo, IReloj reloj,
        IRepositorioClientes clientes, IRepositorioProveedores proveedores, IRepositorioContactabilidad contactabilidad,
        IReferenciasCondicionesTercero? referencias = null)
    {
        _repo = repo;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
        _clientes = clientes;
        _proveedores = proveedores;
        _contactabilidad = contactabilidad;
        _referencias = referencias;
    }

    public async Task<Resultado<CondicionesTerceroDto>> EjecutarAsync(Guid empresaId, TipoTercero tipo, Guid terceroId, DatosCondicionesTercero datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var sujetoId = await SujetoAsync(tipo, terceroId, ct).ConfigureAwait(false);
        if (sujetoId is null)
        {
            return Resultado.Fallo<CondicionesTerceroDto>(Error.NoEncontrado("condiciones.tercero_no_encontrado",
                tipo == TipoTercero.Cliente ? "El cliente no existe." : "El proveedor no existe."));
        }

        var referencias = await ComprobarReferenciasAsync(empresaId, tipo, sujetoId.Value, datos, ct).ConfigureAwait(false);
        if (referencias.EsFallo)
        {
            return Resultado.Fallo<CondicionesTerceroDto>(referencias.Error);
        }

        var condiciones = await _repo.ObtenerAsync(tipo, terceroId, ct).ConfigureAwait(false);
        var nuevas = condiciones is null;
        if (condiciones is null)
        {
            var creado = CondicionesTerceroEmpresa.Crear(empresaId, tipo, terceroId, _reloj);
            if (creado.EsFallo)
            {
                return Resultado.Fallo<CondicionesTerceroDto>(creado.Error);
            }

            condiciones = creado.Valor;
        }

        var r = condiciones.Establecer(datos.FormaPagoId, datos.DiasVencimiento, datos.DiasPago, datos.CuentaBancariaSujetoId,
            datos.CuentaBancariaEmpresaId, datos.CuentaGasto, _reloj);
        r = r.EsFallo ? r : condiciones.EstablecerTarifa(datos.TarifaId, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<CondicionesTerceroDto>(r.Error);
        }

        if (nuevas)
        {
            _repo.Agregar(condiciones);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CondicionesTerceroDto.Desde(condiciones));
    }

    // El sujeto del tercero (Guid.Empty si el tercero es antiguo y aún no tiene sujeto); null si no existe.
    private async Task<Guid?> SujetoAsync(TipoTercero tipo, Guid terceroId, CancellationToken ct)
    {
        if (tipo == TipoTercero.Cliente)
        {
            var c = await _clientes.ObtenerPorIdAsync(terceroId, ct).ConfigureAwait(false);
            return c is null ? null : c.SujetoId ?? Guid.Empty;
        }

        var p = await _proveedores.ObtenerPorIdAsync(terceroId, ct).ConfigureAwait(false);
        return p is null ? null : p.SujetoId ?? Guid.Empty;
    }

    private async Task<Resultado> ComprobarReferenciasAsync(Guid empresaId, TipoTercero tipo, Guid sujetoId, DatosCondicionesTercero datos, CancellationToken ct)
    {
        if (datos.CuentaBancariaSujetoId is { } cuentaId && cuentaId != Guid.Empty)
        {
            var cuenta = await _contactabilidad.CuentaAsync(cuentaId, ct).ConfigureAwait(false);
            var quien = tipo == TipoTercero.Cliente ? "del cliente" : "del proveedor";
            if (cuenta is null || cuenta.SujetoId != sujetoId)
            {
                return Resultado.Fallo(Error.Validacion("condiciones.cuenta_tercero_ajena", $"La cuenta bancaria seleccionada no es {quien}: selecciona una de su pestaña Bancos."));
            }

            if (!cuenta.Activa)
            {
                return Resultado.Fallo(Error.Validacion("condiciones.cuenta_tercero_inactiva", $"La cuenta {cuenta.IbanFormateado} {quien} está inactiva."));
            }
        }

        if (_referencias is null)
        {
            return Resultado.Ok();
        }

        if (datos.FormaPagoId is { } formaId && formaId != Guid.Empty)
        {
            var uso = await _referencias.UsoFormaPagoAsync(empresaId, formaId, ct).ConfigureAwait(false);
            if (uso is null)
            {
                return Resultado.Fallo(Error.Validacion("condiciones.forma_pago_no_encontrada",
                    tipo == TipoTercero.Cliente ? "La forma de cobro seleccionada no existe en esta empresa." : "La forma de pago seleccionada no existe en esta empresa."));
            }

            if (tipo == TipoTercero.Cliente ? !MediosPago.ValeParaCobros(uso.Value) : !MediosPago.ValeParaPagos(uso.Value))
            {
                return Resultado.Fallo(Error.Validacion("condiciones.forma_pago_uso",
                    tipo == TipoTercero.Cliente
                        ? "La forma seleccionada es solo para pagos a proveedores: selecciona una forma de cobro."
                        : "La forma seleccionada es solo para cobros a clientes: selecciona una forma de pago."));
            }
        }

        if (datos.CuentaBancariaEmpresaId is { } bancoId && bancoId != Guid.Empty
            && !await _referencias.CuentaBancariaEmpresaActivaAsync(empresaId, bancoId, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo(Error.Validacion("condiciones.banco_propio_no_valido", "El banco propio seleccionado no es una cuenta activa de esta empresa."));
        }

        if (tipo == TipoTercero.Cliente && datos.TarifaId is { } tarifaId && tarifaId != Guid.Empty
            && !await _referencias.TarifaDeEmpresaAsync(empresaId, tarifaId, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo(Error.Validacion("condiciones.tarifa_no_valida", "La tarifa seleccionada no existe en esta empresa."));
        }

        if (tipo == TipoTercero.Proveedor && !string.IsNullOrWhiteSpace(datos.CuentaGasto)
            && await _referencias.RevisarCuentaGastoAsync(empresaId, datos.CuentaGasto.Trim(), ct).ConfigureAwait(false) is { } motivo)
        {
            return Resultado.Fallo(Error.Validacion("condiciones.cuenta_gasto_fuera_del_plan", motivo));
        }

        return Resultado.Ok();
    }
}
