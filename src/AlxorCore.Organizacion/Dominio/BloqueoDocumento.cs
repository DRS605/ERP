using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Organizacion.Dominio;

/// <summary>
/// <b>Bloqueo de periodo</b> por tipo de documento: fija una fecha hasta la cual (inclusive) no se pueden
/// crear, modificar ni anular documentos de ese tipo en la empresa. Es el cierre operativo por documento,
/// complementario al cierre contable de asientos. Pertenece a la empresa.
/// </summary>
public sealed class BloqueoDocumento : RaizAgregadoEmpresa<Guid>
{
    /// <summary>Tipos de documento para los que tiene sentido fijar un bloqueo de periodo.</summary>
    public static readonly IReadOnlyList<TipoDocumento> TiposBloqueables = new[]
    {
        TipoDocumento.Factura,
        TipoDocumento.Ticket,
        TipoDocumento.Rectificativa,
        TipoDocumento.AlbaranVenta,
        TipoDocumento.DevolucionVenta,
        TipoDocumento.AlbaranCompra,
    };

    private BloqueoDocumento(Guid id)
        : base(id, Guid.Empty)
    {
    }

    private BloqueoDocumento(Guid id, Guid empresaId, TipoDocumento tipo, DateOnly fechaBloqueo, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Tipo = tipo;
        FechaBloqueo = fechaBloqueo;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Tipo de documento al que aplica el bloqueo.</summary>
    public TipoDocumento Tipo { get; private set; }

    /// <summary>Fecha de cierre: no se admiten documentos con fecha <b>igual o anterior</b> a esta.</summary>
    public DateOnly FechaBloqueo { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static bool EsBloqueable(TipoDocumento tipo) => TiposBloqueables.Contains(tipo);

    public static Resultado<BloqueoDocumento> Crear(Guid empresaId, TipoDocumento tipo, DateOnly fechaBloqueo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (!EsBloqueable(tipo))
        {
            return Resultado.Fallo<BloqueoDocumento>(Error.Validacion("bloqueo.tipo_invalido", "Ese tipo de documento no admite bloqueo de periodo."));
        }

        return Resultado.Ok(new BloqueoDocumento(Guid.NewGuid(), empresaId, tipo, fechaBloqueo, reloj.AhoraUtc));
    }

    /// <summary>Cambia la fecha de bloqueo.</summary>
    public void EstablecerFecha(DateOnly fechaBloqueo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        FechaBloqueo = fechaBloqueo;
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>¿Se permite un documento con esta fecha? (debe ser posterior a la fecha de bloqueo).</summary>
    public bool PermiteFecha(DateOnly fecha) => fecha > FechaBloqueo;
}
