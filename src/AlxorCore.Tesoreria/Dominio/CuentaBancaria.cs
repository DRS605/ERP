using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Tesoreria.Dominio;

/// <summary>
/// Cuenta bancaria de la empresa: un maestro de tesorería. Agrupa el IBAN, el BIC y el banco bajo un
/// alias para poder referenciarla desde remesas, pagos, conciliación o financiación. Una empresa puede
/// tener varias; se puede marcar una como predeterminada.
/// </summary>
public sealed class CuentaBancaria : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaAlias = 80;
    public const int LongitudMaximaBanco = 80;

    private CuentaBancaria(Guid id)
        : base(id, Guid.Empty)
    {
        Alias = null!;
        Iban = null!;
    }

    private CuentaBancaria(Guid id, Guid empresaId, string alias, string iban, string? bic, string? banco, bool predeterminada, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Alias = alias;
        Iban = iban;
        Bic = bic;
        Banco = banco;
        Predeterminada = predeterminada;
        Activa = true;
        CreadoEn = ahora;
    }

    public string Alias { get; private set; }

    public string Iban { get; private set; }

    public string? Bic { get; private set; }

    /// <summary>Nombre del banco/entidad (informativo).</summary>
    public string? Banco { get; private set; }

    public bool Predeterminada { get; private set; }

    public bool Activa { get; private set; }

    /// <summary>
    /// Saldo contable/bancario actual de la cuenta, mantenido por el usuario (o actualizado desde el
    /// saldo final de un extracto Norma 43). Es la base de la posición de tesorería consolidada.
    /// </summary>
    public decimal SaldoActual { get; private set; }

    /// <summary>Cuándo se actualizó por última vez el saldo (null si nunca se ha fijado).</summary>
    public DateTimeOffset? SaldoActualizadoEn { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    /// <summary>Fija el saldo actual de la cuenta y registra el instante del cambio.</summary>
    public void ActualizarSaldo(decimal saldo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        SaldoActual = decimal.Round(saldo, 2, MidpointRounding.AwayFromZero);
        SaldoActualizadoEn = reloj.AhoraUtc;
    }

    /// <param name="directorio">Dónde buscar el banco y el BIC que falten: el maestro de entidades bancarias del grupo; sin él, la lista estándar.</param>
    public static Resultado<CuentaBancaria> Crear(Guid empresaId, string? alias, string? iban, string? bic, string? banco, bool predeterminada, IReloj reloj,
        IDirectorioEntidadesBancarias? directorio = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var aliasLimpio = (alias ?? string.Empty).Trim();
        if (aliasLimpio.Length == 0)
        {
            return Resultado.Fallo<CuentaBancaria>(Error.Validacion("cuenta.alias_vacio", "Indica un alias para la cuenta (p. ej. «Cuenta principal BBVA»)."));
        }

        if (aliasLimpio.Length > LongitudMaximaAlias)
        {
            return Resultado.Fallo<CuentaBancaria>(Error.Validacion("cuenta.alias_largo", $"El alias no puede superar {LongitudMaximaAlias} caracteres."));
        }

        var datos = Revisar(iban, bic, banco, ibanActual: null, directorio);
        if (datos.EsFallo)
        {
            return Resultado.Fallo<CuentaBancaria>(datos.Error);
        }

        var (ibanNormalizado, bicLimpio, bancoLimpio) = datos.Valor;
        var cuenta = new CuentaBancaria(Guid.NewGuid(), empresaId, aliasLimpio, ibanNormalizado, bicLimpio, bancoLimpio, predeterminada, reloj.AhoraUtc);
        return Resultado.Ok(cuenta);
    }

    public Resultado Actualizar(string? alias, string? iban, string? bic, string? banco, IDirectorioEntidadesBancarias? directorio = null)
    {
        var aliasLimpio = (alias ?? string.Empty).Trim();
        if (aliasLimpio.Length == 0)
        {
            return Resultado.Fallo(Error.Validacion("cuenta.alias_vacio", "Indica un alias para la cuenta (p. ej. «Cuenta principal BBVA»)."));
        }

        if (aliasLimpio.Length > LongitudMaximaAlias)
        {
            return Resultado.Fallo(Error.Validacion("cuenta.alias_largo", $"El alias no puede superar {LongitudMaximaAlias} caracteres."));
        }

        var datos = Revisar(iban, bic, banco, Iban, directorio);
        if (datos.EsFallo)
        {
            return Resultado.Fallo(datos.Error);
        }

        Alias = aliasLimpio;
        (Iban, Bic, Banco) = datos.Valor;
        return Resultado.Ok();
    }

    public void MarcarPredeterminada(bool valor) => Predeterminada = valor;

    public void Activar(bool valor) => Activa = valor;

    /// <summary>Normaliza un IBAN: sin espacios y en mayúsculas.</summary>
    public static string NormalizarIban(string? iban) => CuentaIban.Normalizar(iban) ?? string.Empty;

    // IBAN con sus dígitos de control (regla única de CuentaIban), BIC bien formado y, si faltan, banco y
    // BIC tomados del maestro de entidades (o de la lista estándar). Un IBAN ya guardado que no cambia no se vuelve a validar.
    private static Resultado<(string Iban, string? Bic, string? Banco)> Revisar(string? iban, string? bic, string? banco, string? ibanActual,
        IDirectorioEntidadesBancarias? directorio)
    {
        var normalizado = CuentaIban.Normalizar(iban);
        var revisado = ibanActual is not null && normalizado == ibanActual ? Resultado.Ok(ibanActual) : CuentaIban.Exigir(iban);
        if (revisado.EsFallo)
        {
            return Resultado.Fallo<(string, string?, string?)>(revisado.Error);
        }

        var bicRevisado = CodigoBic.Revisar(bic);
        if (bicRevisado.EsFallo)
        {
            return Resultado.Fallo<(string, string?, string?)>(bicRevisado.Error);
        }

        var conocida = (directorio ?? EntidadesBancarias.Estandar).DeIban(revisado.Valor);
        var bancoLimpio = string.IsNullOrWhiteSpace(banco) ? conocida?.Nombre : banco.Trim();
        if (bancoLimpio is { Length: > LongitudMaximaBanco })
        {
            bancoLimpio = bancoLimpio[..LongitudMaximaBanco];
        }

        return Resultado.Ok((revisado.Valor, bicRevisado.Valor ?? conocida?.Bic, bancoLimpio));
    }
}
