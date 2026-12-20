using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>Se ha creado un agricultor.</summary>
public sealed record AgricultorCreado(Guid AgricultorId, Guid GrupoId, DateTimeOffset OcurridoEn) : IEventoDominio;

/// <summary>
/// Agricultor (o socio) que entrega mercancía a la empresa para su manipulado y comercialización. Es el
/// origen de la cadena agro-comercial: a él se le <b>recepciona</b> género, se le pagan <b>anticipos</b> y
/// se le <b>liquida</b> el resultado de la venta. Guarda los datos necesarios para pagarle (IBAN, IRPF
/// agrario) y, cuando es <see cref="EsSocio"/>, su condición y número de socio en la cooperativa/S.A.T.
/// El identificador fiscal es opcional y se acepta como texto.
/// </summary>
public sealed class Agricultor : RaizAgregadoGrupo<Guid>, IRolDeSujeto
{
    public const int LongitudMaximaNombre = 200;
    public const int LongitudMaximaNombreComercial = 200;
    public const int LongitudMaximaCodigo = 12;
    public const int LongitudMaximaNumeroSocio = 20;
    public const decimal IrpfMaximo = 60m;

    private Agricultor(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
        Direccion = Direccion.Vacia;
    }

    private Agricultor(Guid id, Guid grupoId, string nombre, string? nifFiscal, string? email, Direccion direccion, decimal irpf, string? iban, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Nombre = nombre;
        NifFiscal = nifFiscal;
        Email = email;
        Direccion = direccion;
        PorcentajeIrpfDefecto = irpf;
        Iban = NormalizarIban(iban);
        Activo = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public string Nombre { get; private set; }

    /// <summary>
    /// Nombre comercial o alias propio de esta ficha (p. ej. «Mercadona · Plataforma Riba-roja»). La razón
    /// social (<see cref="Nombre"/>) es de la identidad y la comparten todos los roles del mismo NIF; el
    /// nombre comercial distingue fichas que comparten NIF. Null = se usa la razón social.
    /// </summary>
    public string? NombreComercial { get; private set; }

    /// <summary>
    /// Código de agricultor (único por grupo). Es la parte significativa de la cuenta contable: con raíz
    /// 400, el código «1» corresponde a la cuenta 40000001. Se autonumera si no se indica y es editable.
    /// </summary>
    public string? Codigo { get; private set; }

    public string? NifFiscal { get; private set; }

    public string? Email { get; private set; }

    public Direccion Direccion { get; private set; }

    /// <summary>Retención de IRPF agrario por defecto (0–60 %). Se prerrellena en anticipos y liquidaciones.</summary>
    public decimal PorcentajeIrpfDefecto { get; private set; }

    /// <summary>IBAN del agricultor para abonarle anticipos y liquidaciones. Opcional.</summary>
    public string? Iban { get; private set; }

    /// <summary>¿Es <b>socio</b> de la cooperativa/S.A.T. (frente a un agricultor no socio que solo entrega género)?</summary>
    public bool EsSocio { get; private set; }

    /// <summary>Número de socio en la entidad. Solo tiene sentido cuando <see cref="EsSocio"/>. Opcional.</summary>
    public string? NumeroSocio { get; private set; }

    /// <summary>Fecha de alta como socio/agricultor. Opcional.</summary>
    public DateOnly? FechaAlta { get; private set; }

    /// <summary>
    /// Actividad de negocio (línea/división del grupo) con la que se clasifica el agricultor. Segmenta la
    /// información y controla qué usuarios lo ven. Null = sin actividad (visible para todos).
    /// </summary>
    public Guid? ActividadNegocioId { get; private set; }

    /// <summary>
    /// Sujeto (persona física/jurídica) del que este agricultor es un <i>rol</i>. Permite que un mismo NIF
    /// sea a la vez agricultor y, p. ej., cliente sin duplicar su identidad. Null si aún no está vinculado.
    /// </summary>
    public Guid? SujetoId { get; private set; }

    public bool Activo { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>Fija el código de agricultor (dígitos, sin ceros a la izquierda; vacío = sin código).</summary>
    public void EstablecerCodigo(string? codigo) => Codigo = Cliente.NormalizarCodigo(codigo);

    /// <summary>Fija el código ya formateado (autonumerado con relleno) sin volver a normalizarlo.</summary>
    public void EstablecerCodigoExacto(string? codigo)
    {
        var limpio = string.IsNullOrWhiteSpace(codigo) ? null : codigo.Trim();
        Codigo = limpio is not null && limpio.Length > LongitudMaximaCodigo ? limpio[..LongitudMaximaCodigo] : limpio;
    }

    /// <summary>Marca o desmarca la condición de socio y fija (o limpia) su número de socio.</summary>
    public void EstablecerSocio(bool esSocio, string? numeroSocio)
    {
        EsSocio = esSocio;
        if (!esSocio)
        {
            NumeroSocio = null;
            return;
        }

        var limpio = Normalizar(numeroSocio);
        NumeroSocio = limpio is not null && limpio.Length > LongitudMaximaNumeroSocio ? limpio[..LongitudMaximaNumeroSocio] : limpio;
    }

    /// <summary>Fija la fecha de alta del agricultor/socio (null = sin fecha).</summary>
    public void EstablecerFechaAlta(DateOnly? fechaAlta) => FechaAlta = fechaAlta;

    /// <summary>Clasifica el agricultor en una actividad de negocio (null o vacío = sin actividad).</summary>
    public void EstablecerActividad(Guid? actividadNegocioId) =>
        ActividadNegocioId = actividadNegocioId is { } a && a != Guid.Empty ? a : null;

    /// <summary>Fija el nombre comercial (vacío = sin nombre comercial).</summary>
    public void EstablecerNombreComercial(string? nombreComercial)
    {
        var limpio = string.IsNullOrWhiteSpace(nombreComercial) ? null : nombreComercial.Trim();
        NombreComercial = limpio is not null && limpio.Length > LongitudMaximaNombreComercial ? limpio[..LongitudMaximaNombreComercial] : limpio;
    }

    /// <summary>Copia la razón social y el NIF de su identidad (cambiados desde otro rol o desde el sujeto).</summary>
    public void CambiarIdentidad(string nombre, string? nifFiscal, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return;
        }

        var limpio = nombre.Trim();
        Nombre = limpio.Length > LongitudMaximaNombre ? limpio[..LongitudMaximaNombre] : limpio;
        NifFiscal = string.IsNullOrWhiteSpace(nifFiscal) ? null : nifFiscal.Trim();
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>Vincula el agricultor a un sujeto (su identidad fiscal). Guid.Empty = desvincular.</summary>
    public void VincularSujeto(Guid? sujetoId) => SujetoId = sujetoId is { } s && s != Guid.Empty ? s : null;

    public static Resultado<Agricultor> Crear(
        Guid grupoId,
        string? nombre,
        string? nifFiscal,
        string? email,
        Direccion direccion,
        decimal porcentajeIrpfDefecto,
        IReloj reloj,
        string? iban = null)
    {
        ArgumentNullException.ThrowIfNull(direccion);
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(nombre, porcentajeIrpfDefecto);
        if (error is not null)
        {
            return Resultado.Fallo<Agricultor>(error);
        }

        var contacto = ContactoFicha.Revisar(email, direccion, alta: true, null, null, "El email");
        if (contacto.EsFallo)
        {
            return Resultado.Fallo<Agricultor>(contacto.Error);
        }

        var agricultor = new Agricultor(
            Guid.NewGuid(), grupoId, nombre!.Trim(), Normalizar(nifFiscal), contacto.Valor.Email, contacto.Valor.Direccion, porcentajeIrpfDefecto, iban, reloj.AhoraUtc);
        agricultor.RegistrarEvento(new AgricultorCreado(agricultor.Id, grupoId, reloj.AhoraUtc));
        return Resultado.Ok(agricultor);
    }

    public Resultado Actualizar(string? nombre, string? nifFiscal, string? email, Direccion direccion, decimal porcentajeIrpfDefecto, IReloj reloj, string? iban = null)
    {
        ArgumentNullException.ThrowIfNull(direccion);
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(nombre, porcentajeIrpfDefecto);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        var contacto = ContactoFicha.Revisar(email, direccion, alta: false, Email, Direccion, "El email");
        if (contacto.EsFallo)
        {
            return Resultado.Fallo(contacto.Error);
        }

        Nombre = nombre!.Trim();
        NifFiscal = Normalizar(nifFiscal);
        Email = contacto.Valor.Email;
        Direccion = contacto.Valor.Direccion;
        PorcentajeIrpfDefecto = porcentajeIrpfDefecto;
        Iban = NormalizarIban(iban);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    public void Desactivar(IReloj reloj)
    {
        Activo = false;
        ActualizadoEn = reloj.AhoraUtc;
    }

    private static Error? Validar(string? nombre, decimal irpf)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return Error.Validacion("agricultor.nombre_vacio", "El nombre del agricultor es obligatorio.");
        }

        if (nombre.Trim().Length > LongitudMaximaNombre)
        {
            return Error.Validacion("agricultor.nombre_largo", "El nombre del agricultor es demasiado largo.");
        }

        if (irpf is < 0 or > IrpfMaximo)
        {
            return Error.Validacion("agricultor.irpf_invalido", "El porcentaje de IRPF no es válido.");
        }

        return null;
    }

    private static string? Normalizar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    private static string? NormalizarIban(string? iban) =>
        string.IsNullOrWhiteSpace(iban) ? null : iban.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
}
