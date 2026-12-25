using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;

namespace AlxorCore.Gastos.Dominio;

/// <summary>El documento original de una factura de compra: su PDF, su foto o su fichero de factura electrónica. Se guarda aparte para no leer su contenido con la factura.</summary>
public sealed class AdjuntoGasto : RaizAgregadoEmpresa<Guid>
{
    /// <summary>10 MB.</summary>
    public const int TamanoMaximo = 10 * 1024 * 1024;
    public const int Maximo = 10;
    public const int LongitudMaximaNombre = 150;

    private AdjuntoGasto(Guid id, Guid empresaId)
        : base(id, empresaId)
    {
        Nombre = null!;
        Tipo = null!;
        Contenido = null!;
        Usuario = null!;
    }

    public AdjuntoGasto(Guid empresaId, Guid gastoId, string? nombre, FicheroRecibido fichero, string usuario, DateTimeOffset ahora)
        : this(Guid.NewGuid(), empresaId)
    {
        ArgumentNullException.ThrowIfNull(fichero);
        ArgumentNullException.ThrowIfNull(usuario);
        (GastoId, Nombre, CreadoEn) = (gastoId, FicheroRecibido.Nombre(nombre, LongitudMaximaNombre), ahora);
        (Tipo, Contenido, Tamano) = (fichero.Tipo, fichero.Contenido, fichero.Contenido.Length);
        Usuario = usuario[..Math.Min(usuario.Length, Autor.LongitudMaximaNombre)];
    }

    public Guid GastoId { get; private set; }

    public string Nombre { get; private set; }

    /// <summary>Véase <see cref="FicheroRecibido"/>.</summary>
    public string Tipo { get; private set; }

    public byte[] Contenido { get; private set; }

    public int Tamano { get; private set; }

    public string Usuario { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }
}
