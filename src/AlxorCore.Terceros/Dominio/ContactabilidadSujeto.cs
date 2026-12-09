using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>Uso de una dirección de un sujeto.</summary>
public enum UsoDireccion
{
    /// <summary>Domicilio fiscal (el que figura en facturas).</summary>
    Fiscal = 1,

    /// <summary>Dirección de envío/entrega de mercancía.</summary>
    Envio = 2,

    /// <summary>Dirección de facturación (si difiere de la fiscal).</summary>
    Facturacion = 3,

    /// <summary>Otra dirección.</summary>
    Otra = 4,
}

/// <summary>Una de las <b>direcciones</b> de un sujeto (fiscal, de envío…). Un sujeto puede tener varias.</summary>
public sealed class DireccionSujeto : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaNombre = 150;

    private DireccionSujeto(Guid id)
        : base(id, Guid.Empty)
    {
        Direccion = Direccion.Vacia;
    }

    private DireccionSujeto(Guid id, Guid grupoId, Guid sujetoId, UsoDireccion uso, string? nombre, Direccion direccion, bool predeterminada, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        SujetoId = sujetoId;
        Uso = uso;
        Nombre = Recortar(nombre, LongitudMaximaNombre);
        Direccion = direccion;
        Predeterminada = predeterminada;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public Guid SujetoId { get; private set; }

    public UsoDireccion Uso { get; private set; }

    /// <summary>Etiqueta de la dirección (p. ej. «Almacén central», «Tienda centro»). Opcional.</summary>
    public string? Nombre { get; private set; }

    public Direccion Direccion { get; private set; }

    /// <summary>¿Es la dirección por defecto para su uso?</summary>
    public bool Predeterminada { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<DireccionSujeto> Crear(Guid grupoId, Guid sujetoId, UsoDireccion uso, string? nombre, Direccion direccion, bool predeterminada, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(direccion);
        ArgumentNullException.ThrowIfNull(reloj);
        if (sujetoId == Guid.Empty)
        {
            return Resultado.Fallo<DireccionSujeto>(Error.Validacion("direccion.sujeto_requerido", "Falta el sujeto."));
        }

        return Resultado.Ok(new DireccionSujeto(Guid.NewGuid(), grupoId, sujetoId, uso, nombre, direccion, predeterminada, reloj.AhoraUtc));
    }

    public void Actualizar(UsoDireccion uso, string? nombre, Direccion direccion, bool predeterminada, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(direccion);
        ArgumentNullException.ThrowIfNull(reloj);
        Uso = uso;
        Nombre = Recortar(nombre, LongitudMaximaNombre);
        Direccion = direccion;
        Predeterminada = predeterminada;
        ActualizadoEn = reloj.AhoraUtc;
    }

    internal static string? Recortar(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var limpio = valor.Trim();
        return limpio.Length > max ? limpio[..max] : limpio;
    }
}

/// <summary>Una <b>persona de contacto</b> de un sujeto (comercial, administración…). Varias por sujeto.</summary>
public sealed class ContactoSujeto : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaxima = 100;

    private ContactoSujeto(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
    }

    private ContactoSujeto(Guid id, Guid grupoId, Guid sujetoId, string nombre, string? cargo, string? telefono, string? movil, string? email, bool principal, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        SujetoId = sujetoId;
        Nombre = nombre;
        Cargo = cargo;
        Telefono = telefono;
        Movil = movil;
        Email = email;
        Principal = principal;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public Guid SujetoId { get; private set; }

    public string Nombre { get; private set; }

    public string? Cargo { get; private set; }

    public string? Telefono { get; private set; }

    public string? Movil { get; private set; }

    public string? Email { get; private set; }

    /// <summary>¿Es el contacto principal del sujeto?</summary>
    public bool Principal { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<ContactoSujeto> Crear(Guid grupoId, Guid sujetoId, string? nombre, string? cargo, string? telefono, string? movil, string? email, bool principal, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (sujetoId == Guid.Empty)
        {
            return Resultado.Fallo<ContactoSujeto>(Error.Validacion("contacto.sujeto_requerido", "Falta el sujeto."));
        }

        if (string.IsNullOrWhiteSpace(nombre))
        {
            return Resultado.Fallo<ContactoSujeto>(Error.Validacion("contacto.nombre_vacio", "El nombre del contacto es obligatorio."));
        }

        return Resultado.Ok(new ContactoSujeto(Guid.NewGuid(), grupoId, sujetoId, nombre.Trim(),
            N(cargo), N(telefono), N(movil), N(email), principal, reloj.AhoraUtc));
    }

    public Resultado Actualizar(string? nombre, string? cargo, string? telefono, string? movil, string? email, bool principal, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return Resultado.Fallo(Error.Validacion("contacto.nombre_vacio", "El nombre del contacto es obligatorio."));
        }

        Nombre = nombre.Trim();
        Cargo = N(cargo);
        Telefono = N(telefono);
        Movil = N(movil);
        Email = N(email);
        Principal = principal;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    private static string? N(string? v) => string.IsNullOrWhiteSpace(v) ? null : (v.Trim().Length > LongitudMaxima ? v.Trim()[..LongitudMaxima] : v.Trim());
}

/// <summary>Una <b>cuenta bancaria</b> de un sujeto (para domiciliar cobros o pagar). Varias por sujeto.</summary>
public sealed class CuentaBancariaSujeto : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaTitular = 150;

    private CuentaBancariaSujeto(Guid id)
        : base(id, Guid.Empty)
    {
        Iban = null!;
    }

    private CuentaBancariaSujeto(Guid id, Guid grupoId, Guid sujetoId, string iban, string? bic, string? titular, bool predeterminada, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        SujetoId = sujetoId;
        Iban = iban;
        Bic = bic;
        Titular = titular;
        Predeterminada = predeterminada;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public Guid SujetoId { get; private set; }

    public string Iban { get; private set; }

    /// <summary>Código BIC/SWIFT de la entidad. Opcional.</summary>
    public string? Bic { get; private set; }

    /// <summary>Titular de la cuenta, si difiere del nombre del sujeto. Opcional.</summary>
    public string? Titular { get; private set; }

    public bool Predeterminada { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<CuentaBancariaSujeto> Crear(Guid grupoId, Guid sujetoId, string? iban, string? bic, string? titular, bool predeterminada, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (sujetoId == Guid.Empty)
        {
            return Resultado.Fallo<CuentaBancariaSujeto>(Error.Validacion("cuenta.sujeto_requerido", "Falta el sujeto."));
        }

        var ibanN = NormalizarIban(iban);
        if (ibanN is null || ibanN.Length < 5)
        {
            return Resultado.Fallo<CuentaBancariaSujeto>(Error.Validacion("cuenta.iban_invalido", "El IBAN no es válido."));
        }

        return Resultado.Ok(new CuentaBancariaSujeto(Guid.NewGuid(), grupoId, sujetoId, ibanN, NormalizarBic(bic),
            DireccionSujeto.Recortar(titular, LongitudMaximaTitular), predeterminada, reloj.AhoraUtc));
    }

    public Resultado Actualizar(string? iban, string? bic, string? titular, bool predeterminada, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var ibanN = NormalizarIban(iban);
        if (ibanN is null || ibanN.Length < 5)
        {
            return Resultado.Fallo(Error.Validacion("cuenta.iban_invalido", "El IBAN no es válido."));
        }

        Iban = ibanN;
        Bic = NormalizarBic(bic);
        Titular = DireccionSujeto.Recortar(titular, LongitudMaximaTitular);
        Predeterminada = predeterminada;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    private static string? NormalizarIban(string? iban) =>
        string.IsNullOrWhiteSpace(iban) ? null : new string(iban.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    private static string? NormalizarBic(string? bic) =>
        string.IsNullOrWhiteSpace(bic) ? null : new string(bic.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
}
