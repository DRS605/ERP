using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>
/// Caso de uso: mandar por correo el DeCA al transportista, para que el conductor lo lleve antes de salir (apartado séptimo de la
/// Resolución de 5 de junio de 2026). Va el PDF y la dirección desde la que se descarga.
/// </summary>
public sealed class EnviarDecaPorEmail
{
    private static readonly char[] Separadores = [',', ';'];

    private readonly IConsultaCartasPorte _cartas;
    private readonly IRepositorioTransportistas _transportistas;
    private readonly CompositorCorreo _compositor;

    public EnviarDecaPorEmail(IConsultaCartasPorte cartas, IRepositorioTransportistas transportistas, CompositorCorreo compositor)
    {
        _cartas = cartas;
        _transportistas = transportistas;
        _compositor = compositor;
    }

    /// <param name="email">Uno o varios, separados por coma. Sin él, el de la ficha del transportista.</param>
    /// <returns>A quién ha ido.</returns>
    public async Task<Resultado<string>> EjecutarAsync(Guid empresaId, Guid cartaPorteId, string? email, CancellationToken ct = default)
    {
        var carta = await _cartas.ObtenerAsync(cartaPorteId, ct).ConfigureAwait(false);
        if (carta is null)
        {
            return Resultado.Fallo<string>(Error.NoEncontrado("cartaporte.no_encontrada", "La carta de porte no existe."));
        }

        if (carta.Deca is not { } deca || await _cartas.FicheroDecaAsync(cartaPorteId, null, ct).ConfigureAwait(false) is not { } contenido)
        {
            return Resultado.Fallo<string>(Error.Validacion("cartaporte.deca_sin_emitir", "El DeCA de esta carta no se ha emitido todavía."));
        }

        var escritos = string.IsNullOrWhiteSpace(email) && carta.TransportistaId is { } id
            ? (await _transportistas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false))?.Email : email;
        var lista = (escritos ?? string.Empty).Split(Separadores, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lista.Length == 0)
        {
            return Resultado.Fallo<string>(Error.Validacion("correo.destinatario", "El transportista no tiene email en su ficha: indica el destinatario."));
        }

        if (lista.FirstOrDefault(e => !CorreoElectronico.EsValido(e)) is { } mala)
        {
            return Resultado.Fallo<string>(Error.Validacion("correo.destinatario_invalido", $"El email «{mala}» no es válido: debe ser del tipo nombre@dominio.es."));
        }

        var para = string.Join(", ", lista.Select(e => CorreoElectronico.Normalizar(e)!));
        await _compositor.EnviarAsync(empresaId, para, Asunto(carta), Cuerpo(carta, deca), contenido, DescargarDeca.Nombre(carta), ct).ConfigureAwait(false);
        return Resultado.Ok(para);
    }

    private static string Asunto(CartaPorteDto carta) =>
        $"DeCA {carta.NumeroCompleto}{(carta.Estado == EstadoCartaPorte.Anulada ? " ANULADO" : carta.Deca!.Version > 1 ? " modificado" : string.Empty)}: {(carta.Envios is [var unico] ? unico.LugarDestino : $"{carta.Envios.Count} envíos")}";

    private static string Cuerpo(CartaPorteDto carta, DecaDto deca) => carta.Estado == EstadoCartaPorte.Anulada
        ? $"El documento de control del transporte {carta.NumeroCompleto} está anulado: no es válido para circular.\n\nMotivo: {carta.MotivoAnulacion}"
        : $"""
           Adjuntamos el documento electrónico de control administrativo (DeCA) del transporte {carta.NumeroCompleto}{(deca.Version > 1 ? ", con los últimos cambios" : string.Empty)}.

           Carga: {carta.FechaCarga:dd/MM/yyyy}, {string.Join("; ", carta.Envios.Select(e => e.LugarOrigen ?? carta.LugarOrigen).Distinct())}
           {(carta.Envios is [var unico] ? $"Entrega: {unico.LugarDestino}" : $"Entregas:\n{string.Join('\n', carta.Envios.Select((e, i) => $"{i + 1}. {e.DestinatarioNombre}: {e.LugarDestino}"))}")}
           Vehículo: {string.Join(" y ", new[] { carta.Matricula, carta.MatriculaRemolque }.Where(m => m is not null))}

           El conductor debe llevarlo desde el inicio del transporte, en el móvil o impreso, con su código QR. Descarga directa:
           {deca.Url}
           """;
}
