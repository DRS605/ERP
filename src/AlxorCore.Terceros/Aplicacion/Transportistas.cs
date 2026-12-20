using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Vista de un transportista.</summary>
public sealed record TransportistaDto(Guid Id, string Nombre, string? Codigo, string? NifFiscal, string? Telefono, string? Email, bool Activo)
{
    public static TransportistaDto Desde(Transportista t) => new(t.Id, t.Nombre, t.Codigo, t.NifFiscal, t.Telefono, t.Email, t.Activo);
}

/// <summary>Datos para crear o editar un transportista.</summary>
public sealed record DatosTransportista(string Nombre, string? Codigo = null, string? NifFiscal = null, string? Telefono = null, string? Email = null, bool Activo = true);

/// <summary>Repositorio de transportistas (maestro del grupo).</summary>
public interface IRepositorioTransportistas
{
    Task<IReadOnlyList<Transportista>> ListarAsync(Guid grupoId, bool soloActivos, CancellationToken ct = default);

    Task<Transportista?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    Task<bool> ExisteNombreAsync(Guid grupoId, string nombre, Guid? exceptoId, CancellationToken ct = default);

    void Agregar(Transportista transportista);

    void Eliminar(Transportista transportista);
}

/// <summary>Caso de uso: listar los transportistas.</summary>
public sealed class ListarTransportistas
{
    private readonly IRepositorioTransportistas _repositorio;

    public ListarTransportistas(IRepositorioTransportistas repositorio) => _repositorio = repositorio;

    public async Task<IReadOnlyList<TransportistaDto>> EjecutarAsync(Guid grupoId, bool soloActivos, CancellationToken ct = default)
    {
        var transportistas = await _repositorio.ListarAsync(grupoId, soloActivos, ct).ConfigureAwait(false);
        return transportistas.OrderBy(t => t.Nombre, StringComparer.OrdinalIgnoreCase).Select(TransportistaDto.Desde).ToList();
    }
}

/// <summary>Caso de uso: crear un transportista.</summary>
public sealed class CrearTransportista
{
    private readonly IRepositorioTransportistas _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public CrearTransportista(IRepositorioTransportistas repositorio, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<TransportistaDto>> EjecutarAsync(Guid grupoId, DatosTransportista datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var transportista = Transportista.Crear(grupoId, datos.Nombre, datos.Codigo, datos.NifFiscal, datos.Telefono, datos.Email, _reloj);
        if (transportista.EsFallo)
        {
            return Resultado.Fallo<TransportistaDto>(transportista.Error);
        }

        if (await _repositorio.ExisteNombreAsync(grupoId, transportista.Valor.Nombre, null, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<TransportistaDto>(Error.Validacion("transportista.duplicado", $"Ya existe un transportista «{transportista.Valor.Nombre}»."));
        }

        _repositorio.Agregar(transportista.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(TransportistaDto.Desde(transportista.Valor));
    }
}

/// <summary>Caso de uso: editar un transportista.</summary>
public sealed class ActualizarTransportista
{
    private readonly IRepositorioTransportistas _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;
    private readonly IReloj _reloj;

    public ActualizarTransportista(IRepositorioTransportistas repositorio, IUnidadDeTrabajoTerceros unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<TransportistaDto>> EjecutarAsync(Guid grupoId, Guid id, DatosTransportista datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var transportista = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (transportista is null)
        {
            return Resultado.Fallo<TransportistaDto>(Error.NoEncontrado("transportista.no_encontrado", "No existe ese transportista."));
        }

        var nombre = datos.Nombre?.Trim();
        if (!string.IsNullOrWhiteSpace(nombre) && await _repositorio.ExisteNombreAsync(grupoId, nombre, id, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<TransportistaDto>(Error.Validacion("transportista.duplicado", $"Ya existe un transportista «{nombre}»."));
        }

        var r = transportista.Actualizar(datos.Nombre, datos.Codigo, datos.NifFiscal, datos.Telefono, datos.Email, datos.Activo, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<TransportistaDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(TransportistaDto.Desde(transportista));
    }
}

/// <summary>Caso de uso: eliminar un transportista.</summary>
public sealed class EliminarTransportista
{
    private readonly IRepositorioTransportistas _repositorio;
    private readonly IUnidadDeTrabajoTerceros _unidad;

    public EliminarTransportista(IRepositorioTransportistas repositorio, IUnidadDeTrabajoTerceros unidad)
    {
        _repositorio = repositorio;
        _unidad = unidad;
    }

    public async Task<Resultado> EjecutarAsync(Guid id, CancellationToken ct = default)
    {
        var transportista = await _repositorio.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (transportista is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("transportista.no_encontrado", "No existe ese transportista."));
        }

        _repositorio.Eliminar(transportista);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>
/// Qué transportista proponer en un documento de venta cuando no se indica ninguno: el habitual del
/// cliente; si no tiene, el que cubre la ruta de su zona (la de su ficha o, si la ficha no la lleva, la de
/// su dirección de envío predeterminada). Los transportistas de baja y las zonas desactivadas se saltan.
/// </summary>
public sealed class PropuestaTransportista
{
    private readonly IRepositorioTransportistas _transportistas;
    private readonly IRepositorioZonasReparto _zonas;
    private readonly IRepositorioContactabilidad _contactabilidad;

    public PropuestaTransportista(IRepositorioTransportistas transportistas, IRepositorioZonasReparto zonas, IRepositorioContactabilidad contactabilidad)
    {
        _transportistas = transportistas;
        _zonas = zonas;
        _contactabilidad = contactabilidad;
    }

    public async Task<Transportista?> ParaClienteAsync(ClienteDto cliente, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cliente);

        var habitual = await DeAltaAsync(cliente.TransportistaHabitualId, ct).ConfigureAwait(false);
        if (habitual is not null)
        {
            return habitual;
        }

        var zonaId = cliente.ZonaRepartoId;
        if (zonaId is null && cliente.SujetoId is { } sujetoId)
        {
            var envio = (await _contactabilidad.DireccionesAsync(sujetoId, ct).ConfigureAwait(false))
                .Where(d => d.Uso == UsoDireccion.Envio && d.ZonaRepartoId is not null)
                .OrderByDescending(d => d.Predeterminada)
                .FirstOrDefault();
            zonaId = envio?.ZonaRepartoId;
        }

        if (zonaId is not { } z)
        {
            return null;
        }

        var zona = await _zonas.ObtenerPorIdAsync(z, ct).ConfigureAwait(false);
        return zona is { Activa: true } ? await DeAltaAsync(zona.TransportistaId, ct).ConfigureAwait(false) : null;
    }

    private async Task<Transportista?> DeAltaAsync(Guid? id, CancellationToken ct)
    {
        if (id is not { } t)
        {
            return null;
        }

        var transportista = await _transportistas.ObtenerPorIdAsync(t, ct).ConfigureAwait(false);
        return transportista is { Activo: true } ? transportista : null;
    }
}
