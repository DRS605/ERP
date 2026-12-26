using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Organizacion.Dominio;

/// <summary>
/// <b>Cierre de periodo</b> de un tipo de documento: hasta ese día (incluido) no se hacen, no se cambian ni se anulan. Se cierra lo ya declarado o entregado a la asesoría, sin esperar al
/// cierre contable del ejercicio. Al abrirlo se conserva quién lo hizo y cuándo.
/// </summary>
public sealed class BloqueoDocumento : RaizAgregadoEmpresa<Guid>
{
    /// <summary>Los que se pueden cerrar: los que cuentan en un periodo, por el IVA, por el almacén o por la tesorería.</summary>
    public static readonly IReadOnlyList<TipoDocumento> TiposBloqueables =
    [
        TipoDocumento.Factura,
        TipoDocumento.Rectificativa,
        TipoDocumento.Ticket,
        TipoDocumento.AlbaranVenta,
        TipoDocumento.DevolucionVenta,
        TipoDocumento.AlbaranCompra,
        TipoDocumento.DevolucionCompra,
        TipoDocumento.FacturaCompra,
        TipoDocumento.Cobro,
        TipoDocumento.Pago,
        TipoDocumento.MovimientoTesoreria,
    ];

    private BloqueoDocumento(Guid id)
        : base(id, Guid.Empty)
    {
    }

    private BloqueoDocumento(Guid id, Guid empresaId, TipoDocumento tipo, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Tipo = tipo;
        CreadoEn = ahora;
    }

    public TipoDocumento Tipo { get; private set; }

    /// <summary>El último día cerrado. Null = se volvió a abrir.</summary>
    public DateOnly? FechaBloqueo { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>Quién lo cerró o lo abrió la última vez.</summary>
    public string? CambiadoPor { get; private set; }

    public static bool EsBloqueable(TipoDocumento tipo) => TiposBloqueables.Contains(tipo);

    public static Resultado<BloqueoDocumento> Crear(Guid empresaId, TipoDocumento tipo, DateOnly fechaBloqueo, string? quien, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (!EsBloqueable(tipo))
        {
            return Resultado.Fallo<BloqueoDocumento>(Error.Validacion("bloqueo.tipo_invalido", "El periodo de esos documentos no se cierra."));
        }

        var nuevo = new BloqueoDocumento(Guid.NewGuid(), empresaId, tipo, reloj.AhoraUtc);
        nuevo.Cambiar(fechaBloqueo, quien, reloj);
        return Resultado.Ok(nuevo);
    }

    /// <summary>Lo cierra hasta otro día o, sin fecha, lo abre.</summary>
    public void Cambiar(DateOnly? hasta, string? quien, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        FechaBloqueo = hasta;
        CambiadoPor = quien;
        ActualizadoEn = reloj.AhoraUtc;
    }
}
