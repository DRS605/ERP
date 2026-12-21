using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>Se ha creado un sujeto.</summary>
public sealed record SujetoCreado(Guid SujetoId, Guid GrupoId, DateTimeOffset OcurridoEn) : IEventoDominio;

/// <summary>Clase de documento identificador de un sujeto (determina validación y tratamiento fiscal).</summary>
public enum TipoIdentificadorFiscal
{
    /// <summary>Sin identificador (p. ej. consumidor final sin NIF).</summary>
    SinIdentificar = 0,

    /// <summary>NIF/CIF español (persona física o jurídica residente).</summary>
    Nif = 1,

    /// <summary>NIE (extranjero con número de identidad de extranjero).</summary>
    Nie = 2,

    /// <summary>Pasaporte u otro documento de persona física extranjera.</summary>
    Pasaporte = 3,

    /// <summary>NIF-IVA intracomunitario (VIES): código de país + número.</summary>
    NifIva = 4,

    /// <summary>Otro identificador fiscal (p. ej. censal de un tercer país).</summary>
    Otro = 5,
}

/// <summary>Naturaleza jurídica del sujeto.</summary>
/// <summary>
/// Consentimiento para recibir comunicaciones comerciales por email u otro medio electrónico (art. 21 de la
/// LSSI). Sin indicar no es aceptar: a un cliente con relación previa se le puede escribir de productos
/// similares mientras no se oponga (art. 21.2); a los demás, solo si aceptan.
/// </summary>
public enum ComunicacionesComerciales
{
    SinIndicar = 0,
    Acepta = 1,
    Rechaza = 2,
}

public enum TipoSujeto
{
    /// <summary>Persona física (con nombre y apellidos).</summary>
    Fisica = 1,

    /// <summary>Persona jurídica (razón social).</summary>
    Juridica = 2,
}

/// <summary>
/// <b>Sujeto</b>: la persona física o jurídica a la que se refiere cualquier tercero. Es la raíz de
/// terceros y guarda la identidad fiscal única (un NIF ⇒ un sujeto). Un mismo sujeto puede desempeñar
/// varios <i>roles</i> —cliente, proveedor, acreedor— sin duplicar su identificación ni su historial.
/// Pertenece al grupo (holding), compartido por todas sus empresas.
/// </summary>
public sealed class Sujeto : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaNombre = 200;
    public const int LongitudMaximaApellido = 100;
    public const int LongitudMaximaIdentificador = 25;
    public const int LongitudMaximaOrigenComunicaciones = 200;

    private Sujeto(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
    }

    private Sujeto(Guid id, Guid grupoId, TipoSujeto tipo, TipoIdentificadorFiscal tipoIdentificador, string? identificador, string nombre, string? primerApellido, string? segundoApellido, string paisEmisor, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Tipo = tipo;
        TipoIdentificador = tipoIdentificador;
        Identificador = identificador;
        Nombre = nombre;
        PrimerApellido = primerApellido;
        SegundoApellido = segundoApellido;
        PaisEmisor = paisEmisor;
        Activo = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Naturaleza jurídica (física/jurídica).</summary>
    public TipoSujeto Tipo { get; private set; }

    /// <summary>Clase de identificador fiscal.</summary>
    public TipoIdentificadorFiscal TipoIdentificador { get; private set; }

    /// <summary>
    /// Identificador fiscal normalizado (sin espacios, mayúsculas). Null cuando el sujeto no se
    /// identifica (consumidor final). La unicidad por grupo se controla en persistencia.
    /// </summary>
    public string? Identificador { get; private set; }

    /// <summary>Nombre de pila (física) o razón social (jurídica).</summary>
    public string Nombre { get; private set; }

    /// <summary>Primer apellido (solo persona física).</summary>
    public string? PrimerApellido { get; private set; }

    /// <summary>Segundo apellido (solo persona física).</summary>
    public string? SegundoApellido { get; private set; }

    /// <summary>País emisor del identificador (ISO-3166 alfa-2). «ES» por defecto.</summary>
    public string PaisEmisor { get; private set; } = "ES";

    public bool Activo { get; private set; }

    /// <summary>Teléfono fijo principal (común a todas las fichas del sujeto).</summary>
    public string? Telefono { get; private set; }

    /// <summary>Teléfono móvil principal.</summary>
    public string? Movil { get; private set; }

    /// <summary>Fax.</summary>
    public string? Fax { get; private set; }

    /// <summary>Página web (con http/https).</summary>
    public string? Web { get; private set; }

    /// <summary>
    /// Si acepta recibir comunicaciones comerciales por medios electrónicos (art. 21 LSSI), las rechaza o no
    /// consta. Es del sujeto, común a todas sus fichas, y la respeta el mailing de terceros.
    /// </summary>
    public ComunicacionesComerciales Comunicaciones { get; private set; }

    /// <summary>Fecha en la que dio o retiró el consentimiento (null si no consta).</summary>
    public DateOnly? FechaComunicaciones { get; private set; }

    /// <summary>Cómo consta el consentimiento o la oposición («Formulario web», «Contrato», «Email del cliente»…).</summary>
    public string? OrigenComunicaciones { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>Nombre completo para mostrar: razón social, o «Apellidos, Nombre» en persona física.</summary>
    public string NombreCompleto =>
        Tipo == TipoSujeto.Juridica
            ? Nombre
            : string.Join(" ", new[] { Nombre, PrimerApellido, SegundoApellido }.Where(s => !string.IsNullOrWhiteSpace(s))).Trim();

    /// <summary>¿Es operador intracomunitario? (identificador NIF-IVA, modelo 349).</summary>
    public bool EsIntracomunitario => TipoIdentificador == TipoIdentificadorFiscal.NifIva;

    public static Resultado<Sujeto> Crear(
        Guid grupoId,
        TipoSujeto tipo,
        TipoIdentificadorFiscal tipoIdentificador,
        string? identificador,
        string? nombre,
        string? primerApellido,
        string? segundoApellido,
        IReloj reloj,
        string? paisEmisor = "ES")
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(tipo, tipoIdentificador, identificador, nombre);
        if (error is not null)
        {
            return Resultado.Fallo<Sujeto>(error);
        }

        var sujeto = new Sujeto(
            Guid.NewGuid(), grupoId, tipo, tipoIdentificador, NormalizarIdentificador(identificador),
            nombre!.Trim(), Normalizar(primerApellido), Normalizar(segundoApellido), NormalizarPais(paisEmisor), reloj.AhoraUtc);
        sujeto.RegistrarEvento(new SujetoCreado(sujeto.Id, grupoId, reloj.AhoraUtc));
        return Resultado.Ok(sujeto);
    }

    public Resultado Actualizar(
        TipoSujeto tipo,
        TipoIdentificadorFiscal tipoIdentificador,
        string? identificador,
        string? nombre,
        string? primerApellido,
        string? segundoApellido,
        IReloj reloj,
        string? paisEmisor = "ES")
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(tipo, tipoIdentificador, identificador, nombre);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        Tipo = tipo;
        TipoIdentificador = tipoIdentificador;
        Identificador = NormalizarIdentificador(identificador);
        Nombre = nombre!.Trim();
        PrimerApellido = Normalizar(primerApellido);
        SegundoApellido = Normalizar(segundoApellido);
        PaisEmisor = NormalizarPais(paisEmisor);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>
    /// Crea el sujeto de un tercero a partir de su identificación fiscal y su razón social (alta de un
    /// cliente, proveedor o agricultor que aún no tiene identidad).
    /// </summary>
    public static Resultado<Sujeto> CrearDesde(Guid grupoId, IdentificacionFiscal identificacion, string? nombre, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(identificacion);
        return Crear(grupoId, identificacion.Tipo, identificacion.TipoIdentificador, identificacion.Identificador, nombre, null, null, reloj, identificacion.PaisEmisor);
    }

    /// <summary>
    /// Fija la identificación fiscal y la razón social que llegan desde uno de sus roles. El tipo de
    /// persona solo cambia cuando lo dice el NIF; si la razón social es la que ya se mostraba, se
    /// conservan nombre y apellidos tal como estaban.
    /// </summary>
    public Resultado Identificar(IdentificacionFiscal identificacion, string? nombre, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(identificacion);
        var tipo = identificacion.Concluyente ? identificacion.Tipo : Tipo;
        var mismoNombre = string.Equals(nombre?.Trim(), NombreCompleto, StringComparison.Ordinal);
        return mismoNombre
            ? Actualizar(tipo, identificacion.TipoIdentificador, identificacion.Identificador, Nombre, PrimerApellido, SegundoApellido, reloj, identificacion.PaisEmisor)
            : Actualizar(tipo, identificacion.TipoIdentificador, identificacion.Identificador, nombre, null, null, reloj, identificacion.PaisEmisor);
    }

    /// <summary>
    /// Fija los medios de contacto del sujeto (teléfono, móvil, fax y web), comunes a todas sus fichas.
    /// Valida el formato de cada uno; si alguno es incorrecto no cambia nada.
    /// </summary>
    public Resultado EstablecerMediosContacto(string? telefono, string? movil, string? fax, string? web, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var tel = Nucleo.Comun.Telefono.Revisar(telefono, "El teléfono");
        var mov = Nucleo.Comun.Telefono.Revisar(movil, "El móvil");
        var fx = Nucleo.Comun.Telefono.Revisar(fax, "El fax");
        var w = PaginaWeb.Revisar(web);
        foreach (var r in new[] { tel, mov, fx, w })
        {
            if (r.EsFallo)
            {
                return Resultado.Fallo(r.Error);
            }
        }

        Telefono = tel.Valor;
        Movil = mov.Valor;
        Fax = fx.Valor;
        Web = w.Valor;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>
    /// Registra si acepta o rechaza las comunicaciones comerciales, con la fecha y cómo consta. Sin fecha se toma
    /// la de hoy si cambia la decisión, y se conserva la que había si no cambia; la fecha no puede ser futura. Sin
    /// indicar borra la fecha y el origen.
    /// </summary>
    public Resultado RegistrarComunicaciones(ComunicacionesComerciales estado, DateOnly? fecha, string? origen, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (!Enum.IsDefined(estado))
        {
            return Resultado.Fallo(Error.Validacion("sujeto.comunicaciones_invalido", "Indica si acepta o rechaza las comunicaciones comerciales."));
        }

        var hoy = DateOnly.FromDateTime(reloj.AhoraUtc.UtcDateTime);
        var texto = Normalizar(origen);
        if (estado == ComunicacionesComerciales.SinIndicar)
        {
            Comunicaciones = estado;
            FechaComunicaciones = null;
            OrigenComunicaciones = null;
            ActualizadoEn = reloj.AhoraUtc;
            return Resultado.Ok();
        }

        if (fecha is { } f && f > hoy)
        {
            return Resultado.Fallo(Error.Validacion("sujeto.comunicaciones_fecha_futura", "La fecha del consentimiento no puede ser posterior a hoy."));
        }

        if (texto is { Length: > LongitudMaximaOrigenComunicaciones })
        {
            return Resultado.Fallo(Error.Validacion("sujeto.comunicaciones_origen_largo",
                $"Cómo consta el consentimiento no puede pasar de {LongitudMaximaOrigenComunicaciones} caracteres."));
        }

        FechaComunicaciones = fecha ?? (estado == Comunicaciones ? FechaComunicaciones ?? hoy : hoy);
        Comunicaciones = estado;
        OrigenComunicaciones = texto;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    public void Desactivar(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Activo = false;
        ActualizadoEn = reloj.AhoraUtc;
    }

    private static Error? Validar(TipoSujeto tipo, TipoIdentificadorFiscal tipoIdentificador, string? identificador, string? nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return Error.Validacion("sujeto.nombre_vacio", "El nombre o razón social del sujeto es obligatorio.");
        }

        if (nombre.Trim().Length > LongitudMaximaNombre)
        {
            return Error.Validacion("sujeto.nombre_largo", "El nombre del sujeto es demasiado largo.");
        }

        if (tipoIdentificador != TipoIdentificadorFiscal.SinIdentificar && string.IsNullOrWhiteSpace(identificador))
        {
            return Error.Validacion("sujeto.identificador_vacio", "Falta el número del identificador fiscal.");
        }

        if (tipoIdentificador == TipoIdentificadorFiscal.SinIdentificar && !string.IsNullOrWhiteSpace(identificador))
        {
            return Error.Validacion("sujeto.identificador_sin_tipo", "Indica la clase del identificador fiscal.");
        }

        if (identificador is not null && NormalizarIdentificador(identificador)!.Length > LongitudMaximaIdentificador)
        {
            return Error.Validacion("sujeto.identificador_largo", "El identificador fiscal es demasiado largo.");
        }

        return null;
    }

    private static string? Normalizar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    private static string? NormalizarIdentificador(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        // Conservar solo letras y dígitos (quita espacios, guiones, puntos, barras…) y pasar a mayúsculas.
        var limpio = new string(valor.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        return limpio.Length == 0 ? null : limpio;
    }

    private static string NormalizarPais(string? pais) =>
        string.IsNullOrWhiteSpace(pais) ? "ES" : pais.Trim().ToUpperInvariant();
}
