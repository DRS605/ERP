using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Dominio;

/// <summary>Lo que se sabe de un lote cuando entra.</summary>
/// <param name="Origen">De dónde viene: proveedor, documento o partida de campo.</param>
/// <param name="LoteProveedor">El código que le da el proveedor, si aquí se usa otro.</param>
public sealed record FichaLote(DateOnly? Caducidad = null, DateOnly? FechaFabricacion = null, string? Origen = null, Guid? PartidaId = null,
    Guid? ProveedorId = null, string? LoteProveedor = null);

/// <summary>
/// Ficha maestra de un lote de un artículo: su caducidad y su origen (de dónde entró). Es la base de
/// la trazabilidad alimentaria (Reg. UE 178/2002): permite el paso atrás (de qué entrada/proveedor
/// viene) y, cruzando con los movimientos, el paso adelante (a qué salidas/clientes fue), además de
/// avisar de caducidades y decidir qué lote sale antes.
/// Identidad lógica: (empresa, artículo, código de lote).
/// </summary>
public sealed class Lote : RaizAgregadoEmpresa<Guid>
{
    private readonly List<BloqueoLote> _bloqueos = [];

    public const int LongitudMaximaCodigo = 80;
    public const int LongitudMaximaOrigen = 200;
    public const int LongitudMaximaObservaciones = 500;

    private Lote(Guid id) : base(id, Guid.Empty) => Codigo = null!;

    private Lote(Guid id, Guid empresaId, Guid productoId, string codigo, DateOnly fechaAlta, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        ProductoId = productoId;
        Codigo = codigo;
        FechaAlta = fechaAlta;
        CreadoEn = ahora;
    }

    public Guid ProductoId { get; private set; }

    /// <summary>Código de lote tal y como aparece en la mercancía (coincide con el lote de las existencias y movimientos).</summary>
    public string Codigo { get; private set; }

    /// <summary>Fecha de caducidad o de consumo preferente. Null si el artículo no caduca.</summary>
    public DateOnly? Caducidad { get; private set; }

    /// <summary>Cuándo se fabricó o se envasó. Null si no se sabe.</summary>
    public DateOnly? FechaFabricacion { get; private set; }

    /// <summary>Origen del lote (proveedor, documento o partida de campo de la que procede). Null si no se conoce.</summary>
    public string? Origen { get; private set; }

    /// <summary>Proveedor que lo sirvió, si entró por una compra.</summary>
    public Guid? ProveedorId { get; private set; }

    /// <summary>Código que le da el proveedor, si aquí se usa otro.</summary>
    public string? LoteProveedor { get; private set; }

    /// <summary>Partida de campo (finca/cultivo) de la que procede el lote, si aplica. Cierra la trazabilidad agro.</summary>
    public Guid? PartidaId { get; private set; }

    public string? Observaciones { get; private set; }

    /// <summary>Fecha de la primera entrada de este lote (alta).</summary>
    public DateOnly FechaAlta { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    /// <summary>Las veces que ha estado bloqueado, incluida la actual.</summary>
    public IReadOnlyList<BloqueoLote> Bloqueos => _bloqueos;

    public static Lote Nuevo(Guid empresaId, Guid productoId, string codigo, FichaLote datos, DateOnly fechaAlta, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);
        ArgumentException.ThrowIfNullOrWhiteSpace(codigo);
        var lote = new Lote(Guid.NewGuid(), empresaId, productoId, codigo.Trim(), fechaAlta, reloj.AhoraUtc);
        lote.Completar(datos);
        return lote;
    }

    /// <summary>Por qué no valen esas fechas de un lote, o null si valen.</summary>
    public static Error? FechasNoValidas(DateOnly? fabricacion, DateOnly? caducidad) =>
        fabricacion is { } f && caducidad is { } c && c < f
            ? Error.Validacion("lote.fechas_no_validas", $"Un lote fabricado el {f:dd/MM/yyyy} no puede caducar antes, el {c:dd/MM/yyyy}.")
            : null;

    /// <summary>
    /// Completa datos del lote en una reentrada: solo sobrescribe los que llegan con valor, para no
    /// borrar lo que ya se conocía cuando una entrada posterior viene sin esos datos.
    /// </summary>
    public void Completar(FichaLote datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        Caducidad = datos.Caducidad ?? Caducidad;
        FechaFabricacion = datos.FechaFabricacion ?? FechaFabricacion;
        Origen = Recortado(datos.Origen, LongitudMaximaOrigen) ?? Origen;
        PartidaId = datos.PartidaId ?? PartidaId;
        ProveedorId = datos.ProveedorId ?? ProveedorId;
        LoteProveedor = Recortado(datos.LoteProveedor, LongitudMaximaCodigo) ?? LoteProveedor;
    }

    /// <summary>Corrige sus datos a mano: lo que llega vacío se queda vacío.</summary>
    public Resultado Corregir(DateOnly? caducidad, DateOnly? fechaFabricacion, string? loteProveedor, string? observaciones)
    {
        if (FechasNoValidas(fechaFabricacion, caducidad) is { } error)
        {
            return Resultado.Fallo(error);
        }

        if (loteProveedor?.Trim().Length > LongitudMaximaCodigo || observaciones?.Trim().Length > LongitudMaximaObservaciones)
        {
            return Resultado.Fallo(Error.Validacion("lote.texto_largo",
                $"El lote del proveedor no puede superar {LongitudMaximaCodigo} caracteres y las observaciones, {LongitudMaximaObservaciones}."));
        }

        Caducidad = caducidad;
        FechaFabricacion = fechaFabricacion;
        LoteProveedor = Recortado(loteProveedor, LongitudMaximaCodigo);
        Observaciones = Recortado(observaciones, LongitudMaximaObservaciones);
        return Resultado.Ok();
    }

    /// <summary>El bloqueo que tiene ese día. Null si se puede servir.</summary>
    public BloqueoLote? BloqueoVigente(DateOnly dia) => _bloqueos.Where(b => b.Vigente(dia)).OrderByDescending(b => b.CreadoEn).FirstOrDefault();

    /// <summary>Por qué está retenido ese día: «el lote L-0412 está en cuarentena (pendiente de análisis)». Null si no lo está.</summary>
    public string? Retenido(DateOnly dia) => BloqueoVigente(dia) is { } b ? $"el lote {Codigo} {b.Describir()}" : null;

    /// <summary>
    /// Lo pone en cuarentena, lo bloquea o lo retira desde hoy. Si ya lo estaba por otra cosa, aquello se cierra y vale esto:
    /// una cuarentena que acaba en retirada.
    /// </summary>
    public Resultado Bloquear(TipoBloqueoLote tipo, string? motivo, DateOnly? hasta, Guid? usuarioId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var hoy = reloj.Hoy;
        if (BloqueoLote.Revisar(tipo, motivo, hoy, hasta) is { } error)
        {
            return Resultado.Fallo(error);
        }

        BloqueoVigente(hoy)?.Levantar("Sustituido por otro bloqueo", usuarioId, reloj);
        _bloqueos.Add(new BloqueoLote(Id, tipo, motivo!.Trim(), hoy, hasta, usuarioId, reloj.AhoraUtc));
        return Resultado.Ok();
    }

    /// <summary>Vuelve a poderse servir.</summary>
    public Resultado Desbloquear(string? resultado, Guid? usuarioId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (BloqueoVigente(reloj.Hoy) is not { } bloqueo)
        {
            return Resultado.Fallo(Error.Conflicto("lote.no_bloqueado", $"El lote «{Codigo}» no está bloqueado."));
        }

        if (resultado?.Trim().Length > BloqueoLote.LongitudMaximaMotivo)
        {
            return Resultado.Fallo(Error.Validacion("lote.bloqueo_motivo", $"El resultado no puede pasar de {BloqueoLote.LongitudMaximaMotivo} caracteres."));
        }

        bloqueo.Levantar(resultado, usuarioId, reloj);
        return Resultado.Ok();
    }

    /// <summary>Días que faltan para caducar (negativo si ya caducó). Null si el lote no tiene caducidad.</summary>
    public int? DiasParaCaducar(DateOnly hoy) => Caducidad is { } c ? c.DayNumber - hoy.DayNumber : null;

    /// <summary>true si el lote tiene caducidad y ya ha pasado.</summary>
    public bool EstaCaducado(DateOnly hoy) => Caducidad is { } c && c < hoy;

    private static string? Recortado(string? valor, int maximo)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var limpio = valor.Trim();
        return limpio.Length > maximo ? limpio[..maximo] : limpio;
    }
}
