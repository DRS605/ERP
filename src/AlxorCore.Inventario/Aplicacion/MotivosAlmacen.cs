using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Inventario.Aplicacion;

/// <summary>Un motivo de los documentos de almacén.</summary>
public sealed record MotivoAlmacenDto(Guid Id, string Codigo, string Nombre, string Clase, bool ParaEntradas, bool ParaSalidas, bool ParaRegularizaciones, bool ParaConsumos,
    bool PideExplicacion, bool Activo, bool ParaTraspasos)
{
    public static MotivoAlmacenDto Desde(MotivoAlmacen m)
    {
        ArgumentNullException.ThrowIfNull(m);
        return new(m.Id, m.Codigo, m.Nombre, m.Clase.ToString(), m.ParaEntradas, m.ParaSalidas, m.ParaRegularizaciones, m.ParaConsumos, m.PideExplicacion, m.Activo, m.ParaTraspasos);
    }
}

/// <summary>Los datos con los que se da de alta o se cambia un motivo.</summary>
public sealed record GuardarMotivoAlmacen(string? Codigo, string? Nombre, ClaseMotivoAlmacen Clase = ClaseMotivoAlmacen.General, bool ParaEntradas = false, bool ParaSalidas = false,
    bool ParaRegularizaciones = false, bool ParaConsumos = false, bool PideExplicacion = false, bool Activo = true,
    bool ParaTraspasos = false)
{
    internal DatosMotivoAlmacen Datos => new(Codigo ?? string.Empty, Nombre ?? string.Empty, Clase, ParaEntradas, ParaSalidas, ParaRegularizaciones, ParaConsumos, PideExplicacion, ParaTraspasos);
}

public interface IRepositorioMotivosAlmacen
{
    void Agregar(MotivoAlmacen motivo);

    void Quitar(MotivoAlmacen motivo);

    Task<MotivoAlmacen?> ObtenerAsync(Guid id, CancellationToken ct = default);

    /// <summary>Los del grupo, por nombre, también los de baja.</summary>
    Task<IReadOnlyList<MotivoAlmacen>> ListarAsync(CancellationToken ct = default);

    /// <summary>Espera a que nadie más esté creando los del grupo, hasta que se guarde.</summary>
    Task BloquearAltaAsync(Guid grupoId, CancellationToken ct = default);
}

/// <summary>Los motivos de los documentos de almacén. Los habituales se crean solos la primera vez que hacen falta.</summary>
public sealed class GestionMotivosAlmacen
{
    private readonly IRepositorioMotivosAlmacen _motivos;
    private readonly IContextoEmpresa _contexto;
    private readonly IComprobadorUso _uso;
    private readonly IUnidadDeTrabajoInventario _unidad;

    public GestionMotivosAlmacen(IRepositorioMotivosAlmacen motivos, IContextoEmpresa contexto, IComprobadorUso uso, IUnidadDeTrabajoInventario unidad)
    {
        _uso = uso;
        _motivos = motivos;
        _contexto = contexto;
        _unidad = unidad;
    }

    public async Task<IReadOnlyList<MotivoAlmacenDto>> ListarAsync(CancellationToken ct = default)
    {
        var motivos = await _motivos.ListarAsync(ct).ConfigureAwait(false);
        if (motivos.Count == 0 && _contexto.GrupoId is { } grupo)
        {
            await _motivos.BloquearAltaAsync(grupo, ct).ConfigureAwait(false);
            motivos = await _motivos.ListarAsync(ct).ConfigureAwait(false);
            if (motivos.Count == 0)
            {
                foreach (var datos in MotivoAlmacen.Habituales)
                {
                    _motivos.Agregar(MotivoAlmacen.Crear(grupo, datos).Valor);
                }
            }

            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
            motivos = await _motivos.ListarAsync(ct).ConfigureAwait(false);
        }

        return motivos.Select(MotivoAlmacenDto.Desde).ToList();
    }

    public async Task<Resultado<MotivoAlmacenDto>> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        await _motivos.ObtenerAsync(id, ct).ConfigureAwait(false) is { } m ? Resultado.Ok(MotivoAlmacenDto.Desde(m)) : Resultado.Fallo<MotivoAlmacenDto>(NoEncontrado);

    public async Task<Resultado<MotivoAlmacenDto>> CrearAsync(GuardarMotivoAlmacen datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (_contexto.GrupoId is not { } grupo)
        {
            return Resultado.Fallo<MotivoAlmacenDto>(Error.Validacion("motivo_almacen.sin_grupo", "Selecciona antes la empresa."));
        }

        var motivo = MotivoAlmacen.Crear(grupo, datos.Datos);
        if (motivo.EsFallo)
        {
            return Resultado.Fallo<MotivoAlmacenDto>(motivo.Error);
        }

        // Con los habituales puestos antes, para que el primero que se cree a mano no los deje sin crear.
        await ListarAsync(ct).ConfigureAwait(false);
        await _motivos.BloquearAltaAsync(grupo, ct).ConfigureAwait(false);
        if (await RepetidoAsync(motivo.Valor, ct).ConfigureAwait(false) is { } repetido)
        {
            return Resultado.Fallo<MotivoAlmacenDto>(repetido);
        }

        _motivos.Agregar(motivo.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(MotivoAlmacenDto.Desde(motivo.Valor));
    }

    public async Task<Resultado<MotivoAlmacenDto>> ActualizarAsync(Guid id, GuardarMotivoAlmacen datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (await _motivos.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } motivo)
        {
            return Resultado.Fallo<MotivoAlmacenDto>(NoEncontrado);
        }

        await _motivos.BloquearAltaAsync(motivo.GrupoId, ct).ConfigureAwait(false);
        var cambio = motivo.Actualizar(datos.Datos, datos.Activo);
        if ((cambio.EsFallo ? cambio.Error : await RepetidoAsync(motivo, ct).ConfigureAwait(false)) is { } error)
        {
            return Resultado.Fallo<MotivoAlmacenDto>(error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(MotivoAlmacenDto.Desde(motivo));
    }

    /// <summary>Lo borra si no está en ningún documento de ninguna empresa del grupo; si está, se da de baja.</summary>
    public async Task<Resultado> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        if (await _motivos.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } motivo)
        {
            return Resultado.Fallo(NoEncontrado);
        }

        if (await _uso.BuscarUsoAsync(TiposRegistro.MotivoAlmacen, id, ct).ConfigureAwait(false) is { } uso)
        {
            return Resultado.Fallo(Bajas.EnUso("motivo_almacen", $"el motivo «{motivo.Nombre}»", uso));
        }

        _motivos.Quitar(motivo);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    private async Task<Error?> RepetidoAsync(MotivoAlmacen motivo, CancellationToken ct) =>
        (await _motivos.ListarAsync(ct).ConfigureAwait(false)).Any(m => m.Id != motivo.Id && string.Equals(m.Codigo, motivo.Codigo, StringComparison.OrdinalIgnoreCase))
            ? Error.Conflicto("motivo_almacen.codigo_duplicado", $"Ya hay un motivo con el código {motivo.Codigo}.")
            : null;

    private static readonly Error NoEncontrado = Error.NoEncontrado("motivo_almacen.no_encontrado", "El motivo no existe.");
}
