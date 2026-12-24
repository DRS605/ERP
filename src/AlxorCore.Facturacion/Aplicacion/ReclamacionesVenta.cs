using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

// ----------------------------------------------------------------------------- Lo que se enseña

/// <summary>Una línea de una reclamación. Sus importes, sin IVA.</summary>
/// <param name="Mercancia">Se puede reponer o devolver.</param>
/// <param name="Vendida">Las unidades que llevaba la línea del documento.</param>
/// <param name="BaseVendida">Lo que costó entera: lo más que se le puede abonar.</param>
/// <param name="Compensacion">Null = aún no se ha decidido.</param>
public sealed record LineaReclamacionVentaDto(Guid Id, Guid? AlbaranId, Guid? LineaAlbaranId, string? AlbaranNumero, DateOnly? AlbaranFecha, Guid? FacturaId, Guid? LineaFacturaId, string? FacturaNumero,
    DateOnly? FacturaFecha, Guid? ProductoId, string Descripcion, string? ReferenciaCliente, bool Mercancia, decimal Cantidad, decimal Vendida, decimal? PrecioUnitario, decimal PorcentajeDescuento,
    string CodigoIva, string? Lote, decimal ImporteReclamado, decimal BaseVendida, Guid? MotivoId, string? MotivoNombre, CompensacionReclamacion? Compensacion, decimal CantidadReconocida,
    decimal ImporteReconocido, decimal CantidadPendiente, decimal ImportePendiente);

/// <summary>Un documento que compensa algo de una reclamación.</summary>
/// <param name="Importe">Lo que compensa, sin IVA y en la moneda de la reclamación.</param>
public sealed record CompensacionDto(DocumentoCompensacion Documento, Guid Id, string Numero, DateOnly Fecha, decimal Importe);

public sealed record ApunteReclamacionDto(Guid Id, DateTimeOffset En, string Usuario, string Texto, bool Automatico);

/// <summary>Una foto o un documento, sin su contenido.</summary>
/// <param name="Tamano">En bytes.</param>
public sealed record AdjuntoReclamacionDto(Guid Id, string Nombre, string Tipo, int Tamano, string Usuario, DateTimeOffset CreadoEn);

/// <summary>Una reclamación. Sus importes, sin IVA y en su moneda.</summary>
/// <param name="PorCompensar">Lo que falta por abonarle, reponerle o descontarle.</param>
public sealed record ReclamacionVentaDto(Guid Id, string NumeroCompleto, DateOnly Fecha, DateOnly? ContestarAntesDe, EstadoReclamacionVenta Estado, Guid? ClienteId, string ClienteNombre, Guid? FacturarAId,
    string? FacturarANombre, Guid MotivoId, string MotivoNombre, string Descripcion, CanalReclamacion Canal, string? Contacto, string? Referencia, Guid? ResponsableId, string? ResponsableNombre,
    string? NotasInternas, ResolucionReclamacion? Resolucion, string? Respuesta, DateOnly? FechaResolucion, string? ResueltaPor, string? MotivoCierre, DateTimeOffset? CerradaEn, DateTimeOffset CreadaEn,
    string Divisa, decimal Cambio, decimal Reclamado, decimal Reconocido, decimal PorCompensar, IReadOnlyList<LineaReclamacionVentaDto> Lineas, IReadOnlyList<CompensacionDto> Compensaciones,
    IReadOnlyList<ApunteReclamacionDto> Apuntes)
{
    /// <summary>Se ha pasado el plazo y no se le ha contestado.</summary>
    public bool Vencida { get; init; }

    /// <summary>El motivo es que no le llegó.</summary>
    public bool EsFalta { get; init; }

    public IReadOnlyList<DocumentoVinculado> Albaranes { get; init; } = [];

    public IReadOnlyList<DocumentoVinculado> Facturas { get; init; } = [];

    public IReadOnlyList<AdjuntoReclamacionDto> Adjuntos { get; init; } = [];

    /// <summary>El idioma en el que recibe el cliente sus documentos. Null = en español. Solo al consultar una.</summary>
    public string? Idioma { get; init; }

    public static ReclamacionVentaDto Desde(ReclamacionVenta r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return new(r.Id, r.NumeroCompleto, r.Fecha, r.ContestarAntesDe, r.Estado, r.ClienteId, r.ClienteNombre, r.FacturarAId, r.FacturarANombre, r.MotivoId, r.MotivoNombre, r.Descripcion, r.Canal,
            r.Contacto, r.Referencia, r.ResponsableId, r.ResponsableNombre, r.NotasInternas, r.Resolucion, r.Respuesta, r.FechaResolucion, r.ResueltaPor, r.MotivoCierre, r.CerradaEn, r.CreadoEn,
            r.Divisa, r.Moneda.PorEuro, r.Reclamado, r.Reconocido, r.PorCompensar,
            r.Lineas.Select(l => new LineaReclamacionVentaDto(l.Id, l.AlbaranId, l.LineaAlbaranId, l.AlbaranNumero, l.AlbaranFecha, l.FacturaId, l.LineaFacturaId, l.FacturaNumero, l.FacturaFecha, l.ProductoId,
                l.Descripcion, l.ReferenciaCliente, l.Mercancia, l.Cantidad, l.Vendida, l.PrecioUnitario, l.PorcentajeDescuento, l.CodigoIva, l.Lote, l.ImporteReclamado, l.BaseVendida, l.MotivoId,
                l.MotivoNombre, l.Compensacion, l.CantidadReconocida, l.ImporteReconocido, l.CantidadPendiente, l.ImportePendiente)).ToList(),
            r.Compensaciones.GroupBy(c => c.DocumentoId).Select(g => new CompensacionDto(g.First().Documento, g.Key, g.First().Numero, g.First().Fecha, g.Sum(c => c.Importe))).ToList(),
            r.Apuntes.Select(a => new ApunteReclamacionDto(a.Id, a.En, a.Usuario, a.Texto, a.Automatico)).ToList());
    }
}

/// <summary>Una reclamación en la lista. Sus importes, sin IVA y en euros.</summary>
/// <param name="Dias">Los que se tardó en contestarle o, si aún no se le ha contestado, los que lleva esperando. Null si se anuló antes de contestarle.</param>
public sealed record ReclamacionVentaResumen(Guid Id, string NumeroCompleto, DateOnly Fecha, DateOnly? ContestarAntesDe, bool Vencida, Guid? ClienteId, string ClienteNombre, string? FacturarANombre,
    EstadoReclamacionVenta Estado, ResolucionReclamacion? Resolucion, string MotivoNombre, CanalReclamacion Canal, string? ResponsableNombre, string? Referencia, string Descripcion, string Articulos,
    decimal Reclamado, decimal Reconocido, decimal PorCompensar, DateOnly? FechaResolucion, int? Dias, IReadOnlyList<DocumentoVinculado> Albaranes, IReadOnlyList<DocumentoVinculado> Facturas,
    IReadOnlyList<CompensacionDto> Compensaciones, string Divisa);

/// <param name="HayMas">Hay más de las que se enseñan: conviene acotar la búsqueda.</param>
public sealed record ListaReclamacionesVenta(IReadOnlyList<ReclamacionVentaResumen> Reclamaciones, bool HayMas);

/// <summary>Qué reclamaciones se buscan.</summary>
/// <param name="ClienteId">Las que hace ese cliente y las de lo que se le factura.</param>
/// <param name="ResponsableId">Las que lleva. Un identificador vacío = las que no lleva nadie.</param>
/// <param name="FacturaId">Las de esa factura, las de sus albaranes y las que compensa.</param>
/// <param name="Pendientes">Solo las que tienen algo por hacer: contestar o compensar.</param>
/// <param name="Vencidas">Solo aquellas en las que se ha pasado el plazo sin contestar.</param>
/// <param name="Texto">En el número, la referencia, el cliente, lo que cuenta, los artículos y los documentos.</param>
public sealed record FiltroReclamacionesVenta(DateOnly? Desde = null, DateOnly? Hasta = null, Guid? ClienteId = null, EstadoReclamacionVenta? Estado = null, Guid? MotivoId = null, Guid? ResponsableId = null,
    Guid? AlbaranId = null, Guid? FacturaId = null, bool Pendientes = false, bool Vencidas = false, string? Texto = null)
{
    public const int Maximo = 1000;
}

/// <summary>Por qué se juntan las reclamaciones en el resumen.</summary>
public enum AgrupacionReclamaciones
{
    Motivo = 1,
    Cliente = 2,
    Articulo = 3,
    Responsable = 4,
    Mes = 5,
}

/// <summary>Lo que suman las reclamaciones de un motivo, un cliente, un artículo, una persona o un mes. En euros y sin IVA.</summary>
/// <param name="Id">El del cliente o el artículo, para ir a su ficha.</param>
/// <param name="SinContestar">Las que esperan respuesta.</param>
/// <param name="DiasMedios">Los que se tarda en contestar. Null si aún no se ha contestado ninguna.</param>
public sealed record GrupoReclamaciones(Guid? Id, string Nombre, int Total, int SinContestar, int Aceptadas, int Rechazadas, decimal Reclamado, decimal Reconocido, decimal? DiasMedios);

/// <param name="Total">Todas juntas. Por motivos y por artículos no es la suma de las filas: una reclamación puede llevar varios.</param>
public sealed record ResumenReclamaciones(IReadOnlyList<GrupoReclamaciones> Grupos, GrupoReclamaciones Total);

/// <summary>Algo que un cliente puede reclamar: una línea de un albarán, de una factura o de un ticket. También servicios y cargos.</summary>
/// <param name="FacturaId">La factura. Con albarán, null.</param>
/// <param name="PrecioUnitario">Al que se vendió, sin IVA y en su moneda. Null = se entregó sin precio.</param>
public sealed record LineaReclamable(Guid? AlbaranId, Guid? LineaAlbaranId, Guid? FacturaId, Guid? LineaFacturaId, string Numero, bool EsTicket, DateOnly Fecha, Guid? ProductoId, string Descripcion,
    string? ReferenciaCliente, bool Mercancia, decimal Cantidad, decimal? PrecioUnitario, decimal PorcentajeDescuento, decimal Base, string Divisa)
{
    /// <summary>Las facturas en las que va.</summary>
    public IReadOnlyList<string> Facturas { get; init; } = [];

    /// <summary>El cliente al que se factura, si no es el que lo recibió.</summary>
    public string? FacturarANombre { get; init; }

    /// <summary>Las reclamaciones que ya hay de esa línea.</summary>
    public IReadOnlyList<DocumentoVinculado> Reclamaciones { get; init; } = [];
}

/// <summary>Lo que se puede reclamar de un cliente o de un documento.</summary>
/// <param name="ClienteId">Null si es de un ticket sin cliente.</param>
/// <param name="HayMas">Hay más de lo que se enseña: conviene acotar la búsqueda.</param>
public sealed record LoReclamable(Guid? ClienteId, string ClienteNombre, IReadOnlyList<LineaReclamable> Lineas, bool HayMas);

/// <summary>Lo que se le abonaría por una reclamación.</summary>
/// <param name="Rectificativas">Una por cada grupo de facturas que se pueden corregir juntas.</param>
/// <param name="EnAlbaranes">Lo que aún no se le ha facturado: se le descuenta en el albarán.</param>
public sealed record AbonoReclamacionPrevisto(IReadOnlyList<RectificativaDeDevolucion> Rectificativas, IReadOnlyList<AbonoEnAlbaranPrevisto> EnAlbaranes);

/// <param name="Importe">Sin IVA y en la moneda del albarán.</param>
public sealed record AbonoEnAlbaranPrevisto(Guid AlbaranId, string Numero, decimal Importe);

/// <summary>Lo que se ha compensado.</summary>
/// <param name="Error">Por qué no se ha podido compensar lo demás. Null si se ha hecho todo lo que se pidió.</param>
public sealed record ReclamacionCompensada(ReclamacionVentaDto Reclamacion, IReadOnlyList<CompensacionDto> Hechas, string? Error);

/// <summary>Lo que se propone al apuntar una reclamación.</summary>
/// <param name="DiasParaContestar">Los que se da la empresa. 0 = ninguno.</param>
/// <param name="Responsables">Quién la puede llevar.</param>
public sealed record OpcionesReclamacion(int DiasParaContestar, IReadOnlyList<Autor> Responsables);

// ----------------------------------------------------------------------------- Lo que se pide

/// <summary>Cuánto se reclama de una línea de un albarán, de una factura o de un ticket.</summary>
/// <param name="Importe">Lo que reclama, sin IVA. Null = lo que valen esas unidades.</param>
/// <param name="MotivoId">Si no es el de toda la reclamación.</param>
public sealed record LineaReclamarComando(decimal Cantidad, Guid? AlbaranId = null, Guid? LineaAlbaranId = null, Guid? FacturaId = null, Guid? LineaFacturaId = null, decimal? Importe = null,
    string? Lote = null, Guid? MotivoId = null);

/// <summary>Los datos de una reclamación.</summary>
/// <param name="ClienteId">Quién reclama. No hace falta si se dicen las líneas.</param>
/// <param name="Lineas">Todas del mismo cliente, facturadas al mismo y en la misma moneda. Vacío = reclama en general. Null al cambiarla = las que tiene.</param>
/// <param name="Fecha">Null = hoy.</param>
/// <param name="ContestarAntesDe">Null = según el plazo de la empresa, o el que tenía.</param>
/// <param name="SinPlazo">No hay un día para contestar.</param>
/// <param name="ResponsableId">Quién la lleva. Null = quien la llevaba; vacío, nadie.</param>
public sealed record ReclamacionVentaComando(Guid? ClienteId = null, IReadOnlyList<LineaReclamarComando>? Lineas = null, Guid? MotivoId = null, string? Descripcion = null, DateOnly? Fecha = null,
    DateOnly? ContestarAntesDe = null, bool SinPlazo = false, CanalReclamacion? Canal = null, string? Contacto = null, string? Referencia = null, Guid? ResponsableId = null, string? NotasInternas = null,
    string? Serie = null);

/// <summary>Lo que se le contesta al cliente.</summary>
/// <param name="Lineas">Qué se le reconoce de cada línea. Las que no se nombran no se compensan.</param>
public sealed record ResolverReclamacionComando(bool Acepta, string? Respuesta, IReadOnlyList<DecisionDeLinea>? Lineas = null);

/// <summary>Cuánto se le abona de una línea, sin IVA.</summary>
/// <param name="FacturaId">En qué factura, si va en varias. Null = en la última.</param>
public sealed record LineaAbonoReclamacion(Guid LineaId, decimal Importe, Guid? FacturaId = null);

/// <summary>Cómo se le abona al cliente lo que se le reconoció.</summary>
/// <param name="Lineas">Null = todo lo que falta.</param>
/// <param name="Causa">Null = cambio de precio.</param>
/// <param name="Motivo">El que lleva la rectificativa. Null = el de la reclamación.</param>
public sealed record AbonarReclamacionComando(IReadOnlyList<LineaAbonoReclamacion>? Lineas = null, DateOnly? FechaEmision = null, string? Serie = null, CausaRectificacion? Causa = null, string? Motivo = null);

public sealed record LineaReponer(Guid LineaId, decimal Cantidad, string? Lote = null);

/// <summary>Cómo se le repone al cliente lo que se le reconoció: con un albarán que no se factura.</summary>
/// <param name="Lineas">Null = todo lo que falta.</param>
/// <param name="AlmacenId">De dónde sale. Null = de donde lo haya.</param>
/// <param name="SoloSiHay">No se hace si ahora no hay bastante.</param>
public sealed record ReponerReclamacionComando(IReadOnlyList<LineaReponer>? Lineas = null, DateOnly? Fecha = null, Guid? AlmacenId = null, Guid? TransportistaId = null, string? Observaciones = null,
    bool SoloSiHay = false);

/// <summary>El contenido de una foto o un documento.</summary>
public sealed record FicheroAdjunto(string Nombre, string Tipo, byte[] Contenido);

// ----------------------------------------------------------------------------- Puertos

/// <summary>Quién está haciendo algo, y quiénes lo pueden hacer.</summary>
public interface IUsuariosDeEmpresa
{
    /// <summary>Quien hace la petición. Si la hace el programa solo, sin identificador.</summary>
    Task<Autor> ActualAsync(CancellationToken ct = default);

    /// <summary>Los usuarios que pueden entrar en la empresa, por su nombre.</summary>
    Task<IReadOnlyList<Autor>> ActivosAsync(Guid empresaId, CancellationToken ct = default);
}

public interface IRepositorioReclamacionesVenta
{
    void Agregar(ReclamacionVenta reclamacion);

    /// <summary>El número que le toca a la siguiente de la serie. Queda reservado hasta que se guarda, y si no se guarda lo lleva otra.</summary>
    Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default);

    Task<ReclamacionVenta?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>De dónde sale lo que reclama, sin leerla para cambiarla. Null si no existe.</summary>
    Task<OrigenesPedidos?> OrigenesAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>Las que compensa un documento, para cambiarlas. No espera a nadie: hay que reservarlas antes.</summary>
    Task<IReadOnlyList<Guid>> CompensadasConAsync(Guid empresaId, Guid documentoId, CancellationToken ct = default);

    /// <summary>Espera a que termine quien la esté cambiando y no deja empezar a otro hasta que se guarde. Va antes de leerla, y después de reservar facturas y albaranes.</summary>
    Task BloquearAsync(Guid id, CancellationToken ct = default);

    void AgregarAdjunto(AdjuntoReclamacion adjunto);

    void QuitarAdjunto(AdjuntoReclamacion adjunto);

    Task<AdjuntoReclamacion?> ObtenerAdjuntoAsync(Guid empresaId, Guid reclamacionId, Guid adjuntoId, CancellationToken ct = default);
}

public interface IConsultaReclamacionesVenta
{
    Task<ReclamacionVentaDto?> ObtenerAsync(Guid empresaId, Guid id, DateOnly hoy, CancellationToken ct = default);

    Task<ListaReclamacionesVenta> ListarAsync(Guid empresaId, FiltroReclamacionesVenta filtro, DateOnly hoy, CancellationToken ct = default);

    /// <summary>Lo que suman las de unos días, sin las anuladas.</summary>
    Task<ResumenReclamaciones> ResumirAsync(Guid empresaId, AgrupacionReclamaciones por, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default);

    /// <summary>Las que ya hay, sin las anuladas, de unas líneas de albaranes o de facturas. Con el identificador de cada línea.</summary>
    Task<IReadOnlyList<(Guid LineaId, DocumentoVinculado Reclamacion)>> DeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, CancellationToken ct = default);

    Task<FicheroAdjunto?> AdjuntoAsync(Guid empresaId, Guid reclamacionId, Guid adjuntoId, CancellationToken ct = default);

    /// <summary>El contenido de sus fotos, para el impreso.</summary>
    Task<IReadOnlyList<FicheroAdjunto>> FotosAsync(Guid empresaId, Guid reclamacionId, CancellationToken ct = default);
}
