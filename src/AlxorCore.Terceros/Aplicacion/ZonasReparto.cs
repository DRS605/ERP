using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>
/// Vista de una zona/ruta de reparto: su ficha, el nombre del transportista que la cubre, el próximo día
/// en que sale y cuántos clientes y direcciones de envío la usan.
/// </summary>
public sealed record ZonaRepartoDto(
    Guid Id,
    string Nombre,
    string? Codigo,
    IReadOnlyList<int> DiasReparto,
    string DiasTexto,
    int Orden,
    Guid? TransportistaId,
    string? Transportista,
    string? Observaciones,
    bool Activa,
    DateOnly? ProximoReparto,
    int Clientes,
    int Direcciones)
{
    public static ZonaRepartoDto Desde(ZonaReparto z, Transportista? transportista, UsoZonaReparto uso, DateOnly hoy) => new(
        z.Id, z.Nombre, z.Codigo, z.DiasReparto, z.DiasEnTexto(), z.Orden, z.TransportistaId, transportista?.Nombre, z.Observaciones, z.Activa,
        z.ProximoReparto(hoy), uso.Clientes, uso.Direcciones);
}

/// <summary>Cuántos clientes tienen la zona en su ficha y cuántas direcciones de envío están en ella.</summary>
public sealed record UsoZonaReparto(int Clientes, int Direcciones)
{
    public static readonly UsoZonaReparto Ninguno = new(0, 0);

    public bool EnUso => Clientes > 0 || Direcciones > 0;
}

/// <summary>
/// Un cliente en una zona/ruta: por su ficha (<see cref="PorFicha"/>, con su domicilio) o por una de sus
/// direcciones de envío (con la persona que recibe, su teléfono y el horario o instrucciones de entrega).
/// </summary>
public sealed record ClienteDeZonaDto(
    Guid ClienteId,
    string? Codigo,
    string Nombre,
    bool Activo,
    bool PorFicha,
    Guid? DireccionId,
    string? DireccionNombre,
    string Direccion,
    string Poblacion,
    string? Contacto,
    string? Telefono,
    string? Observaciones);

/// <summary>
/// Datos para crear o editar una zona/ruta de reparto. <see cref="DiaReparto"/> es el formato antiguo (un
/// solo día): solo cuenta si no llegan <see cref="DiasReparto"/>.
/// </summary>
public sealed record DatosZonaReparto(
    string Nombre,
    string? Codigo = null,
    IReadOnlyList<int>? DiasReparto = null,
    int Orden = 0,
    bool Activa = true,
    Guid? TransportistaId = null,
    string? Observaciones = null,
    int? DiaReparto = null)
{
    internal DatosFichaZona Ficha() => new(
        Nombre, Codigo, DiasReparto ?? (DiaReparto is { } d ? [d] : []), Orden, TransportistaId, Observaciones, Activa);
}

/// <summary>Repositorio de zonas/rutas de reparto (maestro del grupo).</summary>
public interface IRepositorioZonasReparto
{
    Task<IReadOnlyList<ZonaReparto>> ListarAsync(Guid grupoId, bool soloActivas, CancellationToken ct = default);

    Task<ZonaReparto?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    Task<bool> ExisteNombreAsync(Guid grupoId, string nombre, Guid? exceptoId, CancellationToken ct = default);

    /// <summary>Uso de cada zona que tiene alguno (las que no aparecen no se usan).</summary>
    Task<IReadOnlyDictionary<Guid, UsoZonaReparto>> UsosAsync(CancellationToken ct = default);

    /// <summary>Los clientes de una zona: por su ficha y por sus direcciones de envío.</summary>
    Task<IReadOnlyList<ClienteDeZonaDto>> ClientesAsync(Guid zonaId, CancellationToken ct = default);

    void Agregar(ZonaReparto zona);

    void Eliminar(ZonaReparto zona);
}

/// <summary>Reglas comunes de las zonas: la vista, la fecha de hoy y el transportista que cubre la ruta.</summary>
internal static class ReglasZona
{
    public static DateOnly Hoy(IReloj reloj) => DateOnly.FromDateTime(reloj.AhoraUtc.UtcDateTime);

    /// <summary>
    /// El transportista de la ruta debe existir y, si se cambia, estar de alta (uno que ya tenía y está de
    /// baja se conserva hasta que se cambie).
    /// </summary>
    public static async Task<Resultado<Transportista?>> TransportistaAsync(
        IRepositorioTransportistas transportistas, Guid? transportistaId, Guid? anterior, CancellationToken ct)
    {
        if (transportistaId is not { } id || id == Guid.Empty)
        {
            return Resultado.Ok<Transportista?>(null);
        }

        var t = await transportistas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (t is null)
        {
            return Resultado.Fallo<Transportista?>(Error.NoEncontrado("zona_reparto.transportista_no_encontrado", "El transportista de la ruta no existe."));
        }

        if (!t.Activo && id != anterior)
        {
            return Resultado.Fallo<Transportista?>(Error.Validacion("zona_reparto.transportista_de_baja", $"El transportista «{t.Nombre}» está de baja: elige otro para la ruta."));
        }

        return Resultado.Ok<Transportista?>(t);
    }
}

/// <summary>Caso de uso: listar las zonas/rutas de reparto, con su transportista, próximo reparto y uso.</summary>
public sealed class ListarZonasReparto
{
    private readonly IRepositorioZonasReparto _repositorio;
    private readonly IRepositorioTransportistas _transportistas;
    private readonly IReloj _reloj;

    public ListarZonasReparto(IRepositorioZonasReparto repositorio, IRepositorioTransportistas transportistas, IReloj reloj)
    {
        _repositorio = repositorio;
        _transportistas = transportistas;
        _reloj = reloj;
    }

    public async Task<IReadOnlyList<ZonaRepartoDto>> EjecutarAsync(Guid grupoId, bool soloActivas, CancellationToken ct = default)
    {
        var zonas = await _repositorio.ListarAsync(grupoId, soloActivas, ct).ConfigureAwait(false);
        var usos = await _repositorio.UsosAsync(ct).ConfigureAwait(false);
        var transportistas = (await _transportistas.ListarAsync(grupoId, false, ct).ConfigureAwait(false)).ToDictionary(t => t.Id);
        var hoy = ReglasZona.Hoy(_reloj);
        return zonas
            .OrderBy(z => z.Orden)
            .ThenBy(z => z.Nombre, StringComparer.OrdinalIgnoreCase)
            .Select(z => ZonaRepartoDto.Desde(
                z,
                z.TransportistaId is { } t ? transportistas.GetValueOrDefault(t) : null,
                usos.GetValueOrDefault(z.Id, UsoZonaReparto.Ninguno),
                hoy))
            .ToList();
    }
}

/// <summary>Caso de uso: leer una zona/ruta de reparto y la lista de sus clientes.</summary>
public sealed class ObtenerZonaReparto
{
    private readonly IRepositorioZonasReparto _repositorio;
    private readonly IRepositorioTransportistas _transportistas;
    private readonly IReloj _reloj;

    public ObtenerZonaReparto(IRepositorioZonasReparto repositorio, IRepositorioTransportistas transportistas, IReloj reloj)
    {
        _repositorio = repositorio;
        _transportistas = transportistas;
        _reloj = reloj;
    }

    public async Task<Resultado<ZonaRepartoDto>> EjecutarAsync(Guid id, CancellationToken ct = default)
    {
        var zona = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        return zona is null
            ? Resultado.Fallo<ZonaRepartoDto>(ZonaNoEncontrada())
            : Resultado.Ok(await VistaAsync(_repositorio, _transportistas, zona, _reloj, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<IReadOnlyList<ClienteDeZonaDto>>> ClientesAsync(Guid id, CancellationToken ct = default)
    {
        var zona = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        return zona is null
            ? Resultado.Fallo<IReadOnlyList<ClienteDeZonaDto>>(ZonaNoEncontrada())
            : Resultado.Ok(await _repositorio.ClientesAsync(id, ct).ConfigureAwait(false));
    }

    internal static Error ZonaNoEncontrada() => Error.NoEncontrado("zona_reparto.no_encontrada", "No existe esa zona/ruta.");

    internal static async Task<ZonaRepartoDto> VistaAsync(
        IRepositorioZonasReparto repositorio, IRepositorioTransportistas transportistas, ZonaReparto zona, IReloj reloj, CancellationToken ct)
    {
        var usos = await repositorio.UsosAsync(ct).ConfigureAwait(false);
        var transportista = zona.TransportistaId is { } t ? await transportistas.ObtenerPorIdAsync(t, ct).ConfigureAwait(false) : null;
        return ZonaRepartoDto.Desde(zona, transportista, usos.GetValueOrDefault(zona.Id, UsoZonaReparto.Ninguno), ReglasZona.Hoy(reloj));
    }
}

/// <summary>Caso de uso: crear una zona/ruta de reparto.</summary>
public sealed class CrearZonaReparto
{
    private readonly IRepositorioZonasReparto _repositorio;
    private readonly IRepositorioTransportistas _transportistas;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public CrearZonaReparto(IRepositorioZonasReparto repositorio, IRepositorioTransportistas transportistas, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _transportistas = transportistas;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<ZonaRepartoDto>> EjecutarAsync(Guid grupoId, DatosZonaReparto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var zona = ZonaReparto.Crear(grupoId, datos.Ficha(), _reloj);
        if (zona.EsFallo)
        {
            return Resultado.Fallo<ZonaRepartoDto>(zona.Error);
        }

        if (await _repositorio.ExisteNombreAsync(grupoId, zona.Valor.Nombre, null, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<ZonaRepartoDto>(Error.Validacion("zona_reparto.duplicada", $"Ya existe una zona/ruta «{zona.Valor.Nombre}»."));
        }

        var transportista = await ReglasZona.TransportistaAsync(_transportistas, zona.Valor.TransportistaId, null, ct).ConfigureAwait(false);
        if (transportista.EsFallo)
        {
            return Resultado.Fallo<ZonaRepartoDto>(transportista.Error);
        }

        _repositorio.Agregar(zona.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ZonaRepartoDto.Desde(zona.Valor, transportista.Valor, UsoZonaReparto.Ninguno, ReglasZona.Hoy(_reloj)));
    }
}

/// <summary>Caso de uso: editar una zona/ruta de reparto (también activarla o desactivarla).</summary>
public sealed class ActualizarZonaReparto
{
    private readonly IRepositorioZonasReparto _repositorio;
    private readonly IRepositorioTransportistas _transportistas;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public ActualizarZonaReparto(IRepositorioZonasReparto repositorio, IRepositorioTransportistas transportistas, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _transportistas = transportistas;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<ZonaRepartoDto>> EjecutarAsync(Guid grupoId, Guid id, DatosZonaReparto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var zona = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (zona is null)
        {
            return Resultado.Fallo<ZonaRepartoDto>(ObtenerZonaReparto.ZonaNoEncontrada());
        }

        var nombre = datos.Nombre?.Trim();
        if (!string.IsNullOrWhiteSpace(nombre) && await _repositorio.ExisteNombreAsync(grupoId, nombre, id, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<ZonaRepartoDto>(Error.Validacion("zona_reparto.duplicada", $"Ya existe una zona/ruta «{nombre}»."));
        }

        var transportista = await ReglasZona.TransportistaAsync(_transportistas, datos.TransportistaId, zona.TransportistaId, ct).ConfigureAwait(false);
        if (transportista.EsFallo)
        {
            return Resultado.Fallo<ZonaRepartoDto>(transportista.Error);
        }

        var r = zona.Actualizar(datos.Ficha(), _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<ZonaRepartoDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await ObtenerZonaReparto.VistaAsync(_repositorio, _transportistas, zona, _reloj, ct).ConfigureAwait(false));
    }
}

/// <summary>
/// Caso de uso: eliminar una zona/ruta de reparto. Solo si nadie la usa: con clientes o direcciones de
/// envío en ella se rechaza y se propone desactivarla (deja de ofrecerse, pero lo asignado se conserva).
/// </summary>
public sealed class EliminarZonaReparto
{
    private readonly IRepositorioZonasReparto _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;

    public EliminarZonaReparto(IRepositorioZonasReparto repositorio, IUnidadDeTrabajoTerceros unidad)
    {
        _repositorio = repositorio;
        _unidad = unidad;
    }

    public async Task<Resultado> EjecutarAsync(Guid id, CancellationToken ct = default)
    {
        var zona = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (zona is null)
        {
            return Resultado.Fallo(ObtenerZonaReparto.ZonaNoEncontrada());
        }

        var uso = (await _repositorio.UsosAsync(ct).ConfigureAwait(false)).GetValueOrDefault(id, UsoZonaReparto.Ninguno);
        if (uso.EnUso)
        {
            return Resultado.Fallo(Error.Conflicto("zona_reparto.en_uso", $"La zona «{zona.Nombre}» está en uso ({DescribirUso(uso)}): desactívala para que no se asigne a nadie más."));
        }

        _repositorio.Eliminar(zona);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    internal static string DescribirUso(UsoZonaReparto uso)
    {
        var partes = new List<string>();
        if (uso.Clientes > 0)
        {
            partes.Add(uso.Clientes == 1 ? "1 cliente la tiene en su ficha" : $"{uso.Clientes} clientes la tienen en su ficha");
        }

        if (uso.Direcciones > 0)
        {
            partes.Add(uso.Direcciones == 1 ? "1 dirección de envío" : $"{uso.Direcciones} direcciones de envío");
        }

        return string.Join(" y ", partes);
    }
}
