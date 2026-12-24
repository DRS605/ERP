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

    /// <summary>Se lleva de un almacén a otro: de una vez o enviándolo primero y recibiéndolo al llegar.</summary>
    Traspaso = 5,
}

public enum EstadoDocumentoAlmacen
{
    /// <summary>Se está preparando: no ha movido nada y se puede cambiar o eliminar.</summary>
    Borrador = 1,

    /// <summary>Tiene número y ha movido la mercancía. En un traspaso, ya ha llegado (o se sabe que no llegará).</summary>
    Registrado = 2,

    /// <summary>Lo que movió ha vuelto a su sitio. Conserva su número.</summary>
    Anulado = 3,

    /// <summary>Un traspaso que ha salido del origen y está de camino: su mercancía está en el almacén de tránsito.</summary>
    Enviado = 4,
}

/// <summary>Qué pasa con lo que se envió y no ha llegado.</summary>
public enum LoQueFalta
{
    /// <summary>Llegará después: se queda en tránsito.</summary>
    SigueEnCamino = 1,

    /// <summary>Se ha perdido o se ha roto: se da de baja.</summary>
    SeDaDeBaja = 2,

    /// <summary>Vuelve al almacén del que salió.</summary>
    VuelveAlOrigen = 3,
}

/// <summary>La cabecera de un documento de almacén.</summary>
/// <param name="Motivo">El nombre del motivo, que queda escrito en el documento.</param>
/// <param name="ProveedorId">En una entrada, de quién viene.</param>
/// <param name="Referencia">El número de su papel: un parte, un vale, un albarán.</param>
/// <param name="Persona">Quién lo entrega o quién se lo lleva.</param>
/// <param name="CentroCosteId">En un consumo, a qué centro va. Null = el de cada artículo o, si no tiene, el del almacén.</param>
public sealed record CabeceraDocumentoAlmacen(Guid AlmacenId, DateOnly Fecha, Guid MotivoId, string Motivo, Guid? ProveedorId = null, string? Referencia = null, string? Persona = null,
    Guid? CentroCosteId = null, Guid? ProyectoId = null, string? Observaciones = null)
{
    /// <summary>En un traspaso, a qué almacén va. Puede ser el mismo, para cambiar algo de sitio.</summary>
    public Guid? AlmacenDestinoId { get; init; }

    /// <summary>En un traspaso, se envía ahora y se recibe cuando llega. Si no, cambia de almacén en el momento.</summary>
    public bool RecepcionAparte { get; init; }

    /// <summary>En un traspaso, quién lo transporta, si no son medios propios.</summary>
    public Guid? TransportistaId { get; init; }

    public string? Matricula { get; init; }

    public int? Bultos { get; init; }
}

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
    bool Exacta = false)
{
    /// <summary>En un traspaso, dónde se deja. Null = en la ubicación del artículo en ese almacén.</summary>
    public Guid? UbicacionDestinoId { get; init; }
}

/// <summary>Lo que ha movido de verdad una línea al registrar el documento.</summary>
/// <param name="CosteEstimado">El coste no lo ha dicho nadie: es lo que valía el artículo.</param>
/// <param name="Habia">En una regularización, lo que decía el programa.</param>
/// <param name="CentroCosteId">En un consumo, el centro al que ha ido.</param>
public sealed record LineaMovida(DatosLineaAlmacen Datos, bool CosteEstimado = true, decimal? Habia = null, Guid? CentroCosteId = null);

/// <summary>Lo que ha llegado de una línea de un traspaso.</summary>
/// <param name="UbicacionId">Dónde se ha dejado.</param>
/// <param name="Perdida">Lo que no llegará: se ha dado de baja.</param>
/// <param name="Devuelta">Lo que ha vuelto al almacén de origen.</param>
public sealed record LineaRecibida(Guid LineaId, decimal Recibida, Guid? UbicacionId = null, decimal Perdida = 0m, decimal Devuelta = 0m);

/// <summary>Cada vez que llega algo de un traspaso: cuándo, quién lo recibió y qué.</summary>
public sealed class RecepcionTraspaso
{
    private readonly List<LineaRecepcionTraspaso> _lineas = [];

    private RecepcionTraspaso()
    {
    }

    internal RecepcionTraspaso(Guid documentoId, int orden, DateOnly fecha, string? persona, string? observaciones, string? motivoBaja, IEnumerable<LineaRecibida> lineas, Guid? usuarioId, DateTimeOffset ahora)
    {
        Id = Guid.NewGuid();
        DocumentoId = documentoId;
        Orden = orden;
        Fecha = fecha;
        Persona = persona;
        Observaciones = observaciones;
        MotivoBaja = motivoBaja;
        UsuarioId = usuarioId;
        CreadoEn = ahora;
        _lineas.AddRange(lineas.Select(l => new LineaRecepcionTraspaso(Id, l)));
    }

    public Guid Id { get; private set; }

    public Guid DocumentoId { get; private set; }

    public int Orden { get; private set; }

    public DateOnly Fecha { get; private set; }

    /// <summary>Quién lo recibió.</summary>
    public string? Persona { get; private set; }

    public string? Observaciones { get; private set; }

    /// <summary>Por qué se dio de baja lo que no llegó.</summary>
    public string? MotivoBaja { get; private set; }

    public Guid? UsuarioId { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public IReadOnlyList<LineaRecepcionTraspaso> Lineas => _lineas;
}

/// <summary>Lo que llegó de una línea en una recepción.</summary>
public sealed class LineaRecepcionTraspaso
{
    private LineaRecepcionTraspaso()
    {
    }

    internal LineaRecepcionTraspaso(Guid recepcionId, LineaRecibida l)
    {
        Id = Guid.NewGuid();
        RecepcionId = recepcionId;
        LineaId = l.LineaId;
        Recibida = l.Recibida;
        UbicacionId = l.UbicacionId;
        Perdida = l.Perdida;
        Devuelta = l.Devuelta;
    }

    public Guid Id { get; private set; }

    public Guid RecepcionId { get; private set; }

    /// <summary>La línea del traspaso.</summary>
    public Guid LineaId { get; private set; }

    public decimal Recibida { get; private set; }

    public Guid? UbicacionId { get; private set; }

    public decimal Perdida { get; private set; }

    public decimal Devuelta { get; private set; }
}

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
        UbicacionDestinoId = d.UbicacionDestinoId is { } destino && destino != Guid.Empty ? destino : null;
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

    /// <summary>En un traspaso, dónde se deja en el destino. Null = en la ubicación del artículo en ese almacén.</summary>
    public Guid? UbicacionDestinoId { get; private set; }

    /// <summary>En un traspaso, lo que ya ha llegado.</summary>
    public decimal Recibida { get; private set; }

    /// <summary>En un traspaso, lo que no llegó y se dio de baja.</summary>
    public decimal Perdida { get; private set; }

    /// <summary>En un traspaso, lo que volvió al almacén de origen.</summary>
    public decimal Devuelta { get; private set; }

    /// <summary>En un traspaso enviado, lo que sigue de camino.</summary>
    public decimal EnCamino => Cantidad - Recibida - Perdida - Devuelta;

    internal void Llega(LineaRecibida l)
    {
        Recibida += l.Recibida;
        Perdida += l.Perdida;
        Devuelta += l.Devuelta;
        UbicacionDestinoId = l.Recibida > 0m ? l.UbicacionId : UbicacionDestinoId;
    }

    internal void LlegaToda() => Recibida = Cantidad;

    /// <summary>Lo que cambia el stock: + entra, − sale. En una regularización sin registrar aún no se sabe, y un traspaso solo lo cambia si algo no llega.</summary>
    public decimal Variacion(TipoDocumentoAlmacen tipo) => tipo switch
    {
        TipoDocumentoAlmacen.Entrada => Cantidad,
        TipoDocumentoAlmacen.Regularizacion => Habia is { } habia ? Cantidad - habia : 0m,
        TipoDocumentoAlmacen.Traspaso => -Perdida,
        _ => -Cantidad,
    };

    /// <summary>Lo que cambia el valor del almacén, con el signo de lo que se mueve.</summary>
    public decimal Importe(TipoDocumentoAlmacen tipo) => Redondeo.Dos(Variacion(tipo) * (CosteUnitario ?? 0m));

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static string? Cortar(string? texto, int maximo) => Limpio(texto) is { } t ? t.Length > maximo ? t[..maximo] : t : null;
}

/// <summary>
/// Un documento de almacén: varias líneas que entran, salen, se consumen, se corrigen o cambian de almacén a la vez, por un motivo y con
/// quién lo hizo. En borrador no mueve nada; al registrarlo toma número y mueve la mercancía, y al anularlo la devuelve a su sitio. Un
/// traspaso puede enviarse primero y recibirse, de una o varias veces, cuando llega.
/// </summary>
public sealed class DocumentoAlmacen : RaizAgregadoEmpresa<Guid>
{
    public const int MaximoLineas = 500;
    public const int LongitudMaximaPersona = 120;
    public const int LongitudMaximaObservaciones = 1000;
    public const int LongitudMaximaMotivoAnulacion = 200;

    public const int LongitudMaximaMatricula = Almacen.LongitudMaximaMatricula;
    public const int MaximoBultos = 100_000;

    private readonly List<LineaDocumentoAlmacen> _lineas = [];
    private readonly List<RecepcionTraspaso> _recepciones = [];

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

    /// <summary>En un traspaso, a qué almacén va.</summary>
    public Guid? AlmacenDestinoId { get; private set; }

    /// <summary>En un traspaso, se envía primero y se recibe cuando llega.</summary>
    public bool RecepcionAparte { get; private set; }

    /// <summary>En un traspaso enviado, el almacén en el que está mientras viaja.</summary>
    public Guid? AlmacenTransitoId { get; private set; }

    public Guid? TransportistaId { get; private set; }

    public string? Matricula { get; private set; }

    public int? Bultos { get; private set; }

    public Guid? CreadoPor { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public Guid? RegistradoPor { get; private set; }

    public DateTimeOffset? RegistradoEn { get; private set; }

    public Guid? AnuladoPor { get; private set; }

    public DateTimeOffset? AnuladoEn { get; private set; }

    public string? MotivoAnulacion { get; private set; }

    public IReadOnlyList<LineaDocumentoAlmacen> Lineas => _lineas;

    /// <summary>En un traspaso que se recibe aparte, cada vez que ha llegado algo.</summary>
    public IReadOnlyList<RecepcionTraspaso> Recepciones => _recepciones;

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
        TipoDocumentoAlmacen.Traspaso => "TRA",
        _ => "CON",
    } + string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{ejercicio}/{numero:000000}");

    public static Resultado<DocumentoAlmacen> Crear(Guid empresaId, TipoDocumentoAlmacen tipo, CabeceraDocumentoAlmacen cabecera, IReadOnlyList<DatosLineaAlmacen> lineas, Guid? usuarioId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var documento = new DocumentoAlmacen(Guid.NewGuid(), empresaId, tipo, usuarioId, reloj.AhoraUtc);
        var puesto = documento.Editar(cabecera, lineas, reloj);
        return puesto.EsFallo ? Resultado.Fallo<DocumentoAlmacen>(puesto.Error) : Resultado.Ok(documento);
    }

    /// <summary>La regularización que sale de un recuento: ya registrada y con todas las líneas corregidas, sean las que sean.</summary>
    /// <param name="id">El que ya llevan sus movimientos.</param>
    public static Resultado<DocumentoAlmacen> DeRecuento(Guid id, Guid empresaId, CabeceraDocumentoAlmacen cabecera, int numero, IReadOnlyList<LineaMovida> corregidas, Guid? usuarioId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var documento = new DocumentoAlmacen(id, empresaId, TipoDocumentoAlmacen.Regularizacion, usuarioId, reloj.AhoraUtc);
        var hecho = documento.Editar(cabecera, [], reloj);
        if (hecho.EsCorrecto)
        {
            hecho = documento.Registrar(numero, corregidas, usuarioId, reloj);
        }

        return hecho.EsFallo ? Resultado.Fallo<DocumentoAlmacen>(hecho.Error) : Resultado.Ok(documento);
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

        if ((Revisar(c, reloj) ?? RevisarTraspaso(c) ?? RevisarLineas(lineas)) is { } error)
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
        var traspaso = Tipo == TipoDocumentoAlmacen.Traspaso;
        AlmacenDestinoId = traspaso ? c.AlmacenDestinoId : null;
        RecepcionAparte = traspaso && c.RecepcionAparte && c.AlmacenDestinoId != c.AlmacenId;
        TransportistaId = traspaso && c.TransportistaId is { } t && t != Guid.Empty ? t : null;
        Matricula = traspaso ? Limpio(c.Matricula)?.ToUpperInvariant() : null;
        Bultos = traspaso ? c.Bultos : null;
        _lineas.Clear();
        _lineas.AddRange(lineas.Select((l, i) => new LineaDocumentoAlmacen(Id, i + 1, l)));
        return Resultado.Ok();
    }

    /// <summary>Pone el número y deja en las líneas lo que se ha movido de verdad: una por sitio y lote.</summary>
    /// <param name="almacenTransitoId">En un traspaso que se recibe aparte, dónde está mientras viaja: el documento queda enviado.</param>
    public Resultado Registrar(int numero, IReadOnlyList<LineaMovida> movidas, Guid? usuarioId, IReloj reloj, Guid? almacenTransitoId = null)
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
        Estado = almacenTransitoId is null ? EstadoDocumentoAlmacen.Registrado : EstadoDocumentoAlmacen.Enviado;
        AlmacenTransitoId = almacenTransitoId;
        if (Tipo == TipoDocumentoAlmacen.Traspaso && almacenTransitoId is null)
        {
            _lineas.ForEach(l => l.LlegaToda());
        }

        Ejercicio = Fecha.Year;
        Numero = numero;
        NumeroCompleto = Numeracion(Tipo, Fecha.Year, numero);
        RegistradoPor = usuarioId;
        RegistradoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Null si ese día se puede recibir algo de este traspaso.</summary>
    public Error? PorQueNoSeRecibe(DateOnly fecha, string? persona, string? observaciones, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        return Estado != EstadoDocumentoAlmacen.Enviado
                ? Error.Conflicto("documento_almacen.no_enviado", Estado == EstadoDocumentoAlmacen.Registrado && Tipo == TipoDocumentoAlmacen.Traspaso ? "El traspaso ya está recibido." : "Solo se puede recibir un traspaso en tránsito.")
            : fecha < Fecha ? Error.Validacion("documento_almacen.recepcion_antes", $"La llegada no puede ser anterior a la salida, del {Fecha:dd/MM/yyyy}.")
            : fecha > reloj.Hoy ? Error.Validacion("documento_almacen.fecha_futura", "La fecha no puede ser posterior a hoy.")
            : persona?.Trim().Length > LongitudMaximaPersona ? Error.Validacion("documento_almacen.persona_larga", $"El nombre no puede pasar de {LongitudMaximaPersona} caracteres.")
            : observaciones?.Trim().Length > LongitudMaximaObservaciones
                ? Error.Validacion("documento_almacen.observaciones_largas", $"Las observaciones no pueden pasar de {LongitudMaximaObservaciones} caracteres.")
            : null;
    }

    /// <summary>Apunta lo que ha llegado de un traspaso. Cuando no queda nada de camino, el documento queda registrado.</summary>
    /// <param name="motivoBaja">Por qué se da de baja lo que no llega.</param>
    public Resultado Recibir(DateOnly fecha, string? persona, string? observaciones, string? motivoBaja, IReadOnlyList<LineaRecibida> lineas, Guid? usuarioId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (PorQueNoSeRecibe(fecha, persona, observaciones, reloj) is { } error)
        {
            return Resultado.Fallo(error);
        }

        var porId = _lineas.ToDictionary(l => l.Id);
        var llegan = lineas.Where(l => l.Recibida != 0m || l.Perdida != 0m || l.Devuelta != 0m).ToList();
        foreach (var l in llegan)
        {
            if (!porId.TryGetValue(l.LineaId, out var linea))
            {
                return Resultado.Fallo(Error.Validacion("documento_almacen.linea_no_valida", "Una de las líneas no es de este traspaso."));
            }

            if (l.Recibida < 0m || l.Perdida < 0m || l.Devuelta < 0m)
            {
                return Resultado.Fallo(Error.Validacion("documento_almacen.linea_no_valida", $"Línea {linea.Orden}, «{linea.Articulo}»: la cantidad no puede ser negativa."));
            }

            if (l.Recibida + l.Perdida + l.Devuelta > linea.EnCamino)
            {
                return Resultado.Fallo(Error.Validacion("documento_almacen.llega_de_mas",
                    $"Línea {linea.Orden}, «{linea.Articulo}»: hay {linea.EnCamino.EnEspanol()} en tránsito. Si se ha recibido más, registra el exceso con una regularización."));
            }
        }

        if (llegan.Count == 0)
        {
            return Resultado.Fallo(Error.Validacion("documento_almacen.no_llega_nada", "Indica las cantidades recibidas."));
        }

        llegan.ForEach(l => porId[l.LineaId].Llega(l));
        _recepciones.Add(new RecepcionTraspaso(Id, _recepciones.Count + 1, fecha, Limpio(persona), Limpio(observaciones), llegan.Exists(l => l.Perdida > 0m) ? motivoBaja : null, llegan, usuarioId, reloj.AhoraUtc));
        if (_lineas.TrueForAll(l => l.EnCamino == 0m))
        {
            Estado = EstadoDocumentoAlmacen.Registrado;
        }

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
        Estado == EstadoDocumentoAlmacen.Borrador ? Error.Conflicto("documento_almacen.es_borrador", "Documento en borrador, sin efecto en las existencias: elimínalo si no procede.")
        : Estado == EstadoDocumentoAlmacen.Anulado ? Error.Conflicto("documento_almacen.ya_anulado", "El documento ya está anulado.")
        : string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length > LongitudMaximaMotivoAnulacion
            ? Error.Validacion("documento_almacen.motivo_anulacion", $"Indica el motivo de la anulación, con un máximo de {LongitudMaximaMotivoAnulacion} caracteres.")
        : null;

    private static Error? Revisar(CabeceraDocumentoAlmacen c, IReloj reloj) =>
        c.AlmacenId == Guid.Empty ? Error.Validacion("documento_almacen.sin_almacen", "Selecciona el almacén.")
        : c.MotivoId == Guid.Empty || string.IsNullOrWhiteSpace(c.Motivo) ? Error.Validacion("documento_almacen.sin_motivo", "Selecciona el motivo.")
        : c.Fecha > reloj.Hoy ? Error.Validacion("documento_almacen.fecha_futura", "La fecha no puede ser posterior a hoy.")
        : c.Referencia?.Trim().Length > MovimientoInventario.LongitudMaximaReferencia
            ? Error.Validacion("documento_almacen.referencia_larga", $"La referencia no puede pasar de {MovimientoInventario.LongitudMaximaReferencia} caracteres.")
        : c.Persona?.Trim().Length > LongitudMaximaPersona ? Error.Validacion("documento_almacen.persona_larga", $"El nombre no puede pasar de {LongitudMaximaPersona} caracteres.")
        : c.Observaciones?.Trim().Length > LongitudMaximaObservaciones
            ? Error.Validacion("documento_almacen.observaciones_largas", $"Las observaciones no pueden pasar de {LongitudMaximaObservaciones} caracteres.")
        : null;

    private Error? RevisarTraspaso(CabeceraDocumentoAlmacen c) =>
        Tipo != TipoDocumentoAlmacen.Traspaso ? null
        : c.AlmacenDestinoId is null || c.AlmacenDestinoId == Guid.Empty ? Error.Validacion("documento_almacen.sin_destino", "Selecciona el almacén de destino.")
        : c.Matricula?.Trim().Length > LongitudMaximaMatricula ? Error.Validacion("documento_almacen.matricula_larga", $"La matrícula no puede pasar de {LongitudMaximaMatricula} caracteres.")
        : c.Bultos is < 0 or > MaximoBultos ? Error.Validacion("documento_almacen.bultos", "El número de bultos no es válido.")
        : null;

    private Error? RevisarLineas(IReadOnlyList<DatosLineaAlmacen> lineas)
    {
        if (lineas.Count > MaximoLineas)
        {
            return Error.Validacion("documento_almacen.demasiadas_lineas", $"Un documento admite {MaximoLineas} líneas como máximo: repártelo en varios.");
        }

        for (var i = 0; i < lineas.Count; i++)
        {
            var l = lineas[i];
            var cual = $"Línea {i + 1}, «{l.Articulo}»";
            var error = l.ProductoId == Guid.Empty ? $"Línea {i + 1}: selecciona el artículo."
                : Tipo == TipoDocumentoAlmacen.Regularizacion && l.Cantidad < 0m ? $"{cual}: la cantidad no puede ser negativa."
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
            ? Error.Validacion("documento_almacen.linea_repetida", $"«{repetida.First().Articulo}» está duplicado en la misma ubicación y lote.")
            : null;
    }

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private Error NoEsBorrador(string que) => Error.Conflicto("documento_almacen.no_es_borrador",
        Estado == EstadoDocumentoAlmacen.Anulado ? $"El documento está anulado y no se puede {que}." : $"El documento ya está registrado y no se puede {que}: anúlalo y crea otro.");
}
