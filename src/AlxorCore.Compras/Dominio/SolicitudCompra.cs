using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Compras.Dominio;

/// <summary>Estado de una solicitud de compra (petición interna de aprovisionamiento).</summary>
public enum EstadoSolicitud
{
    /// <summary>Quien la hace la está preparando.</summary>
    Borrador = 1,

    /// <summary>Se puede pedir. Cuánto se ha pedido ya lo dicen los pedidos: <see cref="SituacionSolicitud"/>.</summary>
    Aprobada = 2,

    Rechazada = 3,

    /// <summary>Enviada: espera a que la firmen quienes diga la regla de aprobación o, si no hay ninguna, a que Compras la apruebe.</summary>
    PendienteAprobacion = 5,

    /// <summary>Al final no hace falta. Conserva su número.</summary>
    Anulada = 6,
}

/// <summary>Por dónde va una solicitud, contando con lo que ya se ha pedido de ella.</summary>
public enum SituacionSolicitud
{
    Borrador = 1,
    PendienteAprobacion = 2,

    /// <summary>Aprobada, sin nada pedido.</summary>
    PorPedir = 3,

    PedidaParcial = 4,

    Pedida = 5,

    /// <summary>Se dio por cerrada sin pedir nada.</summary>
    Cerrada = 6,

    Rechazada = 7,
    Anulada = 8,
}

/// <summary>Una línea de una solicitud tal como ha de quedar.</summary>
/// <param name="Factor">Las unidades de stock que hay en cada <paramref name="Unidad"/>.</param>
/// <param name="PrecioEstimado">En euros por <paramref name="Unidad"/>, sin impuestos. Null = no se sabe.</param>
/// <param name="ProveedorTexto">El nombre del proveedor sugerido, tenga ficha o no.</param>
/// <param name="FechaNecesaria">Null = la de la solicitud.</param>
public sealed record DatosLineaSolicitud(Guid? ProductoId, string Descripcion, decimal Cantidad, string? Unidad = null, decimal Factor = 1m, decimal? PrecioEstimado = null,
    Guid? ProveedorId = null, string? ProveedorTexto = null, DateOnly? FechaNecesaria = null)
{
    /// <summary>La que ya tenía la solicitud. Null = se añade.</summary>
    public Guid? LineaId { get; init; }
}

/// <summary>Quién decide algo de una solicitud, y cuándo.</summary>
public sealed record DecisionSolicitud(Autor Autor, DateTimeOffset En, string? Motivo = null);

/// <summary>Línea de una solicitud de compra.</summary>
public sealed class LineaSolicitud
{
    private LineaSolicitud() => Descripcion = null!;

    internal LineaSolicitud(int orden, DatosLineaSolicitud datos)
    {
        Id = Guid.NewGuid();
        Descripcion = null!;
        Cambiar(orden, datos);
    }

    public Guid Id { get; private set; }

    /// <summary>Puesto de la línea en el documento (1, 2, 3…): el orden en que se escribió.</summary>
    public int Orden { get; private set; }

    /// <summary>Artículo del catálogo. Null = lo que diga la descripción.</summary>
    public Guid? ProductoId { get; private set; }

    public string Descripcion { get; private set; }

    /// <summary>Lo que hace falta, en <see cref="Unidad"/>.</summary>
    public decimal Cantidad { get; private set; }

    public string? Unidad { get; private set; }

    /// <summary>Las unidades de stock que había en cada <see cref="Unidad"/> al solicitarlo.</summary>
    public decimal FactorUnidad { get; private set; } = 1m;

    /// <summary>En euros por <see cref="Unidad"/>, sin impuestos.</summary>
    public decimal? PrecioEstimado { get; private set; }

    /// <summary>El proveedor sugerido, si tiene ficha.</summary>
    public Guid? ProveedorId { get; private set; }

    public string? ProveedorTexto { get; private set; }

    /// <summary>Cuándo hace falta, si no es el día de la solicitud entera.</summary>
    public DateOnly? FechaNecesaria { get; private set; }

    /// <summary>Lo que al final no se va a pedir.</summary>
    public decimal CantidadCerrada { get; private set; }

    /// <summary>Por qué se cerró.</summary>
    public string? MotivoCerrada { get; private set; }

    public decimal Importe => Redondeo.Dos(Cantidad * (PrecioEstimado ?? 0m));

    /// <summary>Lo que queda por pedir, en <see cref="Unidad"/>.</summary>
    /// <param name="pedida">Lo que ya está en los pedidos, en unidades de stock.</param>
    public decimal Pendiente(decimal pedida) => Math.Max(0m, Cantidad - CantidadCerrada - EnSuUnidad(pedida));

    /// <summary>Una cantidad de unidades de stock, en la unidad de la línea.</summary>
    public decimal EnSuUnidad(decimal pedida) => Math.Round(pedida / FactorUnidad, 3, MidpointRounding.AwayFromZero);

    internal void Cambiar(int orden, DatosLineaSolicitud d)
    {
        (Orden, ProductoId, Descripcion, Cantidad) = (orden, d.ProductoId, d.Descripcion.Trim(), Math.Round(d.Cantidad, 3, MidpointRounding.AwayFromZero));
        (Unidad, FactorUnidad) = (Vacio(d.Unidad), d.Factor);
        PrecioEstimado = d.PrecioEstimado is { } precio ? Redondeo.PrecioLinea(precio) : null;
        (ProveedorId, ProveedorTexto, FechaNecesaria) = (d.ProveedorId, Vacio(d.ProveedorTexto), d.FechaNecesaria);
    }

    internal void Cerrar(decimal cuanto, string? motivo) => (CantidadCerrada, MotivoCerrada) = (CantidadCerrada + cuanto, Vacio(motivo));

    internal void Reabrir() => (CantidadCerrada, MotivoCerrada) = (0m, null);

    private static string? Vacio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}

/// <summary>
/// Solicitud de compra: petición interna (quién necesita qué, y para cuándo) que, una vez aprobada, se convierte en uno o varios pedidos a proveedor, de una vez
/// o por partes. Primer eslabón de la cadena de compras. Lo que se ha pedido de cada línea lo dicen los pedidos que la llevan.
/// </summary>
public sealed class SolicitudCompra : RaizAgregadoEmpresa<Guid>
{
    public const string SeriePorDefecto = "SC";
    public const int LongitudMaximaTexto = 200;
    public const int LongitudMaximaJustificacion = 500;
    public const int LongitudMaximaNotas = 1000;
    public const int MaximoLineas = 500;

    private readonly List<LineaSolicitud> _lineas = new();

    private SolicitudCompra(Guid id) : base(id, Guid.Empty) => (Serie, Solicitante) = (null!, null!);

    private SolicitudCompra(Guid empresaId, DateOnly fecha, string serie, int numero, Autor solicitante, DateTimeOffset ahora)
        : base(Guid.NewGuid(), empresaId)
    {
        (Fecha, Ejercicio, Serie, Numero) = (fecha, fecha.Year, serie, numero);
        (SolicitanteId, Solicitante) = (solicitante.Id, solicitante.Nombre);
        Estado = EstadoSolicitud.Borrador;
        CreadoEn = ahora;
    }

    public DateOnly Fecha { get; private set; }

    public int Ejercicio { get; private set; }

    public string Serie { get; private set; }

    public int Numero { get; private set; }

    public string NumeroCompleto => $"{Serie}{Ejercicio}/{Numero.ToString("D5", System.Globalization.CultureInfo.InvariantCulture)}";

    /// <summary>Quién la ha hecho. Null en las anteriores a que se guardara.</summary>
    public Guid? SolicitanteId { get; private set; }

    public string Solicitante { get; private set; }

    /// <summary>Cuándo hace falta.</summary>
    public DateOnly? FechaNecesaria { get; private set; }

    public bool Urgente { get; private set; }

    /// <summary>A qué centro de coste se imputará la compra.</summary>
    public Guid? CentroCosteId { get; private set; }

    /// <summary>En qué almacén ha de entrar.</summary>
    public Guid? AlmacenId { get; private set; }

    public string? AlmacenNombre { get; private set; }

    /// <summary>Para qué hace falta.</summary>
    public string? Justificacion { get; private set; }

    public string? Notas { get; private set; }

    public EstadoSolicitud Estado { get; private set; }

    /// <summary>Quién la aprobó, la rechazó o la anuló.</summary>
    public string? DecididaPor { get; private set; }

    public DateTimeOffset? DecididaEn { get; private set; }

    /// <summary>Por qué se rechazó o se anuló.</summary>
    public string? MotivoDecision { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public IReadOnlyList<LineaSolicitud> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    /// <summary>Lo que se calcula que costará, sin impuestos y en euros. Lo que no tiene precio no suma.</summary>
    public decimal Total => _lineas.Sum(l => l.Importe);

    /// <summary>¿La hizo este usuario?</summary>
    public bool EsDe(Guid? usuarioId) => usuarioId is not null && SolicitanteId == usuarioId;

    /// <param name="pedidas">Lo que ya está en los pedidos de cada línea, en unidades de stock.</param>
    public SituacionSolicitud Situacion(IReadOnlyDictionary<Guid, decimal> pedidas)
    {
        ArgumentNullException.ThrowIfNull(pedidas);
        var conPedidos = _lineas.Exists(l => pedidas.GetValueOrDefault(l.Id) > 0m);
        return Estado switch
        {
            EstadoSolicitud.Borrador => SituacionSolicitud.Borrador,
            EstadoSolicitud.PendienteAprobacion => SituacionSolicitud.PendienteAprobacion,
            EstadoSolicitud.Rechazada => SituacionSolicitud.Rechazada,
            EstadoSolicitud.Anulada => SituacionSolicitud.Anulada,
            _ when _lineas.Exists(l => l.Pendiente(pedidas.GetValueOrDefault(l.Id)) > 0m) => conPedidos ? SituacionSolicitud.PedidaParcial : SituacionSolicitud.PorPedir,
            _ => conPedidos ? SituacionSolicitud.Pedida : SituacionSolicitud.Cerrada,
        };
    }

    public static Resultado<SolicitudCompra> Crear(Guid empresaId, DateOnly fecha, string? serie, int numero, Autor solicitante, IReadOnlyList<DatosLineaSolicitud> lineas, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        ArgumentNullException.ThrowIfNull(solicitante);
        var solicitud = new SolicitudCompra(empresaId, fecha, string.IsNullOrWhiteSpace(serie) ? SeriePorDefecto : serie, numero, solicitante, reloj.AhoraUtc);
        return solicitud.CambiarLineas(lineas) is { EsFallo: true } no ? Resultado.Fallo<SolicitudCompra>(no.Error) : Resultado.Ok(solicitud);
    }

    /// <summary>Pone su cabecera. Solo mientras se prepara.</summary>
    public Resultado EstablecerCabecera(DateOnly? fechaNecesaria, bool urgente, Guid? centroCosteId, Guid? almacenId, string? almacenNombre, string? justificacion, string? notas)
    {
        if (NoEsBorrador() is { } cerrada)
        {
            return Resultado.Fallo(cerrada);
        }

        if (fechaNecesaria < Fecha)
        {
            return Resultado.Fallo(Error.Validacion("solicitud.fecha_necesaria", "La fecha necesaria no puede ser anterior a la de la solicitud."));
        }

        if (justificacion?.Trim().Length > LongitudMaximaJustificacion || notas?.Trim().Length > LongitudMaximaNotas)
        {
            return Resultado.Fallo(Error.Validacion("solicitud.texto_largo", $"La justificación no puede pasar de {LongitudMaximaJustificacion} caracteres ni las observaciones de {LongitudMaximaNotas}."));
        }

        (FechaNecesaria, Urgente, CentroCosteId, AlmacenId, AlmacenNombre) = (fechaNecesaria, urgente, centroCosteId, almacenId, almacenNombre);
        (Justificacion, Notas) = (Vacio(justificacion), Vacio(notas));
        return Resultado.Ok();
    }

    /// <summary>Deja estas líneas: las que lleven su identificador se cambian, las demás se añaden y las que falten se quitan.</summary>
    public Resultado CambiarLineas(IReadOnlyList<DatosLineaSolicitud> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (NoEsBorrador() is { } cerrada)
        {
            return Resultado.Fallo(cerrada);
        }

        if ((lineas.Count == 0 ? Error.Validacion("solicitud.sin_lineas", "La solicitud necesita al menos una línea.")
            : lineas.Count > MaximoLineas ? Error.Validacion("solicitud.demasiadas_lineas", $"Una solicitud no puede tener más de {MaximoLineas} líneas.")
            : lineas.Select(NoValida).FirstOrDefault(e => e is not null)) is { } error)
        {
            return Resultado.Fallo(error);
        }

        var suyas = _lineas.ToDictionary(l => l.Id);
        if (lineas.Any(l => l.LineaId is { } id && !suyas.ContainsKey(id)) || lineas.Where(l => l.LineaId is not null).GroupBy(l => l.LineaId).Any(g => g.Count() > 1))
        {
            return Resultado.Fallo(Error.Validacion("solicitud.linea_desconocida", "Una de las líneas no es de esta solicitud."));
        }

        var quedan = lineas.Select(l => l.LineaId).OfType<Guid>().ToHashSet();
        _lineas.RemoveAll(l => !quedan.Contains(l.Id));
        for (var i = 0; i < lineas.Count; i++)
        {
            if (lineas[i].LineaId is { } id)
            {
                suyas[id].Cambiar(i + 1, lineas[i]);
            }
            else
            {
                _lineas.Add(new LineaSolicitud(i + 1, lineas[i]));
            }
        }

        return Resultado.Ok();
    }

    /// <summary>La envía para que se la aprueben.</summary>
    public Resultado Enviar()
    {
        if (Estado is not EstadoSolicitud.Borrador)
        {
            return Resultado.Fallo(NoEsBorrador()!);
        }

        Estado = EstadoSolicitud.PendienteAprobacion;
        return Resultado.Ok();
    }

    public Resultado Aprobar(DecisionSolicitud decision)
    {
        if (Estado is not (EstadoSolicitud.Borrador or EstadoSolicitud.PendienteAprobacion))
        {
            return Resultado.Fallo(Error.Conflicto("solicitud.estado", $"La solicitud {NumeroCompleto} no está pendiente de aprobación."));
        }

        return Decidir(EstadoSolicitud.Aprobada, decision);
    }

    /// <summary>No se aprueba. Quien la hizo la puede corregir y volver a enviar.</summary>
    public Resultado Rechazar(DecisionSolicitud decision) =>
        Estado is EstadoSolicitud.Borrador or EstadoSolicitud.PendienteAprobacion ? Decidir(EstadoSolicitud.Rechazada, decision)
            : Resultado.Fallo(Error.Conflicto("solicitud.estado", $"La solicitud {NumeroCompleto} no está pendiente de aprobación."));

    /// <summary>Vuelve a prepararse, para cambiarla. Habrá que aprobarla otra vez.</summary>
    /// <param name="conPedidos">Ya se ha pedido algo de ella.</param>
    public Resultado VolverABorrador(bool conPedidos)
    {
        if (Estado is EstadoSolicitud.Borrador)
        {
            return Resultado.Ok();
        }

        if (ConPedidos(conPedidos, "modificarla") is { } no)
        {
            return Resultado.Fallo(no);
        }

        _lineas.ForEach(l => l.Reabrir());
        (Estado, DecididaPor, DecididaEn, MotivoDecision) = (EstadoSolicitud.Borrador, null, null, null);
        return Resultado.Ok();
    }

    /// <param name="conPedidos">Ya se ha pedido algo de ella.</param>
    public Resultado Anular(DecisionSolicitud decision, bool conPedidos)
    {
        if (Estado is EstadoSolicitud.Anulada)
        {
            return Resultado.Fallo(Error.Conflicto("solicitud.estado", $"La solicitud {NumeroCompleto} ya está anulada."));
        }

        return ConPedidos(conPedidos, "anularla. Cierra lo que queda por pedir") is { } no ? Resultado.Fallo(no) : Decidir(EstadoSolicitud.Anulada, decision);
    }

    /// <summary>Lo que falta por pedir ya no se va a pedir.</summary>
    /// <param name="lineaIds">Null = todas las que tengan algo pendiente.</param>
    public Resultado CerrarPendiente(IReadOnlyCollection<Guid>? lineaIds, string? motivo, IReadOnlyDictionary<Guid, decimal> pedidas)
    {
        ArgumentNullException.ThrowIfNull(pedidas);
        var suyas = Elegidas(lineaIds);
        if (suyas.EsFallo)
        {
            return Resultado.Fallo(suyas.Error);
        }

        var abiertas = suyas.Valor.Where(l => l.Pendiente(pedidas.GetValueOrDefault(l.Id)) > 0m).ToList();
        if (abiertas.Count == 0)
        {
            return Resultado.Fallo(Error.Conflicto("solicitud.nada_pendiente", $"La solicitud {NumeroCompleto} no tiene nada pendiente de pedir."));
        }

        abiertas.ForEach(l => l.Cerrar(l.Pendiente(pedidas.GetValueOrDefault(l.Id)), motivo));
        return Resultado.Ok();
    }

    public Resultado ReabrirPendiente(IReadOnlyCollection<Guid>? lineaIds)
    {
        var suyas = Elegidas(lineaIds);
        if (suyas.EsFallo)
        {
            return Resultado.Fallo(suyas.Error);
        }

        var cerradas = suyas.Valor.Where(l => l.CantidadCerrada > 0m).ToList();
        if (cerradas.Count == 0)
        {
            return Resultado.Fallo(Error.Conflicto("solicitud.nada_cerrado", $"La solicitud {NumeroCompleto} no tiene nada cerrado."));
        }

        cerradas.ForEach(l => l.Reabrir());
        return Resultado.Ok();
    }

    /// <summary>¿Por qué no se puede pedir esta línea? Null = se puede.</summary>
    public Error? NoSePuedePedir(Guid lineaId) =>
        Estado is not EstadoSolicitud.Aprobada ? Error.Conflicto("solicitud.no_aprobada", $"La solicitud {NumeroCompleto} no está aprobada.")
        : _lineas.Find(l => l.Id == lineaId) is { CantidadCerrada: > 0m } l ? Error.Conflicto("solicitud.linea_cerrada", $"«{l.Descripcion}» está cerrada en la solicitud {NumeroCompleto}.")
        : null;

    private Resultado<IReadOnlyList<LineaSolicitud>> Elegidas(IReadOnlyCollection<Guid>? ids)
    {
        if (Estado is not EstadoSolicitud.Aprobada)
        {
            return Resultado.Fallo<IReadOnlyList<LineaSolicitud>>(Error.Conflicto("solicitud.no_aprobada", $"La solicitud {NumeroCompleto} no está aprobada."));
        }

        if (ids is null or { Count: 0 })
        {
            return Resultado.Ok<IReadOnlyList<LineaSolicitud>>(_lineas);
        }

        return ids.All(id => _lineas.Exists(l => l.Id == id)) ? Resultado.Ok<IReadOnlyList<LineaSolicitud>>(_lineas.Where(l => ids.Contains(l.Id)).ToList())
            : Resultado.Fallo<IReadOnlyList<LineaSolicitud>>(Error.Validacion("solicitud.linea_desconocida", "Una de las líneas no es de esta solicitud."));
    }

    private Resultado Decidir(EstadoSolicitud estado, DecisionSolicitud decision)
    {
        ArgumentNullException.ThrowIfNull(decision);
        if (decision.Motivo?.Trim().Length > LongitudMaximaTexto)
        {
            return Resultado.Fallo(Error.Validacion("solicitud.texto_largo", $"El motivo no puede pasar de {LongitudMaximaTexto} caracteres."));
        }

        (Estado, DecididaPor, DecididaEn, MotivoDecision) = (estado, decision.Autor.Nombre, decision.En, Vacio(decision.Motivo));
        return Resultado.Ok();
    }

    private Error? ConPedidos(bool conPedidos, string paraQue) =>
        conPedidos ? Error.Conflicto("solicitud.con_pedidos", $"La solicitud {NumeroCompleto} ya tiene pedidos: no es posible {paraQue}.") : null;

    private Error? NoEsBorrador() =>
        Estado is EstadoSolicitud.Borrador ? null : Error.Conflicto("solicitud.estado", $"La solicitud {NumeroCompleto} ya no está en borrador.");

    private static Error? NoValida(DatosLineaSolicitud l) =>
        string.IsNullOrWhiteSpace(l.Descripcion) ? Error.Validacion("solicitud.descripcion_vacia", "Cada línea necesita una descripción.")
        : l.Descripcion.Trim().Length > LongitudMaximaTexto ? Error.Validacion("solicitud.descripcion_larga", $"La descripción de una línea no puede pasar de {LongitudMaximaTexto} caracteres.")
        : l.Cantidad <= 0m ? Error.Validacion("solicitud.cantidad_invalida", "La cantidad debe ser mayor que cero.")
        : l.PrecioEstimado < 0m ? Error.Validacion("solicitud.precio_invalido", "El precio estimado no puede ser negativo.")
        : l.Factor <= 0m || l.Unidad?.Trim().Length > PedidoCompra.LongitudMaximaUnidad ? Error.Validacion("solicitud.unidad_invalida", $"La unidad de «{l.Descripcion}» no es válida.")
        : l.ProveedorTexto?.Trim().Length > LongitudMaximaTexto ? Error.Validacion("solicitud.texto_largo", $"El nombre del proveedor no puede pasar de {LongitudMaximaTexto} caracteres.")
        : null;

    private static string? Vacio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
