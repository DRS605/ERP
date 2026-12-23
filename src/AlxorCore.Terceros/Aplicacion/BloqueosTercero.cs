using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>
/// Bloqueo (o aviso) de un tercero por proceso en la empresa activa. <see cref="Vigente"/> dice si hoy
/// afecta (activo y dentro de su vigencia); <see cref="Ambito"/>, si toca a su lado de cliente, de proveedor
/// o a los dos.
/// </summary>
public sealed record BloqueoTerceroDto(Guid Id, Guid SujetoId, ProcesoBloqueado Proceso, string Motivo,
    DateOnly? FechaInicio, DateOnly? FechaFin, bool Activo,
    NivelBloqueo Nivel = NivelBloqueo.Bloqueo, bool Vigente = false, AmbitoBloqueo Ambito = AmbitoBloqueo.Todo,
    string? CreadoPor = null, DateTimeOffset? CreadoEn = null, DateTimeOffset? LevantadoEn = null, string? LevantadoPor = null)
{
    public static BloqueoTerceroDto Desde(BloqueoTercero b, DateOnly hoy)
    {
        ArgumentNullException.ThrowIfNull(b);
        return new(b.Id, b.SujetoId, b.Proceso, b.Motivo, b.FechaInicio, b.FechaFin, b.Activo, b.Nivel, b.EsVigente(hoy),
            ProcesosBloqueo.Ambito(b.Proceso), b.CreadoPor, b.CreadoEn, b.LevantadoEn, b.LevantadoPor);
    }
}

/// <summary>Datos para crear o cambiar un bloqueo de tercero. Sin nivel, bloquea.</summary>
public sealed record DatosBloqueoTercero(ProcesoBloqueado Proceso, string? Motivo, DateOnly? FechaInicio = null, DateOnly? FechaFin = null,
    NivelBloqueo? Nivel = null);

/// <summary>Repositorio de bloqueos de tercero (escritura y lectura por sujeto).</summary>
public interface IRepositorioBloqueosTercero
{
    void Agregar(BloqueoTercero bloqueo);

    Task<BloqueoTercero?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Todos los bloqueos del sujeto en la empresa activa: los activos primero, luego el histórico.</summary>
    Task<IReadOnlyList<BloqueoTercero>> ListarPorSujetoAsync(Guid sujetoId, CancellationToken ct = default);
}

/// <summary>
/// Puerto de solo lectura con los bloqueos vigentes de la empresa activa (la aplica el filtro multiempresa
/// del contexto). Lo usan <see cref="ControlBloqueosTercero"/> y las listas de terceros.
/// </summary>
public interface IBloqueosTercero
{
    /// <summary>Bloqueos y avisos vigentes en <paramref name="fecha"/> de los sujetos indicados (null = de todos).</summary>
    Task<IReadOnlyList<BloqueoTerceroDto>> VigentesAsync(IReadOnlyCollection<Guid>? sujetos, DateOnly fecha, CancellationToken ct = default);
}

/// <summary>Con quién se opera: decide el código de error y cómo se nombra al tercero en los mensajes.</summary>
public enum RolBloqueo
{
    Cliente = 1,
    Proveedor = 2,
}

/// <summary>Tercero sujeto a control: su identidad (sujeto), su nombre y su rol en la operación.</summary>
public sealed record TerceroControlado(RolBloqueo Rol, Guid? SujetoId, string Nombre, bool EsAcreedor = false)
{
    public static TerceroControlado De(ClienteDto cliente)
    {
        ArgumentNullException.ThrowIfNull(cliente);
        return new(RolBloqueo.Cliente, cliente.SujetoId, cliente.Nombre);
    }

    public static TerceroControlado De(ProveedorDto proveedor)
    {
        ArgumentNullException.ThrowIfNull(proveedor);
        return new(RolBloqueo.Proveedor, proveedor.SujetoId, proveedor.Nombre, proveedor.EsAcreedor);
    }

    /// <summary>«El cliente Talleres Ebro SA», «El acreedor Gestoría López»…</summary>
    public string Descripcion => $"{(Rol == RolBloqueo.Cliente ? "El cliente" : EsAcreedor ? "El acreedor" : "El proveedor")} {Nombre}";
}

/// <summary>
/// Control de bloqueos de tercero que aplican los documentos de venta, compra y tesorería antes de crearse.
/// Un bloqueo vigente que cubra la operación la impide (409 <c>cliente.bloqueado</c> o
/// <c>proveedor.bloqueado</c>, con su motivo); un aviso la deja pasar y anota su motivo en
/// <see cref="IAvisosPeticion"/> para que la interfaz lo muestre. Sin sujeto (tercero sin NIF) no hay bloqueos.
/// </summary>
public sealed class ControlBloqueosTercero
{
    private readonly IBloqueosTercero _bloqueos;
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaProveedores _proveedores;
    private readonly IReloj _reloj;
    private readonly IAvisosPeticion? _avisos;

    public ControlBloqueosTercero(IBloqueosTercero bloqueos, IConsultaClientes clientes, IConsultaProveedores proveedores, IReloj reloj,
        IAvisosPeticion? avisos = null)
    {
        _bloqueos = bloqueos;
        _clientes = clientes;
        _proveedores = proveedores;
        _reloj = reloj;
        _avisos = avisos;
    }

    /// <summary>Comprueba una operación con el cliente <paramref name="clienteId"/> (si no existe, no hay nada que vetar).</summary>
    public async Task<Error?> ClienteAsync(Guid clienteId, ProcesoBloqueado operacion, DateOnly? fecha, CancellationToken ct = default) =>
        await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false) is { } cliente
            ? await ComprobarAsync(TerceroControlado.De(cliente), operacion, fecha, ct).ConfigureAwait(false)
            : null;

    /// <summary>Comprueba una operación con el proveedor o acreedor <paramref name="proveedorId"/>.</summary>
    public async Task<Error?> ProveedorAsync(Guid proveedorId, ProcesoBloqueado operacion, DateOnly? fecha, CancellationToken ct = default) =>
        await _proveedores.ObtenerAsync(proveedorId, ct).ConfigureAwait(false) is { } proveedor
            ? await ComprobarAsync(TerceroControlado.De(proveedor), operacion, fecha, ct).ConfigureAwait(false)
            : null;

    public Task<Error?> ClienteAsync(ClienteDto cliente, ProcesoBloqueado operacion, DateOnly? fecha, CancellationToken ct = default) =>
        ComprobarAsync(TerceroControlado.De(cliente), operacion, fecha, ct);

    public Task<Error?> ProveedorAsync(ProveedorDto proveedor, ProcesoBloqueado operacion, DateOnly? fecha, CancellationToken ct = default) =>
        ComprobarAsync(TerceroControlado.De(proveedor), operacion, fecha, ct);

    /// <summary>
    /// Comprueba la operación con un tercero en <paramref name="fecha"/> (por defecto, hoy): el error del primer
    /// bloqueo que la impide o null; los avisos que le afectan quedan anotados para la respuesta.
    /// </summary>
    public async Task<Error?> ComprobarAsync(TerceroControlado tercero, ProcesoBloqueado operacion, DateOnly? fecha, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(tercero);
        if (tercero.SujetoId is not { } sujeto)
        {
            return null;
        }

        var vigentes = await _bloqueos.VigentesAsync([sujeto], fecha ?? Hoy, ct).ConfigureAwait(false);
        return Evaluar(tercero, vigentes, operacion);
    }

    /// <summary>
    /// Versión masiva (remesas, pagos): de los terceros indicados, el mensaje de los que tienen la operación
    /// bloqueada, por sujeto. Los avisos de los demás quedan anotados, salvo que solo se consulte.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, string>> VetadosAsync(IEnumerable<TerceroControlado> terceros, ProcesoBloqueado operacion,
        DateOnly? fecha, bool soloConsulta = false, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(terceros);
        var porSujeto = terceros.Where(t => t.SujetoId is not null).GroupBy(t => t.SujetoId!.Value).ToDictionary(g => g.Key, g => g.First());
        var vetados = new Dictionary<Guid, string>();
        if (porSujeto.Count == 0)
        {
            return vetados;
        }

        var vigentes = (await _bloqueos.VigentesAsync(porSujeto.Keys.ToList(), fecha ?? Hoy, ct).ConfigureAwait(false))
            .GroupBy(b => b.SujetoId).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var (sujeto, tercero) in porSujeto)
        {
            if (vigentes.TryGetValue(sujeto, out var suyos) && Evaluar(tercero, suyos, operacion, soloConsulta) is { } error)
            {
                vetados[sujeto] = error.Mensaje;
            }
        }

        return vetados;
    }

    /// <summary>
    /// Lo que afecta a varios terceros en una operación, para enseñarlo antes de hacerla: por sujeto, el mensaje del bloqueo que la impide y los de sus
    /// avisos. No anota nada. Solo salen los que tienen algo.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, (string? Veto, IReadOnlyList<string> Avisos)>> RevisarAsync(IEnumerable<TerceroControlado> terceros, ProcesoBloqueado operacion, DateOnly? fecha,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(terceros);
        var porSujeto = terceros.Where(t => t.SujetoId is not null).GroupBy(t => t.SujetoId!.Value).ToDictionary(g => g.Key, g => g.First());
        return porSujeto.Count == 0 ? new Dictionary<Guid, (string?, IReadOnlyList<string>)>()
            : (await _bloqueos.VigentesAsync(porSujeto.Keys.ToList(), fecha ?? Hoy, ct).ConfigureAwait(false)).Where(b => ProcesosBloqueo.Cubre(b.Proceso, operacion)).GroupBy(b => b.SujetoId)
                .ToDictionary(g => g.Key, g => (g.Where(b => b.Nivel == NivelBloqueo.Bloqueo).Select(b => Mensaje(porSujeto[g.Key], b)).FirstOrDefault(),
                    (IReadOnlyList<string>)g.Where(b => b.Nivel == NivelBloqueo.Aviso).Select(b => TextoAviso(porSujeto[g.Key], b)).ToList()));
    }

    /// <summary>Mensaje de un bloqueo: «El cliente X está bloqueado para ventas: impago reiterado.»</summary>
    public static string Mensaje(TerceroControlado tercero, BloqueoTerceroDto bloqueo)
    {
        ArgumentNullException.ThrowIfNull(tercero);
        ArgumentNullException.ThrowIfNull(bloqueo);
        return $"{tercero.Descripcion} está bloqueado para {ProcesosBloqueo.Nombre(bloqueo.Proceso)}: {Punto(bloqueo.Motivo)}";
    }

    /// <summary>Texto de un aviso: «El cliente X tiene un aviso en facturas de venta: revisar precios.»</summary>
    public static string TextoAviso(TerceroControlado tercero, BloqueoTerceroDto aviso)
    {
        ArgumentNullException.ThrowIfNull(tercero);
        ArgumentNullException.ThrowIfNull(aviso);
        return $"{tercero.Descripcion} tiene un aviso en {ProcesosBloqueo.Nombre(aviso.Proceso)}: {Punto(aviso.Motivo)}";
    }

    private DateOnly Hoy => CrearBloqueoTercero.Hoy(_reloj);

    private Error? Evaluar(TerceroControlado tercero, IEnumerable<BloqueoTerceroDto> vigentes, ProcesoBloqueado operacion, bool soloConsulta = false)
    {
        var aplican = vigentes.Where(b => ProcesosBloqueo.Cubre(b.Proceso, operacion)).ToList();
        if (aplican.FirstOrDefault(b => b.Nivel == NivelBloqueo.Bloqueo) is { } veto)
        {
            var codigo = tercero.Rol == RolBloqueo.Cliente ? "cliente.bloqueado" : "proveedor.bloqueado";
            return Error.Conflicto(codigo, Mensaje(tercero, veto));
        }

        foreach (var aviso in aplican.Where(b => b.Nivel == NivelBloqueo.Aviso && !soloConsulta))
        {
            _avisos?.Avisar(TextoAviso(tercero, aviso));
        }

        return null;
    }

    private static string Punto(string texto)
    {
        var t = texto.Trim();
        return t.EndsWith('.') || t.EndsWith('!') || t.EndsWith('?') ? t : t + ".";
    }
}

/// <summary>Caso de uso: crea un bloqueo (o aviso) de tercero en la empresa activa.</summary>
public sealed class CrearBloqueoTercero
{
    private readonly IRepositorioBloqueosTercero _repo;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public CrearBloqueoTercero(IRepositorioBloqueosTercero repo, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repo = repo;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<BloqueoTerceroDto>> EjecutarAsync(Guid empresaId, Guid sujetoId, DatosBloqueoTercero datos, string? usuario = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var creado = BloqueoTercero.Crear(empresaId, sujetoId, datos.Proceso, datos.Motivo, datos.FechaInicio, datos.FechaFin, _reloj,
            datos.Nivel ?? NivelBloqueo.Bloqueo, usuario);
        if (creado.EsFallo)
        {
            return Resultado.Fallo<BloqueoTerceroDto>(creado.Error);
        }

        _repo.Agregar(creado.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(BloqueoTerceroDto.Desde(creado.Valor, Hoy(_reloj)));
    }

    internal static DateOnly Hoy(IReloj reloj) => reloj.Hoy;
}

/// <summary>Caso de uso: cambia un bloqueo activo (proceso, nivel, motivo o vigencia).</summary>
public sealed class ModificarBloqueoTercero
{
    private readonly IRepositorioBloqueosTercero _repo;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public ModificarBloqueoTercero(IRepositorioBloqueosTercero repo, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repo = repo;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<BloqueoTerceroDto>> EjecutarAsync(Guid bloqueoId, DatosBloqueoTercero datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var bloqueo = await _repo.ObtenerPorIdAsync(bloqueoId, ct).ConfigureAwait(false);
        if (bloqueo is null)
        {
            return Resultado.Fallo<BloqueoTerceroDto>(LevantarBloqueoTercero.NoEncontrado);
        }

        var r = bloqueo.Modificar(datos.Proceso, datos.Nivel ?? bloqueo.Nivel, datos.Motivo, datos.FechaInicio, datos.FechaFin, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<BloqueoTerceroDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(BloqueoTerceroDto.Desde(bloqueo, CrearBloqueoTercero.Hoy(_reloj)));
    }
}

/// <summary>Caso de uso: lista los bloqueos de un tercero en la empresa activa (activos e histórico).</summary>
public sealed class ListarBloqueosTercero
{
    private readonly IRepositorioBloqueosTercero _repo;
    private readonly IReloj _reloj;

    public ListarBloqueosTercero(IRepositorioBloqueosTercero repo, IReloj reloj)
    {
        _repo = repo;
        _reloj = reloj;
    }

    public async Task<IReadOnlyList<BloqueoTerceroDto>> EjecutarAsync(Guid sujetoId, CancellationToken ct = default)
    {
        var hoy = CrearBloqueoTercero.Hoy(_reloj);
        return (await _repo.ListarPorSujetoAsync(sujetoId, ct).ConfigureAwait(false)).Select(b => BloqueoTerceroDto.Desde(b, hoy)).ToList();
    }
}

/// <summary>Caso de uso: bloqueos y avisos vigentes hoy en la empresa activa, para marcar las listas de terceros.</summary>
public sealed class ListarBloqueosVigentes
{
    private readonly IBloqueosTercero _bloqueos;
    private readonly IReloj _reloj;

    public ListarBloqueosVigentes(IBloqueosTercero bloqueos, IReloj reloj)
    {
        _bloqueos = bloqueos;
        _reloj = reloj;
    }

    public Task<IReadOnlyList<BloqueoTerceroDto>> EjecutarAsync(CancellationToken ct = default) =>
        _bloqueos.VigentesAsync(null, CrearBloqueoTercero.Hoy(_reloj), ct);
}

/// <summary>Caso de uso: levanta (desactiva) un bloqueo de tercero, anotando quién y cuándo.</summary>
public sealed class LevantarBloqueoTercero
{
    internal static readonly Error NoEncontrado = Error.NoEncontrado("bloqueo.no_encontrado", "No se encontró el bloqueo.");

    private readonly IRepositorioBloqueosTercero _repo;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public LevantarBloqueoTercero(IRepositorioBloqueosTercero repo, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repo = repo;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<BloqueoTerceroDto>> EjecutarAsync(Guid bloqueoId, string? usuario = null, CancellationToken ct = default)
    {
        var bloqueo = await _repo.ObtenerPorIdAsync(bloqueoId, ct).ConfigureAwait(false);
        if (bloqueo is null)
        {
            return Resultado.Fallo<BloqueoTerceroDto>(NoEncontrado);
        }

        var r = bloqueo.Levantar(_reloj, usuario);
        if (r.EsFallo)
        {
            return Resultado.Fallo<BloqueoTerceroDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(BloqueoTerceroDto.Desde(bloqueo, CrearBloqueoTercero.Hoy(_reloj)));
    }
}
