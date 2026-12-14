using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Organizacion.Dominio;

/// <summary>
/// <b>Vista de informe</b> guardada: una disposición con nombre de una pantalla analizable (columnas
/// visibles y su orden, agrupación, agregados por columna, columnas calculadas, ordenación y filtros),
/// serializada como JSON. Pertenece al grupo (holding) y se acota a una <see cref="EmpresaId"/>.
/// <para>
/// Una vista con <see cref="UsuarioId"/> es <b>privada</b> de ese usuario; con <see cref="UsuarioId"/>
/// nulo es una <b>plantilla de empresa</b> compartida, visible para todos los usuarios de la empresa.
/// </para>
/// </summary>
public sealed class VistaInforme : RaizAgregadoGrupo<Guid>
{
    /// <summary>Longitud máxima del nombre visible de la vista.</summary>
    public const int LongitudMaximaNombre = 80;

    /// <summary>Longitud máxima de la clave de pantalla (p. ej. «pagos», «an:clientes:…»).</summary>
    public const int LongitudMaximaPantalla = 160;

    /// <summary>Tope de tamaño de la configuración serializada (JSON), como red de seguridad.</summary>
    public const int LongitudMaximaConfiguracion = 12000;

    private VistaInforme(Guid id)
        : base(id, Guid.Empty)
    {
        Pantalla = null!;
        Nombre = null!;
        ConfiguracionJson = null!;
    }

    private VistaInforme(
        Guid id, Guid grupoId, Guid empresaId, Guid? usuarioId, Guid creadorUsuarioId,
        string pantalla, string nombre, string configuracionJson, bool esPredeterminada, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        EmpresaId = empresaId;
        UsuarioId = usuarioId;
        CreadorUsuarioId = creadorUsuarioId;
        Pantalla = pantalla;
        Nombre = nombre;
        ConfiguracionJson = configuracionJson;
        EsPredeterminada = esPredeterminada;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Empresa (tenant) a la que pertenece la vista.</summary>
    public Guid EmpresaId { get; private set; }

    /// <summary>Usuario propietario si es privada; <c>null</c> si es una plantilla de empresa compartida.</summary>
    public Guid? UsuarioId { get; private set; }

    /// <summary>Usuario que creó la vista (autoría, también en las compartidas).</summary>
    public Guid CreadorUsuarioId { get; private set; }

    /// <summary>Clave de la pantalla/tabla a la que aplica la vista.</summary>
    public string Pantalla { get; private set; }

    /// <summary>Nombre visible elegido por el usuario.</summary>
    public string Nombre { get; private set; }

    /// <summary>Disposición serializada (columnas, orden, agrupación, agregados, fórmulas, filtros…).</summary>
    public string ConfiguracionJson { get; private set; }

    /// <summary>La vista predeterminada del usuario para esa pantalla (solo aplica a vistas privadas).</summary>
    public bool EsPredeterminada { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary><c>true</c> si es una plantilla de empresa compartida (sin propietario).</summary>
    public bool EsCompartida => UsuarioId is null;

    /// <summary>Crea una vista privada de un usuario.</summary>
    public static Resultado<VistaInforme> CrearPrivada(
        Guid grupoId, Guid empresaId, Guid usuarioId, string? pantalla, string? nombre,
        string? configuracionJson, bool esPredeterminada, IReloj reloj) =>
        Crear(grupoId, empresaId, usuarioId, usuarioId, pantalla, nombre, configuracionJson, esPredeterminada, reloj);

    /// <summary>Crea una plantilla de empresa compartida (visible para todos los usuarios de la empresa).</summary>
    public static Resultado<VistaInforme> CrearCompartida(
        Guid grupoId, Guid empresaId, Guid creadorUsuarioId, string? pantalla, string? nombre,
        string? configuracionJson, IReloj reloj) =>
        Crear(grupoId, empresaId, null, creadorUsuarioId, pantalla, nombre, configuracionJson, false, reloj);

    private static Resultado<VistaInforme> Crear(
        Guid grupoId, Guid empresaId, Guid? usuarioId, Guid creadorUsuarioId, string? pantalla, string? nombre,
        string? configuracionJson, bool esPredeterminada, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var p = ValidarPantalla(pantalla);
        if (p.EsFallo)
        {
            return Resultado.Fallo<VistaInforme>(p.Error);
        }

        var n = ValidarNombre(nombre);
        if (n.EsFallo)
        {
            return Resultado.Fallo<VistaInforme>(n.Error);
        }

        var c = ValidarConfiguracion(configuracionJson);
        if (c.EsFallo)
        {
            return Resultado.Fallo<VistaInforme>(c.Error);
        }

        return Resultado.Ok(new VistaInforme(
            Guid.NewGuid(), grupoId, empresaId, usuarioId, creadorUsuarioId,
            p.Valor, n.Valor, c.Valor, esPredeterminada, reloj.AhoraUtc));
    }

    /// <summary>Renombra y/o actualiza la disposición de la vista.</summary>
    public Resultado Actualizar(string? nombre, string? configuracionJson, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var n = ValidarNombre(nombre);
        if (n.EsFallo)
        {
            return Resultado.Fallo(n.Error);
        }

        var c = ValidarConfiguracion(configuracionJson);
        if (c.EsFallo)
        {
            return Resultado.Fallo(c.Error);
        }

        Nombre = n.Valor;
        ConfiguracionJson = c.Valor;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Marca o desmarca la vista como predeterminada (solo tiene efecto en vistas privadas).</summary>
    public void MarcarPredeterminada(bool valor, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (EsCompartida)
        {
            EsPredeterminada = false;
            return;
        }

        EsPredeterminada = valor;
        ActualizadoEn = reloj.AhoraUtc;
    }

    private static Resultado<string> ValidarPantalla(string? pantalla)
    {
        var v = (pantalla ?? string.Empty).Trim();
        if (v.Length == 0)
        {
            return Resultado.Fallo<string>(Error.Validacion("vista.pantalla_requerida", "La pantalla de la vista es obligatoria."));
        }

        if (v.Length > LongitudMaximaPantalla)
        {
            return Resultado.Fallo<string>(Error.Validacion("vista.pantalla_larga", $"La pantalla no puede superar {LongitudMaximaPantalla} caracteres."));
        }

        return Resultado.Ok(v);
    }

    private static Resultado<string> ValidarNombre(string? nombre)
    {
        var v = (nombre ?? string.Empty).Trim();
        if (v.Length == 0)
        {
            return Resultado.Fallo<string>(Error.Validacion("vista.nombre_requerido", "El nombre de la vista es obligatorio."));
        }

        if (v.Length > LongitudMaximaNombre)
        {
            return Resultado.Fallo<string>(Error.Validacion("vista.nombre_largo", $"El nombre no puede superar {LongitudMaximaNombre} caracteres."));
        }

        return Resultado.Ok(v);
    }

    private static Resultado<string> ValidarConfiguracion(string? configuracionJson)
    {
        var v = (configuracionJson ?? string.Empty).Trim();
        if (v.Length == 0)
        {
            return Resultado.Fallo<string>(Error.Validacion("vista.config_requerida", "La configuración de la vista es obligatoria."));
        }

        if (v.Length > LongitudMaximaConfiguracion)
        {
            return Resultado.Fallo<string>(Error.Validacion("vista.config_larga", "La configuración de la vista es demasiado grande."));
        }

        return Resultado.Ok(v);
    }
}
