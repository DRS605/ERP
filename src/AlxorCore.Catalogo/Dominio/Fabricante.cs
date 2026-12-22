using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>Datos de la ficha de un fabricante.</summary>
/// <param name="Pais">País (dos letras). Vacío = no se sabe.</param>
/// <param name="Sinonimos">Otras formas de escribir su nombre, separadas por comas.</param>
/// <param name="ResponsableNombre">Responsable en la UE de sus productos, si el fabricante está fuera de ella.</param>
public sealed record DatosFabricante(
    string? Nombre,
    string? Sinonimos = null,
    string? Nif = null,
    string? Direccion = null,
    string? CodigoPostal = null,
    string? Poblacion = null,
    string? Provincia = null,
    string? Pais = null,
    string? Telefono = null,
    string? Email = null,
    string? Web = null,
    string? ResponsableNombre = null,
    string? ResponsableDireccion = null,
    string? ResponsableEmail = null,
    string? Observaciones = null);

/// <summary>
/// <b>Fabricante</b> de los artículos del grupo, con su dirección y su contacto. Al vender un producto a distancia, su
/// oferta tiene que decir quién lo fabrica, con su dirección postal y electrónica, y si está fuera de la UE también quién
/// responde de él en ella (Reglamento (UE) 2023/988, art. 19): <see cref="DatosPendientes"/> dice lo que falta.
/// </summary>
public sealed class Fabricante : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaNombre = 120;
    public const int LongitudMaximaNif = 25;
    public const int LongitudMaximaDireccion = 200;
    public const int LongitudMaximaCodigoPostal = 12;
    public const int LongitudMaximaPoblacion = 100;
    public const int LongitudMaximaObservaciones = 1000;

    private Fabricante(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
        Clave = null!;
    }

    private Fabricante(Guid id, Guid grupoId, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Nombre = string.Empty;
        Clave = string.Empty;
        Activo = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public string Nombre { get; private set; }

    /// <summary>El nombre como se compara; único en el grupo.</summary>
    public string Clave { get; private set; }

    public string? Sinonimos { get; private set; }

    public string? Nif { get; private set; }

    public string? Direccion { get; private set; }

    public string? CodigoPostal { get; private set; }

    public string? Poblacion { get; private set; }

    public string? Provincia { get; private set; }

    /// <summary>País (dos letras). Null = no se sabe.</summary>
    public string? Pais { get; private set; }

    public string? Telefono { get; private set; }

    public string? Email { get; private set; }

    public string? Web { get; private set; }

    public string? ResponsableNombre { get; private set; }

    public string? ResponsableDireccion { get; private set; }

    public string? ResponsableEmail { get; private set; }

    public string? Observaciones { get; private set; }

    /// <summary>De baja no se ofrece; los artículos que lo llevan lo conservan.</summary>
    public bool Activo { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public bool FueraDeLaUe => Pais is not null && !PaisesUe.Contiene(Pais);

    /// <summary>Lo que falta para ofrecer sus productos a distancia; vacío si está todo.</summary>
    public IReadOnlyList<string> DatosPendientes
    {
        get
        {
            var faltan = new List<string>();
            if (Direccion is null || Poblacion is null || Pais is null)
            {
                faltan.Add("dirección postal");
            }

            if (Email is null && Web is null)
            {
                faltan.Add("email o web");
            }

            if (FueraDeLaUe && (ResponsableNombre is null || ResponsableDireccion is null || ResponsableEmail is null))
            {
                faltan.Add("responsable en la UE");
            }

            return faltan;
        }
    }

    /// <summary>¿Se le llama así? (su nombre u otra forma de escribirlo).</summary>
    public bool SeLlama(string clave) => NombresConSinonimos.Claves(Nombre, Sinonimos).Contains(clave, StringComparer.Ordinal);

    public static Resultado<Fabricante> Crear(Guid grupoId, DatosFabricante datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);
        var f = new Fabricante(Guid.NewGuid(), grupoId, reloj.AhoraUtc);
        var r = f.Aplicar(datos);
        return r.EsFallo ? Resultado.Fallo<Fabricante>(r.Error) : Resultado.Ok(f);
    }

    public Resultado Actualizar(DatosFabricante datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);
        var r = Aplicar(datos);
        if (r.EsCorrecto)
        {
            ActualizadoEn = reloj.AhoraUtc;
        }

        return r;
    }

    public void CambiarEstado(bool activo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Activo = activo;
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>Se le reconoce también por este nombre (al unificar otro con él).</summary>
    public void AgregarSinonimo(string otro, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Sinonimos = NombresConSinonimos.Agregar(Sinonimos, otro, Nombre);
        ActualizadoEn = reloj.AhoraUtc;
    }

    private Resultado Aplicar(DatosFabricante datos)
    {
        var nombre = NombresConSinonimos.Limpiar(datos.Nombre);
        if (nombre is null)
        {
            return Fallo("nombre_vacio", "El fabricante necesita un nombre.");
        }

        var sinonimos = NombresConSinonimos.LimpiarSinonimos(datos.Sinonimos, nombre);
        var pais = Limpio(datos.Pais)?.ToUpperInvariant();
        if (pais is not null && (pais.Length != 2 || !pais.All(char.IsAsciiLetterUpper)))
        {
            return Fallo("pais_no_valido", "El país son las dos letras de su código (ES, FR, CN…).");
        }

        var direccion = Limpio(datos.Direccion);
        var codigoPostal = Limpio(datos.CodigoPostal);
        var poblacion = Limpio(datos.Poblacion);
        var provincia = Limpio(datos.Provincia);
        if (pais == "ES")
        {
            var completa = Nucleo.Comun.Direccion.Crear(direccion, codigoPostal, poblacion, provincia).Completar();
            if (completa.EsFallo)
            {
                return Resultado.Fallo(completa.Error);
            }

            codigoPostal = Limpio(completa.Valor.CodigoPostal);
            provincia = Limpio(completa.Valor.Provincia);
        }

        var telefono = Nucleo.Comun.Telefono.Revisar(datos.Telefono);
        var email = CorreoElectronico.Revisar(datos.Email);
        var web = PaginaWeb.Revisar(datos.Web);
        var emailResponsable = CorreoElectronico.Revisar(datos.ResponsableEmail, "El email del responsable");
        foreach (var r in new[] { telefono, email, web, emailResponsable })
        {
            if (r.EsFallo)
            {
                return Resultado.Fallo(r.Error);
            }
        }

        var responsable = Limpio(datos.ResponsableNombre);
        var direccionResponsable = Limpio(datos.ResponsableDireccion);
        if (responsable is null && (direccionResponsable is not null || emailResponsable.Valor is not null))
        {
            return Fallo("responsable_sin_nombre", "Indica el nombre del responsable en la UE.");
        }

        var nif = Limpio(datos.Nif)?.ToUpperInvariant();
        var observaciones = Limpio(datos.Observaciones);
        foreach (var (texto, maximo, campo) in new[]
        {
            (nombre, LongitudMaximaNombre, "El nombre"), (sinonimos, NombresConSinonimos.LongitudMaximaSinonimos, "Las otras formas de escribirlo"),
            (nif, LongitudMaximaNif, "El NIF"), (direccion, LongitudMaximaDireccion, "La dirección"), (codigoPostal, LongitudMaximaCodigoPostal, "El código postal"),
            (poblacion, LongitudMaximaPoblacion, "La población"), (provincia, LongitudMaximaPoblacion, "La provincia"),
            (responsable, LongitudMaximaNombre, "El nombre del responsable"), (direccionResponsable, LongitudMaximaDireccion, "La dirección del responsable"),
            (observaciones, LongitudMaximaObservaciones, "Las observaciones"),
        })
        {
            if (texto?.Length > maximo)
            {
                return Fallo("texto_largo", $"{campo} no {(campo.StartsWith("Las", StringComparison.Ordinal) ? "pueden" : "puede")} pasar de {maximo} caracteres.");
            }
        }

        Nombre = nombre;
        Clave = NombresConSinonimos.Clave(nombre);
        Sinonimos = sinonimos;
        Nif = nif;
        Direccion = direccion;
        CodigoPostal = codigoPostal;
        Poblacion = poblacion;
        Provincia = provincia;
        Pais = pais;
        Telefono = telefono.Valor;
        Email = email.Valor;
        Web = web.Valor;
        ResponsableNombre = responsable;
        ResponsableDireccion = direccionResponsable;
        ResponsableEmail = emailResponsable.Valor;
        Observaciones = observaciones;
        return Resultado.Ok();
    }

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static Resultado Fallo(string codigo, string mensaje) => Resultado.Fallo(Error.Validacion("fabricante." + codigo, mensaje));
}
