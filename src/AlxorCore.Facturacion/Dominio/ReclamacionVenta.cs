using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Por dónde va una reclamación.</summary>
public enum EstadoReclamacionVenta
{
    /// <summary>Ha llegado y nadie la está mirando todavía.</summary>
    Abierta = 1,

    /// <summary>Se está comprobando.</summary>
    EnEstudio = 2,

    /// <summary>Se le ha dado la razón, y falta abonarle, reponerle o descontarle algo.</summary>
    PorCompensar = 3,

    /// <summary>Se le ha contestado y no queda nada por hacer.</summary>
    Cerrada = 4,

    /// <summary>No se le ha dado la razón.</summary>
    Rechazada = 5,

    /// <summary>Se apuntó por error o la retira. Conserva su número.</summary>
    Anulada = 6,
}

/// <summary>Cómo ha llegado una reclamación.</summary>
public enum CanalReclamacion
{
    Telefono = 1,
    Correo = 2,
    EnPersona = 3,
    Comercial = 4,
    Transportista = 5,
    Otro = 6,
}

/// <summary>Lo que se le contesta al cliente.</summary>
public enum ResolucionReclamacion
{
    Aceptada = 1,
    EnParte = 2,
    Rechazada = 3,
}

/// <summary>Cómo se le compensa al cliente una línea que reclama con razón.</summary>
public enum CompensacionReclamacion
{
    /// <summary>De ninguna manera.</summary>
    Nada = 1,

    /// <summary>Se le abona un importe: se queda la mercancía y paga menos.</summary>
    Abono = 2,

    /// <summary>Se le manda otra vez, sin cobrarlo.</summary>
    Reposicion = 3,

    /// <summary>Se le quitan unidades: las devuelve o no le llegaron.</summary>
    Devolucion = 4,
}

/// <summary>Con qué documento se ha compensado algo de una reclamación.</summary>
public enum DocumentoCompensacion
{
    /// <summary>Una factura rectificativa.</summary>
    Rectificativa = 1,

    /// <summary>Un abono en un albarán que aún no se había facturado.</summary>
    AbonoEnAlbaran = 2,

    /// <summary>El albarán con el que se le repone.</summary>
    Reposicion = 3,

    /// <summary>Una devolución.</summary>
    Devolucion = 4,
}

/// <summary>Quién hace algo. El nombre se guarda como era entonces.</summary>
public sealed record Autor(Guid? Id, string Nombre)
{
    public const int LongitudMaximaNombre = 160;
}

/// <summary>Los datos de una línea nueva: qué se reclama, de dónde salió y a qué precio se vendió.</summary>
/// <param name="AlbaranId">El albarán con el que se entregó. Null si va directamente en una factura o un ticket.</param>
/// <param name="Mercancia">Es mercancía: se puede reponer o devolver. Un servicio o unos portes, no.</param>
/// <param name="Vendida">Lo que llevaba esa línea.</param>
/// <param name="PrecioUnitario">Al que se vendió, en la moneda de la reclamación y sin IVA. Null = se entregó sin precio.</param>
/// <param name="Importe">Lo que reclama, sin IVA. Null = lo que valen las unidades que reclama.</param>
/// <param name="MotivoId">Si no es el de la reclamación entera.</param>
public sealed record NuevaLineaReclamacion(Guid? AlbaranId, Guid? LineaAlbaranId, string? AlbaranNumero, DateOnly? AlbaranFecha, Guid? FacturaId, Guid? LineaFacturaId, string? FacturaNumero, DateOnly? FacturaFecha,
    Guid? ProductoId, string Descripcion, string? ReferenciaCliente, bool Mercancia, decimal Cantidad, decimal Vendida, decimal? PrecioUnitario, decimal PorcentajeDescuento, string CodigoIva,
    string? Lote = null, decimal? Importe = null, Guid? MotivoId = null, string? MotivoNombre = null);

/// <summary>Lo que se decide de una línea.</summary>
/// <param name="Cantidad">Las unidades que se le reponen o se le quitan.</param>
/// <param name="Importe">Lo que se le abona, sin IVA.</param>
public sealed record DecisionDeLinea(Guid LineaId, CompensacionReclamacion Compensacion, decimal Cantidad = 0m, decimal Importe = 0m);

/// <summary>Lo que se compensa de una línea con un documento.</summary>
public sealed record ParteCompensada(Guid LineaId, decimal Cantidad, decimal Importe);

/// <summary>Una línea de una reclamación: qué reclama el cliente de una línea de un albarán, de una factura o de un ticket, y qué se le reconoce.</summary>
public sealed class LineaReclamacionVenta
{
    private LineaReclamacionVenta()
    {
        Descripcion = null!;
        CodigoIva = null!;
    }

    internal LineaReclamacionVenta(Guid id, int orden, NuevaLineaReclamacion d)
    {
        Id = id;
        Orden = orden;
        (AlbaranId, LineaAlbaranId, AlbaranNumero, AlbaranFecha) = (d.AlbaranId, d.LineaAlbaranId, d.AlbaranNumero, d.AlbaranFecha);
        (FacturaId, LineaFacturaId, FacturaNumero, FacturaFecha) = (d.FacturaId, d.LineaFacturaId, d.FacturaNumero, d.FacturaFecha);
        (ProductoId, Descripcion, ReferenciaCliente, Mercancia) = (d.ProductoId, d.Descripcion.Trim(), d.ReferenciaCliente, d.Mercancia);
        (Cantidad, Vendida, PrecioUnitario, PorcentajeDescuento, CodigoIva) = (d.Cantidad, d.Vendida, d.PrecioUnitario, d.PorcentajeDescuento, d.CodigoIva);
        Lote = string.IsNullOrWhiteSpace(d.Lote) ? null : d.Lote.Trim();
        ImporteReclamado = d.Importe is { } importe ? Redondeo.Dos(importe) : BaseDe(Cantidad);
        (MotivoId, MotivoNombre) = (d.MotivoId, d.MotivoNombre);
    }

    public Guid Id { get; private set; }

    public int Orden { get; private set; }

    public Guid? AlbaranId { get; private set; }

    public Guid? LineaAlbaranId { get; private set; }

    public string? AlbaranNumero { get; private set; }

    public DateOnly? AlbaranFecha { get; private set; }

    /// <summary>La factura o el ticket. Con albarán, null: se busca en qué facturas va cuando hay que abonarla.</summary>
    public Guid? FacturaId { get; private set; }

    public Guid? LineaFacturaId { get; private set; }

    public string? FacturaNumero { get; private set; }

    public DateOnly? FacturaFecha { get; private set; }

    public Guid? ProductoId { get; private set; }

    public string Descripcion { get; private set; }

    /// <summary>El código que le da el cliente al artículo.</summary>
    public string? ReferenciaCliente { get; private set; }

    /// <summary>Se puede reponer o devolver. Un servicio o unos portes, no.</summary>
    public bool Mercancia { get; private set; }

    /// <summary>Las unidades que reclama.</summary>
    public decimal Cantidad { get; private set; }

    /// <summary>Las que llevaba la línea del documento.</summary>
    public decimal Vendida { get; private set; }

    /// <summary>Al que se vendió, sin IVA. Null = se entregó sin precio.</summary>
    public decimal? PrecioUnitario { get; private set; }

    public decimal PorcentajeDescuento { get; private set; }

    public string CodigoIva { get; private set; }

    public string? Lote { get; private set; }

    /// <summary>Lo que reclama, sin IVA.</summary>
    public decimal ImporteReclamado { get; private set; }

    /// <summary>Por qué reclama esto, si no es por lo mismo que lo demás.</summary>
    public Guid? MotivoId { get; private set; }

    public string? MotivoNombre { get; private set; }

    /// <summary>Cómo se le compensa. Null = aún no se ha decidido.</summary>
    public CompensacionReclamacion? Compensacion { get; private set; }

    /// <summary>Las unidades que se le reponen o se le quitan.</summary>
    public decimal CantidadReconocida { get; private set; }

    /// <summary>Lo que se le reconoce, sin IVA: lo que se le abona o lo que valen las unidades que se le reponen o se le quitan.</summary>
    public decimal ImporteReconocido { get; private set; }

    public decimal CantidadCompensada { get; private set; }

    public decimal ImporteCompensado { get; private set; }

    /// <summary>Lo más que se le puede abonar: lo que costó la línea entera.</summary>
    public decimal BaseVendida => BaseDe(Vendida);

    public decimal BaseDe(decimal unidades) => Redondeo.Dos(unidades * (PrecioUnitario ?? 0m) * (1m - (PorcentajeDescuento / 100m)));

    /// <summary>Las unidades que falta reponerle o quitarle.</summary>
    public decimal CantidadPendiente => Compensacion is CompensacionReclamacion.Reposicion or CompensacionReclamacion.Devolucion ? Math.Max(0m, CantidadReconocida - CantidadCompensada) : 0m;

    /// <summary>Lo que falta por abonarle.</summary>
    public decimal ImportePendiente => Compensacion is CompensacionReclamacion.Abono ? Math.Max(0m, ImporteReconocido - ImporteCompensado) : 0m;

    public bool FaltaCompensar => CantidadPendiente > 0m || ImportePendiente > 0m;

    /// <summary>Se le reconoce todo lo que reclama.</summary>
    internal bool Entera => Compensacion is CompensacionReclamacion.Abono ? ImporteReconocido >= ImporteReclamado
        : Compensacion is CompensacionReclamacion.Reposicion or CompensacionReclamacion.Devolucion && CantidadReconocida >= Cantidad;

    internal void Decidir(CompensacionReclamacion? compensacion, decimal cantidad, decimal importe) =>
        (Compensacion, CantidadReconocida, ImporteReconocido, CantidadCompensada, ImporteCompensado) = (compensacion, cantidad, importe, 0m, 0m);

    internal void AnotarCompensado(decimal cantidad, decimal importe) => (CantidadCompensada, ImporteCompensado) = (cantidad, importe);
}

/// <summary>Lo que un documento ha compensado de una línea.</summary>
public sealed class CompensacionDeReclamacion
{
    private CompensacionDeReclamacion() => Numero = null!;

    internal CompensacionDeReclamacion(DocumentoCompensacion documento, Guid documentoId, string numero, DateOnly fecha, ParteCompensada parte) =>
        (Id, Documento, DocumentoId, Numero, Fecha, LineaReclamacionId, Cantidad, Importe) = (Guid.NewGuid(), documento, documentoId, numero, fecha, parte.LineaId, parte.Cantidad, parte.Importe);

    public Guid Id { get; private set; }

    public DocumentoCompensacion Documento { get; private set; }

    public Guid DocumentoId { get; private set; }

    public string Numero { get; private set; }

    public DateOnly Fecha { get; private set; }

    public Guid LineaReclamacionId { get; private set; }

    public decimal Cantidad { get; private set; }

    public decimal Importe { get; private set; }
}

/// <summary>Algo que se ha hecho o se ha hablado para resolver una reclamación.</summary>
public sealed class ApunteReclamacion
{
    public const int LongitudMaxima = 1000;

    private ApunteReclamacion()
    {
        Texto = null!;
        Usuario = null!;
    }

    internal ApunteReclamacion(int orden, string texto, Autor quien, DateTimeOffset ahora, bool automatico) =>
        (Id, Orden, Texto, UsuarioId, Usuario, En, Automatico) = (Guid.NewGuid(), orden, texto.Length > LongitudMaxima ? texto[..LongitudMaxima] : texto, quien.Id,
            quien.Nombre.Length > Autor.LongitudMaximaNombre ? quien.Nombre[..Autor.LongitudMaximaNombre] : quien.Nombre, ahora, automatico);

    public Guid Id { get; private set; }

    /// <summary>El primero es el 1. Varios pueden ser del mismo momento.</summary>
    public int Orden { get; private set; }

    public DateTimeOffset En { get; private set; }

    public Guid? UsuarioId { get; private set; }

    public string Usuario { get; private set; }

    public string Texto { get; private set; }

    /// <summary>Lo ha escrito el programa al cambiar algo.</summary>
    public bool Automatico { get; private set; }
}

/// <summary>Una foto o un documento que acompaña a una reclamación. Se guarda aparte para no leer su contenido cada vez que se mira la reclamación.</summary>
public sealed class AdjuntoReclamacion : RaizAgregadoEmpresa<Guid>
{
    /// <summary>5 MB.</summary>
    public const int TamanoMaximo = 5 * 1024 * 1024;
    public const int Maximo = 10;
    public const int LongitudMaximaNombre = 150;

    private AdjuntoReclamacion(Guid id, Guid empresaId)
        : base(id, empresaId)
    {
        Nombre = null!;
        Tipo = null!;
        Contenido = null!;
        Usuario = null!;
    }

    public AdjuntoReclamacion(Guid empresaId, Guid reclamacionId, string nombre, string tipo, byte[] contenido, Autor quien, DateTimeOffset ahora)
        : this(Guid.NewGuid(), empresaId)
    {
        ArgumentNullException.ThrowIfNull(nombre);
        ArgumentNullException.ThrowIfNull(contenido);
        ArgumentNullException.ThrowIfNull(quien);
        (ReclamacionId, Tipo, Contenido, Tamano, Usuario, CreadoEn) = (reclamacionId, tipo, contenido, contenido.Length, quien.Nombre, ahora);
        Nombre = nombre.Length > LongitudMaximaNombre ? nombre[^LongitudMaximaNombre..] : nombre;
    }

    public Guid ReclamacionId { get; private set; }

    public string Nombre { get; private set; }

    /// <summary><c>image/jpeg</c>, <c>image/png</c>, <c>image/webp</c> o <c>application/pdf</c>.</summary>
    public string Tipo { get; private set; }

    public byte[] Contenido { get; private set; }

    public int Tamano { get; private set; }

    public string Usuario { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    /// <summary>De qué tipo es un fichero, por lo que lleva y no por su nombre. Null si no es de los que valen.</summary>
    public static string? TipoDe(ReadOnlySpan<byte> contenido) =>
        contenido.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "image/jpeg"
        : contenido.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]) ? "image/png"
        : contenido.StartsWith("RIFF"u8) && contenido.Length > 12 && contenido[8..].StartsWith("WEBP"u8) ? "image/webp"
        : contenido.StartsWith("%PDF-"u8) ? "application/pdf"
        : null;
}

/// <summary>
/// Lo que reclama un cliente: de qué líneas de sus albaranes, facturas o tickets o en general, por qué, quién lo lleva y para cuándo hay que contestarle, lo que
/// se va hablando y lo que se decide. Lo que se le reconoce queda por compensar hasta que lo cubren sus documentos.
/// </summary>
public sealed class ReclamacionVenta : RaizAgregadoEmpresa<Guid>
{
    public const string SeriePorDefecto = "RC";
    public const int LongitudMaximaDescripcion = 2000;
    public const int LongitudMaximaRespuesta = 2000;
    public const int LongitudMaximaReferencia = 60;
    public const int LongitudMaximaContacto = 160;
    public const int LongitudMaximaNotas = 1000;
    public const int LongitudMaximaMotivoCierre = 500;

    private readonly List<LineaReclamacionVenta> _lineas = [];
    private readonly List<CompensacionDeReclamacion> _compensaciones = [];
    private readonly List<ApunteReclamacion> _apuntes = [];

    private ReclamacionVenta(Guid id, Guid empresaId)
        : base(id, empresaId)
    {
        ClienteNombre = null!;
        Serie = null!;
        Divisa = null!;
        Descripcion = null!;
        MotivoNombre = null!;
    }

    public string Serie { get; private set; }

    public int Ejercicio { get; private set; }

    public int Numero { get; private set; }

    /// <summary><c>RC2026/00001</c>.</summary>
    public string NumeroCompleto => NumeroDe(Serie, Ejercicio, Numero);

    public static string NumeroDe(string serie, int ejercicio, int numero) => $"{serie}{ejercicio}/{numero:D5}";

    /// <summary>El día en que reclama.</summary>
    public DateOnly Fecha { get; private set; }

    /// <summary>El último día para contestarle. Null = sin plazo.</summary>
    public DateOnly? ContestarAntesDe { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public EstadoReclamacionVenta Estado { get; private set; }

    /// <summary>Null si es de un ticket sin cliente.</summary>
    public Guid? ClienteId { get; private set; }

    public string ClienteNombre { get; private set; }

    /// <summary>A quién se le factura lo que reclama, si no es al mismo. Null también si no reclama nada en concreto.</summary>
    public Guid? FacturarAId { get; private set; }

    public string? FacturarANombre { get; private set; }

    public string Divisa { get; private set; }

    /// <summary>Lo que vale una unidad de su moneda, en euros.</summary>
    public decimal Cambio { get; private set; }

    public MonedaDocumento Moneda => new(Divisa, Cambio);

    public Guid MotivoId { get; private set; }

    public string MotivoNombre { get; private set; }

    /// <summary>Lo que cuenta el cliente.</summary>
    public string Descripcion { get; private set; }

    public CanalReclamacion Canal { get; private set; }

    /// <summary>Quién ha reclamado, y cómo se le localiza.</summary>
    public string? Contacto { get; private set; }

    /// <summary>El número con el que la identifica el cliente.</summary>
    public string? Referencia { get; private set; }

    /// <summary>Quién la lleva.</summary>
    public Guid? ResponsableId { get; private set; }

    public string? ResponsableNombre { get; private set; }

    public string? NotasInternas { get; private set; }

    public ResolucionReclamacion? Resolucion { get; private set; }

    /// <summary>Lo que se le contesta.</summary>
    public string? Respuesta { get; private set; }

    public DateOnly? FechaResolucion { get; private set; }

    public string? ResueltaPor { get; private set; }

    /// <summary>Por qué se cerró sin compensar todo o por qué se anuló.</summary>
    public string? MotivoCierre { get; private set; }

    public DateTimeOffset? CerradaEn { get; private set; }

    /// <summary>Cuántas fotos y documentos lleva.</summary>
    public int NumeroAdjuntos { get; private set; }

    public IReadOnlyList<LineaReclamacionVenta> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    public IReadOnlyList<CompensacionDeReclamacion> Compensaciones => _compensaciones.OrderBy(c => c.Fecha).ThenBy(c => c.Numero, StringComparer.Ordinal).ToList();

    /// <summary>El seguimiento, lo último primero.</summary>
    public IReadOnlyList<ApunteReclamacion> Apuntes => _apuntes.OrderByDescending(a => a.Orden).ToList();

    public decimal Reclamado => _lineas.Sum(l => l.ImporteReclamado);

    public decimal Reconocido => _lineas.Sum(l => l.ImporteReconocido);

    /// <summary>Lo que falta por compensarle, sin IVA.</summary>
    public decimal PorCompensar => Estado is EstadoReclamacionVenta.PorCompensar ? _lineas.Sum(l => l.ImportePendiente + l.BaseDe(l.CantidadPendiente)) : 0m;

    public bool SinResolver => Estado is EstadoReclamacionVenta.Abierta or EstadoReclamacionVenta.EnEstudio;

    public bool Vencida(DateOnly hoy) => SinResolver && ContestarAntesDe < hoy;

    // ------------------------------------------------------------------------- Alta y cambios

    public static Resultado<ReclamacionVenta> Crear(Guid empresaId, Guid? clienteId, string clienteNombre, DateOnly fecha, string serie, int numero, MotivoIncidencia motivo, string? descripcion,
        CanalReclamacion canal, Autor quien, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(clienteNombre);
        ArgumentNullException.ThrowIfNull(quien);
        var nueva = new ReclamacionVenta(Guid.NewGuid(), empresaId)
        {
            ClienteId = clienteId,
            ClienteNombre = clienteNombre,
            Serie = serie,
            Ejercicio = fecha.Year,
            Numero = numero,
            Fecha = fecha,
            CreadoEn = ahora,
            Estado = EstadoReclamacionVenta.Abierta,
            Divisa = MonedaDocumento.Euro.Divisa,
            Cambio = MonedaDocumento.Euro.Tasa,
        };
        if (nueva.Contar(motivo, descripcion, canal) is { EsFallo: true } no)
        {
            return Resultado.Fallo<ReclamacionVenta>(no.Error);
        }

        nueva.Apuntar("La da de alta.", quien, ahora);
        return Resultado.Ok(nueva);
    }

    /// <summary>Por qué reclama, lo que cuenta y cómo ha llegado. Con respuesta ya no se cambia.</summary>
    public Resultado Contar(MotivoIncidencia motivo, string? descripcion, CanalReclamacion canal)
    {
        ArgumentNullException.ThrowIfNull(motivo);
        var texto = Recortar(descripcion, LongitudMaximaDescripcion);
        if (texto is null)
        {
            return Resultado.Fallo(Error.Validacion("reclamacion.sin_descripcion", "Escribe lo que reclama el cliente."));
        }

        if (!Enum.IsDefined(canal))
        {
            return Resultado.Fallo(Error.Validacion("reclamacion.canal", "Di cómo ha llegado la reclamación."));
        }

        if ((motivo.Id, texto, canal) == (MotivoId, Descripcion, Canal))
        {
            return Resultado.Ok();
        }

        if (!SinResolver)
        {
            return Resultado.Fallo(YaResuelta());
        }

        (MotivoId, MotivoNombre, Descripcion, Canal) = (motivo.Id, motivo.Nombre, texto, canal);
        return Resultado.Ok();
    }

    /// <summary>Cambia lo que reclama. Sin líneas, es una reclamación en general: se le contesta, pero no hay qué compensarle.</summary>
    public Resultado CambiarLineas(IReadOnlyList<NuevaLineaReclamacion> lineas, MonedaDocumento moneda, Guid? facturarAId, string? facturarANombre)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(moneda);
        if (!SinResolver)
        {
            return Resultado.Fallo(YaResuelta());
        }

        foreach (var l in lineas)
        {
            if (l.Cantidad <= 0m || l.Cantidad > l.Vendida)
            {
                return Resultado.Fallo(Error.Validacion("reclamacion.cantidad", $"De «{l.Descripcion}» puede reclamar hasta {l.Vendida.EnEspanol()}, que es lo que llevaba."));
            }

            if (l.Lote is { } lote && lote.Trim().Length > LineaAlbaranVenta.LongitudMaximaLote)
            {
                return Resultado.Fallo(Error.Validacion("reclamacion.lote", $"El lote no puede pasar de {LineaAlbaranVenta.LongitudMaximaLote} caracteres."));
            }

            if (l.Importe is { } importe && (importe < 0m || importe > new LineaReclamacionVenta(Guid.Empty, 0, l).BaseVendida))
            {
                return Resultado.Fallo(Error.Validacion("reclamacion.importe", l.PrecioUnitario is null
                    ? $"«{l.Descripcion}» se entregó sin precio: ponlo antes en el albarán."
                    : $"Por «{l.Descripcion}» no puede reclamar más de lo que costó, {moneda.Formatear(new LineaReclamacionVenta(Guid.Empty, 0, l).BaseVendida)} sin impuestos."));
            }
        }

        _lineas.Clear();
        _lineas.AddRange(lineas.Select((l, i) => new LineaReclamacionVenta(Guid.NewGuid(), i + 1, l)));
        (Divisa, Cambio, FacturarAId, FacturarANombre) = (moneda.Divisa, moneda.Tasa, facturarAId, facturarANombre);
        return Resultado.Ok();
    }

    public void EstablecerDatos(string? contacto, string? referencia, string? notasInternas) =>
        (Contacto, Referencia, NotasInternas) = (Recortar(contacto, LongitudMaximaContacto), Recortar(referencia, LongitudMaximaReferencia), Recortar(notasInternas, LongitudMaximaNotas));

    public Resultado EstablecerPlazo(DateOnly? contestarAntesDe)
    {
        if (contestarAntesDe is { } dia && dia < Fecha)
        {
            return Resultado.Fallo(Error.Validacion("reclamacion.plazo", "El plazo para contestar no puede acabar antes de que reclamara."));
        }

        ContestarAntesDe = contestarAntesDe;
        return Resultado.Ok();
    }

    /// <returns>Si ha pasado a llevarla alguien distinto.</returns>
    public bool Asignar(Autor? responsable, Autor quien, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(quien);
        if (responsable?.Id == ResponsableId)
        {
            return false;
        }

        (ResponsableId, ResponsableNombre) = (responsable?.Id, Recortar(responsable?.Nombre, Autor.LongitudMaximaNombre));
        Apuntar(responsable is null ? "La deja sin responsable." : $"Pasa a llevarla {responsable.Nombre}.", quien, ahora);
        return responsable is not null;
    }

    /// <summary>Apunta algo que se ha hecho o se ha hablado.</summary>
    public Resultado Anotar(string? texto, Autor quien, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(quien);
        if (string.IsNullOrWhiteSpace(texto))
        {
            return Resultado.Fallo(Error.Validacion("reclamacion.apunte_vacio", "Escribe qué se ha hecho o qué se ha hablado."));
        }

        if (texto.Trim().Length > ApunteReclamacion.LongitudMaxima)
        {
            return Resultado.Fallo(Error.Validacion("reclamacion.apunte_largo", $"El apunte no puede pasar de {ApunteReclamacion.LongitudMaxima} caracteres."));
        }

        _apuntes.Add(new ApunteReclamacion(_apuntes.Count + 1, texto.Trim(), quien, ahora, automatico: false));
        return Resultado.Ok();
    }

    /// <summary>Se empieza a mirar.</summary>
    public Resultado Estudiar(Autor quien, DateTimeOffset ahora)
    {
        if (Estado is not EstadoReclamacionVenta.Abierta)
        {
            return Resultado.Fallo(Error.Conflicto("reclamacion.no_abierta", $"La reclamación {NumeroCompleto} ya se está mirando o ya tiene respuesta."));
        }

        Estado = EstadoReclamacionVenta.EnEstudio;
        Apuntar("Empieza a mirarla.", quien, ahora);
        return Resultado.Ok();
    }

    /// <summary>Anota cuántas fotos y documentos lleva.</summary>
    public Resultado EstablecerAdjuntos(int cuantos)
    {
        if (cuantos > AdjuntoReclamacion.Maximo)
        {
            return Resultado.Fallo(Error.Validacion("reclamacion.adjuntos", $"Una reclamación lleva como mucho {AdjuntoReclamacion.Maximo} fotos y documentos."));
        }

        NumeroAdjuntos = cuantos;
        return Resultado.Ok();
    }

    // ------------------------------------------------------------------------- Lo que se decide

    /// <summary>Se le contesta: se le da la razón, diciendo qué se le reconoce de cada línea, o no.</summary>
    /// <param name="decisiones">Las líneas que no se nombran no se compensan. No se miran si se rechaza.</param>
    public Resultado Resolver(bool acepta, string? respuesta, IReadOnlyList<DecisionDeLinea> decisiones, DateOnly dia, Autor quien, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(decisiones);
        ArgumentNullException.ThrowIfNull(quien);
        if (!SinResolver)
        {
            return Resultado.Fallo(YaResuelta());
        }

        if (Recortar(respuesta, LongitudMaximaRespuesta) is not { } texto)
        {
            return Resultado.Fallo(Error.Validacion("reclamacion.sin_respuesta", "Escribe lo que se le contesta al cliente."));
        }

        var deCada = decisiones.GroupBy(d => d.LineaId).ToDictionary(g => g.Key, g => g.Last());
        if (acepta && deCada.Keys.Any(id => !_lineas.Exists(l => l.Id == id)))
        {
            return Resultado.Fallo(Error.Validacion("reclamacion.linea_desconocida", "Una de las líneas no es de esta reclamación."));
        }

        var decididas = _lineas.ConvertAll(l => (Linea: l, Decision: acepta ? deCada.GetValueOrDefault(l.Id) ?? new DecisionDeLinea(l.Id, CompensacionReclamacion.Nada) : new DecisionDeLinea(l.Id, CompensacionReclamacion.Nada)));
        if (decididas.Select(x => NoVale(x.Linea, x.Decision)).OfType<Error>().FirstOrDefault() is { } error)
        {
            return Resultado.Fallo(error);
        }

        foreach (var (linea, d) in decididas)
        {
            var unidades = d.Compensacion is CompensacionReclamacion.Reposicion or CompensacionReclamacion.Devolucion ? Math.Round(d.Cantidad, 3, MidpointRounding.AwayFromZero) : 0m;
            linea.Decidir(d.Compensacion, unidades, d.Compensacion is CompensacionReclamacion.Abono ? Redondeo.Dos(d.Importe) : linea.BaseDe(unidades));
        }

        var compensadas = _lineas.FindAll(l => l.Compensacion is not CompensacionReclamacion.Nada);
        Resolucion = !acepta ? ResolucionReclamacion.Rechazada
            : compensadas.Count == 0 || (compensadas.Count == _lineas.Count && compensadas.TrueForAll(l => l.Entera)) ? ResolucionReclamacion.Aceptada
            : ResolucionReclamacion.EnParte;
        (Respuesta, FechaResolucion, ResueltaPor) = (texto, dia, Recortar(quien.Nombre, Autor.LongitudMaximaNombre));
        Estado = !acepta ? EstadoReclamacionVenta.Rechazada : compensadas.Count > 0 ? EstadoReclamacionVenta.PorCompensar : EstadoReclamacionVenta.Cerrada;
        Apuntar(Resolucion switch
        {
            ResolucionReclamacion.Aceptada => "La acepta.",
            ResolucionReclamacion.EnParte => "La acepta en parte.",
            _ => "La rechaza.",
        }, quien, ahora);
        return Resultado.Ok();
    }

    private Error? NoVale(LineaReclamacionVenta linea, DecisionDeLinea d) => d.Compensacion switch
    {
        CompensacionReclamacion.Nada => null,
        CompensacionReclamacion.Abono when linea.PrecioUnitario is null =>
            Error.Validacion("reclamacion.sin_precio", $"«{linea.Descripcion}» se entregó sin precio: ponlo antes en el albarán para poder abonar algo."),
        CompensacionReclamacion.Abono => Redondeo.Dos(d.Importe) > 0m && Redondeo.Dos(d.Importe) <= linea.BaseVendida ? null
            : Error.Validacion("reclamacion.importe", $"De «{linea.Descripcion}» se le puede abonar hasta lo que costó, {Moneda.Formatear(linea.BaseVendida)} sin impuestos."),
        CompensacionReclamacion.Reposicion when ClienteId is null =>
            Error.Validacion("reclamacion.sin_cliente", "Es de un ticket sin cliente: no se le puede hacer un albarán para reponerle nada."),
        CompensacionReclamacion.Reposicion or CompensacionReclamacion.Devolucion when !linea.Mercancia =>
            Error.Validacion("reclamacion.no_es_mercancia", $"«{linea.Descripcion}» no es mercancía: solo se le puede abonar un importe."),
        CompensacionReclamacion.Reposicion or CompensacionReclamacion.Devolucion => d.Cantidad > 0m && d.Cantidad <= linea.Cantidad ? null
            : Error.Validacion("reclamacion.cantidad", $"De «{linea.Descripcion}» reclama {linea.Cantidad.EnEspanol()}: di cuánto se le {(d.Compensacion is CompensacionReclamacion.Reposicion ? "repone" : "quita")}, sin pasar de ahí."),
        _ => Error.Validacion("reclamacion.compensacion", $"Di qué se hace con «{linea.Descripcion}»."),
    };

    /// <summary>Anota lo que le compensa un documento.</summary>
    public Resultado Compensar(DocumentoCompensacion documento, Guid documentoId, string numero, DateOnly fecha, IReadOnlyList<ParteCompensada> partes, Autor quien, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(partes);
        if (PuedeCompensarse() is { EsFallo: true } no)
        {
            return no;
        }

        if (partes.Count == 0)
        {
            return Resultado.Fallo(Error.Validacion("reclamacion.nada_que_compensar", "Di qué se compensa."));
        }

        if (!Caben(documento, partes))
        {
            return Resultado.Fallo(Error.Validacion("reclamacion.compensa_de_mas", $"Se quiere compensar más de lo que falta de la reclamación {NumeroCompleto}."));
        }

        _compensaciones.AddRange(partes.Select(p => new CompensacionDeReclamacion(documento, documentoId, numero, fecha, p)));
        Recontar();
        Apuntar(documento switch
        {
            DocumentoCompensacion.Rectificativa => $"Le abona {Moneda.Formatear(partes.Sum(p => p.Importe))} con la {numero}.",
            DocumentoCompensacion.AbonoEnAlbaran => $"Le abona {Moneda.Formatear(partes.Sum(p => p.Importe))} en el albarán {numero}.",
            DocumentoCompensacion.Reposicion => $"Le repone mercancía con el albarán {numero}.",
            _ => $"Le descuenta mercancía con la devolución {numero}.",
        }, quien, ahora);
        return Resultado.Ok();
    }

    private bool Caben(DocumentoCompensacion documento, IReadOnlyList<ParteCompensada> partes)
    {
        var suya = documento switch
        {
            DocumentoCompensacion.Reposicion => CompensacionReclamacion.Reposicion,
            DocumentoCompensacion.Devolucion => CompensacionReclamacion.Devolucion,
            _ => CompensacionReclamacion.Abono,
        };
        return partes.GroupBy(p => p.LineaId).All(suma => _lineas.Find(l => l.Id == suma.Key) is { } linea && linea.Compensacion == suya && suma.All(p => p.Cantidad >= 0m && p.Importe >= 0m)
            && (suya is CompensacionReclamacion.Abono ? suma.Sum(p => p.Importe) > 0m && suma.Sum(p => p.Importe) <= linea.ImportePendiente
                : suma.Sum(p => p.Cantidad) > 0m && suma.Sum(p => p.Cantidad) <= linea.CantidadPendiente));
    }

    /// <summary>El documento con el que se compensó algo ya no vale: vuelve a faltar.</summary>
    public void QuitarCompensacion(Guid documentoId, Autor quien, DateTimeOffset ahora)
    {
        if (_compensaciones.Find(c => c.DocumentoId == documentoId) is not { Numero: var numero })
        {
            return;
        }

        _compensaciones.RemoveAll(c => c.DocumentoId == documentoId);
        Recontar();
        Apuntar($"Deja sin efecto la compensación con {numero}.", quien, ahora);
    }

    /// <summary>Un documento que ya compensaba algo compensa ahora otra cosa. Sin partes, deja de compensar.</summary>
    public Resultado CambiarCompensacion(DocumentoCompensacion documento, Guid documentoId, string numero, DateOnly fecha, IReadOnlyList<ParteCompensada> partes, Autor quien, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(partes);
        if (partes.Count == 0)
        {
            QuitarCompensacion(documentoId, quien, ahora);
            return Resultado.Ok();
        }

        var antes = _compensaciones.FindAll(c => c.DocumentoId == documentoId);
        if (antes.Select(c => new ParteCompensada(c.LineaReclamacionId, c.Cantidad, c.Importe)).OrderBy(p => p.LineaId).SequenceEqual(partes.OrderBy(p => p.LineaId)))
        {
            return Resultado.Ok();
        }

        _compensaciones.RemoveAll(c => c.DocumentoId == documentoId);
        Recontar();
        if (!Caben(documento, partes))
        {
            _compensaciones.AddRange(antes);
            Recontar();
            return Resultado.Fallo(Error.Validacion("reclamacion.compensa_de_mas", $"Se quiere compensar más de lo que falta de la reclamación {NumeroCompleto}."));
        }

        _compensaciones.AddRange(partes.Select(p => new CompensacionDeReclamacion(documento, documentoId, numero, fecha, p)));
        Recontar();
        Apuntar($"Cambia lo que compensa con {numero}.", quien, ahora);
        return Resultado.Ok();
    }

    public Resultado PuedeCompensarse() => Estado switch
    {
        EstadoReclamacionVenta.PorCompensar => Resultado.Ok(),
        EstadoReclamacionVenta.Anulada => Resultado.Fallo(EstaAnulada()),
        EstadoReclamacionVenta.Abierta or EstadoReclamacionVenta.EnEstudio => Resultado.Fallo(Error.Conflicto("reclamacion.sin_resolver", $"La reclamación {NumeroCompleto} aún no tiene respuesta: decide antes qué se le reconoce.")),
        _ => Resultado.Fallo(Error.Conflicto("reclamacion.nada_que_compensar", $"En la reclamación {NumeroCompleto} no queda nada por compensar.")),
    };

    /// <summary>Se cierra sin compensarle lo que falta.</summary>
    public Resultado CerrarSinCompensar(string? motivo, Autor quien, DateTimeOffset ahora)
    {
        if (PuedeCompensarse() is { EsFallo: true } no)
        {
            return no;
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            return Resultado.Fallo(Error.Validacion("reclamacion.sin_motivo", "Indica por qué no se le compensa lo que falta."));
        }

        Estado = EstadoReclamacionVenta.Cerrada;
        (MotivoCierre, CerradaEn) = (Recortar(motivo, LongitudMaximaMotivoCierre), ahora);
        Apuntar("La cierra sin compensar lo que faltaba.", quien, ahora);
        return Resultado.Ok();
    }

    /// <summary>
    /// Se vuelve sobre ella. Si ya se le ha compensado algo, lo decidido sigue y vuelve a estar por compensar lo que se dejó sin hacer; si no, vuelve a estar en
    /// estudio y hay que contestarle otra vez.
    /// </summary>
    public Resultado Reabrir(Autor quien, DateTimeOffset ahora)
    {
        if (Estado is EstadoReclamacionVenta.Anulada)
        {
            return Resultado.Fallo(EstaAnulada());
        }

        if (SinResolver || (_compensaciones.Count > 0 && MotivoCierre is null))
        {
            return Resultado.Fallo(Error.Conflicto("reclamacion.no_cerrada", SinResolver ? $"La reclamación {NumeroCompleto} no está cerrada." : $"Lo de la reclamación {NumeroCompleto} ya se le ha compensado: si reclama otra cosa, haz otra."));
        }

        (MotivoCierre, CerradaEn) = (null, null);
        if (_compensaciones.Count > 0)
        {
            Estado = EstadoReclamacionVenta.PorCompensar;
        }
        else
        {
            Estado = EstadoReclamacionVenta.EnEstudio;
            (Resolucion, Respuesta, FechaResolucion, ResueltaPor) = (null, null, null, null);
            _lineas.ForEach(l => l.Decidir(null, 0m, 0m));
        }

        Apuntar("La vuelve a abrir.", quien, ahora);
        return Resultado.Ok();
    }

    public Resultado Anular(string? motivo, Autor quien, DateTimeOffset ahora)
    {
        if (Estado is EstadoReclamacionVenta.Anulada)
        {
            return Resultado.Fallo(EstaAnulada());
        }

        if (Compensaciones is [var primera, ..])
        {
            return Resultado.Fallo(Error.Conflicto("reclamacion.compensada", $"La reclamación {NumeroCompleto} ya se ha compensado con {primera.Numero}: no se puede anular."));
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            return Resultado.Fallo(Error.Validacion("reclamacion.sin_motivo", "Indica por qué se anula."));
        }

        Estado = EstadoReclamacionVenta.Anulada;
        (MotivoCierre, CerradaEn) = (Recortar(motivo, LongitudMaximaMotivoCierre), ahora);
        Apuntar("La anula.", quien, ahora);
        return Resultado.Ok();
    }

    /// <summary>Pone al día lo compensado de cada línea y, con ello, si falta algo.</summary>
    private void Recontar()
    {
        foreach (var linea in _lineas)
        {
            var suyas = _compensaciones.FindAll(c => c.LineaReclamacionId == linea.Id);
            linea.AnotarCompensado(suyas.Sum(c => c.Cantidad), suyas.Sum(c => c.Importe));
        }

        if (MotivoCierre is null)
        {
            Estado = _lineas.Exists(l => l.FaltaCompensar) ? EstadoReclamacionVenta.PorCompensar : EstadoReclamacionVenta.Cerrada;
        }
    }

    /// <summary>Se le ha mandado al cliente un correo con ella.</summary>
    public void AnotarEnvio(string para, Autor quien, DateTimeOffset ahora) => Apuntar($"Se le envía {(Resolucion is null ? "el acuse de recibo" : "la respuesta")} a {para}.", quien, ahora);

    private void Apuntar(string texto, Autor quien, DateTimeOffset ahora) => _apuntes.Add(new ApunteReclamacion(_apuntes.Count + 1, texto, quien, ahora, automatico: true));

    private Error YaResuelta() => Estado is EstadoReclamacionVenta.Anulada ? EstaAnulada()
        : Error.Conflicto("reclamacion.resuelta", $"La reclamación {NumeroCompleto} ya tiene respuesta: ábrela de nuevo para cambiar lo que reclama o lo que se le contesta.");

    private Error EstaAnulada() => Error.Conflicto("reclamacion.anulada", $"La reclamación {NumeroCompleto} está anulada.");

    private static string? Recortar(string? valor, int maximo) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim() is var limpio && limpio.Length > maximo ? limpio[..maximo] : limpio;
}
