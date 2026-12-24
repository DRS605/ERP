using AlxorCore.Contabilidad.Dominio.Plastico;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Contabilidad.Aplicacion.Plastico;

/// <summary>Un apunte hecho a mano, para la pantalla.</summary>
public sealed record ApuntePlasticoDto(Guid Id, ActividadPlastico Actividad, ConceptoPlastico Concepto, DateOnly Fecha, ClavePlastico Clave, Guid? ProductoId, string Articulo, decimal Kg,
    decimal KgNoReciclado, RegimenPlastico Regimen, string Justificante, string? Tercero, string? Nif, Guid? DocumentoId, string? Motivo);

/// <summary>Los apuntes a mano del libro. En un periodo ya presentado no se tocan.</summary>
public sealed class GestionApuntesPlastico
{
    private readonly IRepositorioPlastico _plastico;
    private readonly IUnidadDeTrabajoContabilidad _unidad;
    private readonly IReloj _reloj;

    public GestionApuntesPlastico(IRepositorioPlastico plastico, IUnidadDeTrabajoContabilidad unidad, IReloj reloj)
    {
        _plastico = plastico;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<ApuntePlasticoDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _plastico.ApunteAsync(empresaId, id, ct).ConfigureAwait(false) is { } apunte ? Resultado.Ok(ADto(apunte)) : Resultado.Fallo<ApuntePlasticoDto>(NoEncontrado);

    public async Task<Resultado<ApuntePlasticoDto>> CrearAsync(Guid empresaId, DatosApuntePlastico datos, CancellationToken ct = default)
    {
        var creado = ApuntePlastico.Crear(empresaId, datos, _reloj);
        if (creado.EsFallo)
        {
            return Resultado.Fallo<ApuntePlasticoDto>(creado.Error);
        }

        var apunte = creado.Valor;
        if (await PresentadoAsync(empresaId, apunte.Actividad, apunte.Fecha, ct).ConfigureAwait(false) is { } presentado)
        {
            return Resultado.Fallo<ApuntePlasticoDto>(presentado);
        }

        // Sobre un documento se decide una vez: dos personas a la vez no pueden deducirlo dos veces.
        if (apunte.DocumentoId is not null && (await _plastico.ApuntesAsync(empresaId, apunte.Actividad, _reloj.Hoy, ct).ConfigureAwait(false))
            .Any(a => a.DocumentoId == apunte.DocumentoId && a.ProductoId == apunte.ProductoId))
        {
            return Resultado.Fallo<ApuntePlasticoDto>(Error.Conflicto("plastico.ya_apuntado", $"{apunte.Articulo} ya está registrado con el documento {apunte.Justificante}."));
        }

        _plastico.Agregar(apunte);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ADto(apunte));
    }

    public Task<Resultado<ApuntePlasticoDto>> CambiarAsync(Guid empresaId, Guid id, DatosApuntePlastico datos, CancellationToken ct = default) =>
        TocarAsync(empresaId, id, a => a.Cambiar(datos, _reloj), ct);

    public Task<Resultado<ApuntePlasticoDto>> QuitarAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        TocarAsync(empresaId, id, a =>
        {
            _plastico.Quitar(a);
            return Resultado.Ok();
        }, ct);

    private async Task<Resultado<ApuntePlasticoDto>> TocarAsync(Guid empresaId, Guid id, Func<ApuntePlastico, Resultado> cambio, CancellationToken ct)
    {
        if (await _plastico.ApunteAsync(empresaId, id, ct).ConfigureAwait(false) is not { } apunte)
        {
            return Resultado.Fallo<ApuntePlasticoDto>(NoEncontrado);
        }

        if (await PresentadoAsync(empresaId, apunte.Actividad, apunte.Fecha, ct).ConfigureAwait(false) is { } antes)
        {
            return Resultado.Fallo<ApuntePlasticoDto>(antes);
        }

        var hecho = cambio(apunte);
        var error = hecho.EsFallo ? hecho.Error : await PresentadoAsync(empresaId, apunte.Actividad, apunte.Fecha, ct).ConfigureAwait(false);
        if (error is not null)
        {
            return Resultado.Fallo<ApuntePlasticoDto>(error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ADto(apunte));
    }

    private async Task<Error?> PresentadoAsync(Guid empresaId, ActividadPlastico actividad, DateOnly fecha, CancellationToken ct) =>
        (await _plastico.LiquidacionesAsync(empresaId, actividad, ct: ct).ConfigureAwait(false)).FirstOrDefault(l => l.Desde <= fecha && l.Hasta >= fecha) is { } ya
            ? Error.Conflicto("plastico.periodo_presentado", $"El {ya.Periodo} de {ya.Ejercicio} ya está presentado. Anúlalo para cambiar sus apuntes.")
            : null;

    private static readonly Error NoEncontrado = Error.NoEncontrado("plastico.apunte_no_encontrado", "No se encuentra ese apunte.");

    private static ApuntePlasticoDto ADto(ApuntePlastico a) => new(a.Id, a.Actividad, a.Concepto, a.Fecha, a.Clave, a.ProductoId, a.Articulo, a.Kg, a.KgNoReciclado, a.Regimen, a.Justificante,
        a.Tercero, a.Nif, a.DocumentoId, a.Motivo);
}
