using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Compras.Aplicacion;

public sealed record AdjuntoDeCompraDto(Guid Id, string Nombre, string Tipo, int Tamano, string Usuario, DateTimeOffset CreadoEn);

public sealed record FicheroDeCompra(string Nombre, string Tipo, byte[] Contenido);

public interface IRepositorioAdjuntosCompra
{
    void Agregar(AdjuntoDeCompra adjunto);

    void Quitar(AdjuntoDeCompra adjunto);

    Task<bool> ExisteAsync(Guid empresaId, DocumentoDeCompra documento, Guid documentoId, CancellationToken ct = default);

    /// <summary>Con seguimiento y su contenido.</summary>
    Task<AdjuntoDeCompra?> ObtenerAsync(Guid empresaId, DocumentoDeCompra documento, Guid documentoId, Guid adjuntoId, CancellationToken ct = default);

    /// <summary>El más antiguo primero, sin su contenido.</summary>
    Task<IReadOnlyList<AdjuntoDeCompraDto>> ListarAsync(Guid empresaId, DocumentoDeCompra documento, Guid documentoId, CancellationToken ct = default);
}

/// <summary>Los ficheros adjuntos de los pedidos, los albaranes y las devoluciones de compra. Se admiten también en un documento anulado o de un periodo cerrado: no cambian nada de él.</summary>
public sealed class AdjuntosDeCompra
{
    private static readonly Error NoExiste = Error.NoEncontrado("compra.adjunto_no_encontrado", "El documento adjunto no existe.");

    private readonly IRepositorioAdjuntosCompra _adjuntos;
    private readonly IUnidadDeTrabajoCompras _unidad;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IReloj _reloj;

    public AdjuntosDeCompra(IRepositorioAdjuntosCompra adjuntos, IUnidadDeTrabajoCompras unidad, IUsuariosDeEmpresa usuarios, IReloj reloj) =>
        (_adjuntos, _unidad, _usuarios, _reloj) = (adjuntos, unidad, usuarios, reloj);

    public async Task<Resultado<IReadOnlyList<AdjuntoDeCompraDto>>> ListarAsync(Guid empresaId, DocumentoDeCompra documento, Guid id, CancellationToken ct = default) =>
        await _adjuntos.ExisteAsync(empresaId, documento, id, ct).ConfigureAwait(false) ? Resultado.Ok(await _adjuntos.ListarAsync(empresaId, documento, id, ct).ConfigureAwait(false)) : No(SinDocumento(documento));

    /// <param name="base64">El contenido, con o sin el prefijo <c>data:</c>.</param>
    public async Task<Resultado<IReadOnlyList<AdjuntoDeCompraDto>>> AdjuntarAsync(Guid empresaId, DocumentoDeCompra documento, Guid id, string? nombre, string? base64, CancellationToken ct = default)
    {
        var fichero = FicheroRecibido.Leer(base64, "compra", AdjuntoDeCompra.TamanoMaximo, conXml: true);
        if (fichero.EsFallo)
        {
            return No(fichero.Error);
        }

        await _unidad.BloquearAsync(Turnos.De("adjuntos_compra", id), ct).ConfigureAwait(false);
        if (!await _adjuntos.ExisteAsync(empresaId, documento, id, ct).ConfigureAwait(false))
        {
            return No(SinDocumento(documento));
        }

        if ((await _adjuntos.ListarAsync(empresaId, documento, id, ct).ConfigureAwait(false)).Count >= AdjuntoDeCompra.Maximo)
        {
            return No(Error.Validacion("compra.adjuntos", $"Se admiten {AdjuntoDeCompra.Maximo} documentos adjuntos como máximo."));
        }

        _adjuntos.Agregar(new AdjuntoDeCompra(empresaId, documento, id, nombre, fichero.Valor, (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Nombre, _reloj.AhoraUtc));
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await _adjuntos.ListarAsync(empresaId, documento, id, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<IReadOnlyList<AdjuntoDeCompraDto>>> QuitarAsync(Guid empresaId, DocumentoDeCompra documento, Guid id, Guid adjuntoId, CancellationToken ct = default)
    {
        if (await _adjuntos.ObtenerAsync(empresaId, documento, id, adjuntoId, ct).ConfigureAwait(false) is not { } adjunto)
        {
            return No(NoExiste);
        }

        _adjuntos.Quitar(adjunto);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await _adjuntos.ListarAsync(empresaId, documento, id, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<FicheroDeCompra>> LeerAsync(Guid empresaId, DocumentoDeCompra documento, Guid id, Guid adjuntoId, CancellationToken ct = default) =>
        await _adjuntos.ObtenerAsync(empresaId, documento, id, adjuntoId, ct).ConfigureAwait(false) is { } a ? Resultado.Ok(new FicheroDeCompra(a.Nombre, a.Tipo, a.Contenido)) : Resultado.Fallo<FicheroDeCompra>(NoExiste);

    private static Resultado<IReadOnlyList<AdjuntoDeCompraDto>> No(Error error) => Resultado.Fallo<IReadOnlyList<AdjuntoDeCompraDto>>(error);

    private static Error SinDocumento(DocumentoDeCompra documento) => documento switch
    {
        DocumentoDeCompra.Albaran => Error.NoEncontrado("albaran.no_encontrado", "El albarán no existe."),
        DocumentoDeCompra.Devolucion => Error.NoEncontrado("devolucion.no_encontrada", "La devolución no existe."),
        _ => Error.NoEncontrado("pedido.no_encontrado", "El pedido no existe."),
    };
}
