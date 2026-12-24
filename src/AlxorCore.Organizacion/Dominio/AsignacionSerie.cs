using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Organizacion.Dominio;

/// <summary>
/// De quién es una serie: la general de la empresa para un tipo de documento, o la de los documentos de un cliente, de un proveedor o de un centro de coste.
/// Quién es se guarda en <see cref="TerceroId"/>; en la general vale <see cref="Guid.Empty"/>, para que el índice único no tenga nulos.
/// </summary>
public sealed class AsignacionSerie : RaizAgregadoEmpresa<Guid>
{
    private AsignacionSerie(Guid id)
        : base(id, Guid.Empty)
    {
        Prefijo = null!;
    }

    private AsignacionSerie(Guid id, Guid empresaId, TipoDocumento tipoDocumento, AmbitoSerie ambito, Guid terceroId, string prefijo, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        TipoDocumento = tipoDocumento;
        Ambito = ambito;
        TerceroId = terceroId;
        Prefijo = prefijo;
        CreadoEn = ahora;
    }

    public TipoDocumento TipoDocumento { get; private set; }

    public AmbitoSerie Ambito { get; private set; }

    /// <summary>El cliente, el proveedor o el centro de coste; <see cref="Guid.Empty"/> en la general de la empresa.</summary>
    public Guid TerceroId { get; private set; }

    /// <summary>El de la serie, que es del mismo tipo de documento.</summary>
    public string Prefijo { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public static Resultado<AsignacionSerie> Crear(SerieNumeracion serie, AmbitoSerie ambito, Guid? terceroId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(serie);
        ArgumentNullException.ThrowIfNull(reloj);
        var documento = DocumentosDeSerie.De(serie.TipoDocumento);
        if (ambito == AmbitoSerie.Empresa)
        {
            terceroId = Guid.Empty;
        }
        else if (!Vale(documento, ambito))
        {
            return Resultado.Fallo<AsignacionSerie>(Error.Validacion("serie.ambito_no_valido",
                $"Las series de {documento.EnPlural} no se le asignan a un {(ambito == AmbitoSerie.Cliente ? "cliente" : "proveedor")}."));
        }
        else if (terceroId is null || terceroId == Guid.Empty)
        {
            return Resultado.Fallo<AsignacionSerie>(Error.Validacion("serie.tercero_obligatorio",
                $"Indica de qué {(ambito switch { AmbitoSerie.Cliente => "cliente", AmbitoSerie.Proveedor => "proveedor", _ => "centro" })} es la serie."));
        }

        return Resultado.Ok(new AsignacionSerie(Guid.NewGuid(), serie.EmpresaId, serie.TipoDocumento, ambito, terceroId ?? Guid.Empty, serie.Prefijo, reloj.AhoraUtc));
    }

    /// <summary>Pasa a numerar con otra serie de los mismos documentos.</summary>
    public void PasarA(SerieNumeracion serie)
    {
        ArgumentNullException.ThrowIfNull(serie);
        (TipoDocumento, Prefijo) = (serie.TipoDocumento, serie.Prefijo);
    }

    private static bool Vale(DocumentoDeSerie documento, AmbitoSerie ambito) => ambito switch
    {
        AmbitoSerie.Cliente => documento is { DeCompra: false, TieneTercero: true },
        AmbitoSerie.Proveedor => documento is { DeCompra: true, TieneTercero: true },
        _ => true,
    };
}
