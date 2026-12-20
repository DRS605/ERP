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

/// <summary>
/// Una de las <b>direcciones</b> de un sujeto (envío, facturación, otras). Un sujeto puede tener varias;
/// una por uso es la predeterminada. Las de envío llevan quién recibe, su teléfono y las instrucciones
/// de entrega (horario de descarga, muelle…), que acompañan al pedido y al albarán.
/// </summary>
public sealed class DireccionSujeto : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaNombre = 150;
    public const int LongitudMaximaContacto = 100;
    public const int LongitudMaximaObservaciones = 500;

    private DireccionSujeto(Guid id)
        : base(id, Guid.Empty)
    {
        Direccion = Direccion.Vacia;
    }

    private DireccionSujeto(Guid id, Guid grupoId, Guid sujetoId, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        SujetoId = sujetoId;
        Direccion = Direccion.Vacia;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public Guid SujetoId { get; private set; }

    public UsoDireccion Uso { get; private set; }

    /// <summary>Etiqueta de la dirección (p. ej. «Almacén central», «Tienda centro»). Opcional.</summary>
    public string? Nombre { get; private set; }

    public Direccion Direccion { get; private set; }

    /// <summary>Persona que recibe en esta dirección. Opcional.</summary>
    public string? Contacto { get; private set; }

    /// <summary>Teléfono de la dirección (el del almacén o la tienda). Opcional.</summary>
    public string? Telefono { get; private set; }

    /// <summary>Horario e instrucciones de entrega. Opcional.</summary>
    public string? Observaciones { get; private set; }

    /// <summary>¿Es la dirección por defecto para su uso?</summary>
    public bool Predeterminada { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<DireccionSujeto> Crear(Guid grupoId, Guid sujetoId, UsoDireccion uso, string? nombre, Direccion direccion, bool predeterminada, IReloj reloj,
        string? contacto = null, string? telefono = null, string? observaciones = null)
    {
        ArgumentNullException.ThrowIfNull(direccion);
        ArgumentNullException.ThrowIfNull(reloj);
        if (sujetoId == Guid.Empty)
        {
            return Resultado.Fallo<DireccionSujeto>(Error.Validacion("direccion.sujeto_requerido", "Falta el sujeto."));
        }

        var d = new DireccionSujeto(Guid.NewGuid(), grupoId, sujetoId, reloj.AhoraUtc);
        var r = d.Aplicar(uso, nombre, direccion, predeterminada, contacto, telefono, observaciones, validarCp: true);
        return r.EsFallo ? Resultado.Fallo<DireccionSujeto>(r.Error) : Resultado.Ok(d);
    }

    /// <summary>Cambia la dirección. El código postal solo se valida si cambia (las antiguas se pueden seguir editando).</summary>
    public Resultado Actualizar(UsoDireccion uso, string? nombre, Direccion direccion, bool predeterminada, IReloj reloj,
        string? contacto = null, string? telefono = null, string? observaciones = null)
    {
        ArgumentNullException.ThrowIfNull(direccion);
        ArgumentNullException.ThrowIfNull(reloj);
        var r = Aplicar(uso, nombre, direccion, predeterminada, contacto, telefono, observaciones, direccion.CambiaCodigoPostal(Direccion));
        if (r.EsCorrecto)
        {
            ActualizadoEn = reloj.AhoraUtc;
        }

        return r;
    }

    /// <summary>Deja de ser la predeterminada de su uso (porque otra pasa a serlo).</summary>
    public void QuitarPredeterminada(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Predeterminada)
        {
            Predeterminada = false;
            ActualizadoEn = reloj.AhoraUtc;
        }
    }

    /// <summary>Descripción para elegirla o imprimirla: «Etiqueta — calle, CP población (provincia)».</summary>
    public string Resumen() =>
        string.Join(" — ", new[] { Nombre, Direccion.EnUnaLinea() }.Where(s => !string.IsNullOrWhiteSpace(s)));

    private Resultado Aplicar(UsoDireccion uso, string? nombre, Direccion direccion, bool predeterminada, string? contacto, string? telefono, string? observaciones, bool validarCp)
    {
        if (!Enum.IsDefined(uso))
        {
            return Resultado.Fallo(Error.Validacion("direccion.uso_invalido", "Indica para qué es la dirección (envío, facturación…)."));
        }

        var completa = direccion.Completar(validarCp);
        if (completa.EsFallo)
        {
            return Resultado.Fallo(Etiquetar(nombre, completa.Error));
        }

        if (completa.Valor.Calle.Length == 0 && completa.Valor.Poblacion.Length == 0 && completa.Valor.CodigoPostal.Length == 0)
        {
            return Resultado.Fallo(Error.Validacion("direccion.vacia", $"{Titulo(nombre)}: falta la calle o la población."));
        }

        var tel = Nucleo.Comun.Telefono.Revisar(telefono);
        if (tel.EsFallo)
        {
            return Resultado.Fallo(Etiquetar(nombre, tel.Error));
        }

        Uso = uso;
        Nombre = Recortar(nombre, LongitudMaximaNombre);
        Direccion = completa.Valor;
        Contacto = Recortar(contacto, LongitudMaximaContacto);
        Telefono = tel.Valor;
        Observaciones = Recortar(observaciones, LongitudMaximaObservaciones);
        Predeterminada = predeterminada;
        return Resultado.Ok();
    }

    private static string Titulo(string? nombre) => string.IsNullOrWhiteSpace(nombre) ? "Dirección" : $"Dirección «{nombre.Trim()}»";

    private static Error Etiquetar(string? nombre, Error error) => Error.Validacion(error.Codigo, $"{Titulo(nombre)}: {error.Mensaje}");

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

/// <summary>
/// Una <b>persona de contacto</b> de un sujeto (compras, administración, calidad…). Varias por sujeto;
/// una puede ser la principal, a la que se escribe cuando no hay un email específico para un documento.
/// </summary>
public sealed class ContactoSujeto : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaxima = 100;
    public const int LongitudMaximaNotas = 500;

    private ContactoSujeto(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
    }

    private ContactoSujeto(Guid id, Guid grupoId, Guid sujetoId, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        SujetoId = sujetoId;
        Nombre = string.Empty;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public Guid SujetoId { get; private set; }

    public string Nombre { get; private set; }

    public string? Cargo { get; private set; }

    /// <summary>Departamento (compras, administración, calidad, logística…).</summary>
    public string? Departamento { get; private set; }

    public string? Telefono { get; private set; }

    public string? Movil { get; private set; }

    public string? Email { get; private set; }

    /// <summary>Notas (horario de atención, idioma, preferencias…).</summary>
    public string? Notas { get; private set; }

    /// <summary>¿Es el contacto principal del sujeto?</summary>
    public bool Principal { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<ContactoSujeto> Crear(Guid grupoId, Guid sujetoId, string? nombre, string? cargo, string? telefono, string? movil, string? email, bool principal, IReloj reloj,
        string? departamento = null, string? notas = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (sujetoId == Guid.Empty)
        {
            return Resultado.Fallo<ContactoSujeto>(Error.Validacion("contacto.sujeto_requerido", "Falta el sujeto."));
        }

        var c = new ContactoSujeto(Guid.NewGuid(), grupoId, sujetoId, reloj.AhoraUtc);
        var r = c.Aplicar(nombre, cargo, departamento, telefono, movil, email, notas, principal);
        return r.EsFallo ? Resultado.Fallo<ContactoSujeto>(r.Error) : Resultado.Ok(c);
    }

    public Resultado Actualizar(string? nombre, string? cargo, string? telefono, string? movil, string? email, bool principal, IReloj reloj,
        string? departamento = null, string? notas = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var r = Aplicar(nombre, cargo, departamento, telefono, movil, email, notas, principal);
        if (r.EsCorrecto)
        {
            ActualizadoEn = reloj.AhoraUtc;
        }

        return r;
    }

    /// <summary>Deja de ser el contacto principal (porque otro pasa a serlo).</summary>
    public void QuitarPrincipal(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Principal)
        {
            Principal = false;
            ActualizadoEn = reloj.AhoraUtc;
        }
    }

    private Resultado Aplicar(string? nombre, string? cargo, string? departamento, string? telefono, string? movil, string? email, string? notas, bool principal)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return Resultado.Fallo(Error.Validacion("contacto.nombre_vacio", "Persona de contacto: el nombre es obligatorio."));
        }

        var titulo = $"Persona de contacto «{nombre.Trim()}»";
        var tel = Nucleo.Comun.Telefono.Revisar(telefono, "el teléfono");
        var mov = Nucleo.Comun.Telefono.Revisar(movil, "el móvil");
        var mail = CorreoElectronico.Revisar(email, "el email");
        foreach (var r in new[] { tel, mov, mail })
        {
            if (r.EsFallo)
            {
                return Resultado.Fallo(Error.Validacion(r.Error.Codigo, $"{titulo}: {r.Error.Mensaje}"));
            }
        }

        Nombre = DireccionSujeto.Recortar(nombre, LongitudMaxima)!;
        Cargo = DireccionSujeto.Recortar(cargo, LongitudMaxima);
        Departamento = DireccionSujeto.Recortar(departamento, LongitudMaxima);
        Telefono = tel.Valor;
        Movil = mov.Valor;
        Email = mail.Valor;
        Notas = DireccionSujeto.Recortar(notas, LongitudMaximaNotas);
        Principal = principal;
        return Resultado.Ok();
    }
}

/// <summary>
/// Un <b>email</b> de un sujeto con su uso: a qué documentos se envía (facturas, pedidos, albaranes,
/// pagos…). Un sujeto puede tener varios por uso (todos reciben el documento) y el mismo email puede
/// servir para varios usos.
/// </summary>
public sealed class EmailSujeto : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaDescripcion = 100;

    private EmailSujeto(Guid id)
        : base(id, Guid.Empty)
    {
        Email = null!;
    }

    private EmailSujeto(Guid id, Guid grupoId, Guid sujetoId, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        SujetoId = sujetoId;
        Email = string.Empty;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public Guid SujetoId { get; private set; }

    public string Email { get; private set; }

    public UsoCorreo Uso { get; private set; }

    /// <summary>A quién corresponde o para qué (p. ej. «Administración», «Juan – almacén»). Opcional.</summary>
    public string? Descripcion { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<EmailSujeto> Crear(Guid grupoId, Guid sujetoId, string? email, UsoCorreo uso, string? descripcion, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (sujetoId == Guid.Empty)
        {
            return Resultado.Fallo<EmailSujeto>(Error.Validacion("email.sujeto_requerido", "Falta el sujeto."));
        }

        var e = new EmailSujeto(Guid.NewGuid(), grupoId, sujetoId, reloj.AhoraUtc);
        var r = e.Aplicar(email, uso, descripcion);
        return r.EsFallo ? Resultado.Fallo<EmailSujeto>(r.Error) : Resultado.Ok(e);
    }

    public Resultado Actualizar(string? email, UsoCorreo uso, string? descripcion, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var r = Aplicar(email, uso, descripcion);
        if (r.EsCorrecto)
        {
            ActualizadoEn = reloj.AhoraUtc;
        }

        return r;
    }

    /// <summary>¿Es el mismo email para el mismo uso? (no se repite en un sujeto).</summary>
    public bool Coincide(string email, UsoCorreo uso) => Uso == uso && string.Equals(Email, email, StringComparison.OrdinalIgnoreCase);

    private Resultado Aplicar(string? email, UsoCorreo uso, string? descripcion)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return Resultado.Fallo(Error.Validacion("contacto.email_vacio", "Falta la dirección del email."));
        }

        var e = CorreoElectronico.Revisar(email);
        if (e.EsFallo)
        {
            return Resultado.Fallo(e.Error);
        }

        if (!Enum.IsDefined(uso))
        {
            return Resultado.Fallo(Error.Validacion("contacto.email_uso_invalido", $"Indica para qué es el email «{e.Valor}» (facturas, pedidos…)."));
        }

        Email = e.Valor!;
        Uso = uso;
        Descripcion = DireccionSujeto.Recortar(descripcion, LongitudMaximaDescripcion);
        return Resultado.Ok();
    }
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
