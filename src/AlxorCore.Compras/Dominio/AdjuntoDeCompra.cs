using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;

namespace AlxorCore.Compras.Dominio;

/// <summary>El documento de compra al que se adjunta un fichero. Se guarda por su nombre.</summary>
public enum DocumentoDeCompra
{
    Pedido = 1,
    Albaran = 2,
    Devolucion = 3,
}

/// <summary>Un fichero adjunto a un documento de compra: la confirmación del proveedor, el albarán firmado, un certificado de calidad, una foto de la mercancía dañada…</summary>
public sealed class AdjuntoDeCompra : RaizAgregadoEmpresa<Guid>
{
    /// <summary>10 MB.</summary>
    public const int TamanoMaximo = 10 * 1024 * 1024;

    /// <summary>Por documento.</summary>
    public const int Maximo = 20;
    public const int LongitudMaximaNombre = 150;

    private AdjuntoDeCompra(Guid id, Guid empresaId)
        : base(id, empresaId) => (Nombre, Tipo, Contenido, Usuario) = (null!, null!, null!, null!);

    public AdjuntoDeCompra(Guid empresaId, DocumentoDeCompra documento, Guid documentoId, string? nombre, FicheroRecibido fichero, string usuario, DateTimeOffset ahora)
        : this(Guid.NewGuid(), empresaId)
    {
        ArgumentNullException.ThrowIfNull(fichero);
        ArgumentNullException.ThrowIfNull(usuario);
        (Documento, DocumentoId, Nombre, CreadoEn) = (documento, documentoId, FicheroRecibido.Nombre(nombre, LongitudMaximaNombre), ahora);
        (Tipo, Contenido, Tamano) = (fichero.Tipo, fichero.Contenido, fichero.Contenido.Length);
        Usuario = usuario[..Math.Min(usuario.Length, Autor.LongitudMaximaNombre)];
    }

    public DocumentoDeCompra Documento { get; private set; }

    public Guid DocumentoId { get; private set; }

    public string Nombre { get; private set; }

    /// <summary>Véase <see cref="FicheroRecibido"/>.</summary>
    public string Tipo { get; private set; }

    public byte[] Contenido { get; private set; }

    public int Tamano { get; private set; }

    public string Usuario { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }
}
