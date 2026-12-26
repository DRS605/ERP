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
/// Cuenta de la empresa desde la que se paga (el ordenante): un banco propio elegido (<paramref name="Id"/>) o,
/// sin elegir, el IBAN de los datos de cobro de la empresa.
/// </summary>
public sealed record CuentaCargoPago(Guid? Id, string Iban, string? BicCuenta = null)
{
    /// <summary>BIC del banco: el de la cuenta o, si no lo tiene escrito, el que corresponde a su IBAN.</summary>
    public string? Bic => string.IsNullOrWhiteSpace(BicCuenta) ? EntidadesBancarias.DeIban(Iban)?.Bic : BicCuenta.Trim();

    /// <summary>El sufijo que dio la entidad para esa cuenta. Null = 000.</summary>
    public string? Sufijo { get; init; }

    public VersionSepa Version { get; init; } = VersionSepa.V2009;

    /// <summary>El formato en el que la entidad admite el confirming.</summary>
    public FormatoConfirming Confirming { get; init; } = FormatoConfirming.Aef;

    public string? ContratoConfirming { get; init; }

    /// <summary>La de un banco propio. Con <paramref name="cuenta"/> null, el IBAN de los datos de cobro de la empresa.</summary>
    internal static CuentaCargoPago De(CuentaBancaria? cuenta, string iban) => new(cuenta?.Id, iban, cuenta?.Bic)
    {
        Sufijo = cuenta?.SufijoOrdenante, Version = cuenta?.VersionSepa ?? VersionSepa.V2009,
        Confirming = cuenta?.FormatoConfirming ?? FormatoConfirming.Aef, ContratoConfirming = cuenta?.ContratoConfirming,
    };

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
    ICondicionesTerceros? Condiciones, IRepositorioCuentasBancarias? Bancos);

/// <summary>Lo que se necesita saber de un documento para decidir cómo se paga.</summary>
/// <param name="Medio">El de su forma de pago. Sin indicar = el habitual del proveedor.</param>
internal sealed record DocumentoDePago(Guid Id, Guid? ProveedorId, string Proveedor, string Divisa, MedioPago Medio, string? FormaPago)
{
    public static DocumentoDePago De(LineaCartera l) => new(l.DocumentoId, l.TerceroId, l.Tercero, l.Divisa, Enum.TryParse<MedioPago>(l.Medio, out var medio) ? medio : MedioPago.NoIndicado, l.FormaPago);
}

/// <summary>Desde qué cuenta y a cuál se paga.</summary>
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
                ? Resultado.Ok(CuentaCargoPago.De(cuenta, CuentaIban.Normalizar(cuenta.Iban) ?? cuenta.Iban))
                : Resultado.Fallo<CuentaCargoPago>(Error.Validacion("pagos.cuenta_cargo_no_valida", "La cuenta de cargo seleccionada no es una cuenta bancaria activa de la empresa."));
        }

        return string.IsNullOrWhiteSpace(empresa.Iban)
            ? Resultado.Fallo<CuentaCargoPago>(Error.Validacion("pagos.empresa_sin_iban",
                "Selecciona la cuenta de cargo o configura el IBAN de la empresa (Ajustes → Datos de cobro)."))
            : Resultado.Ok(await DeLaEmpresaAsync(empresaId, CuentaIban.Normalizar(empresa.Iban) ?? empresa.Iban, bancos, ct).ConfigureAwait(false));
    }

    // La de los datos de cobro suele estar también en el maestro de cuentas: con su ficha se sabe el sufijo y en qué cuenta se registran los pagos.
    private static async Task<CuentaCargoPago> DeLaEmpresaAsync(Guid empresaId, string iban, IRepositorioCuentasBancarias? bancos, CancellationToken ct)
    {
        var cuenta = bancos is null ? null : (await bancos.ListarAsync(empresaId, ct).ConfigureAwait(false)).FirstOrDefault(c => c.Activa && (CuentaIban.Normalizar(c.Iban) ?? c.Iban) == iban);
        return CuentaCargoPago.De(cuenta, iban);
    }

    /// <summary>
    /// A dónde y desde dónde se paga cada documento con cargo en <paramref name="ibanCargo"/>: la cuenta de las
    /// condiciones del proveedor en la empresa (si sigue activa y es suya) o su predeterminada para pagos; y su banco
    /// propio, si lo fija (un proveedor que se paga desde otro banco no entra en esta remesa).
    /// </summary>
    public static async Task<IReadOnlyDictionary<Guid, DestinoPago>> DestinosAsync(Guid empresaId, IReadOnlyCollection<DocumentoDePago> documentos, string? ibanCargo,
        DateOnly? fecha, DependenciasPago d, CancellationToken ct)
    {
        var proveedores = new Dictionary<Guid, ProveedorDto?>();
        foreach (var pid in documentos.Select(g => g.ProveedorId).OfType<Guid>().Distinct())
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

        var bloqueos = new Dictionary<Guid, string?>();
        var destinos = new Dictionary<Guid, DestinoPago>();
        foreach (var documento in documentos.DistinctBy(g => g.Id))
        {
            var proveedor = documento.ProveedorId is { } pid ? proveedores.GetValueOrDefault(pid) : null;
            var nombre = proveedor?.Nombre ?? documento.Proveedor;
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

            if (motivo is null && !DivisasConocidas.EsEuro(documento.Divisa))
            {
                motivo = $"está en {documento.Divisa}, y las remesas de pagos van en euros.";
            }

            // Medio de pago: el de la forma de pago del gasto o, si no lo dice, el habitual del proveedor. Un recibo
            // domiciliado, efectivo, cheque… no sale en un fichero bancario; confirming y transferencia, cada uno en el suyo.
            var conMedio = documento.Medio != MedioPago.NoIndicado;
            var medio = conMedio ? documento.Medio : proveedor is not null ? (MedioPago)(int)proveedor.FormaPago : MedioPago.NoIndicado;
            var deDonde = conMedio ? $"forma de pago «{documento.FormaPago}»" : "medio habitual del proveedor";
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
            destinos[documento.Id] = new DestinoPago(nombre, cuenta, banco, motivo, motivoTransferencia, bloqueado, motivoConfirming, medio, documento.FormaPago);
        }

        return destinos;
    }
}
