using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Adónde va lo que devuelve un cliente.</summary>
public enum DestinoDevolucion
{
    /// <summary>Vuelve al almacén, para venderlo otra vez.</summary>
    Almacen = 1,

    /// <summary>Entra en la ubicación de devoluciones del almacén, que no se sirve, hasta que alguien lo revise.</summary>
    Revision = 2,

    /// <summary>No vuelve al almacén: el cliente se lo queda o lo tira, o ya no vale.</summary>
    NoVuelve = 3,
}

/// <summary>Los datos de un motivo.</summary>
/// <param name="Destino">Lo que se propone hacer con la mercancía que se devuelve por él.</param>
/// <param name="EsDeEnvases">Devuelven envases o embalajes, no mercancía: la rectificativa lo declara como tal (LIVA art. 80.Uno.1.º).</param>
/// <param name="PideExplicacion">El documento tiene que decir qué ha pasado.</param>
/// <param name="EsFalta">Reclaman algo que no les llegó: si se les quita de la factura, esa parte de la venta queda sin efecto, y no hay nada que devolver.</param>
/// <param name="Compensacion">Cómo se propone compensar al que reclama por él. Null = nada en especial.</param>
public sealed record DatosMotivoIncidencia(string Codigo, string Nombre, bool ParaDevoluciones = true, bool ParaReclamaciones = false, DestinoDevolucion Destino = DestinoDevolucion.Almacen,
    bool EsDeEnvases = false, bool PideExplicacion = false, bool EsFalta = false, CompensacionReclamacion? Compensacion = null);

/// <summary>Por qué devuelve un cliente lo que ha comprado, o por qué reclama. Los comparten todas las empresas del grupo.</summary>
public sealed class MotivoIncidencia : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaCodigo = 10;
    public const int LongitudMaximaNombre = 80;

    private MotivoIncidencia(Guid id)
        : base(id, Guid.Empty)
    {
        Codigo = null!;
        Nombre = null!;
    }

    private MotivoIncidencia(Guid id, Guid grupoId, DatosMotivoIncidencia datos)
        : base(id, grupoId)
    {
        Codigo = null!;
        Nombre = null!;
        Activo = true;
        Poner(datos);
    }

    public string Codigo { get; private set; }

    public string Nombre { get; private set; }

    public bool ParaDevoluciones { get; private set; }

    public bool ParaReclamaciones { get; private set; }

    public DestinoDevolucion Destino { get; private set; }

    public bool EsDeEnvases { get; private set; }

    public bool PideExplicacion { get; private set; }

    /// <summary>Reclaman algo que no les llegó.</summary>
    public bool EsFalta { get; private set; }

    /// <summary>Cómo se propone compensar al que reclama por él.</summary>
    public CompensacionReclamacion? Compensacion { get; private set; }

    /// <summary>Uno de baja no se ofrece en documentos nuevos.</summary>
    public bool Activo { get; private set; }

    public static Resultado<MotivoIncidencia> Crear(Guid grupoId, DatosMotivoIncidencia datos) =>
        Revisar(datos) is { } error ? Resultado.Fallo<MotivoIncidencia>(error) : Resultado.Ok(new MotivoIncidencia(Guid.NewGuid(), grupoId, datos));

    public Resultado Actualizar(DatosMotivoIncidencia datos, bool activo)
    {
        if (Revisar(datos) is { } error)
        {
            return Resultado.Fallo(error);
        }

        Poner(datos);
        Activo = activo;
        return Resultado.Ok();
    }

    private void Poner(DatosMotivoIncidencia d)
    {
        Codigo = d.Codigo.Trim().ToUpperInvariant();
        Nombre = d.Nombre.Trim();
        ParaDevoluciones = d.ParaDevoluciones;
        ParaReclamaciones = d.ParaReclamaciones;
        Destino = d.Destino;
        EsDeEnvases = d.ParaDevoluciones && d.EsDeEnvases;
        PideExplicacion = d.PideExplicacion;
        EsFalta = d.ParaReclamaciones && d.EsFalta;
        Compensacion = d.ParaReclamaciones ? d.Compensacion : null;
    }

    private static Error? Revisar(DatosMotivoIncidencia d)
    {
        ArgumentNullException.ThrowIfNull(d);
        return string.IsNullOrWhiteSpace(d.Codigo) || d.Codigo.Trim().Length > LongitudMaximaCodigo
                ? Error.Validacion("motivo_incidencia.codigo_no_valido", $"El código es obligatorio y no puede pasar de {LongitudMaximaCodigo} caracteres.")
            : string.IsNullOrWhiteSpace(d.Nombre) || d.Nombre.Trim().Length > LongitudMaximaNombre
                ? Error.Validacion("motivo_incidencia.nombre_no_valido", $"El nombre es obligatorio y no puede pasar de {LongitudMaximaNombre} caracteres.")
            : !Enum.IsDefined(d.Destino) ? Error.Validacion("motivo_incidencia.destino_no_valido", "Indica el destino de la mercancía devuelta.")
            : d.Compensacion is { } compensacion && !Enum.IsDefined(compensacion) ? Error.Validacion("motivo_incidencia.compensacion_no_valida", "Indica la compensación propuesta para este motivo.")
            : !(d.ParaDevoluciones || d.ParaReclamaciones) ? Error.Validacion("motivo_incidencia.sin_uso", "Marca devoluciones, reclamaciones o ambas.")
            : null;
    }

    /// <summary>Los que trae el programa.</summary>
    public static readonly IReadOnlyList<DatosMotivoIncidencia> Habituales =
    [
        new("DEFECTO", "Defectuoso o en mal estado", ParaReclamaciones: true, Destino: DestinoDevolucion.Revision, Compensacion: CompensacionReclamacion.Devolucion),
        new("ROTURA", "Roto en el transporte", ParaReclamaciones: true, Destino: DestinoDevolucion.NoVuelve, Compensacion: CompensacionReclamacion.Reposicion),
        new("CADUCADO", "Caducado o con vida útil insuficiente", ParaReclamaciones: true, Destino: DestinoDevolucion.NoVuelve, Compensacion: CompensacionReclamacion.Reposicion),
        new("ERROR", "Artículo equivocado", ParaReclamaciones: true, Compensacion: CompensacionReclamacion.Devolucion),
        new("SOBRA", "Exceso de entrega"),
        new("NOQUIERE", "Desistimiento del cliente"),
        new("RECHAZADO", "Rechazado en la entrega"),
        new("ENVASES", "Devolución de envases", EsDeEnvases: true),
        new("FALTA", "Falta de mercancía", ParaDevoluciones: false, ParaReclamaciones: true, EsFalta: true, Compensacion: CompensacionReclamacion.Reposicion),
        new("RETRASO", "Retraso en la entrega", ParaDevoluciones: false, ParaReclamaciones: true, Compensacion: CompensacionReclamacion.Nada),
        new("PRECIO", "Disconformidad con el precio", ParaDevoluciones: false, ParaReclamaciones: true, Compensacion: CompensacionReclamacion.Abono),
        new("OTRO", "Otro motivo", ParaReclamaciones: true, Destino: DestinoDevolucion.Revision, PideExplicacion: true),
    ];
}
