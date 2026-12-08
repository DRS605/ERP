using System.Text.RegularExpressions;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Tesoreria.Dominio;

/// <summary>
/// Cuenta bancaria de la empresa: un maestro de tesorería. Agrupa el IBAN, el BIC y el banco bajo un
/// alias para poder referenciarla desde remesas, pagos, conciliación o financiación. Una empresa puede
/// tener varias; se puede marcar una como predeterminada.
/// </summary>
public sealed partial class CuentaBancaria : RaizAgregadoEmpresa<Guid>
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

    public static Resultado<CuentaBancaria> Crear(Guid empresaId, string? alias, string? iban, string? bic, string? banco, bool predeterminada, IReloj reloj)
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

        var ibanNormalizado = NormalizarIban(iban);
        if (!IbanTieneFormato(ibanNormalizado))
        {
            return Resultado.Fallo<CuentaBancaria>(Error.Validacion("cuenta.iban_invalido", "El IBAN no tiene un formato válido."));
        }

        var bicLimpio = string.IsNullOrWhiteSpace(bic) ? null : bic.Trim().ToUpperInvariant();
        var bancoLimpio = string.IsNullOrWhiteSpace(banco) ? null : banco.Trim();
        if (bancoLimpio is { Length: > LongitudMaximaBanco })
        {
            bancoLimpio = bancoLimpio[..LongitudMaximaBanco];
        }

        var cuenta = new CuentaBancaria(Guid.NewGuid(), empresaId, aliasLimpio, ibanNormalizado, bicLimpio, bancoLimpio, predeterminada, reloj.AhoraUtc);
        return Resultado.Ok(cuenta);
    }

    public Resultado Actualizar(string? alias, string? iban, string? bic, string? banco)
    {
        var actualizada = Crear(EmpresaId, alias, iban, bic, banco, Predeterminada, new RelojFijo(CreadoEn));
        if (actualizada.EsFallo)
        {
            return Resultado.Fallo(actualizada.Error);
        }

        Alias = actualizada.Valor.Alias;
        Iban = actualizada.Valor.Iban;
        Bic = actualizada.Valor.Bic;
        Banco = actualizada.Valor.Banco;
        return Resultado.Ok();
    }

    public void MarcarPredeterminada(bool valor) => Predeterminada = valor;

    public void Activar(bool valor) => Activa = valor;

    /// <summary>Normaliza un IBAN: sin espacios y en mayúsculas.</summary>
    public static string NormalizarIban(string? iban) => (iban ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();

    private static bool IbanTieneFormato(string iban) => iban.Length is >= 15 and <= 34 && RegexIban().IsMatch(iban);

    [GeneratedRegex("^[A-Z]{2}[0-9]{2}[A-Z0-9]{11,30}$")]
    private static partial Regex RegexIban();

    private sealed class RelojFijo : IReloj
    {
        private readonly DateTimeOffset _ahora;
        public RelojFijo(DateTimeOffset ahora) => _ahora = ahora;
        public DateTimeOffset AhoraUtc => _ahora;
    }
}
