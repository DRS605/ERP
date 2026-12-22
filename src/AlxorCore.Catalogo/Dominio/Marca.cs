using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>Datos de la ficha de una marca.</summary>
/// <param name="Sinonimos">Otras formas de escribirla, separadas por comas.</param>
/// <param name="FabricanteId">Quién la fabrica: lo toman sus artículos al ponerles la marca, si no llevan otro.</param>
/// <param name="Propia">Marca de la casa (o de distribuidor), no de un tercero.</param>
public sealed record DatosMarca(string? Nombre, string? Sinonimos = null, Guid? FabricanteId = null, bool Propia = false, string? Web = null, string? Observaciones = null);

/// <summary><b>Marca</b> comercial de los artículos del grupo.</summary>
public sealed class Marca : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaNombre = 80;
    public const int LongitudMaximaObservaciones = 1000;

    private Marca(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
        Clave = null!;
    }

    private Marca(Guid id, Guid grupoId, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Nombre = string.Empty;
        Clave = string.Empty;
        Activa = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public string Nombre { get; private set; }

    /// <summary>El nombre como se compara; único en el grupo.</summary>
    public string Clave { get; private set; }

    public string? Sinonimos { get; private set; }

    public Guid? FabricanteId { get; private set; }

    public bool Propia { get; private set; }

    public string? Web { get; private set; }

    public string? Observaciones { get; private set; }

    /// <summary>De baja no se ofrece; los artículos que la llevan la conservan.</summary>
    public bool Activa { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>¿Se llama así? (su nombre u otra forma de escribirla).</summary>
    public bool SeLlama(string clave) => NombresConSinonimos.Claves(Nombre, Sinonimos).Contains(clave, StringComparer.Ordinal);

    public static Resultado<Marca> Crear(Guid grupoId, DatosMarca datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);
        var m = new Marca(Guid.NewGuid(), grupoId, reloj.AhoraUtc);
        var r = m.Aplicar(datos);
        return r.EsFallo ? Resultado.Fallo<Marca>(r.Error) : Resultado.Ok(m);
    }

    public Resultado Actualizar(DatosMarca datos, IReloj reloj)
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

    public void CambiarEstado(bool activa, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Activa = activa;
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>Se la reconoce también por este nombre (al unificar otra con ella).</summary>
    public void AgregarSinonimo(string otro, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Sinonimos = NombresConSinonimos.Agregar(Sinonimos, otro, Nombre);
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>Pasa a ser de otro fabricante (al unificar el suyo con él).</summary>
    public void CambiarFabricante(Guid? fabricanteId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        FabricanteId = fabricanteId;
        ActualizadoEn = reloj.AhoraUtc;
    }

    private Resultado Aplicar(DatosMarca datos)
    {
        var nombre = NombresConSinonimos.Limpiar(datos.Nombre);
        if (nombre is null)
        {
            return Fallo("nombre_vacio", "La marca necesita un nombre.");
        }

        if (nombre.Length > LongitudMaximaNombre)
        {
            return Fallo("nombre_largo", $"El nombre no puede pasar de {LongitudMaximaNombre} caracteres.");
        }

        var sinonimos = NombresConSinonimos.LimpiarSinonimos(datos.Sinonimos, nombre);
        if (sinonimos is { Length: > NombresConSinonimos.LongitudMaximaSinonimos })
        {
            return Fallo("sinonimos_largos", $"Las otras formas de escribirla no pueden pasar de {NombresConSinonimos.LongitudMaximaSinonimos} caracteres.");
        }

        var web = PaginaWeb.Revisar(datos.Web);
        if (web.EsFallo)
        {
            return Resultado.Fallo(web.Error);
        }

        var observaciones = string.IsNullOrWhiteSpace(datos.Observaciones) ? null : datos.Observaciones.Trim();
        if (observaciones is { Length: > LongitudMaximaObservaciones })
        {
            return Fallo("observaciones_largas", $"Las observaciones no pueden pasar de {LongitudMaximaObservaciones} caracteres.");
        }

        Nombre = nombre;
        Clave = NombresConSinonimos.Clave(nombre);
        Sinonimos = sinonimos;
        FabricanteId = datos.FabricanteId is { } f && f != Guid.Empty ? f : null;
        Propia = datos.Propia;
        Web = web.Valor;
        Observaciones = observaciones;
        return Resultado.Ok();
    }

    private static Resultado Fallo(string codigo, string mensaje) => Resultado.Fallo(Error.Validacion("marca." + codigo, mensaje));
}
