using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>
/// Un pago a un proveedor (línea de una remesa de transferencias o de confirming). La cuenta es la de sus
/// condiciones en la empresa o, si no fijan ninguna, la predeterminada para pagos de su sujeto;
/// <paramref name="Titular"/> es el nombre que figura como beneficiario (el titular de la cuenta o, si no lo
/// tiene, el del proveedor).
/// </summary>
public sealed record PagoProveedor(string Referencia, string ProveedorNombre, string? Iban, decimal Importe, string Concepto, string? Bic = null, string? Titular = null)
{
    /// <summary>Nombre del beneficiario en el fichero.</summary>
    public string Beneficiario => string.IsNullOrWhiteSpace(Titular) ? ProveedorNombre : Titular;
}

/// <summary>
/// Cuenta de la empresa desde la que se paga (el ordenante): un banco propio elegido (<paramref name="Id"/>) o,
/// sin elegir, el IBAN de los datos de cobro de la empresa.
/// </summary>
public sealed record CuentaCargoPago(Guid? Id, string Iban, string? BicCuenta = null)
{
    /// <summary>BIC del banco: el de la cuenta o, si no lo tiene escrito, el que corresponde a su IBAN.</summary>
    public string? Bic => string.IsNullOrWhiteSpace(BicCuenta) ? EntidadesBancarias.DeIban(Iban)?.Bic : BicCuenta.Trim();

    /// <summary>El sufijo que dio la entidad para esa cuenta. Null = 000.</summary>
    public string? Sufijo { get; init; }

    /// <summary>Con lo que la entidad reconoce al ordenante: su NIF y el sufijo.</summary>
    public string NifSufijo(string nif) => nif + (Sufijo ?? "000");
}

/// <summary>
/// Un gasto pendiente de pago para elegir qué va en una remesa de pagos. <paramref name="Vence"/> es el primer
/// plazo pendiente; <paramref name="Iban"/> y <paramref name="Titular"/>, la cuenta a la que se le paga (la de
/// sus condiciones o su predeterminada para pagos). <paramref name="Pagable"/> = puede ir en una remesa desde
/// esa cuenta (no tiene los pagos bloqueados —<paramref name="Bloqueado"/>— ni se le paga desde otro banco propio; si no,
/// <paramref name="Motivo"/>);
/// <paramref name="Transferible"/> = además se le puede pagar por transferencia SEPA (si no,
/// <paramref name="MotivoTransferencia"/>: sin cuenta, IBAN no válido, fuera de la zona SEPA o se le paga por confirming);
/// <paramref name="Confirmable"/> = puede ir en una remesa de confirming (si no, <paramref name="MotivoConfirming"/>: se le
/// paga por transferencia). <paramref name="Medio"/> es el medio con que se le paga: el de la forma de pago del gasto o,
/// si no lo dice, el habitual del proveedor.
/// </summary>
public sealed record GastoPagableDto(
    Guid GastoId, string Concepto, string? NumeroFacturaProveedor, Guid? ProveedorId, string ProveedorNombre, DateOnly FechaGasto,
    DateOnly Vence, int PlazosPendientes, int TotalPlazos, bool Vencido, decimal Pendiente,
    string? Iban, string? Titular, Guid? BancoPagoId, string? BancoPago,
    bool Pagable, string? Motivo, bool Transferible, string? MotivoTransferencia, bool Bloqueado = false,
    bool Confirmable = true, string? MotivoConfirming = null, MedioPago Medio = MedioPago.NoIndicado, string? FormaPago = null);

/// <summary>El banco propio de la empresa desde el que se le paga a un proveedor (de sus condiciones en la empresa).</summary>
internal sealed record BancoPagoProveedor(Guid Id, string Alias, string Iban);

/// <summary>
/// A dónde y desde dónde se le paga un gasto: la cuenta del proveedor, su banco propio y los motivos por los que no
/// puede ir en una remesa (<see cref="Motivo"/>) o no por transferencia SEPA (<see cref="MotivoTransferencia"/>).
/// </summary>
internal sealed record DestinoPago(string Nombre, CuentaPredeterminadaDto? Cuenta, BancoPagoProveedor? Banco, string? Motivo, string? MotivoTransferencia, bool Bloqueado,
    string? MotivoConfirming = null, MedioPago Medio = MedioPago.NoIndicado, string? FormaPago = null);

/// <summary>Lo que se necesita para decidir a dónde y desde dónde se paga a cada proveedor.</summary>
internal sealed record DependenciasPago(
    IConsultaProveedores Proveedores, IConsultaCuentasTerceros Cuentas, ControlBloqueosTercero? Bloqueos,
    ICondicionesTerceros? Condiciones, IRepositorioCuentasBancarias? Bancos, IConsultaFormasPago? FormasPago = null);

/// <summary>Una remesa de pagos preparada: la cuenta de cargo, los pagos y lo que se dejó fuera (con el motivo).</summary>
internal sealed record PagosPreparados(EmpresaDto Empresa, CuentaCargoPago Cargo, List<PagoProveedor> Lista, List<string> Omitidos);

/// <summary>Recopila los pagos pendientes a proveedores para las remesas de pago. Compartido.</summary>
internal static class Pagos
{
    private static readonly IReadOnlyDictionary<Guid, CuentaPredeterminadaDto> SinCuentas = new Dictionary<Guid, CuentaPredeterminadaDto>();
    private static readonly IReadOnlyDictionary<Guid, CondicionesTerceroEnEmpresa> SinCondiciones = new Dictionary<Guid, CondicionesTerceroEnEmpresa>();

    /// <summary>
    /// La cuenta de la empresa desde la que se paga: el banco propio indicado (ha de ser una cuenta activa de la
    /// empresa) o, sin indicar, el IBAN de sus datos de cobro.
    /// </summary>
    public static async Task<Resultado<CuentaCargoPago>> CuentaCargoAsync(Guid empresaId, EmpresaDto empresa, Guid? cuentaBancariaId,
        IRepositorioCuentasBancarias? bancos, CancellationToken ct)
    {
        if (cuentaBancariaId is { } id && id != Guid.Empty)
        {
            var cuenta = bancos is null ? null : await bancos.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
            return cuenta is { Activa: true }
                ? Resultado.Ok(new CuentaCargoPago(cuenta.Id, CuentaIban.Normalizar(cuenta.Iban) ?? cuenta.Iban, cuenta.Bic) { Sufijo = cuenta.SufijoOrdenante })
                : Resultado.Fallo<CuentaCargoPago>(Error.Validacion("pagos.cuenta_cargo_no_valida", "La cuenta de cargo seleccionada no es una cuenta bancaria activa de la empresa."));
        }

        return string.IsNullOrWhiteSpace(empresa.Iban)
            ? Resultado.Fallo<CuentaCargoPago>(Error.Validacion("pagos.empresa_sin_iban",
                "Selecciona la cuenta de cargo o configura el IBAN de la empresa (Ajustes → Datos de cobro)."))
            : Resultado.Ok(new CuentaCargoPago(null, CuentaIban.Normalizar(empresa.Iban) ?? empresa.Iban));
    }

    /// <summary>
    /// A dónde y desde dónde se le paga cada gasto con cargo en <paramref name="ibanCargo"/>: la cuenta de las
    /// condiciones del proveedor en la empresa (si sigue activa y es suya) o su predeterminada para pagos; y su banco
    /// propio, si lo fija (un proveedor que se paga desde otro banco no entra en esta remesa).
    /// </summary>
    public static async Task<IReadOnlyDictionary<Guid, DestinoPago>> DestinosAsync(Guid empresaId, IReadOnlyCollection<GastoDto> gastos, string? ibanCargo,
        DateOnly? fecha, DependenciasPago d, CancellationToken ct)
    {
        var proveedores = new Dictionary<Guid, ProveedorDto?>();
        foreach (var pid in gastos.Where(g => g.ProveedorId is not null).Select(g => g.ProveedorId!.Value).Distinct())
        {
            proveedores[pid] = await d.Proveedores.ObtenerAsync(pid, ct).ConfigureAwait(false);
        }

        var conProveedor = proveedores.Where(p => p.Value is not null).Select(p => p.Key).ToList();
        var condiciones = d.Condiciones is null || conProveedor.Count == 0
            ? SinCondiciones
            : await d.Condiciones.ProveedoresAsync(empresaId, conProveedor, ct).ConfigureAwait(false);

        var fijadas = condiciones.Values.Where(c => c.CuentaBancariaSujetoId is not null).Select(c => c.CuentaBancariaSujetoId!.Value).Distinct().ToList();
        var cuentasFijadas = fijadas.Count == 0
            ? SinCuentas
            : await d.Cuentas.ActivasAsync(fijadas, ct).ConfigureAwait(false);
        var sujetos = proveedores.Values.Where(p => p?.SujetoId is not null).Select(p => p!.SujetoId!.Value).Distinct().ToList();
        var predeterminadas = sujetos.Count == 0
            ? SinCuentas
            : await d.Cuentas.PredeterminadasAsync(sujetos, UsoCuentaBancaria.Pagos, ct).ConfigureAwait(false);
        IReadOnlyList<CuentaBancaria> bancos = d.Bancos is null || condiciones.Values.All(c => c.CuentaBancariaEmpresaId is null)
            ? []
            : await d.Bancos.ListarAsync(empresaId, ct).ConfigureAwait(false);

        var formas = new Dictionary<Guid, FormaPagoDto?>();
        if (d.FormasPago is not null)
        {
            foreach (var fp in gastos.Where(g => g.FormaPagoId is not null).Select(g => g.FormaPagoId!.Value).Distinct())
            {
                formas[fp] = await d.FormasPago.ObtenerAsync(fp, ct).ConfigureAwait(false);
            }
        }

        var bloqueos = new Dictionary<Guid, string?>();
        var destinos = new Dictionary<Guid, DestinoPago>();
        foreach (var gasto in gastos)
        {
            var proveedor = gasto.ProveedorId is { } pid ? proveedores.GetValueOrDefault(pid) : null;
            var nombre = proveedor?.Nombre ?? gasto.ProveedorTexto ?? gasto.Concepto;
            var c = proveedor is not null ? condiciones.GetValueOrDefault(proveedor.Id) : null;

            var cuenta = c?.CuentaBancariaSujetoId is { } fijada && cuentasFijadas.TryGetValue(fijada, out var cf) && cf.SujetoId == proveedor!.SujetoId
                ? cf
                : proveedor?.SujetoId is { } sujeto ? predeterminadas.GetValueOrDefault(sujeto) : null;
            var banco = c?.CuentaBancariaEmpresaId is { } bid && bancos.FirstOrDefault(b => b.Id == bid && b.Activa) is { } propio
                ? new BancoPagoProveedor(propio.Id, propio.Alias, CuentaIban.Normalizar(propio.Iban) ?? propio.Iban)
                : null;

            // Proveedor con los pagos bloqueados (o bloqueado para todo): no entra en ninguna remesa.
            string? motivo = null;
            if (proveedor is not null && d.Bloqueos is not null && !bloqueos.TryGetValue(proveedor.Id, out motivo))
            {
                motivo = (await d.Bloqueos.ProveedorAsync(proveedor, ProcesoBloqueado.Pagos, fecha, ct).ConfigureAwait(false))?.Mensaje;
                bloqueos[proveedor.Id] = motivo;
            }

            var bloqueado = motivo is not null;

            if (motivo is null && !DivisasConocidas.EsEuro(gasto.Divisa))
            {
                motivo = $"está en {gasto.Divisa}, y las remesas de pagos van en euros.";
            }

            // Medio de pago: el de la forma de pago del gasto o, si no lo dice, el habitual del proveedor. Un recibo
            // domiciliado, efectivo, cheque… no sale en un fichero bancario; confirming y transferencia, cada uno en el suyo.
            var forma = gasto.FormaPagoId is { } fpId ? formas.GetValueOrDefault(fpId) : null;
            var medio = forma is { Medio: not MedioPago.NoIndicado } ? forma.Medio
                : proveedor is not null ? (MedioPago)(int)proveedor.FormaPago
                : MedioPago.NoIndicado;
            var deDonde = forma is { Medio: not MedioPago.NoIndicado } ? $"forma de pago «{forma.Nombre}»" : "medio habitual del proveedor";
            if (motivo is null && MediosPago.MotivoSinFicheroPago(medio) is { } sinFichero)
            {
                motivo = $"{sinFichero[..^1]} ({deDonde}).";
            }

            if (motivo is null && banco is not null && ibanCargo is not null && !string.Equals(banco.Iban, ibanCargo, StringComparison.Ordinal))
            {
                motivo = $"se paga desde {banco.Alias} ({CuentaIban.Formatear(banco.Iban)}): inclúyelo en una remesa de esa cuenta.";
            }

            var motivoTransferencia = !MediosPago.AdmiteTransferencia(medio) ? $"se paga por {MediosPago.EnFrase(medio)} ({deDonde}), no por transferencia."
                : cuenta is null ? "el proveedor no tiene cuenta para pagarle (pestaña Bancos)."
                : !CuentaIban.EsValido(cuenta.Iban) ? $"el IBAN {CuentaIban.Formatear(cuenta.Iban)} de {nombre} no es válido; corrígelo en su pestaña Bancos."
                : !CuentaIban.EsSepa(cuenta.Iban) ? $"la cuenta {CuentaIban.Formatear(cuenta.Iban)} de {nombre} no es de la zona SEPA."
                : null;
            var motivoConfirming = MediosPago.AdmiteConfirming(medio) ? null
                : $"se paga por {MediosPago.EnFrase(medio)} ({deDonde}), no por confirming.";
            destinos[gasto.Id] = new DestinoPago(nombre, cuenta, banco, motivo, motivoTransferencia, bloqueado, motivoConfirming, medio, forma?.Nombre);
        }

        return destinos;
    }

    public static async Task<Resultado<PagosPreparados>> RecopilarAsync(
        Guid empresaId, GenerarPagosComando comando, IConsultaGastos gastos, IConsultaEmpresas empresas, IRepositorioMovimientos movimientos,
        DependenciasPago dependencias, bool transferencia, CancellationToken ct)
    {
        if (comando.GastoIds is null || comando.GastoIds.Count == 0)
        {
            return Resultado.Fallo<PagosPreparados>(Error.Validacion("pagos.sin_gastos", "Selecciona al menos un gasto para pagar."));
        }

        var empresa = await empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<PagosPreparados>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var cargo = await CuentaCargoAsync(empresaId, empresa, comando.CuentaBancariaId, dependencias.Bancos, ct).ConfigureAwait(false);
        if (cargo.EsFallo)
        {
            return Resultado.Fallo<PagosPreparados>(cargo.Error);
        }

        var omitidos = new List<string>();
        var aPagar = new List<(GastoDto Gasto, decimal Pendiente)>();
        foreach (var gastoId in comando.GastoIds.Distinct())
        {
            var gasto = await gastos.ObtenerAsync(gastoId, ct).ConfigureAwait(false);
            if (gasto is null)
            {
                omitidos.Add($"{gastoId}: gasto no encontrado.");
                continue;
            }

            // Solo se paga lo registrado: un gasto anulado no se debe y uno pendiente de aprobación aún no se ha aceptado.
            if (!EstadosGasto.Computa(gasto.Estado))
            {
                omitidos.Add($"{gasto.Concepto}: {(string.Equals(gasto.Estado, "Anulado", StringComparison.OrdinalIgnoreCase) ? "está anulado" : "está pendiente de aprobación")}.");
                continue;
            }

            var liquidado = await movimientos.SumaAsync(TipoDocumentoTesoreria.Gasto, gastoId, ct).ConfigureAwait(false);
            var pendiente = Redondeo.Dos(gasto.Total - liquidado);
            if (pendiente <= 0m)
            {
                omitidos.Add($"{gasto.Concepto}: ya está pagado.");
                continue;
            }

            aPagar.Add((gasto, pendiente));
        }

        var destinos = await DestinosAsync(empresaId, aPagar.Select(p => p.Gasto).ToList(), cargo.Valor.Iban, comando.FechaPago, dependencias, ct).ConfigureAwait(false);
        var lista = new List<PagoProveedor>();
        foreach (var (gasto, pendiente) in aPagar)
        {
            var destino = destinos[gasto.Id];
            var motivo = destino.Motivo ?? (transferencia ? destino.MotivoTransferencia : destino.MotivoConfirming);
            if (motivo is not null)
            {
                omitidos.Add($"{gasto.Concepto}: {motivo}");
                continue;
            }

            var cuenta = destino.Cuenta;
            lista.Add(new PagoProveedor(gasto.Id.ToString("N")[..12], destino.Nombre, cuenta?.Iban, pendiente, gasto.Concepto, cuenta?.Bic, cuenta?.Titular));
        }

        if (lista.Count == 0)
        {
            return Resultado.Fallo<PagosPreparados>(Error.Validacion("pagos.sin_pagos", "Ninguno de los gastos seleccionados se puede pagar. " + string.Join(" ", omitidos)));
        }

        return Resultado.Ok(new PagosPreparados(empresa, cargo.Valor, lista, omitidos));
    }
}

/// <summary>
/// Gastos pendientes de pago de la empresa, para elegir cuáles van en una remesa de transferencias o de confirming:
/// cuándo vence lo pendiente, a qué cuenta se le paga a cada proveedor y si puede ir en una remesa con cargo en
/// la cuenta elegida (o, sin elegir, en el IBAN de los datos de cobro).
/// </summary>
public sealed class CarteraPagable
{
    private readonly IConsultaGastos _gastos;
    private readonly IConsultaEmpresas _empresas;
    private readonly IConsultaTesoreria _tesoreria;
    private readonly IReloj _reloj;
    private readonly DependenciasPago _dependencias;

    public CarteraPagable(IConsultaGastos gastos, IConsultaProveedores proveedores, IConsultaEmpresas empresas, IConsultaTesoreria tesoreria,
        IConsultaCuentasTerceros cuentas, IReloj reloj, ControlBloqueosTercero? bloqueos = null, ICondicionesTerceros? condiciones = null,
        IRepositorioCuentasBancarias? bancos = null, IConsultaFormasPago? formasPago = null)
    {
        _gastos = gastos;
        _empresas = empresas;
        _tesoreria = tesoreria;
        _reloj = reloj;
        _dependencias = new DependenciasPago(proveedores, cuentas, bloqueos, condiciones, bancos, formasPago);
    }

    /// <summary>
    /// Los gastos registrados con algo pendiente, por su primer vencimiento pendiente (<paramref name="hasta"/>: solo
    /// los que vencen hasta esa fecha). Con <paramref name="cuentaBancariaId"/> (la cuenta desde la que se va a pagar)
    /// los de proveedores que se pagan desde otro banco propio salen como no pagables, con el motivo.
    /// </summary>
    public async Task<Resultado<IReadOnlyList<GastoPagableDto>>> ListarAsync(Guid empresaId, Guid? cuentaBancariaId = null, DateOnly? hasta = null,
        CancellationToken ct = default)
    {
        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<IReadOnlyList<GastoPagableDto>>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        string? ibanCargo = null;
        if (cuentaBancariaId is { } id && id != Guid.Empty)
        {
            var cargo = await Pagos.CuentaCargoAsync(empresaId, empresa, id, _dependencias.Bancos, ct).ConfigureAwait(false);
            if (cargo.EsFallo)
            {
                return Resultado.Fallo<IReadOnlyList<GastoPagableDto>>(cargo.Error);
            }

            ibanCargo = cargo.Valor.Iban;
        }
        else if (!string.IsNullOrWhiteSpace(empresa.Iban))
        {
            ibanCargo = CuentaIban.Normalizar(empresa.Iban) ?? empresa.Iban;
        }

        var hoy = _reloj.Hoy;
        var gastos = (await _gastos.ListarAsync(empresaId, ct).ConfigureAwait(false)).Where(g => EstadosGasto.Computa(g.Estado)).ToList();
        var pagado = await _tesoreria.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Gasto, gastos.Select(g => g.Id).ToList(), ct).ConfigureAwait(false);

        var asignado = await _tesoreria.AsignadoPorVencimientoAsync(TipoDocumentoTesoreria.Gasto, gastos.Select(g => g.Id).ToList(), ct).ConfigureAwait(false);
        var pendientes = new List<(GastoDto Gasto, int TotalPlazos, List<VencimientoGastoPendiente> Abiertos)>();
        foreach (var g in gastos)
        {
            var plazos = g.PendientePorVencimiento(pagado.TryGetValue(g.Id, out var l) ? l : 0m, asignado: asignado.GetValueOrDefault(g.Id));
            var abiertos = plazos.Where(p => p.Pendiente > 0m).ToList();
            if (abiertos.Count > 0 && (hasta is null || abiertos[0].Fecha <= hasta))
            {
                pendientes.Add((g, plazos.Count, abiertos));
            }
        }

        var destinos = await Pagos.DestinosAsync(empresaId, pendientes.Select(p => p.Gasto).ToList(), ibanCargo, hoy, _dependencias, ct).ConfigureAwait(false);
        var lista = pendientes.Select(p =>
        {
            var (g, totalPlazos, abiertos) = p;
            var destino = destinos[g.Id];
            return new GastoPagableDto(
                g.Id, g.Concepto, g.NumeroFacturaProveedor, g.ProveedorId, destino.Nombre, g.Fecha,
                abiertos[0].Fecha, abiertos.Count, totalPlazos, abiertos[0].Fecha < hoy, Redondeo.Dos(abiertos.Sum(v => v.Pendiente)),
                destino.Cuenta is { } c ? CuentaIban.Formatear(c.Iban) : null, destino.Cuenta?.Titular, destino.Banco?.Id, destino.Banco?.Alias,
                destino.Motivo is null, destino.Motivo, destino.Motivo is null && destino.MotivoTransferencia is null, destino.MotivoTransferencia, destino.Bloqueado,
                destino.Motivo is null && destino.MotivoConfirming is null, destino.MotivoConfirming, destino.Medio, destino.FormaPago);
        })
        .OrderBy(x => x.Vence).ThenBy(x => x.ProveedorNombre, StringComparer.CurrentCultureIgnoreCase).ToList();
        return Resultado.Ok<IReadOnlyList<GastoPagableDto>>(lista);
    }
}
