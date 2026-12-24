using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>Datos de la ficha de una entidad bancaria.</summary>
/// <param name="Pais">País de la entidad (ISO de dos letras). Vacío = España.</param>
/// <param name="Codigo">Código de la entidad en el IBAN (en España, las posiciones 5 a 8: «0049»).</param>
/// <param name="Nombre">Nombre de la entidad.</param>
/// <param name="Bic">BIC (SWIFT) de la entidad, el que se propone en sus cuentas.</param>
/// <param name="Telefono">Teléfono de atención a empresas.</param>
/// <param name="Email">Email de contacto.</param>
/// <param name="Web">Página web.</param>
/// <param name="Notas">Notas internas (gestor, condiciones, horarios de envío de ficheros…).</param>
/// <param name="Activa">Si se propone en las cuentas nuevas.</param>
public sealed record DatosFichaEntidadBancaria(
    string? Pais,
    string? Codigo,
    string? Nombre,
    string? Bic = null,
    string? Telefono = null,
    string? Email = null,
    string? Web = null,
    string? Notas = null,
    bool Activa = true);

/// <summary>
/// <b>Entidad bancaria</b> del maestro del grupo: país, código con el que aparece en el IBAN, nombre, BIC y contacto. Al
/// escribir el IBAN de una cuenta (de un tercero o de la empresa) se busca aquí su entidad para mostrar el banco y
/// proponer el BIC. El maestro se siembra con la lista estándar de entidades españolas (<see cref="Estandar"/>); de esas
/// no cambian el país ni el código, y no se eliminan: se dan de baja (deja de proponerse) o se restablecen. Las demás
/// son propias del grupo (un banco extranjero, una caja que no está en la lista).
/// </summary>
public sealed class EntidadBancaria : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaNombre = 100;
    public const int LongitudMaximaCodigo = 11;
    public const int LongitudMaximaTelefono = 30;
    public const int LongitudMaximaEmail = 200;
    public const int LongitudMaximaWeb = 200;
    public const int LongitudMaximaNotas = 1000;

    private EntidadBancaria(Guid id)
        : base(id, Guid.Empty)
    {
        Pais = null!;
        Nombre = null!;
    }

    private EntidadBancaria(Guid id, Guid grupoId, bool estandar, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Pais = "ES";
        Nombre = string.Empty;
        Activa = true;
        Estandar = estandar;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>País de la entidad (ISO de dos letras).</summary>
    public string Pais { get; private set; }

    /// <summary>Código de la entidad en el IBAN. Null solo en países en que no tiene posición fija.</summary>
    public string? Codigo { get; private set; }

    public string Nombre { get; private set; }

    public string? Bic { get; private set; }

    public string? Telefono { get; private set; }

    public string? Email { get; private set; }

    public string? Web { get; private set; }

    public string? Notas { get; private set; }

    /// <summary>De baja no se propone en las cuentas (las que ya la llevan conservan su banco y su BIC).</summary>
    public bool Activa { get; private set; }

    /// <summary>Viene de la lista estándar: su país y su código no cambian y no se elimina.</summary>
    public bool Estandar { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>La entidad tal como se propone en una cuenta (null si está de baja).</summary>
    public EntidadBancariaConocida? Conocida => Activa ? new EntidadBancariaConocida(Codigo ?? string.Empty, Nombre, Bic, Pais) : null;

    /// <summary>La de la lista estándar con su país y código (null si no es estándar).</summary>
    public EntidadBancariaConocida? DeLaListaEstandar => Estandar ? EntidadesBancarias.Buscar(Pais, Codigo) : null;

    /// <summary>¿Es estándar y su nombre o su BIC ya no son los de la lista?</summary>
    public bool CambiadaRespectoDeLaLista =>
        DeLaListaEstandar is { } e && (!string.Equals(e.Nombre, Nombre, StringComparison.Ordinal) || !string.Equals(e.Bic, Bic, StringComparison.Ordinal));

    /// <summary>¿El IBAN es de esta entidad? (mismo país y código en las posiciones de la entidad).</summary>
    public bool EsDeIban(string? iban) =>
        Codigo is not null && CuentaIban.Entidad(iban) is { } e && e.Pais == Pais && e.Codigo == Codigo;

    public static Resultado<EntidadBancaria> Crear(Guid grupoId, DatosFichaEntidadBancaria datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);

        var entidad = new EntidadBancaria(Guid.NewGuid(), grupoId, estandar: false, reloj.AhoraUtc);
        var r = entidad.Aplicar(datos, alta: true);
        return r.EsFallo ? Resultado.Fallo<EntidadBancaria>(r.Error) : Resultado.Ok(entidad);
    }

    /// <summary>Una entidad de la lista estándar, para sembrar el maestro del grupo.</summary>
    public static EntidadBancaria DeLista(Guid grupoId, EntidadBancariaConocida estandar, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(estandar);
        ArgumentNullException.ThrowIfNull(reloj);
        return new EntidadBancaria(Guid.NewGuid(), grupoId, estandar: true, reloj.AhoraUtc)
        {
            Pais = estandar.Pais,
            Codigo = estandar.Codigo,
            Nombre = estandar.Nombre,
            Bic = estandar.Bic,
        };
    }

    public Resultado Actualizar(DatosFichaEntidadBancaria datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);

        var r = Aplicar(datos, alta: false);
        if (r.EsCorrecto)
        {
            ActualizadoEn = reloj.AhoraUtc;
        }

        return r;
    }

    /// <summary>Vuelve a poner el nombre y el BIC de la lista estándar (solo en las estándar).</summary>
    public Resultado Restablecer(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (DeLaListaEstandar is not { } e)
        {
            return Resultado.Fallo(Error.Validacion("entidad_bancaria.no_estandar", $"«{Nombre}» no es de la lista estándar: no tiene valores que restablecer."));
        }

        Nombre = e.Nombre;
        Bic = e.Bic;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Normaliza el país: dos letras en mayúsculas; vacío = España.</summary>
    public static Resultado<string> RevisarPais(string? texto)
    {
        var pais = string.IsNullOrWhiteSpace(texto) ? "ES" : texto.Trim().ToUpperInvariant();
        return pais.Length == 2 && pais.All(c => c is >= 'A' and <= 'Z')
            ? Resultado.Ok(pais)
            : Resultado.Fallo<string>(Error.Validacion("entidad_bancaria.pais_invalido", $"El país «{texto}» no es válido: indica el código ISO de dos letras (ES, PT, FR…)."));
    }

    private Resultado Aplicar(DatosFichaEntidadBancaria datos, bool alta)
    {
        var pais = RevisarPais(datos.Pais);
        if (pais.EsFallo)
        {
            return Resultado.Fallo(pais.Error);
        }

        var codigo = CuentaIban.RevisarCodigoEntidad(pais.Valor, datos.Codigo);
        if (codigo.EsFallo)
        {
            return Resultado.Fallo(codigo.Error);
        }

        if (!alta && Estandar && (pais.Valor != Pais || codigo.Valor != Codigo))
        {
            return Resultado.Fallo(Error.Validacion("entidad_bancaria.codigo_estandar",
                $"«{Nombre}» es de la lista estándar: su país y su código ({Pais} {Codigo}) no se modifican. Para otro código, crea otra entidad."));
        }

        var nombre = datos.Nombre?.Trim();
        if (string.IsNullOrEmpty(nombre))
        {
            return Resultado.Fallo(Error.Validacion("entidad_bancaria.nombre_vacio", "La entidad necesita un nombre."));
        }

        if (nombre.Length > LongitudMaximaNombre)
        {
            return Resultado.Fallo(Error.Validacion("entidad_bancaria.nombre_largo", $"El nombre de la entidad admite {LongitudMaximaNombre} caracteres."));
        }

        var bic = CodigoBic.Revisar(datos.Bic);
        if (bic.EsFallo)
        {
            return Resultado.Fallo(bic.Error);
        }

        if (bic.Valor is { } b && b.Substring(4, 2) != pais.Valor)
        {
            return Resultado.Fallo(Error.Validacion("entidad_bancaria.bic_otro_pais",
                $"El BIC {b} es de un banco de {CuentaIban.NombrePais(b.Substring(4, 2))} (letras 5 y 6), no de {CuentaIban.NombrePais(pais.Valor)}."));
        }

        var telefono = AlxorCore.Nucleo.Comun.Telefono.Revisar(datos.Telefono);
        if (telefono.EsFallo)
        {
            return Resultado.Fallo(telefono.Error);
        }

        var email = CorreoElectronico.Revisar(datos.Email);
        if (email.EsFallo)
        {
            return Resultado.Fallo(email.Error);
        }

        var web = PaginaWeb.Revisar(datos.Web);
        if (web.EsFallo)
        {
            return Resultado.Fallo(web.Error);
        }

        var notas = string.IsNullOrWhiteSpace(datos.Notas) ? null : datos.Notas.Trim();
        if (notas?.Length > LongitudMaximaNotas)
        {
            return Resultado.Fallo(Error.Validacion("entidad_bancaria.notas_largas", $"Las notas admiten {LongitudMaximaNotas} caracteres."));
        }

        if (telefono.Valor?.Length > LongitudMaximaTelefono || email.Valor?.Length > LongitudMaximaEmail || web.Valor?.Length > LongitudMaximaWeb)
        {
            return Resultado.Fallo(Error.Validacion("entidad_bancaria.contacto_largo",
                $"El teléfono admite {LongitudMaximaTelefono} caracteres, y el email y la web, {LongitudMaximaEmail}."));
        }

        Pais = pais.Valor;
        Codigo = codigo.Valor;
        Nombre = nombre;
        Bic = bic.Valor;
        Telefono = telefono.Valor;
        Email = email.Valor;
        Web = web.Valor;
        Notas = notas;
        Activa = datos.Activa;
        return Resultado.Ok();
    }
}
