using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Tesoreria.Dominio;

/// <summary>De qué es la cuenta.</summary>
public enum TipoCuentaBancaria
{
    /// <summary>Cuenta corriente: su saldo es dinero de la empresa.</summary>
    Corriente = 1,

    /// <summary>Póliza de crédito: su saldo es lo que se ha dispuesto, y se puede disponer hasta su límite.</summary>
    Credito = 2,
}

/// <summary>
/// Las condiciones pactadas con el banco, con las que se propone lo que cobrará por cada operación. Los porcentajes van sobre el importe de cada
/// recibo o efecto. Null = no pactada: no se propone nada.
/// </summary>
public sealed record CondicionesBancarias
{
    public static readonly CondicionesBancarias Ninguna = new();

    /// <summary>Lo que cobra por presentar una remesa, sea cual sea su importe.</summary>
    public decimal? GastoRemesa { get; init; }

    /// <summary>Gestión de cobro: comisión de cada recibo o efecto.</summary>
    public decimal? GestionPorcentaje { get; init; }

    /// <summary>Gestión de cobro: lo menos que cobra por cada uno.</summary>
    public decimal? GestionMinimo { get; init; }

    /// <summary>Descuento: hasta cuánto anticipa el banco en total. Null = sin línea de descuento pactada.</summary>
    public decimal? DescuentoLimite { get; init; }

    /// <summary>Descuento: interés anual.</summary>
    public decimal? DescuentoInteres { get; init; }

    /// <summary>Descuento: los días de interés que cobra como mínimo aunque falten menos para el vencimiento.</summary>
    public int? DescuentoDiasMinimos { get; init; }

    public decimal? DescuentoPorcentaje { get; init; }

    public decimal? DescuentoMinimo { get; init; }

    /// <summary>Devolución de un recibo o efecto.</summary>
    public decimal? DevolucionPorcentaje { get; init; }

    public decimal? DevolucionMinimo { get; init; }

    /// <summary>Lo que cobra por cada transferencia emitida.</summary>
    public decimal? Transferencia { get; init; }

    /// <summary>El IVA de sus comisiones por gestión de cobro. Las del descuento y los intereses están exentos (LIVA, art. 20.Uno.18.º).</summary>
    public decimal? IvaComisiones { get; init; }

    /// <summary>Póliza de crédito: hasta cuánto se puede disponer.</summary>
    public decimal? CreditoLimite { get; init; }

    public DateOnly? CreditoVencimiento { get; init; }

    /// <summary>Póliza de crédito: interés anual de lo dispuesto.</summary>
    public decimal? CreditoInteres { get; init; }

    /// <summary>Póliza de crédito: comisión sobre lo que no se dispone.</summary>
    public decimal? CreditoNoDispuesto { get; init; }

    private const decimal PorcentajeMaximo = 100m;
    private const decimal ImporteMaximo = 1_000_000_000m;
    private const int DiasMaximos = 366;

    internal Error? Comprobar()
    {
        decimal?[] porcentajes = [GestionPorcentaje, DescuentoInteres, DescuentoPorcentaje, DevolucionPorcentaje, IvaComisiones, CreditoInteres, CreditoNoDispuesto];
        if (porcentajes.Any(p => p is < 0m or > PorcentajeMaximo))
        {
            return Error.Validacion("cuenta.porcentaje_no_valido", "Los porcentajes de las condiciones bancarias van de 0 a 100.");
        }

        decimal?[] importes = [GastoRemesa, GestionMinimo, DescuentoLimite, DescuentoMinimo, DevolucionMinimo, Transferencia, CreditoLimite];
        if (importes.Any(i => i is < 0m or > ImporteMaximo))
        {
            return Error.Validacion("cuenta.importe_no_valido", "Los importes de las condiciones bancarias no pueden ser negativos ni superar los mil millones.");
        }

        return DescuentoDiasMinimos is < 0 or > DiasMaximos
            ? Error.Validacion("cuenta.dias_no_validos", $"Los días mínimos de descuento van de 0 a {DiasMaximos}.")
            : null;
    }
}

/// <summary>El formato en el que admite la entidad las órdenes de confirming.</summary>
public enum FormatoConfirming
{
    /// <summary>El estándar de la Asociación Española de Factoring.</summary>
    Aef = 1,

    /// <summary>El basado en el Cuaderno 68.</summary>
    Cuaderno68 = 2,
}

/// <summary>La versión de los ficheros SEPA que admite la entidad.</summary>
public enum VersionSepa
{
    /// <summary>La de 2009: pain.001.001.03 y pain.008.001.02.</summary>
    V2009 = 1,

    /// <summary>La de 2019: pain.001.001.09 y pain.008.001.08.</summary>
    V2019 = 2,
}

/// <summary>Los datos de la ficha de una cuenta bancaria.</summary>
public sealed record DatosFichaCuenta(string? Alias, string? Iban, string? Bic = null, string? Banco = null)
{
    /// <summary>Único en la empresa. Null = el que tenía o, si es nueva, el siguiente.</summary>
    public string? Codigo { get; init; }

    public TipoCuentaBancaria Tipo { get; init; } = TipoCuentaBancaria.Corriente;

    /// <summary>La cuenta contable (572 o 5201). Null = la que tenía o, si no tiene, la siguiente libre.</summary>
    public string? Subcuenta { get; init; }

    /// <summary>Identificador de acreedor SEPA con el que se presentan sus remesas. Null = el de la empresa.</summary>
    public string? IdentificadorAcreedor { get; init; }

    /// <summary>Sufijo que dio el banco para ordenar transferencias (tres posiciones).</summary>
    public string? SufijoOrdenante { get; init; }

    /// <summary>Null = la que tenía o, si es nueva, la de 2009.</summary>
    public VersionSepa? VersionSepa { get; init; }

    /// <summary>Null = el que tuviera.</summary>
    public FormatoConfirming? FormatoConfirming { get; init; }

    public string? ContratoConfirming { get; init; }

    /// <summary>La ficha del banco como acreedor, con la que se registran las facturas de sus comisiones.</summary>
    public Guid? AcreedorId { get; init; }

    public string? Oficina { get; init; }

    public string? Gestor { get; init; }

    public string? Telefono { get; init; }

    public string? Email { get; init; }

    public string? Observaciones { get; init; }

    public CondicionesBancarias? Condiciones { get; init; }
}

/// <summary>
/// Cuenta bancaria de la empresa: un maestro de tesorería. Agrupa el IBAN, el BIC y el banco bajo un
/// alias para poder referenciarla desde remesas, pagos, conciliación o financiación. Una empresa puede
/// tener varias; se puede marcar una como predeterminada.
/// </summary>
public sealed class CuentaBancaria : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaCodigo = 20;
    public const int LongitudMaximaAlias = 80;
    public const int LongitudMaximaBanco = 80;
    public const int LongitudMaximaSubcuenta = 12;
    public const int LongitudMaximaIdentificador = 35;
    public const int LongitudSufijo = 3;
    public const int LongitudMaximaContrato = 20;
    public const int LongitudMaximaTexto = 200;
    public const int LongitudMaximaTelefono = 30;
    public const int LongitudMaximaObservaciones = 1000;

    /// <summary>Bancos e instituciones de crédito, cuentas corrientes.</summary>
    public const string RaizCorriente = "572";

    /// <summary>Deudas a corto plazo por crédito dispuesto.</summary>
    public const string RaizCredito = "5201";

    private CuentaBancaria(Guid id)
        : base(id, Guid.Empty)
    {
        Codigo = null!;
        Alias = null!;
        Iban = null!;
        Condiciones = CondicionesBancarias.Ninguna;
    }

    private CuentaBancaria(Guid id, Guid empresaId, bool predeterminada, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Codigo = string.Empty;
        Alias = string.Empty;
        Iban = string.Empty;
        Condiciones = CondicionesBancarias.Ninguna;
        Tipo = TipoCuentaBancaria.Corriente;
        Predeterminada = predeterminada;
        Activa = true;
        CreadoEn = ahora;
    }

    public string Codigo { get; private set; }

    public string Alias { get; private set; }

    public TipoCuentaBancaria Tipo { get; private set; }

    public string Iban { get; private set; }

    public string? Bic { get; private set; }

    /// <summary>Nombre del banco/entidad (informativo).</summary>
    public string? Banco { get; private set; }

    public bool Predeterminada { get; private set; }

    public bool Activa { get; private set; }

    /// <summary>Su cuenta en el plan contable. Null = todavía no la ha necesitado.</summary>
    public string? Subcuenta { get; private set; }

    public string? IdentificadorAcreedor { get; private set; }

    public string? SufijoOrdenante { get; private set; }

    public VersionSepa VersionSepa { get; private set; } = VersionSepa.V2009;

    public FormatoConfirming FormatoConfirming { get; private set; } = FormatoConfirming.Aef;

    /// <summary>El número del contrato de confirming con la entidad.</summary>
    public string? ContratoConfirming { get; private set; }

    public Guid? AcreedorId { get; private set; }

    public string? Oficina { get; private set; }

    public string? Gestor { get; private set; }

    public string? Telefono { get; private set; }

    public string? Email { get; private set; }

    public string? Observaciones { get; private set; }

    public CondicionesBancarias Condiciones { get; private set; }

    /// <summary>Lo que había en ella al empezar a llevar sus movimientos (en una póliza, en negativo lo dispuesto).</summary>
    public decimal SaldoInicial { get; private set; }

    /// <summary>El día al que corresponde el saldo inicial: cuentan los movimientos posteriores. Null = todos.</summary>
    public DateOnly? FechaSaldoInicial { get; private set; }

    /// <summary>
    /// El último saldo que se sabe del banco: el que escribe el usuario o el final de un extracto Norma 43.
    /// </summary>
    public decimal SaldoActual { get; private set; }

    /// <summary>Cuándo se actualizó por última vez el saldo del banco (null si nunca se ha fijado).</summary>
    public DateTimeOffset? SaldoActualizadoEn { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    /// <summary>La raíz de su cuenta contable.</summary>
    public string Raiz => RaizDe(Tipo);

    public static string RaizDe(TipoCuentaBancaria tipo) => tipo == TipoCuentaBancaria.Credito ? RaizCredito : RaizCorriente;

    /// <summary>Fija el saldo del banco y registra el instante del cambio.</summary>
    public void ActualizarSaldo(decimal saldo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        SaldoActual = Redondeo.Dos(saldo);
        SaldoActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>El saldo del que parten sus movimientos.</summary>
    public void PartirDe(decimal saldo, DateOnly? fecha)
    {
        (SaldoInicial, FechaSaldoInicial) = (Redondeo.Dos(saldo), fecha);
        if (SaldoActualizadoEn is null)
        {
            // Mientras no se sepa otro, el del banco es el de partida.
            SaldoActual = SaldoInicial;
        }
    }

    /// <summary>La cuenta que le ha dado el plan contable.</summary>
    public void PonerSubcuenta(string subcuenta)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subcuenta);
        Subcuenta = subcuenta;
    }

    /// <param name="directorio">Dónde buscar el banco y el BIC que falten: el maestro de entidades bancarias del grupo; sin él, la lista estándar.</param>
    public static Resultado<CuentaBancaria> Crear(Guid empresaId, DatosFichaCuenta datos, bool predeterminada, IReloj reloj, IDirectorioEntidadesBancarias? directorio = null)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);
        var cuenta = new CuentaBancaria(Guid.NewGuid(), empresaId, predeterminada, reloj.AhoraUtc);
        var puestos = cuenta.Actualizar(datos, directorio);
        return puestos.EsFallo ? Resultado.Fallo<CuentaBancaria>(puestos.Error) : Resultado.Ok(cuenta);
    }

    /// <summary>Pone los datos de la ficha. Si algo no vale no cambia nada.</summary>
    public Resultado Actualizar(DatosFichaCuenta datos, IDirectorioEntidadesBancarias? directorio = null)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var alias = Limpio(datos.Alias);
        if (alias is null)
        {
            return Fallo("cuenta.alias_vacio", "Indica un alias para la cuenta (p. ej. «Cuenta principal BBVA»).");
        }

        if (alias.Length > LongitudMaximaAlias)
        {
            return Fallo("cuenta.alias_largo", $"El alias no puede superar {LongitudMaximaAlias} caracteres.");
        }

        var codigo = Limpio(datos.Codigo) ?? Codigo;
        if (codigo.Length > LongitudMaximaCodigo)
        {
            return Fallo("cuenta.codigo_largo", $"El código no puede superar {LongitudMaximaCodigo} caracteres.");
        }

        var banco = Revisar(datos.Iban, datos.Bic, datos.Banco, Iban, directorio);
        if (banco.EsFallo)
        {
            return Resultado.Fallo(banco.Error);
        }

        var subcuenta = Limpio(datos.Subcuenta);
        if (subcuenta is not null && (subcuenta.Length > LongitudMaximaSubcuenta || !subcuenta.All(char.IsAsciiDigit) || !subcuenta.StartsWith(RaizDe(datos.Tipo)[..2], StringComparison.Ordinal)))
        {
            return Fallo("cuenta.subcuenta_no_valida", datos.Tipo == TipoCuentaBancaria.Credito
                ? "La cuenta contable de una póliza de crédito es de tesorería o de deudas a corto plazo (52…), como 5201."
                : "La cuenta contable de un banco es de tesorería (57…), como 572.");
        }

        var identificador = IdentificadorAcreedorSepa.Normalizar(datos.IdentificadorAcreedor);
        if (identificador is not null && identificador != IdentificadorAcreedor && IdentificadorAcreedorSepa.Revisar(identificador) is { EsFallo: true } noEsSuyo)
        {
            return Resultado.Fallo(noEsSuyo.Error);
        }

        var sufijo = Limpio(datos.SufijoOrdenante)?.ToUpperInvariant();
        if (sufijo is not null && (sufijo.Length != LongitudSufijo || !sufijo.All(char.IsAsciiLetterOrDigit)))
        {
            return Fallo("cuenta.sufijo_no_valido", $"El sufijo del ordenante tiene {LongitudSufijo} posiciones, como 000 o 001.");
        }

        var contrato = Limpio(datos.ContratoConfirming)?.ToUpperInvariant();
        if (contrato?.Length > LongitudMaximaContrato)
        {
            return Fallo("cuenta.contrato_largo", $"El contrato de confirming no puede superar {LongitudMaximaContrato} caracteres.");
        }

        var (oficina, gestor, telefono, observaciones) = (Limpio(datos.Oficina), Limpio(datos.Gestor), Limpio(datos.Telefono), Limpio(datos.Observaciones));
        if (oficina?.Length > LongitudMaximaTexto || gestor?.Length > LongitudMaximaTexto || telefono?.Length > LongitudMaximaTelefono || observaciones?.Length > LongitudMaximaObservaciones)
        {
            return Fallo("cuenta.texto_largo",
                $"La oficina y el gestor admiten {LongitudMaximaTexto} caracteres, el teléfono {LongitudMaximaTelefono} y las observaciones {LongitudMaximaObservaciones}.");
        }

        var email = CorreoElectronico.Revisar(datos.Email);
        if (email.EsFallo)
        {
            return Resultado.Fallo(email.Error);
        }

        var condiciones = datos.Condiciones ?? Condiciones;
        if (condiciones.Comprobar() is { } noVale)
        {
            return Resultado.Fallo(noVale);
        }

        // Una póliza no es una cuenta corriente: al cambiar de tipo, su cuenta contable deja de valer.
        var cambiaDeTipo = Tipo != datos.Tipo;
        (Codigo, Alias, Tipo) = (codigo, alias, datos.Tipo);
        (Iban, Bic, Banco) = banco.Valor;
        Subcuenta = subcuenta ?? (cambiaDeTipo ? null : Subcuenta);
        (IdentificadorAcreedor, SufijoOrdenante) = (identificador, sufijo);
        VersionSepa = datos.VersionSepa is { } version && Enum.IsDefined(version) ? version : VersionSepa;
        FormatoConfirming = datos.FormatoConfirming is { } formato && Enum.IsDefined(formato) ? formato : FormatoConfirming;
        ContratoConfirming = contrato;
        AcreedorId = datos.AcreedorId == Guid.Empty ? null : datos.AcreedorId;
        (Oficina, Gestor, Telefono, Email, Observaciones) = (oficina, gestor, telefono, email.Valor, observaciones);
        Condiciones = condiciones;
        return Resultado.Ok();
    }

    public void MarcarPredeterminada(bool valor) => Predeterminada = valor;

    /// <summary>De baja no se ofrece en los documentos nuevos; sus movimientos se conservan.</summary>
    public void Activar(bool valor) => Activa = valor;

    /// <summary>Normaliza un IBAN: sin espacios y en mayúsculas.</summary>
    public static string NormalizarIban(string? iban) => CuentaIban.Normalizar(iban) ?? string.Empty;

    // IBAN con sus dígitos de control (regla única de CuentaIban), BIC bien formado y, si faltan, banco y
    // BIC tomados del maestro de entidades (o de la lista estándar). Un IBAN ya guardado que no cambia no se vuelve a validar.
    private static Resultado<(string Iban, string? Bic, string? Banco)> Revisar(string? iban, string? bic, string? banco, string ibanActual,
        IDirectorioEntidadesBancarias? directorio)
    {
        var normalizado = CuentaIban.Normalizar(iban);
        var revisado = ibanActual.Length > 0 && normalizado == ibanActual ? Resultado.Ok(ibanActual) : CuentaIban.Exigir(iban);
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

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static Resultado Fallo(string codigo, string mensaje) => Resultado.Fallo(Error.Validacion(codigo, mensaje));
}
