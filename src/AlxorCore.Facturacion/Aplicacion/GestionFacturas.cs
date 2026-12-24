using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// En qué cuenta de la empresa tiene que ingresar un cliente: la de sus condiciones en ella o, si no tiene, la predeterminada. No se le dice
/// ninguna si no paga ingresando: se le carga un recibo, o paga en efectivo, con tarjeta, con un pagaré…
/// </summary>
public sealed class CuentasDeCobro
{
    private readonly IConsultaCuentasPropias _cuentas;
    private readonly IConsultaEmpresas _empresas;

    public CuentasDeCobro(IConsultaCuentasPropias cuentas, IConsultaEmpresas empresas)
    {
        _cuentas = cuentas;
        _empresas = empresas;
    }

    public async Task<CuentaDeCobro?> ParaAsync(Guid empresaId, FormaPagoDto? forma, Guid? laSuya, CancellationToken ct = default)
    {
        if (forma is not null && (forma.RegistrarPagoAutomatico || !MediosPago.SeIngresaEnCuenta(forma.Medio)))
        {
            return null;
        }

        var activas = (await _cuentas.ListarAsync(ct).ConfigureAwait(false)).Where(c => c.Activa).ToList();
        var elegida = (laSuya is { } suya ? activas.Find(c => c.Id == suya) : null) ?? activas.Find(c => c.Predeterminada) ?? (activas.Count == 1 ? activas[0] : null);
        return elegida is not null ? De(elegida)
            : activas.Count == 0 ? DeLaEmpresa(await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false)) : null;
    }

    /// <summary>La cuenta que se elige a mano. Null si no es de la empresa o está de baja.</summary>
    /// <param name="cuentaId">Null: la de los datos de la empresa.</param>
    public async Task<CuentaDeCobro?> ElegidaAsync(Guid empresaId, Guid? cuentaId, CancellationToken ct = default) =>
        cuentaId is not { } id ? DeLaEmpresa(await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false))
            : (await _cuentas.ListarAsync(ct).ConfigureAwait(false)).FirstOrDefault(c => c.Id == id && c.Activa) is { } cuenta ? De(cuenta) : null;

    private static CuentaDeCobro De(CuentaPropiaResumen c) => new(c.Id, CuentaIban.Normalizar(c.Iban) ?? c.Iban, NombreBanco(c.Banco));

    private static CuentaDeCobro? DeLaEmpresa(EmpresaDto? empresa) => CuentaIban.Normalizar(empresa?.Iban) is { } iban ? new CuentaDeCobro(null, iban, null) : null;

    private static string? NombreBanco(string? banco) => string.IsNullOrWhiteSpace(banco) ? null : banco.Trim() is var b && b.Length > CuentaDeCobro.LongitudMaximaBanco ? b[..CuentaDeCobro.LongitudMaximaBanco] : b;
}

/// <summary>Un vencimiento tal como se quiere dejar.</summary>
public sealed record VencimientoComando(DateOnly Fecha, decimal Importe);

/// <summary>En qué cuenta de la empresa se cobra.</summary>
/// <param name="CuentaId">Null: la de los datos de la empresa.</param>
public sealed record CuentaCobroComando(Guid? CuentaId);

/// <summary>Lo que se puede cambiar de una factura ya emitida. Se manda entero, como queda.</summary>
/// <param name="CuentaCobro">Null: no se le pide que ingrese en ninguna.</param>
/// <param name="Vencimientos">Null: los que tiene.</param>
public sealed record ModificarFacturaComando(string? Referencia, string? NotasInternas, Guid? FormaPagoId, CuentaCobroComando? CuentaCobro, IReadOnlyList<VencimientoComando>? Vencimientos = null);

/// <summary>Los vencimientos que daría una forma de pago, y la cuenta en la que se cobraría.</summary>
public sealed record PropuestaCobroDto(IReadOnlyList<VencimientoComando> Vencimientos, CuentaCobroDto? CuentaCobro);

/// <summary>
/// Lo que se hace con una factura después de emitirla sin tocar lo que dice ante Hacienda: cambiar cuándo y cómo se cobra, en qué cuenta, el número
/// de pedido del cliente y las notas internas, y anotar que se le ha mandado.
/// </summary>
public sealed class GestionFacturas
{
    private readonly IRepositorioFacturas _facturas;
    private readonly ObtenerFactura _consulta;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly IConsultaFormasPago _formasPago;
    private readonly ICondicionesTerceros _condiciones;
    private readonly CuentasDeCobro _cuentas;
    private readonly IConsultaPagosDocumento _pagos;
    private readonly IReloj _reloj;

    public GestionFacturas(IRepositorioFacturas facturas, ObtenerFactura consulta, IUnidadDeTrabajoFacturacion unidadDeTrabajo, IConsultaFormasPago formasPago, ICondicionesTerceros condiciones,
        CuentasDeCobro cuentas, IConsultaPagosDocumento pagos, IReloj reloj)
    {
        _facturas = facturas;
        _consulta = consulta;
        _unidadDeTrabajo = unidadDeTrabajo;
        _formasPago = formasPago;
        _condiciones = condiciones;
        _cuentas = cuentas;
        _pagos = pagos;
        _reloj = reloj;
    }

    public async Task<Resultado<FacturaDto>> ModificarAsync(Guid empresaId, Guid id, ModificarFacturaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        // Mientras se cambian sus vencimientos no se puede hacer una remesa con ellos.
        await _unidadDeTrabajo.BloquearAsync(Turnos.Remesas(empresaId), ct).ConfigureAwait(false);
        if (await _facturas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } factura || factura.EmpresaId != empresaId)
        {
            return Resultado.Fallo<FacturaDto>(NoExiste());
        }

        factura.EstablecerNotasInternas(comando.NotasInternas);
        if (factura.CambiarReferencia(comando.Referencia) is { EsFallo: true } noReferencia)
        {
            return Resultado.Fallo<FacturaDto>(noReferencia.Error);
        }

        if (factura.EsCanje)
        {
            // Cuándo y cómo se cobra es cosa de sus tickets.
            await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
            return await _consulta.EjecutarAsync(id, ct).ConfigureAwait(false);
        }

        var forma = await FormaAsync(factura, comando.FormaPagoId, ct).ConfigureAwait(false);
        if (forma.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(forma.Error);
        }

        // La que ya tenía se queda como se imprimió, aunque después se haya dado de baja o cambiado.
        var cuenta = comando.CuentaCobro is not { } elegida ? null
            : factura.CuentaCobro is { } suya && suya.CuentaId == elegida.CuentaId ? suya
            : await _cuentas.ElegidaAsync(empresaId, elegida.CuentaId, ct).ConfigureAwait(false);
        if (comando.CuentaCobro is not null && cuenta is null)
        {
            return Resultado.Fallo<FacturaDto>(CuentaNoValida());
        }

        if (factura.CambiarFormaDeCobro(comando.FormaPagoId, forma.Valor, cuenta) is { EsFallo: true } noForma)
        {
            return Resultado.Fallo<FacturaDto>(noForma.Error);
        }

        if (comando.Vencimientos is { } vencimientos)
        {
            var enRemesa = await _pagos.PlazosEnRemesaAsync(empresaId, id, ct).ConfigureAwait(false);
            if (factura.CambiarVencimientos(vencimientos.Select(v => new NuevoVencimiento(v.Fecha, v.Importe)).ToList(), enRemesa) is { EsFallo: true } noVencimientos)
            {
                return Resultado.Fallo<FacturaDto>(noVencimientos.Error);
            }
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await _consulta.EjecutarAsync(id, ct).ConfigureAwait(false);
    }

    /// <summary>El nombre de la forma de pago que se elige. La que ya tenía vale aunque esté de baja.</summary>
    private async Task<Resultado<string?>> FormaAsync(Factura factura, Guid? formaPagoId, CancellationToken ct)
    {
        if (formaPagoId is not { } id || id == factura.FormaPagoId)
        {
            return Resultado.Ok(formaPagoId is null ? null : factura.FormaPagoNombre);
        }

        var forma = await _formasPago.ObtenerAsync(id, ct).ConfigureAwait(false);
        return forma is not { Activo: true } ? Resultado.Fallo<string?>(Error.Validacion("forma_pago.no_encontrada", "Esa forma de pago no existe o está de baja: selecciona otra."))
            : !MediosPago.ValeParaCobros(forma.Uso) ? Resultado.Fallo<string?>(Error.Validacion("forma_pago.uso_incompatible",
                $"La forma de pago «{forma.Nombre}» es solo para pagos a proveedores; selecciona una de cobro."))
            : Resultado.Ok<string?>(forma.Nombre);
    }

    /// <summary>
    /// Los vencimientos que le tocarían a la factura con otra forma de pago, contando los días de pago del cliente y en la moneda de la factura. Lo que ya va en una remesa se queda
    /// como está y se reparte lo demás.
    /// </summary>
    public async Task<Resultado<PropuestaCobroDto>> ProponerAsync(Guid empresaId, Guid id, Guid? formaPagoId, CancellationToken ct = default)
    {
        if (await _facturas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } factura || factura.EmpresaId != empresaId)
        {
            return Resultado.Fallo<PropuestaCobroDto>(NoExiste());
        }

        var forma = formaPagoId is { } f ? await _formasPago.ObtenerAsync(f, ct).ConfigureAwait(false) : null;
        var condiciones = factura.ClienteId is { } cliente ? await _condiciones.ClienteAsync(empresaId, cliente, ct).ConfigureAwait(false) : null;
        var enRemesa = await _pagos.PlazosEnRemesaAsync(empresaId, id, ct).ConfigureAwait(false);
        var quietos = factura.Vencimientos.Where(v => enRemesa.Contains(v.Numero)).Select(v => new VencimientoComando(v.Fecha, v.ImporteDocumento)).ToList();
        var resto = factura.TotalDocumento - quietos.Sum(v => v.Importe);
        IEnumerable<VencimientoComando> calculados = resto == 0m && quietos.Count > 0 ? []
            : PlazosPago.Resolver(forma, condiciones).Calcular(resto, factura.FechaEmision).Select(v => new VencimientoComando(v.Fecha, v.Importe));
        var cuenta = await _cuentas.ParaAsync(empresaId, forma, condiciones?.CuentaBancariaEmpresaId, ct).ConfigureAwait(false);
        return Resultado.Ok(new PropuestaCobroDto(quietos.Concat(calculados).OrderBy(v => v.Fecha).ToList(), CuentaCobroDto.De(cuenta)));
    }

    /// <summary>Se le ha mandado al cliente por correo.</summary>
    public async Task<Resultado> AnotarEnvioAsync(Guid empresaId, Guid id, string destinatarios, CancellationToken ct = default)
    {
        if (await _facturas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { } factura || factura.EmpresaId != empresaId)
        {
            return Resultado.Fallo(NoExiste());
        }

        factura.AnotarEnvio(destinatarios, _reloj.AhoraUtc);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    private static Error NoExiste() => Error.NoEncontrado("factura.no_encontrada", "La factura no existe.");

    internal static Error CuentaNoValida() => Error.Validacion("factura.cuenta_cobro", "Esa cuenta no es de la empresa o está de baja: selecciona otra.");
}
