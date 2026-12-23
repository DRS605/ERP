using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Dominio;

public enum TipoDocumentoAlmacen
{
    Entrada = 1,
    Salida = 2,

    /// <summary>Se dice cuánto hay de verdad y se mueve la diferencia.</summary>
    Regularizacion = 3,

    /// <summary>Lo que gasta la empresa: su coste va a un centro o a un proyecto y se contabiliza.</summary>
    Consumo = 4,
}

public enum EstadoDocumentoAlmacen
{
    /// <summary>Se está preparando: no ha movido nada y se puede cambiar o eliminar.</summary>
    Borrador = 1,

    /// <summary>Tiene número y ha movido la mercancía.</summary>
    Registrado = 2,

    /// <summary>Lo que movió ha vuelto a su sitio. Conserva su número.</summary>
    Anulado = 3,
}

/// <summary>La cabecera de un documento de almacén.</summary>
/// <param name="Motivo">El nombre del motivo, que queda escrito en el documento.</param>
/// <param name="ProveedorId">En una entrada, de quién viene.</param>
/// <param name="Referencia">El número de su papel: un parte, un vale, un albarán.</param>
/// <param name="Persona">Quién lo entrega o quién se lo lleva.</param>
/// <param name="CentroCosteId">En un consumo, a qué centro va. Null = el de cada artículo o, si no tiene, el del almacén.</param>
public sealed record CabeceraDocumentoAlmacen(Guid AlmacenId, DateOnly Fecha, Guid MotivoId, string Motivo, Guid? ProveedorId = null, string? Referencia = null, string? Persona = null,
    Guid? CentroCosteId = null, Guid? ProyectoId = null, string? Observaciones = null);

/// <summary>Una línea de un documento de almacén.</summary>
/// <param name="Articulo">El nombre del artículo, que queda escrito en el documento.</param>
/// <param name="Cantidad">Lo que entra o sale. En una regularización, lo que hay de verdad.</param>
/// <param name="UbicacionId">En una entrada, sin ella va a la ubicación por defecto del artículo. En una regularización, sin ella es lo que está sin ubicar.</param>
/// <param name="CosteUnitario">En una entrada, a cuánto entra. En las demás lo pone la valoración al registrar.</param>
/// <param name="Exacta">
/// En una salida o un consumo, justo de esa ubicación y ese lote (sin ellos, de lo que no los tiene). Si no, de donde toque según la ficha del artículo,
/// respetando la ubicación o el lote que se indiquen.
/// </param>
public sealed record DatosLineaAlmacen(Guid ProductoId, string Articulo, string? CodigoArticulo, string? Unidad, decimal Cantidad, Guid? UbicacionId = null, string? Lote = null,
    DateOnly? Caducidad = null, DateOnly? FechaFabricacion = null, string? LoteProveedor = null, decimal? CosteUnitario = null, string? Observaciones = null,
    bool Exacta = false);

/// <summary>Lo que ha movido de verdad una línea al registrar el documento.</summary>
/// <param name="CosteEstimado">El coste no lo ha dicho nadie: es lo que valía el artículo.</param>
/// <param name="Habia">En una regularización, lo que decía el programa.</param>
/// <param name="CentroCosteId">En un consumo, el centro al que ha ido.</param>
public sealed record LineaMovida(DatosLineaAlmacen Datos, bool CosteEstimado = true, decimal? Habia = null, Guid? CentroCosteId = null);

/// <summary>Una línea de un documento de almacén. Al registrarlo, cada una es un movimiento: un sitio y un lote.</summary>
public sealed class LineaDocumentoAlmacen
{
    public const int LongitudMaximaArticulo = 200;
    public const int LongitudMaximaCodigo = 40;
    public const int LongitudMaximaUnidad = 20;
    public const int LongitudMaximaObservaciones = 200;

    private LineaDocumentoAlmacen() => Articulo = null!;

    internal LineaDocumentoAlmacen(Guid documentoId, int orden, DatosLineaAlmacen d, bool costeEstimado = false, decimal? habia = null, Guid? centroCosteId = null)
    {
        Id = Guid.NewGuid();
        DocumentoId = documentoId;
        Orden = orden;
        ProductoId = d.ProductoId;
        Articulo = Cortar(d.Articulo, LongitudMaximaArticulo)!;
        CodigoArticulo = Cortar(d.CodigoArticulo, LongitudMaximaCodigo);
        Unidad = Cortar(d.Unidad, LongitudMaximaUnidad);
        Cantidad = Math.Round(d.Cantidad, 3, MidpointRounding.AwayFromZero);
        UbicacionId = d.UbicacionId is { } u && u != Guid.Empty ? u : null;
        Lote = Limpio(d.Lote);
        Caducidad = d.Caducidad;
        FechaFabricacion = d.FechaFabricacion;
        LoteProveedor = Limpio(d.LoteProveedor);
        CosteUnitario = d.CosteUnitario is { } c ? Redondeo.Precio(c) : null;
        CosteEstimado = costeEstimado && CosteUnitario is not null;
        Exacta = d.Exacta;
        Observaciones = Limpio(d.Observaciones);
        Habia = habia;
        CentroCosteId = centroCosteId;
    }

    public Guid Id { get; private set; }

    public Guid DocumentoId { get; private set; }

    public int Orden { get; private set; }

    public Guid ProductoId { get; private set; }

    public string Articulo { get; private set; }

    public string? CodigoArticulo { get; private set; }

    public string? Unidad { get; private set; }

    public decimal Cantidad { get; private set; }

    /// <summary>En una regularización registrada, lo que decía el programa.</summary>
    public decimal? Habia { get; private set; }

    public Guid? UbicacionId { get; private set; }

    public string? Lote { get; private set; }

    public DateOnly? Caducidad { get; private set; }

    public DateOnly? FechaFabricacion { get; private set; }

    public string? LoteProveedor { get; private set; }

    public decimal? CosteUnitario { get; private set; }

    /// <summary>El coste es lo que valía el artículo al registrar el documento; no lo ha dicho nadie.</summary>
    public bool CosteEstimado { get; private set; }

    /// <summary>En una salida o un consumo, justo de esa ubicación y ese lote, y no de donde toque.</summary>
    public bool Exacta { get; private set; }

    /// <summary>En un consumo registrado, el centro de coste al que ha ido.</summary>
    public Guid? CentroCosteId { get; private set; }

    public string? Observaciones { get; private set; }

    /// <summary>Lo que cambia el stock: + entra, − sale. En una regularización sin registrar aún no se sabe.</summary>
    public decimal Variacion(TipoDocumentoAlmacen tipo) => tipo switch
    {
        TipoDocumentoAlmacen.Entrada => Cantidad,
        TipoDocumentoAlmacen.Regularizacion => Habia is { } habia ? Cantidad - habia : 0m,
        _ => -Cantidad,
    };

    /// <summary>Lo que cambia el valor del almacén, con el signo de lo que se mueve.</summary>
    public decimal Importe(TipoDocumentoAlmacen tipo) => Redondeo.Dos(Variacion(tipo) * (CosteUnitario ?? 0m));

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static string? Cortar(string? texto, int maximo) => Limpio(texto) is { } t ? t.Length > maximo ? t[..maximo] : t : null;
}

/// <summary>
/// Un documento de almacén: varias líneas que entran, salen, se consumen o se corrigen a la vez, por un motivo y con quién lo hizo. En
/// borrador no mueve nada; al registrarlo toma número y mueve la mercancía, y al anularlo la devuelve a su sitio.
/// </summary>
public sealed class DocumentoAlmacen : RaizAgregadoEmpresa<Guid>
{
    public const int MaximoLineas = 500;
    public const int LongitudMaximaPersona = 120;
    public const int LongitudMaximaObservaciones = 1000;
    public const int LongitudMaximaMotivoAnulacion = 200;

    private readonly List<LineaDocumentoAlmacen> _lineas = [];

    private DocumentoAlmacen(Guid id)
        : base(id, Guid.Empty) => Motivo = null!;

    private DocumentoAlmacen(Guid id, Guid empresaId, TipoDocumentoAlmacen tipo, Guid? usuarioId, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Motivo = null!;
        Tipo = tipo;
        Estado = EstadoDocumentoAlmacen.Borrador;
        CreadoPor = usuarioId;
        CreadoEn = ahora;
    }

    public TipoDocumentoAlmacen Tipo { get; private set; }

    public EstadoDocumentoAlmacen Estado { get; private set; }

    /// <summary>El año de la numeración. Null hasta que se registra.</summary>
    public int? Ejercicio { get; private set; }

    public int? Numero { get; private set; }

    public Guid AlmacenId { get; private set; }

    public DateOnly Fecha { get; private set; }

    public Guid MotivoId { get; private set; }

    public string Motivo { get; private set; }

    public Guid? ProveedorId { get; private set; }

    public string? Referencia { get; private set; }

    public string? Persona { get; private set; }

    public Guid? CentroCosteId { get; private set; }

    public Guid? ProyectoId { get; private set; }

    public string? Observaciones { get; private set; }

    public Guid? CreadoPor { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public Guid? RegistradoPor { get; private set; }

    public DateTimeOffset? RegistradoEn { get; private set; }

    public Guid? AnuladoPor { get; private set; }

    public DateTimeOffset? AnuladoEn { get; private set; }

    public string? MotivoAnulacion { get; private set; }

    public IReadOnlyList<LineaDocumentoAlmacen> Lineas => _lineas;

    /// <summary>«SAL2026/000012». Null hasta que se registra.</summary>
    public string? NumeroCompleto { get; private set; }

    /// <summary>Lo que cambia el valor del almacén: en positivo lo que entra, en negativo lo que sale.</summary>
    public decimal Importe => _lineas.Sum(l => l.Importe(Tipo));

    /// <summary>Cómo se escribe el número: cada tipo lleva su cuenta, que empieza cada año.</summary>
    public static string Numeracion(TipoDocumentoAlmacen tipo, int ejercicio, int numero) => tipo switch
    {
        TipoDocumentoAlmacen.Entrada => "ENT",
        TipoDocumentoAlmacen.Salida => "SAL",
        TipoDocumentoAlmacen.Regularizacion => "REG",
        _ => "CON",
    } + string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{ejercicio}/{numero:000000}");

    public static Resultado<DocumentoAlmacen> Crear(Guid empresaId, TipoDocumentoAlmacen tipo, CabeceraDocumentoAlmacen cabecera, IReadOnlyList<DatosLineaAlmacen> lineas, Guid? usuarioId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var documento = new DocumentoAlmacen(Guid.NewGuid(), empresaId, tipo, usuarioId, reloj.AhoraUtc);
        var puesto = documento.Editar(cabecera, lineas, reloj);
        return puesto.EsFallo ? Resultado.Fallo<DocumentoAlmacen>(puesto.Error) : Resultado.Ok(documento);
    }

    /// <summary>Cambia un borrador.</summary>
    public Resultado Editar(CabeceraDocumentoAlmacen c, IReadOnlyList<DatosLineaAlmacen> lineas, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado != EstadoDocumentoAlmacen.Borrador)
        {
            return Resultado.Fallo(NoEsBorrador("cambiar"));
        }

        if ((Revisar(c, reloj) ?? RevisarLineas(lineas)) is { } error)
        {
            return Resultado.Fallo(error);
        }

        AlmacenId = c.AlmacenId;
        Fecha = c.Fecha;
        MotivoId = c.MotivoId;
        Motivo = c.Motivo.Trim();
        ProveedorId = Tipo == TipoDocumentoAlmacen.Entrada && c.ProveedorId is { } p && p != Guid.Empty ? p : null;
        Referencia = Limpio(c.Referencia);
        Persona = Limpio(c.Persona);
        CentroCosteId = Tipo == TipoDocumentoAlmacen.Consumo && c.CentroCosteId is { } centro && centro != Guid.Empty ? centro : null;
        ProyectoId = Tipo == TipoDocumentoAlmacen.Consumo && c.ProyectoId is { } proyecto && proyecto != Guid.Empty ? proyecto : null;
        Observaciones = Limpio(c.Observaciones);
        _lineas.Clear();
        _lineas.AddRange(lineas.Select((l, i) => new LineaDocumentoAlmacen(Id, i + 1, l)));
        return Resultado.Ok();
    }

    /// <summary>Pone el número y deja en las líneas lo que se ha movido de verdad: una por sitio y lote.</summary>
    public Resultado Registrar(int numero, IReadOnlyList<LineaMovida> movidas, Guid? usuarioId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(movidas);
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado != EstadoDocumentoAlmacen.Borrador)
        {
            return Resultado.Fallo(NoEsBorrador("registrar"));
        }

        if (movidas.Count == 0)
        {
            return Resultado.Fallo(Error.Validacion("documento_almacen.sin_lineas", "El documento no tiene líneas."));
        }

        _lineas.Clear();
        _lineas.AddRange(movidas.Select((l, i) => new LineaDocumentoAlmacen(Id, i + 1, l.Datos, l.CosteEstimado, l.Habia, l.CentroCosteId)));
        Estado = EstadoDocumentoAlmacen.Registrado;
        Ejercicio = Fecha.Year;
        Numero = numero;
        NumeroCompleto = Numeracion(Tipo, Fecha.Year, numero);
        RegistradoPor = usuarioId;
        RegistradoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    public Resultado Anular(string? motivo, Guid? usuarioId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (PorQueNoSeAnula(motivo) is { } error)
        {
            return Resultado.Fallo(error);
        }

        Estado = EstadoDocumentoAlmacen.Anulado;
        AnuladoPor = usuarioId;
        AnuladoEn = reloj.AhoraUtc;
        MotivoAnulacion = motivo!.Trim();
        return Resultado.Ok();
    }

    /// <summary>Null si se puede anular con ese motivo.</summary>
    public Error? PorQueNoSeAnula(string? motivo) =>
        Estado == EstadoDocumentoAlmacen.Borrador ? Error.Conflicto("documento_almacen.es_borrador", "Es un borrador: no ha movido nada. Elimínalo si no lo quieres.")
        : Estado == EstadoDocumentoAlmacen.Anulado ? Error.Conflicto("documento_almacen.ya_anulado", "El documento ya está anulado.")
        : string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length > LongitudMaximaMotivoAnulacion
            ? Error.Validacion("documento_almacen.motivo_anulacion", $"Di por qué se anula, en {LongitudMaximaMotivoAnulacion} caracteres como mucho.")
        : null;

    private static Error? Revisar(CabeceraDocumentoAlmacen c, IReloj reloj) =>
        c.AlmacenId == Guid.Empty ? Error.Validacion("documento_almacen.sin_almacen", "Elige el almacén.")
        : c.MotivoId == Guid.Empty || string.IsNullOrWhiteSpace(c.Motivo) ? Error.Validacion("documento_almacen.sin_motivo", "Elige el motivo.")
        : c.Fecha > reloj.Hoy ? Error.Validacion("documento_almacen.fecha_futura", "La fecha no puede ser posterior a hoy.")
        : c.Referencia?.Trim().Length > MovimientoInventario.LongitudMaximaReferencia
            ? Error.Validacion("documento_almacen.referencia_larga", $"La referencia no puede pasar de {MovimientoInventario.LongitudMaximaReferencia} caracteres.")
        : c.Persona?.Trim().Length > LongitudMaximaPersona ? Error.Validacion("documento_almacen.persona_larga", $"El nombre no puede pasar de {LongitudMaximaPersona} caracteres.")
        : c.Observaciones?.Trim().Length > LongitudMaximaObservaciones
            ? Error.Validacion("documento_almacen.observaciones_largas", $"Las observaciones no pueden pasar de {LongitudMaximaObservaciones} caracteres.")
        : null;

    private Error? RevisarLineas(IReadOnlyList<DatosLineaAlmacen> lineas)
    {
        if (lineas.Count > MaximoLineas)
        {
            return Error.Validacion("documento_almacen.demasiadas_lineas", $"Un documento lleva {MaximoLineas} líneas como mucho: repártelo en varios.");
        }

        for (var i = 0; i < lineas.Count; i++)
        {
            var l = lineas[i];
            var cual = $"Línea {i + 1}, «{l.Articulo}»";
            var error = l.ProductoId == Guid.Empty ? $"Línea {i + 1}: elige el artículo."
                : Tipo == TipoDocumentoAlmacen.Regularizacion && l.Cantidad < 0m ? $"{cual}: lo que hay no puede ser negativo."
                : Tipo != TipoDocumentoAlmacen.Regularizacion && Math.Round(l.Cantidad, 3, MidpointRounding.AwayFromZero) <= 0m ? $"{cual}: la cantidad debe ser mayor que cero."
                : l.CosteUnitario < 0m ? $"{cual}: el coste no puede ser negativo."
                : l.Lote?.Trim().Length > Dominio.Lote.LongitudMaximaCodigo ? $"{cual}: el lote no puede pasar de {Dominio.Lote.LongitudMaximaCodigo} caracteres."
                : l.LoteProveedor?.Trim().Length > Dominio.Lote.LongitudMaximaCodigo ? $"{cual}: el lote del proveedor no puede pasar de {Dominio.Lote.LongitudMaximaCodigo} caracteres."
                : l.Observaciones?.Trim().Length > LineaDocumentoAlmacen.LongitudMaximaObservaciones ? $"{cual}: las observaciones no pueden pasar de {LineaDocumentoAlmacen.LongitudMaximaObservaciones} caracteres."
                : null;
            if (error is not null)
            {
                return Error.Validacion("documento_almacen.linea_no_valida", error);
            }
        }

        // Dos cifras para el mismo sitio no se pueden cumplir a la vez.
        return Tipo == TipoDocumentoAlmacen.Regularizacion
            && lineas.GroupBy(l => (l.ProductoId, l.UbicacionId, Limpio(l.Lote))).FirstOrDefault(g => g.Skip(1).Any()) is { } repetida
            ? Error.Validacion("documento_almacen.linea_repetida", $"«{repetida.First().Articulo}» está dos veces en el mismo sitio y lote.")
            : null;
    }

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private Error NoEsBorrador(string que) => Error.Conflicto("documento_almacen.no_es_borrador",
        Estado == EstadoDocumentoAlmacen.Anulado ? $"El documento está anulado y no se puede {que}." : $"El documento ya está registrado y no se puede {que}: anúlalo y haz otro.");
}
