using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Gastos.Aplicacion;

public sealed record AdjuntoGastoDto(Guid Id, string Nombre, string Tipo, int Tamano, string Usuario, DateTimeOffset CreadoEn);

public sealed record FicheroDeGasto(string Nombre, string Tipo, byte[] Contenido);

public interface IRepositorioAdjuntosGasto
{
    void Agregar(AdjuntoGasto adjunto);

    void Quitar(AdjuntoGasto adjunto);

    /// <summary>Con seguimiento.</summary>
    Task<AdjuntoGasto?> ObtenerAsync(Guid empresaId, Guid gastoId, Guid adjuntoId, CancellationToken ct = default);

    /// <summary>El más antiguo primero, sin su contenido.</summary>
    Task<IReadOnlyList<AdjuntoGastoDto>> ListarAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default);

    Task<FicheroDeGasto?> LeerAsync(Guid empresaId, Guid gastoId, Guid adjuntoId, CancellationToken ct = default);
}

/// <summary>Los documentos originales de una factura de compra. También se pueden añadir a una anulada o de un periodo cerrado: no cambian nada de ella.</summary>
public sealed class AdjuntosDeGasto
{
    private static readonly Error NoExiste = Error.NoEncontrado("gasto.adjunto_no_encontrado", "El documento adjunto no existe.");

    private readonly IRepositorioGastos _gastos;
    private readonly IRepositorioAdjuntosGasto _adjuntos;
    private readonly IUnidadDeTrabajoGastos _unidad;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IReloj _reloj;

    public AdjuntosDeGasto(IRepositorioGastos gastos, IRepositorioAdjuntosGasto adjuntos, IUnidadDeTrabajoGastos unidad, IUsuariosDeEmpresa usuarios, IReloj reloj) =>
        (_gastos, _adjuntos, _unidad, _usuarios, _reloj) = (gastos, adjuntos, unidad, usuarios, reloj);

    public Task<IReadOnlyList<AdjuntoGastoDto>> ListarAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default) => _adjuntos.ListarAsync(empresaId, gastoId, ct);

    /// <param name="base64">El contenido, con o sin el prefijo <c>data:</c>.</param>
    public async Task<Resultado<IReadOnlyList<AdjuntoGastoDto>>> AdjuntarAsync(Guid empresaId, Guid gastoId, string? nombre, string? base64, CancellationToken ct = default)
    {
        var fichero = FicheroRecibido.Leer(base64, "gasto", AdjuntoGasto.TamanoMaximo, conXml: true);
        return fichero.EsFallo ? Resultado.Fallo<IReadOnlyList<AdjuntoGastoDto>>(fichero.Error) : await AdjuntarAsync(empresaId, gastoId, nombre, fichero.Valor, ct).ConfigureAwait(false);
    }

    public async Task<Resultado<IReadOnlyList<AdjuntoGastoDto>>> AdjuntarAsync(Guid empresaId, Guid gastoId, string? nombre, FicheroRecibido fichero, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(fichero);
        await _unidad.BloquearAsync(Turnos.De("adjuntos_gasto", gastoId), ct).ConfigureAwait(false);
        if (await _gastos.ObtenerPorIdAsync(gastoId, ct).ConfigureAwait(false) is not { } gasto || gasto.EmpresaId != empresaId)
        {
            return Resultado.Fallo<IReadOnlyList<AdjuntoGastoDto>>(CorregirGasto.NoExiste);
        }

        if ((await _adjuntos.ListarAsync(empresaId, gastoId, ct).ConfigureAwait(false)).Count >= AdjuntoGasto.Maximo)
        {
            return Resultado.Fallo<IReadOnlyList<AdjuntoGastoDto>>(Error.Validacion("gasto.adjuntos", $"Una factura admite {AdjuntoGasto.Maximo} documentos adjuntos como máximo."));
        }

        _adjuntos.Agregar(new AdjuntoGasto(empresaId, gastoId, nombre, fichero, (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Nombre, _reloj.AhoraUtc));
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await _adjuntos.ListarAsync(empresaId, gastoId, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<IReadOnlyList<AdjuntoGastoDto>>> QuitarAsync(Guid empresaId, Guid gastoId, Guid adjuntoId, CancellationToken ct = default)
    {
        if (await _adjuntos.ObtenerAsync(empresaId, gastoId, adjuntoId, ct).ConfigureAwait(false) is not { } adjunto)
        {
            return Resultado.Fallo<IReadOnlyList<AdjuntoGastoDto>>(NoExiste);
        }

        _adjuntos.Quitar(adjunto);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await _adjuntos.ListarAsync(empresaId, gastoId, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<FicheroDeGasto>> LeerAsync(Guid empresaId, Guid gastoId, Guid adjuntoId, CancellationToken ct = default) =>
        await _adjuntos.LeerAsync(empresaId, gastoId, adjuntoId, ct).ConfigureAwait(false) is { } fichero ? Resultado.Ok(fichero) : Resultado.Fallo<FicheroDeGasto>(NoExiste);
}
