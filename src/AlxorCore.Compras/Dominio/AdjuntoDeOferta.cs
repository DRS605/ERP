using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;

namespace AlxorCore.Compras.Dominio;

/// <summary>El documento con el que un proveedor contesta a una petición de oferta. Se guarda aparte para no leer su contenido con la petición.</summary>
public sealed class AdjuntoDeOferta : RaizAgregadoEmpresa<Guid>
{
    /// <summary>10 MB.</summary>
    public const int TamanoMaximo = 10 * 1024 * 1024;

    /// <summary>Por petición, entre todos sus proveedores.</summary>
    public const int Maximo = 60;
    public const int LongitudMaximaNombre = 150;

    private AdjuntoDeOferta(Guid id, Guid empresaId)
        : base(id, empresaId) => (Nombre, Tipo, Contenido, Usuario) = (null!, null!, null!, null!);

    public AdjuntoDeOferta(Guid empresaId, Guid peticionId, Guid ofertaId, string? nombre, FicheroRecibido fichero, string usuario, DateTimeOffset ahora)
        : this(Guid.NewGuid(), empresaId)
    {
        ArgumentNullException.ThrowIfNull(fichero);
        ArgumentNullException.ThrowIfNull(usuario);
        (PeticionId, OfertaId, Nombre, CreadoEn) = (peticionId, ofertaId, FicheroRecibido.Nombre(nombre, LongitudMaximaNombre), ahora);
        (Tipo, Contenido, Tamano) = (fichero.Tipo, fichero.Contenido, fichero.Contenido.Length);
        Usuario = usuario[..Math.Min(usuario.Length, Autor.LongitudMaximaNombre)];
    }

    public Guid PeticionId { get; private set; }

    /// <summary>El proveedor, dentro de la petición.</summary>
    public Guid OfertaId { get; private set; }

    public string Nombre { get; private set; }

    /// <summary>Véase <see cref="FicheroRecibido"/>.</summary>
    public string Tipo { get; private set; }

    public byte[] Contenido { get; private set; }

    public int Tamano { get; private set; }

    public string Usuario { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }
}
