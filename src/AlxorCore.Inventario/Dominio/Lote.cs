using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Dominio;

/// <summary>
/// Ficha maestra de un lote de un artículo: su caducidad y su origen (de dónde entró). Es la base de
/// la trazabilidad alimentaria (Reg. UE 178/2002): permite el paso atrás (de qué entrada/proveedor
/// viene) y, cruzando con los movimientos, el paso adelante (a qué salidas/clientes fue), además de
/// avisar de caducidades y aplicar FEFO (sale antes lo que antes caduca).
/// Identidad lógica: (empresa, artículo, código de lote).
/// </summary>
public sealed class Lote : RaizAgregadoEmpresa<Guid>
{
    private Lote(Guid id) : base(id, Guid.Empty) => Codigo = null!;

    private Lote(Guid id, Guid empresaId, Guid productoId, string codigo, DateOnly? caducidad, string? origen, Guid? partidaId, DateOnly fechaAlta, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        ProductoId = productoId;
        Codigo = codigo;
        Caducidad = caducidad;
        Origen = origen;
        PartidaId = partidaId;
        FechaAlta = fechaAlta;
        CreadoEn = ahora;
    }

    public Guid ProductoId { get; private set; }

    /// <summary>Código de lote tal y como aparece en la mercancía (coincide con el lote de las existencias y movimientos).</summary>
    public string Codigo { get; private set; }

    /// <summary>Fecha de caducidad o de consumo preferente. Null si el artículo no caduca.</summary>
    public DateOnly? Caducidad { get; private set; }

    /// <summary>Origen del lote (proveedor, documento o partida de campo de la que procede). Null si no se conoce.</summary>
    public string? Origen { get; private set; }

    /// <summary>Partida de campo (finca/cultivo) de la que procede el lote, si aplica. Cierra la trazabilidad agro.</summary>
    public Guid? PartidaId { get; private set; }

    /// <summary>Fecha de la primera entrada de este lote (alta).</summary>
    public DateOnly FechaAlta { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public static Lote Nuevo(Guid empresaId, Guid productoId, string codigo, DateOnly? caducidad, string? origen, DateOnly fechaAlta, IReloj reloj, Guid? partidaId = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        ArgumentException.ThrowIfNullOrWhiteSpace(codigo);
        return new Lote(Guid.NewGuid(), empresaId, productoId, codigo.Trim(),
            caducidad, string.IsNullOrWhiteSpace(origen) ? null : origen.Trim(), partidaId, fechaAlta, reloj.AhoraUtc);
    }

    /// <summary>
    /// Completa datos del lote en una reentrada: solo sobrescribe la caducidad o el origen si llegan con
    /// valor, para no borrar lo que ya se conocía cuando una entrada posterior viene sin esos datos.
    /// </summary>
    public void Completar(DateOnly? caducidad, string? origen, Guid? partidaId = null)
    {
        if (caducidad is not null)
        {
            Caducidad = caducidad;
        }

        if (!string.IsNullOrWhiteSpace(origen))
        {
            Origen = origen.Trim();
        }

        if (partidaId is not null)
        {
            PartidaId = partidaId;
        }
    }

    /// <summary>Días que faltan para caducar (negativo si ya caducó). Null si el lote no tiene caducidad.</summary>
    public int? DiasParaCaducar(DateOnly hoy) => Caducidad is { } c ? c.DayNumber - hoy.DayNumber : null;

    /// <summary>true si el lote tiene caducidad y ya ha pasado.</summary>
    public bool EstaCaducado(DateOnly hoy) => Caducidad is { } c && c < hoy;
}
