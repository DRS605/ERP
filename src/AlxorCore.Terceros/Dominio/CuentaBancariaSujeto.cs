using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>Para qué se usa por defecto una cuenta bancaria de un sujeto.</summary>
public enum UsoCuentaBancaria
{
    /// <summary>Cobrarle: domiciliar sus recibos (adeudos SEPA). La del cliente.</summary>
    Cobros = 1,

    /// <summary>Pagarle: transferencias y confirming. La del proveedor, acreedor o agricultor.</summary>
    Pagos = 2,
}

/// <summary>Datos de una cuenta bancaria tal como llegan de la ficha.</summary>
/// <param name="Entidad">Nombre del banco; si viene vacío se toma de la lista de entidades por el IBAN.</param>
/// <param name="Bic">BIC/SWIFT; si viene vacío se toma de la lista de entidades por el IBAN.</param>
public sealed record DatosCuenta(
    string? Iban,
    string? Bic = null,
    string? Entidad = null,
    string? Titular = null,
    bool PredeterminadaCobros = false,
    bool PredeterminadaPagos = false,
    bool Activa = true,
    string? Notas = null);

/// <summary>
/// Una <b>cuenta bancaria</b> de un sujeto: la comparten todas sus fichas (cliente, proveedor,
/// agricultor). Una de las activas es la predeterminada para cobrarle (domiciliar recibos) y otra
/// —o la misma— para pagarle (transferencias); que solo haya una de cada la mantiene
/// <c>CuentasBancariasSujeto</c>. Una cuenta de baja se conserva para consultar, pero no se usa.
/// </summary>
public sealed class CuentaBancariaSujeto : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaTitular = 150;
    public const int LongitudMaximaEntidad = 100;
    public const int LongitudMaximaNotas = 500;

    private CuentaBancariaSujeto(Guid id)
        : base(id, Guid.Empty)
    {
        Iban = null!;
    }

    private CuentaBancariaSujeto(Guid id, Guid grupoId, Guid sujetoId, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        SujetoId = sujetoId;
        Iban = string.Empty;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public Guid SujetoId { get; private set; }

    /// <summary>IBAN normalizado (sin espacios, en mayúsculas), con sus dígitos de control comprobados.</summary>
    public string Iban { get; private set; }

    /// <summary>Código BIC/SWIFT de la entidad. Opcional en SEPA.</summary>
    public string? Bic { get; private set; }

    /// <summary>Nombre del banco.</summary>
    public string? Entidad { get; private set; }

    /// <summary>Titular de la cuenta, si no es el propio sujeto (se usa como nombre en los ficheros SEPA).</summary>
    public string? Titular { get; private set; }

    /// <summary>Es la cuenta en la que se le domicilian los recibos.</summary>
    public bool PredeterminadaCobros { get; private set; }

    /// <summary>Es la cuenta a la que se le paga por transferencia.</summary>
    public bool PredeterminadaPagos { get; private set; }

    /// <summary>False = dada de baja: se conserva, pero no se cobra ni se paga en ella.</summary>
    public bool Activa { get; private set; } = true;

    public string? Notas { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>IBAN en grupos de cuatro.</summary>
    public string IbanFormateado => CuentaIban.Formatear(Iban);

    /// <summary>¿Es de un país de la zona SEPA (se puede domiciliar y transferir en SEPA)?</summary>
    public bool EsSepa => CuentaIban.EsSepa(Iban);

    public bool EsPredeterminada(UsoCuentaBancaria uso) => uso == UsoCuentaBancaria.Cobros ? PredeterminadaCobros : PredeterminadaPagos;

    /// <param name="directorio">Dónde buscar el banco y el BIC que no se escriban: el maestro de entidades bancarias del grupo; sin él, la lista estándar.</param>
    public static Resultado<CuentaBancariaSujeto> Crear(Guid grupoId, Guid sujetoId, DatosCuenta datos, IReloj reloj, IDirectorioEntidadesBancarias? directorio = null)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);
        if (sujetoId == Guid.Empty)
        {
            return Resultado.Fallo<CuentaBancariaSujeto>(Error.Validacion("cuenta.sujeto_requerido", "Falta el sujeto."));
        }

        var cuenta = new CuentaBancariaSujeto(Guid.NewGuid(), grupoId, sujetoId, reloj.AhoraUtc);
        var r = cuenta.Aplicar(datos, reloj, directorio);
        return r.EsFallo ? Resultado.Fallo<CuentaBancariaSujeto>(r.Error) : Resultado.Ok(cuenta);
    }

    public Resultado Actualizar(DatosCuenta datos, IReloj reloj, IDirectorioEntidadesBancarias? directorio = null)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);
        return Aplicar(datos, reloj, directorio);
    }

    /// <summary>La hace predeterminada para ese uso (solo si está activa).</summary>
    public Resultado MarcarPredeterminada(UsoCuentaBancaria uso, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (!Activa)
        {
            return Resultado.Fallo(Error.Validacion("cuenta.baja_predeterminada",
                $"La cuenta {IbanFormateado} está de baja: no puede ser la predeterminada para {(uso == UsoCuentaBancaria.Cobros ? "cobros" : "pagos")}."));
        }

        Fijar(uso, true, reloj);
        return Resultado.Ok();
    }

    /// <summary>Vuelve a darla de alta (sin tocar el resto de sus datos).</summary>
    public void Reactivar(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (!Activa)
        {
            Activa = true;
            ActualizadoEn = reloj.AhoraUtc;
        }
    }

    /// <summary>Deja de ser la predeterminada para ese uso.</summary>
    public void QuitarPredeterminada(UsoCuentaBancaria uso, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Fijar(uso, false, reloj);
    }

    private void Fijar(UsoCuentaBancaria uso, bool valor, IReloj reloj)
    {
        if (EsPredeterminada(uso) == valor)
        {
            return;
        }

        if (uso == UsoCuentaBancaria.Cobros)
        {
            PredeterminadaCobros = valor;
        }
        else
        {
            PredeterminadaPagos = valor;
        }

        ActualizadoEn = reloj.AhoraUtc;
    }

    private Resultado Aplicar(DatosCuenta datos, IReloj reloj, IDirectorioEntidadesBancarias? directorio)
    {
        // Un IBAN ya guardado que no cambia no se vuelve a validar: una cuenta antigua mal escrita no
        // impide tocar su titular o sus notas (la remesa y las transferencias sí la rechazan).
        var sinCambio = Iban.Length > 0 && CuentaIban.Normalizar(datos.Iban) == Iban;
        var iban = sinCambio ? Resultado.Ok(Iban) : CuentaIban.Exigir(datos.Iban);
        if (iban.EsFallo)
        {
            return Resultado.Fallo(iban.Error);
        }

        var bic = CodigoBic.Revisar(datos.Bic);
        if (bic.EsFallo)
        {
            return Resultado.Fallo(Error.Validacion(bic.Error.Codigo, $"Cuenta {CuentaIban.Formatear(iban.Valor)}: {bic.Error.Mensaje}"));
        }

        if (!datos.Activa && (datos.PredeterminadaCobros || datos.PredeterminadaPagos))
        {
            return Resultado.Fallo(Error.Validacion("cuenta.baja_predeterminada",
                $"La cuenta {CuentaIban.Formatear(iban.Valor)} está de baja: no puede ser la predeterminada para cobros ni para pagos."));
        }

        var conocida = (directorio ?? EntidadesBancarias.Estandar).DeIban(iban.Valor);
        Iban = iban.Valor;
        Bic = bic.Valor ?? conocida?.Bic;
        Entidad = DireccionSujeto.Recortar(datos.Entidad, LongitudMaximaEntidad) ?? conocida?.Nombre;
        Titular = DireccionSujeto.Recortar(datos.Titular, LongitudMaximaTitular);
        PredeterminadaCobros = datos.PredeterminadaCobros;
        PredeterminadaPagos = datos.PredeterminadaPagos;
        Activa = datos.Activa;
        Notas = DireccionSujeto.Recortar(datos.Notas, LongitudMaximaNotas);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }
}
