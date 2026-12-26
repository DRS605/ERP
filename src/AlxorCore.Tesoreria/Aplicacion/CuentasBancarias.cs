using System.Globalization;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Repositorio de cuentas bancarias.</summary>
public interface IRepositorioCuentasBancarias
{
    void Agregar(CuentaBancaria cuenta);

    void Eliminar(CuentaBancaria cuenta);

    Task<CuentaBancaria?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<CuentaBancaria>> ListarAsync(Guid empresaId, CancellationToken ct = default);
}

/// <summary>Vista de una cuenta bancaria.</summary>
/// <param name="SaldoActual">El último saldo que se sabe del banco.</param>
public sealed record CuentaBancariaDto(Guid Id, string Alias, string Iban, string? Bic, string? Banco, bool Predeterminada, bool Activa, decimal SaldoActual, DateTimeOffset? SaldoActualizadoEn)
{
    public string Codigo { get; init; } = string.Empty;

    public string Tipo { get; init; } = nameof(TipoCuentaBancaria.Corriente);

    public string? Subcuenta { get; init; }

    public string? IdentificadorAcreedor { get; init; }

    public string? SufijoOrdenante { get; init; }

    public VersionSepa VersionSepa { get; init; } = VersionSepa.V2009;

    public FormatoConfirming FormatoConfirming { get; init; } = FormatoConfirming.Aef;

    public string? ContratoConfirming { get; init; }

    public Guid? AcreedorId { get; init; }

    /// <summary>El nombre del banco como acreedor. Solo en la ficha.</summary>
    public string? Acreedor { get; init; }

    public string? Oficina { get; init; }

    public string? Gestor { get; init; }

    public string? Telefono { get; init; }

    public string? Email { get; init; }

    public string? Observaciones { get; init; }

    public CondicionesBancarias Condiciones { get; init; } = CondicionesBancarias.Ninguna;

    public decimal SaldoInicial { get; init; }

    public DateOnly? FechaSaldoInicial { get; init; }

    /// <summary>El saldo inicial con lo que se ha cobrado, pagado y traspasado por ella desde entonces.</summary>
    public decimal SaldoCalculado { get; init; }

    /// <summary>El saldo de su subcuenta en la contabilidad. Null sin contabilidad completa o sin subcuenta. Solo en la ficha.</summary>
    public decimal? SaldoContable { get; init; }

    /// <summary>Lo anticipado por el banco en remesas al descuento que aún no ha cobrado. Solo en la ficha.</summary>
    public decimal RiesgoDescuento { get; init; }

    public static CuentaBancariaDto Desde(CuentaBancaria c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return new(c.Id, c.Alias, c.Iban, c.Bic, c.Banco, c.Predeterminada, c.Activa, c.SaldoActual, c.SaldoActualizadoEn)
        {
            Codigo = c.Codigo, Tipo = c.Tipo.ToString(), Subcuenta = c.Subcuenta, IdentificadorAcreedor = c.IdentificadorAcreedor, SufijoOrdenante = c.SufijoOrdenante, VersionSepa = c.VersionSepa, FormatoConfirming = c.FormatoConfirming, ContratoConfirming = c.ContratoConfirming,
            AcreedorId = c.AcreedorId, Oficina = c.Oficina, Gestor = c.Gestor, Telefono = c.Telefono, Email = c.Email, Observaciones = c.Observaciones,
            Condiciones = c.Condiciones, SaldoInicial = c.SaldoInicial, FechaSaldoInicial = c.FechaSaldoInicial, SaldoCalculado = c.SaldoInicial,
        };
    }
}

/// <summary>
/// Una cuenta de la empresa para elegirla (banco propio de un tercero, cuenta de abono de una remesa): sin saldos,
/// para quien no gestiona la tesorería.
/// </summary>
public sealed record CuentaBancariaOpcionDto(Guid Id, string Alias, string Iban, string? Banco, bool Predeterminada, bool Activa)
{
    public string Codigo { get; init; } = string.Empty;

    public static CuentaBancariaOpcionDto Desde(CuentaBancariaDto c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return new(c.Id, c.Alias, CuentaIban.Formatear(c.Iban), c.Banco, c.Predeterminada, c.Activa) { Codigo = c.Codigo };
    }
}

/// <summary>Datos para crear o editar una cuenta bancaria.</summary>
public sealed record DatosCuentaBancaria(string? Alias, string? Iban, string? Bic = null, string? Banco = null, bool Predeterminada = false)
{
    public string? Codigo { get; init; }

    /// <summary>Corriente o Credito.</summary>
    public string? Tipo { get; init; }

    public string? Subcuenta { get; init; }

    public string? IdentificadorAcreedor { get; init; }

    public string? SufijoOrdenante { get; init; }

    public VersionSepa? VersionSepa { get; init; }

    public FormatoConfirming? FormatoConfirming { get; init; }

    public string? ContratoConfirming { get; init; }

    public Guid? AcreedorId { get; init; }

    public string? Oficina { get; init; }

    public string? Gestor { get; init; }

    public string? Telefono { get; init; }

    public string? Email { get; init; }

    public string? Observaciones { get; init; }

    public CondicionesBancarias? Condiciones { get; init; }

    public decimal SaldoInicial { get; init; }

    public DateOnly? FechaSaldoInicial { get; init; }

    internal DatosFichaCuenta Ficha(TipoCuentaBancaria tipo) => new(Alias, Iban, Bic, Banco)
    {
        Codigo = Codigo, Tipo = tipo, Subcuenta = Subcuenta, IdentificadorAcreedor = IdentificadorAcreedor, SufijoOrdenante = SufijoOrdenante, VersionSepa = VersionSepa, FormatoConfirming = FormatoConfirming, ContratoConfirming = ContratoConfirming, AcreedorId = AcreedorId,
        Oficina = Oficina, Gestor = Gestor, Telefono = Telefono, Email = Email, Observaciones = Observaciones, Condiciones = Condiciones,
    };
}

/// <summary>Saldo consolidado por banco.</summary>
public sealed record SaldoPorBancoDto(string Banco, decimal Saldo, int Cuentas)
{
    public decimal Calculado { get; init; }
}

/// <summary>Posición de tesorería consolidada: saldo total, por banco y por cuenta.</summary>
public sealed record PosicionTesoreriaDto(decimal Total, IReadOnlyList<SaldoPorBancoDto> PorBanco, IReadOnlyList<CuentaBancariaDto> Cuentas)
{
    /// <summary>La suma de los saldos calculados.</summary>
    public decimal Calculado { get; init; }
}

/// <summary>
/// El maestro de cuentas bancarias de la empresa. El banco y el BIC que no se escriban salen del maestro de entidades bancarias del grupo, y la
/// cuenta contable que no se indique, del plan de la empresa.
/// </summary>
public sealed class GestionCuentasBancarias
{
    internal static readonly Error NoEncontrada = Error.NoEncontrado("cuenta.no_encontrada", "La cuenta bancaria no existe.");

    private readonly IRepositorioCuentasBancarias _cuentas;
    private readonly IUnidadDeTrabajoTesoreria _unidad;
    private readonly IReloj _reloj;
    private readonly IEntidadesBancarias _entidades;
    private readonly IPlanCuentasTesoreria _plan;
    private readonly IConsultaProveedores _proveedores;
    private readonly IRepositorioOperaciones _operaciones;
    private readonly IComprobadorUso _usos;
    private readonly IRepositorioRemesas _remesas;

    public GestionCuentasBancarias(IRepositorioCuentasBancarias cuentas, IUnidadDeTrabajoTesoreria unidad, IReloj reloj, IEntidadesBancarias entidades,
        IPlanCuentasTesoreria plan, IConsultaProveedores proveedores, IRepositorioOperaciones operaciones, IRepositorioRemesas remesas, IComprobadorUso usos)
    {
        _remesas = remesas;
        _operaciones = operaciones;
        _cuentas = cuentas;
        _unidad = unidad;
        _reloj = reloj;
        _entidades = entidades;
        _plan = plan;
        _proveedores = proveedores;
        _usos = usos;
    }

    public async Task<IReadOnlyList<CuentaBancariaDto>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var variacion = await _operaciones.VariacionPorCuentaAsync(empresaId, null, ct).ConfigureAwait(false);
        return (await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false)).Select(c => CuentaBancariaDto.Desde(c) with { SaldoCalculado = c.SaldoInicial + variacion.GetValueOrDefault(c.Id) }).ToList();
    }

    public async Task<Resultado<CuentaBancariaDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _cuentas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } cuenta)
        {
            return Resultado.Fallo<CuentaBancariaDto>(NoEncontrada);
        }

        var saldos = cuenta.Subcuenta is { } sub ? await _plan.SaldosAsync(empresaId, [sub], _reloj.Hoy, ct).ConfigureAwait(false) : null;
        return Resultado.Ok(CuentaBancariaDto.Desde(cuenta) with
        {
            Acreedor = cuenta.AcreedorId is { } a ? (await _proveedores.ObtenerAsync(a, ct).ConfigureAwait(false))?.Nombre : null,
            SaldoContable = saldos is null ? null : saldos[cuenta.Subcuenta!],
            SaldoCalculado = cuenta.SaldoInicial + (await _operaciones.VariacionPorCuentaAsync(empresaId, null, ct).ConfigureAwait(false)).GetValueOrDefault(id),
            RiesgoDescuento = (await _remesas.RiesgoDescuentoAsync(empresaId, ct).ConfigureAwait(false)).GetValueOrDefault(id),
        });
    }

    public async Task<Resultado<CuentaBancariaDto>> CrearAsync(Guid empresaId, DatosCuentaBancaria datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (TipoDe(datos.Tipo) is not { } tipo)
        {
            return Resultado.Fallo<CuentaBancariaDto>(TipoNoValido);
        }

        await _unidad.BloquearAsync(Turnos.De("cuentas_bancarias", empresaId), ct).ConfigureAwait(false);
        var otras = await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var ficha = datos.Ficha(tipo);
        if (string.IsNullOrWhiteSpace(ficha.Codigo))
        {
            ficha = ficha with { Codigo = SiguienteCodigo(otras.Select(c => c.Codigo)) };
        }

        // La primera es la predeterminada. Una póliza de crédito no lo es si nadie lo pide.
        var predeterminada = datos.Predeterminada || (otras.Count == 0 && tipo == TipoCuentaBancaria.Corriente);
        var cuenta = CuentaBancaria.Crear(empresaId, ficha, predeterminada, _reloj, await _entidades.DirectorioAsync(ct).ConfigureAwait(false));
        if (cuenta.EsFallo)
        {
            return Resultado.Fallo<CuentaBancariaDto>(cuenta.Error);
        }

        if (await ComprobarAsync(cuenta.Valor, otras, acreedorActual: null, ct).ConfigureAwait(false) is { } noVale)
        {
            return Resultado.Fallo<CuentaBancariaDto>(noVale);
        }

        cuenta.Valor.PartirDe(datos.SaldoInicial, datos.FechaSaldoInicial);
        if (predeterminada)
        {
            QuitarPredeterminada(otras);
        }

        _cuentas.Agregar(cuenta.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CuentaBancariaDto.Desde(cuenta.Valor));
    }

    public async Task<Resultado<CuentaBancariaDto>> ActualizarAsync(Guid empresaId, Guid id, DatosCuentaBancaria datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (TipoDe(datos.Tipo) is not { } tipo)
        {
            return Resultado.Fallo<CuentaBancariaDto>(TipoNoValido);
        }

        await _unidad.BloquearAsync(Turnos.De("cuentas_bancarias", empresaId), ct).ConfigureAwait(false);
        var todas = await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false);
        if (todas.FirstOrDefault(c => c.Id == id) is not { } cuenta)
        {
            return Resultado.Fallo<CuentaBancariaDto>(NoEncontrada);
        }

        var (acreedorActual, ibanActual) = (cuenta.AcreedorId, cuenta.Iban);
        var puestos = cuenta.Actualizar(datos.Ficha(tipo), await _entidades.DirectorioAsync(ct).ConfigureAwait(false));
        if (puestos.EsFallo)
        {
            return Resultado.Fallo<CuentaBancariaDto>(puestos.Error);
        }

        if (await ComprobarAsync(cuenta, todas.Where(c => c.Id != id).ToList(), acreedorActual, ct, ibanActual).ConfigureAwait(false) is { } noVale)
        {
            return Resultado.Fallo<CuentaBancariaDto>(noVale);
        }

        cuenta.PartirDe(datos.SaldoInicial, datos.FechaSaldoInicial);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
    }

    /// <summary>La que se propone cuando nadie dice otra (las demás dejan de serlo).</summary>
    public async Task<Resultado> MarcarPredeterminadaAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var cuentas = await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false);
        if (cuentas.FirstOrDefault(c => c.Id == id) is not { } objetivo)
        {
            return Resultado.Fallo(NoEncontrada);
        }

        if (!objetivo.Activa)
        {
            return Resultado.Fallo(Error.Conflicto("cuenta.de_baja", "Una cuenta de baja no puede ser la predeterminada: reactívala antes."));
        }

        QuitarPredeterminada(cuentas);
        objetivo.MarcarPredeterminada(true);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>De baja no se ofrece para cobrar ni pagar. La predeterminada no se da de baja mientras lo sea.</summary>
    public async Task<Resultado> ActivarAsync(Guid empresaId, Guid id, bool activa, CancellationToken ct = default)
    {
        if (await _cuentas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } cuenta)
        {
            return Resultado.Fallo(NoEncontrada);
        }

        if (!activa && cuenta.Predeterminada && (await _cuentas.ListarAsync(empresaId, ct).ConfigureAwait(false)).Any(c => c.Activa && c.Id != id))
        {
            return Resultado.Fallo(Error.Conflicto("cuenta.predeterminada", "Es la cuenta predeterminada: marca otra antes de darla de baja."));
        }

        cuenta.Activar(activa);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Fija el saldo del banco de una cuenta.</summary>
    public async Task<Resultado<CuentaBancariaDto>> ActualizarSaldoAsync(Guid empresaId, Guid id, decimal saldo, CancellationToken ct = default)
    {
        if (await _cuentas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } cuenta)
        {
            return Resultado.Fallo<CuentaBancariaDto>(NoEncontrada);
        }

        cuenta.ActualizarSaldo(saldo, _reloj);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(CuentaBancariaDto.Desde(cuenta));
    }

    /// <summary>Solo si no se ha usado; si se ha usado, se da de baja.</summary>
    public async Task<Resultado> EliminarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _cuentas.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } cuenta)
        {
            return Resultado.Fallo(NoEncontrada);
        }

        if (await _usos.BuscarUsoAsync(TiposRegistro.CuentaBancaria, id, ct).ConfigureAwait(false) is { } uso)
        {
            return Resultado.Fallo(Bajas.EnUso("cuenta", $"la cuenta {cuenta.Alias}", uso));
        }

        _cuentas.Eliminar(cuenta);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Posición de tesorería: la suma de los saldos de las cuentas activas, por banco.</summary>
    public async Task<PosicionTesoreriaDto> PosicionAsync(Guid empresaId, CancellationToken ct = default)
    {
        var cuentas = (await ListarAsync(empresaId, ct).ConfigureAwait(false)).Where(c => c.Activa).ToList();
        var porBanco = cuentas
            .GroupBy(c => string.IsNullOrWhiteSpace(c.Banco) ? "Sin banco" : c.Banco!, StringComparer.OrdinalIgnoreCase)
            .Select(g => new SaldoPorBancoDto(g.Key, Redondeo.Dos(g.Sum(c => c.SaldoActual)), g.Count()) { Calculado = Redondeo.Dos(g.Sum(c => c.SaldoCalculado)) })
            .OrderByDescending(b => b.Saldo).ToList();
        return new PosicionTesoreriaDto(Redondeo.Dos(cuentas.Sum(c => c.SaldoActual)), porBanco, cuentas) { Calculado = Redondeo.Dos(cuentas.Sum(c => c.SaldoCalculado)) };
    }

    private static readonly Error TipoNoValido = Error.Validacion("cuenta.tipo_no_valido", "La cuenta es corriente o de crédito.");

    // Sin decirlo, corriente: es lo que mandaba la interfaz clásica.
    private static TipoCuentaBancaria? TipoDe(string? tipo) =>
        string.IsNullOrWhiteSpace(tipo) ? TipoCuentaBancaria.Corriente : Enum.TryParse<TipoCuentaBancaria>(tipo, true, out var t) && Enum.IsDefined(t) ? t : null;

    private static void QuitarPredeterminada(IEnumerable<CuentaBancaria> cuentas)
    {
        foreach (var c in cuentas.Where(c => c.Predeterminada))
        {
            c.MarcarPredeterminada(false);
        }
    }

    private static string SiguienteCodigo(IEnumerable<string> usados) =>
        (usados.Select(c => int.TryParse(c, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0).DefaultIfEmpty(0).Max() + 1)
        .ToString("00", CultureInfo.InvariantCulture);

    private async Task<Error?> ComprobarAsync(CuentaBancaria cuenta, IReadOnlyList<CuentaBancaria> otras, Guid? acreedorActual, CancellationToken ct, string? ibanActual = null)
    {
        if (otras.FirstOrDefault(c => string.Equals(c.Codigo, cuenta.Codigo, StringComparison.OrdinalIgnoreCase)) is { } mismoCodigo)
        {
            return Error.Conflicto("cuenta.codigo_repetido", $"El código «{cuenta.Codigo}» ya es de la cuenta {mismoCodigo.Alias}.");
        }

        // Solo al ponerlo: las que ya estaban repetidas se pueden seguir corrigiendo.
        if (cuenta.Iban != ibanActual && otras.FirstOrDefault(c => c.Iban == cuenta.Iban) is { } mismoIban)
        {
            return Error.Conflicto("cuenta.iban_repetido", $"El IBAN {CuentaIban.Formatear(cuenta.Iban)} ya es de la cuenta {mismoIban.Alias}.");
        }

        if (cuenta.AcreedorId is { } acreedor && acreedor != acreedorActual)
        {
            var suyo = await _proveedores.ObtenerAsync(acreedor, ct).ConfigureAwait(false);
            if (suyo is null)
            {
                return Error.Validacion("cuenta.acreedor_no_encontrado", "El acreedor indicado para la entidad no existe.");
            }

            if (!suyo.Activo)
            {
                return TerceroDeBaja.Proveedor(suyo.Nombre);
            }
        }

        if (cuenta.Subcuenta is { } sub && otras.FirstOrDefault(c => c.Subcuenta == sub) is { } mismaSubcuenta)
        {
            return Error.Conflicto("cuenta.subcuenta_repetida", $"La cuenta contable {sub} ya es de la cuenta {mismaSubcuenta.Alias}.");
        }

        // Lo último, porque la da de alta en el plan.
        var subcuenta = await _plan.AsegurarSubcuentaAsync(cuenta.EmpresaId, cuenta.Raiz, cuenta.Subcuenta, cuenta.Alias, otras.Select(c => c.Subcuenta).OfType<string>().ToList(), ct).ConfigureAwait(false);
        if (subcuenta.EsFallo)
        {
            return subcuenta.Error;
        }

        cuenta.PonerSubcuenta(subcuenta.Valor);
        return null;
    }
}
