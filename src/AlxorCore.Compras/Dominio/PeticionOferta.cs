using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Compras.Dominio;

public enum EstadoPeticion
{
    Abierta = 1,

    /// <summary>Ya no se va a pedir nada más de ella.</summary>
    Cerrada = 2,

    /// <summary>Se hizo por error. Conserva su número.</summary>
    Anulada = 3,
}

/// <summary>Por dónde va una petición de oferta, contando con las respuestas y con lo que ya se ha pedido de ella.</summary>
public enum SituacionPeticion
{
    /// <summary>Sin mandar a nadie.</summary>
    Borrador = 1,

    /// <summary>Falta que conteste alguno.</summary>
    Enviada = 2,

    /// <summary>Han contestado todos.</summary>
    Respondida = 3,

    AdjudicadaParcial = 4,

    Adjudicada = 5,

    /// <summary>Se cerró sin pedir nada.</summary>
    Cerrada = 6,

    Anulada = 7,
}

/// <summary>Una línea de una petición de oferta tal como ha de quedar.</summary>
/// <param name="Factor">Las unidades de stock que hay en cada <paramref name="Unidad"/>.</param>
/// <param name="PrecioReferencia">Lo que se paga ahora o lo que se estimó, en euros por <paramref name="Unidad"/> y sin impuestos: para comparar. Null = no se sabe.</param>
/// <param name="FechaNecesaria">Null = la de la petición.</param>
/// <param name="LineaSolicitudId">La línea de una solicitud de compra para la que se pide.</param>
public sealed record DatosLineaPeticion(Guid? ProductoId, string Descripcion, decimal Cantidad, string? Unidad = null, decimal Factor = 1m, decimal? PrecioReferencia = null, DateOnly? FechaNecesaria = null,
    string? Especificaciones = null, Guid? LineaSolicitudId = null)
{
    /// <summary>La que ya tenía la petición. Null = se añade.</summary>
    public Guid? LineaId { get; init; }
}

/// <summary>La cabecera de una petición de oferta.</summary>
/// <param name="FechaLimite">Hasta cuándo se admiten ofertas.</param>
/// <param name="FechaNecesaria">Cuándo hace falta la mercancía.</param>
/// <param name="Observaciones">Se imprimen.</param>
public sealed record DatosPeticion(string? Asunto = null, DateOnly? FechaLimite = null, DateOnly? FechaNecesaria = null, Guid? AlmacenId = null, string? AlmacenNombre = null, string? DireccionEntrega = null,
    Guid? CentroCosteId = null, Guid? CompradorId = null, string? CompradorNombre = null, string? Observaciones = null, string? NotasInternas = null);

/// <summary>Línea de una petición de oferta.</summary>
public sealed class LineaPeticion
{
    private LineaPeticion() => Descripcion = null!;

    internal LineaPeticion(int orden, DatosLineaPeticion datos)
        : this()
    {
        Id = Guid.NewGuid();
        Cambiar(orden, datos);
    }

    public Guid Id { get; private set; }

    public int Orden { get; private set; }

    /// <summary>Artículo del catálogo. Null = lo que diga la descripción.</summary>
    public Guid? ProductoId { get; private set; }

    public string Descripcion { get; private set; }

    public decimal Cantidad { get; private set; }

    public string? Unidad { get; private set; }

    /// <summary>Las unidades de stock que había en cada <see cref="Unidad"/> al pedir la oferta.</summary>
    public decimal FactorUnidad { get; private set; } = 1m;

    /// <summary>En euros por <see cref="Unidad"/>, sin impuestos.</summary>
    public decimal? PrecioReferencia { get; private set; }

    public DateOnly? FechaNecesaria { get; private set; }

    /// <summary>Calidad, medidas, marca… Se imprime debajo de la descripción.</summary>
    public string? Especificaciones { get; private set; }

    public Guid? LineaSolicitudId { get; private set; }

    /// <summary>Lo que falta por adjudicar, en <see cref="Unidad"/>.</summary>
    /// <param name="pedida">Lo que ya está en los pedidos, en unidades de stock.</param>
    public decimal Pendiente(decimal pedida) => Math.Max(0m, Cantidad - EnSuUnidad(pedida));

    /// <summary>Una cantidad de unidades de stock, en la unidad de la línea.</summary>
    public decimal EnSuUnidad(decimal pedida) => Math.Round(pedida / FactorUnidad, 3, MidpointRounding.AwayFromZero);

    /// <summary>¿Se pide otra cosa? Los precios que ya se tuvieran no valdrían para ella.</summary>
    internal bool EsOtraCosa(DatosLineaPeticion d) => d.ProductoId != ProductoId || !string.Equals(Texto.Limpio(d.Unidad), Unidad, StringComparison.OrdinalIgnoreCase);

    internal DatosLineaPeticion Datos => new(ProductoId, Descripcion, Cantidad, Unidad, FactorUnidad, PrecioReferencia, FechaNecesaria, Especificaciones, LineaSolicitudId) { LineaId = Id };

    internal void Cambiar(int orden, DatosLineaPeticion d)
    {
        (Orden, ProductoId, Descripcion, Cantidad) = (orden, d.ProductoId, d.Descripcion.Trim(), Math.Round(d.Cantidad, 3, MidpointRounding.AwayFromZero));
        (Unidad, FactorUnidad, FechaNecesaria, Especificaciones) = (Texto.Limpio(d.Unidad), d.Factor, d.FechaNecesaria, Texto.Limpio(d.Especificaciones));
        PrecioReferencia = d.PrecioReferencia is > 0m and var precio ? Redondeo.PrecioLinea(precio) : null;
        LineaSolicitudId = d.LineaSolicitudId ?? LineaSolicitudId;
    }
}

/// <summary>
/// Petición de oferta: las mismas líneas a varios proveedores, sus respuestas y a quién se le compra cada cosa. Lo que se ha adjudicado lo dicen los pedidos que salen de ella.
/// </summary>
public sealed class PeticionOferta : RaizAgregadoEmpresa<Guid>
{
    public const string SeriePorDefecto = "PO";
    public const int LongitudMaximaTexto = 200;
    public const int LongitudMaximaEspecificaciones = 500;
    public const int LongitudMaximaReferencia = 60;
    public const int MaximoLineas = 500;
    public const int MaximoProveedores = 20;

    private readonly List<LineaPeticion> _lineas = new();
    private readonly List<OfertaDeProveedor> _ofertas = new();

    private PeticionOferta(Guid id) : base(id, Guid.Empty) => Serie = null!;

    private PeticionOferta(Guid empresaId, DateOnly fecha, string serie, int numero, DateTimeOffset ahora)
        : base(Guid.NewGuid(), empresaId)
    {
        (Fecha, Ejercicio, Serie, Numero) = (fecha, fecha.Year, serie, numero);
        (Estado, CreadoEn, ModificadoEn) = (EstadoPeticion.Abierta, ahora, ahora);
    }

    public DateOnly Fecha { get; private set; }

    public int Ejercicio { get; private set; }

    public string Serie { get; private set; }

    public int Numero { get; private set; }

    public string NumeroCompleto => $"{Serie}{Ejercicio}/{Numero.ToString("D5", System.Globalization.CultureInfo.InvariantCulture)}";

    public string? Asunto { get; private set; }

    public DateOnly? FechaLimite { get; private set; }

    public DateOnly? FechaNecesaria { get; private set; }

    public Guid? AlmacenId { get; private set; }

    public string? AlmacenNombre { get; private set; }

    /// <summary>A dónde se ha de llevar, si no es al almacén.</summary>
    public string? DireccionEntrega { get; private set; }

    public Guid? CentroCosteId { get; private set; }

    public Guid? CompradorId { get; private set; }

    public string? CompradorNombre { get; private set; }

    public string? Observaciones { get; private set; }

    public string? NotasInternas { get; private set; }

    public EstadoPeticion Estado { get; private set; }

    /// <summary>Por qué se cerró o se anuló.</summary>
    public string? Motivo { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    /// <summary>La última vez que cambió algo de lo que reciben los proveedores.</summary>
    public DateTimeOffset ModificadoEn { get; private set; }

    public IReadOnlyList<LineaPeticion> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    public IReadOnlyList<OfertaDeProveedor> Ofertas => _ofertas.OrderBy(o => o.Orden).ToList();

    public OfertaDeProveedor? Oferta(Guid id) => _ofertas.Find(o => o.Id == id);

    /// <summary>¿Se le mandó algo que ya no es así?</summary>
    public bool Desactualizada(OfertaDeProveedor oferta)
    {
        ArgumentNullException.ThrowIfNull(oferta);
        return oferta.EnviadaEn < ModificadoEn;
    }

    /// <summary>El precio neto más bajo que se ha ofertado por una línea, en euros. Las ofertas caducadas no cuentan. Null = nadie la oferta.</summary>
    public decimal? MejorPrecio(Guid lineaId, DateOnly hoy) => _ofertas.Min(o => o.Caducada(hoy) ? null : o.NetoEnEuros(lineaId));

    /// <param name="pedidas">Lo que ya está en los pedidos de cada línea, en unidades de stock.</param>
    public SituacionPeticion Situacion(IReadOnlyDictionary<Guid, decimal> pedidas)
    {
        ArgumentNullException.ThrowIfNull(pedidas);
        if (Estado is EstadoPeticion.Anulada)
        {
            return SituacionPeticion.Anulada;
        }

        if (_lineas.Exists(l => pedidas.GetValueOrDefault(l.Id) > 0m))
        {
            return Estado is EstadoPeticion.Cerrada || _lineas.TrueForAll(l => l.Pendiente(pedidas.GetValueOrDefault(l.Id)) == 0m) ? SituacionPeticion.Adjudicada : SituacionPeticion.AdjudicadaParcial;
        }

        return Estado is EstadoPeticion.Cerrada ? SituacionPeticion.Cerrada
            : _ofertas.TrueForAll(o => o.Estado is EstadoOferta.SinEnviar) ? SituacionPeticion.Borrador
            : _ofertas.TrueForAll(o => o.Estado is EstadoOferta.Recibida or EstadoOferta.Declinada) ? SituacionPeticion.Respondida
            : SituacionPeticion.Enviada;
    }

    public static Resultado<PeticionOferta> Crear(Guid empresaId, DateOnly fecha, string? serie, int numero, DatosPeticion datos, IReadOnlyList<DatosLineaPeticion> lineas, IReadOnlyList<DatosInvitado> proveedores, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var peticion = new PeticionOferta(empresaId, fecha, string.IsNullOrWhiteSpace(serie) ? SeriePorDefecto : serie, numero, reloj.AhoraUtc);
        return peticion.Cambiar(datos, lineas, proveedores, conPedidos: false, reloj) is { EsFallo: true } no ? Resultado.Fallo<PeticionOferta>(no.Error) : Resultado.Ok(peticion);
    }

    /// <summary>La deja así: las líneas y los proveedores que lleven su identificador se cambian, los demás se añaden y los que falten se quitan.</summary>
    /// <param name="conPedidos">Ya se ha pedido algo de ella.</param>
    public Resultado Cambiar(DatosPeticion datos, IReadOnlyList<DatosLineaPeticion> lineas, IReadOnlyList<DatosInvitado> proveedores, bool conPedidos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(proveedores);
        ArgumentNullException.ThrowIfNull(reloj);
        if ((NoEstaAbierta() ?? (conPedidos ? ConPedidos("modificarla") : null) ?? NoValida(datos) ?? NoValidas(lineas) ?? NoValidos(proveedores)) is { } error)
        {
            return Resultado.Fallo(error);
        }

        var antes = (Cabecera(), string.Join('|', Lineas.Select(l => l.Datos)));
        (Asunto, FechaLimite, FechaNecesaria) = (Texto.Limpio(datos.Asunto), datos.FechaLimite, datos.FechaNecesaria);
        (AlmacenId, AlmacenNombre, DireccionEntrega, CentroCosteId) = (datos.AlmacenId, datos.AlmacenNombre, Texto.Limpio(datos.DireccionEntrega), datos.CentroCosteId);
        (CompradorId, CompradorNombre) = (datos.CompradorId, datos.CompradorNombre);
        (Observaciones, NotasInternas) = (Texto.Limpio(datos.Observaciones), Texto.Limpio(datos.NotasInternas));
        PonerLineas(lineas);
        PonerProveedores(proveedores);
        if (antes != (Cabecera(), string.Join('|', Lineas.Select(l => l.Datos))))
        {
            ModificadoEn = reloj.AhoraUtc;
        }

        return Resultado.Ok();
    }

    /// <summary>Anota que se les ha mandado.</summary>
    /// <param name="cuando">El momento en el que se leyó lo que se les ha mandado: lo que haya cambiado desde entonces, no lo tienen.</param>
    public Resultado MarcarEnviada(IReadOnlyCollection<Guid> ofertaIds, ViaEnvioPedido por, string? destino, DateTimeOffset cuando)
    {
        ArgumentNullException.ThrowIfNull(ofertaIds);
        if (NoEstaAbierta() is { } cerrada)
        {
            return Resultado.Fallo(cerrada);
        }

        if (ofertaIds.Count == 0 || ofertaIds.Any(id => Oferta(id) is null))
        {
            return Resultado.Fallo(ProveedorDesconocido());
        }

        foreach (var id in ofertaIds)
        {
            Oferta(id)!.MarcarEnviada(por, destino?.Length > PedidoCompra.LongitudMaximaDestinatarios ? destino[..PedidoCompra.LongitudMaximaDestinatarios] : destino, cuando);
        }

        return Resultado.Ok();
    }

    /// <summary>Apunta lo que contesta un proveedor. Si ya había contestado, es su nueva oferta.</summary>
    /// <param name="yaPedido">Ya se le ha pedido algo de esta oferta.</param>
    public Resultado RegistrarOferta(Guid ofertaId, DatosOferta datos, bool yaPedido)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (DeEsa(ofertaId, yaPedido) is { EsFallo: true } no)
        {
            return Resultado.Fallo(no.Error);
        }

        if (NoValida(datos) is { } error)
        {
            return Resultado.Fallo(error);
        }

        Oferta(ofertaId)!.Registrar(datos);
        return Resultado.Ok();
    }

    /// <summary>El proveedor no va a ofertar.</summary>
    public Resultado Declinar(Guid ofertaId, string? motivo, bool yaPedido)
    {
        if (DeEsa(ofertaId, yaPedido) is { EsFallo: true } no)
        {
            return Resultado.Fallo(no.Error);
        }

        if (motivo?.Trim().Length > LongitudMaximaTexto)
        {
            return Resultado.Fallo(Larga("El motivo", LongitudMaximaTexto));
        }

        Oferta(ofertaId)!.Declinar(motivo);
        return Resultado.Ok();
    }

    /// <summary>Quita lo que se había apuntado de un proveedor.</summary>
    public Resultado QuitarRespuesta(Guid ofertaId, bool yaPedido)
    {
        if (DeEsa(ofertaId, yaPedido) is { EsFallo: true } no)
        {
            return Resultado.Fallo(no.Error);
        }

        Oferta(ofertaId)!.QuitarRespuesta();
        return Resultado.Ok();
    }

    /// <summary>¿Por qué no se le puede pedir esta línea a este proveedor? Null = se puede.</summary>
    public Error? NoSeAdjudica(Guid lineaId, Guid ofertaId)
    {
        if (NoEstaAbierta() is { } cerrada)
        {
            return cerrada;
        }

        if (_lineas.Find(l => l.Id == lineaId) is not { } linea)
        {
            return LineaDesconocida();
        }

        return Oferta(ofertaId) switch
        {
            null => ProveedorDesconocido(),
            { Estado: EstadoOferta.Recibida } oferta when oferta.De(lineaId) is not null => null,
            var oferta => Error.Conflicto("peticion_oferta.sin_precio", $"{oferta.Nombre} no ha ofertado «{linea.Descripcion}»."),
        };
    }

    /// <summary>No se va a pedir nada más de ella.</summary>
    public Resultado Cerrar(string? motivo) => Terminar(EstadoPeticion.Cerrada, motivo);

    /// <param name="conPedidos">Ya se ha pedido algo de ella.</param>
    public Resultado Anular(string? motivo, bool conPedidos)
    {
        if (conPedidos)
        {
            return Resultado.Fallo(ConPedidos("anularla. Cierra lo que queda por adjudicar"));
        }

        return string.IsNullOrWhiteSpace(motivo) ? Resultado.Fallo(Error.Validacion("peticion_oferta.sin_motivo", "Indica el motivo de la anulación.")) : Terminar(EstadoPeticion.Anulada, motivo);
    }

    public Resultado Reabrir()
    {
        if (Estado is not EstadoPeticion.Cerrada)
        {
            return Resultado.Fallo(Error.Conflicto("peticion_oferta.estado", $"La petición de oferta {NumeroCompleto} no está cerrada."));
        }

        (Estado, Motivo) = (EstadoPeticion.Abierta, null);
        return Resultado.Ok();
    }

    private Resultado Terminar(EstadoPeticion estado, string? motivo)
    {
        if (Estado is EstadoPeticion.Anulada || (Estado is EstadoPeticion.Cerrada && estado is EstadoPeticion.Cerrada))
        {
            return Resultado.Fallo(NoEstaAbierta()!);
        }

        if (motivo?.Trim().Length > LongitudMaximaTexto)
        {
            return Resultado.Fallo(Larga("El motivo", LongitudMaximaTexto));
        }

        (Estado, Motivo) = (estado, Texto.Limpio(motivo));
        return Resultado.Ok();
    }

    private DatosPeticion Cabecera() => new(Asunto, FechaLimite, FechaNecesaria, AlmacenId, null, DireccionEntrega, null, CompradorId, null, Observaciones);

    private Resultado DeEsa(Guid ofertaId, bool yaPedido) =>
        NoEstaAbierta() is { } cerrada ? Resultado.Fallo(cerrada)
        : Oferta(ofertaId) is not { } oferta ? Resultado.Fallo(ProveedorDesconocido())
        : yaPedido ? Resultado.Fallo(Error.Conflicto("peticion_oferta.con_pedidos", $"Ya se ha pedido con la oferta de {oferta.Nombre}: no se puede cambiar."))
        : Resultado.Ok();

    private void PonerLineas(IReadOnlyList<DatosLineaPeticion> lineas)
    {
        var suyas = _lineas.ToDictionary(l => l.Id);
        var quedan = lineas.Select(l => l.LineaId).OfType<Guid>().ToHashSet();
        foreach (var quitada in _lineas.Where(l => !quedan.Contains(l.Id)).ToList())
        {
            _lineas.Remove(quitada);
            _ofertas.ForEach(o => o.QuitarLinea(quitada.Id));
        }

        for (var i = 0; i < lineas.Count; i++)
        {
            if (lineas[i].LineaId is { } id)
            {
                suyas[id].Cambiar(i + 1, lineas[i]);
            }
            else
            {
                _lineas.Add(new LineaPeticion(i + 1, lineas[i]));
            }
        }
    }

    private void PonerProveedores(IReadOnlyList<DatosInvitado> proveedores)
    {
        var quedan = proveedores.Select(p => p.OfertaId).OfType<Guid>().ToHashSet();
        _ofertas.RemoveAll(o => !quedan.Contains(o.Id));
        for (var i = 0; i < proveedores.Count; i++)
        {
            if (proveedores[i].OfertaId is { } id)
            {
                Oferta(id)!.Cambiar(i + 1, proveedores[i]);
            }
            else
            {
                _ofertas.Add(new OfertaDeProveedor(i + 1, proveedores[i]));
            }
        }
    }

    private Error? NoEstaAbierta() =>
        Estado is EstadoPeticion.Abierta ? null
            : Error.Conflicto("peticion_oferta.estado", $"La petición de oferta {NumeroCompleto} está {(Estado is EstadoPeticion.Anulada ? "anulada" : "cerrada")}.");

    private Error ConPedidos(string paraQue) => Error.Conflicto("peticion_oferta.con_pedidos", $"La petición de oferta {NumeroCompleto} ya tiene pedidos: no es posible {paraQue}.");

    private Error? NoValida(DatosPeticion d) =>
        d.Asunto?.Trim().Length > LongitudMaximaTexto ? Larga("El asunto", LongitudMaximaTexto)
        : d.DireccionEntrega?.Trim().Length > PedidoCompra.LongitudMaximaDireccionEntrega ? Larga("La dirección de entrega", PedidoCompra.LongitudMaximaDireccionEntrega)
        : d.Observaciones?.Trim().Length > PedidoCompra.LongitudMaximaObservaciones || d.NotasInternas?.Trim().Length > PedidoCompra.LongitudMaximaObservaciones ? Larga("Las notas", PedidoCompra.LongitudMaximaObservaciones)
        : d.FechaLimite < Fecha ? Error.Validacion("peticion_oferta.fecha_limite", "La fecha límite no puede ser anterior a la de la petición.")
        : d.FechaNecesaria < Fecha ? Error.Validacion("peticion_oferta.fecha_necesaria", "La fecha necesaria no puede ser anterior a la de la petición.")
        : null;

    private Error? NoValidas(IReadOnlyList<DatosLineaPeticion> lineas)
    {
        if (lineas.Count is 0 or > MaximoLineas)
        {
            return Error.Validacion("peticion_oferta.sin_lineas", $"Una petición de oferta tiene entre 1 y {MaximoLineas} líneas.");
        }

        if (lineas.Any(l => l.LineaId is { } id && !_lineas.Exists(s => s.Id == id)) || lineas.Where(l => l.LineaId is not null).GroupBy(l => l.LineaId).Any(g => g.Count() > 1))
        {
            return LineaDesconocida();
        }

        if (lineas.Where(l => l.LineaSolicitudId is not null).GroupBy(l => l.LineaSolicitudId).FirstOrDefault(g => g.Count() > 1) is { } repetida)
        {
            return Error.Validacion("peticion_oferta.linea_repetida", $"«{repetida.First().Descripcion}» está dos veces con la misma línea de solicitud.");
        }

        return lineas.Select(NoValida).FirstOrDefault(e => e is not null);
    }

    private Error? NoValida(DatosLineaPeticion l) =>
        string.IsNullOrWhiteSpace(l.Descripcion) ? Error.Validacion("peticion_oferta.descripcion_vacia", "Cada línea necesita una descripción.")
        : l.Descripcion.Trim().Length > LongitudMaximaTexto ? Larga("La descripción de una línea", LongitudMaximaTexto)
        : l.Especificaciones?.Trim().Length > LongitudMaximaEspecificaciones ? Larga($"Las especificaciones de «{l.Descripcion.Trim()}»", LongitudMaximaEspecificaciones)
        : l.Cantidad <= 0m ? Error.Validacion("peticion_oferta.cantidad_invalida", $"La cantidad de «{l.Descripcion.Trim()}» debe ser mayor que cero.")
        : l.Factor <= 0m || l.Unidad?.Trim().Length > PedidoCompra.LongitudMaximaUnidad ? Error.Validacion("peticion_oferta.unidad_invalida", $"La unidad de «{l.Descripcion.Trim()}» no es válida.")
        : l.LineaId is { } id && _lineas.Find(s => s.Id == id) is { } suya && suya.EsOtraCosa(l) && _ofertas.Exists(o => o.De(id) is not null)
            ? Error.Conflicto("peticion_oferta.ya_ofertada", $"«{suya.Descripcion}» ya tiene precios: no se puede cambiar su artículo ni su unidad.")
        : null;

    private Error? NoValidos(IReadOnlyList<DatosInvitado> proveedores)
    {
        if (proveedores.Count > MaximoProveedores)
        {
            return Error.Validacion("peticion_oferta.demasiados_proveedores", $"Una petición de oferta admite {MaximoProveedores} proveedores como máximo.");
        }

        if (proveedores.Any(p => p.OfertaId is { } id && Oferta(id) is null) || proveedores.Where(p => p.OfertaId is not null).GroupBy(p => p.OfertaId).Any(g => g.Count() > 1))
        {
            return ProveedorDesconocido();
        }

        if (proveedores.FirstOrDefault(p => string.IsNullOrWhiteSpace(p.Nombre) || p.Nombre.Trim().Length > LongitudMaximaTexto || p.Email?.Trim().Length > PedidoCompra.LongitudMaximaDestinatarios) is not null)
        {
            return Error.Validacion("peticion_oferta.proveedor_invalido", "Cada proveedor necesita un nombre y, si se indica, un email válido.");
        }

        if (proveedores.GroupBy(p => p.ProveedorId?.ToString() ?? p.Nombre.Trim().ToUpperInvariant()).FirstOrDefault(g => g.Count() > 1) is { } repetido)
        {
            return Error.Validacion("peticion_oferta.proveedor_repetido", $"{repetido.First().Nombre.Trim()} está dos veces.");
        }

        var quedan = proveedores.Select(p => p.OfertaId).OfType<Guid>().ToHashSet();
        return _ofertas.Find(o => o.Estado is EstadoOferta.Recibida && !quedan.Contains(o.Id)) is { } ofertada
            ? Error.Conflicto("peticion_oferta.ya_ofertada", $"{ofertada.Nombre} ya ha presentado su oferta: elimina antes la respuesta.") : null;
    }

    private Error? NoValida(DatosOferta d)
    {
        if (d.Precios.Count == 0)
        {
            return Error.Validacion("peticion_oferta.sin_precios", "Indica el precio de al menos una línea o marca que el proveedor no oferta.");
        }

        if (d.Precios.Any(p => !_lineas.Exists(l => l.Id == p.LineaId)) || d.Precios.GroupBy(p => p.LineaId).Any(g => g.Count() > 1))
        {
            return LineaDesconocida();
        }

        if (d.Precios.FirstOrDefault(p => p.Precio < 0m || p.Descuento is < 0m or > 100m || p.Descuento2 is < 0m or > 100m || p.CantidadMinima < 0m || p.PlazoDias is < 0 or > 3650) is { } mala)
        {
            return Error.Validacion("peticion_oferta.precio_invalido", $"Revisa el precio, los descuentos, el plazo y la cantidad mínima de «{_lineas.Find(l => l.Id == mala.LineaId)!.Descripcion}».");
        }

        return d.ValidaHasta < d.Fecha ? Error.Validacion("peticion_oferta.validez", "La validez no puede terminar antes de la fecha de la oferta.")
            : d.Portes < 0m || d.PlazoDias is < 0 or > 3650 ? Error.Validacion("peticion_oferta.precio_invalido", "Los portes y el plazo de entrega no pueden ser negativos.")
            : d.Referencia?.Trim().Length > LongitudMaximaReferencia ? Larga("El número de la oferta", LongitudMaximaReferencia)
            : d.Observaciones?.Trim().Length > PedidoCompra.LongitudMaximaObservaciones ? Larga("Las observaciones", PedidoCompra.LongitudMaximaObservaciones)
            : d.Precios.Any(p => p.Observaciones?.Trim().Length > LongitudMaximaTexto) ? Larga("Las observaciones de una línea", LongitudMaximaTexto)
            : d.Incoterm is { } i && !string.IsNullOrWhiteSpace(i) && !AlbaranCompra.IncotermsValidos.Contains(i.Trim().ToUpperInvariant()) ? Error.Validacion("peticion_oferta.incoterm", $"«{i.Trim()}» no es un Incoterm.")
            : null;
    }

    private static Error Larga(string que, int maximo) => Error.Validacion("peticion_oferta.texto_largo", $"{que} {(que.StartsWith("La ", StringComparison.Ordinal) || que.StartsWith("El ", StringComparison.Ordinal) ? "no puede" : "no pueden")} pasar de {maximo} caracteres.");

    private static Error LineaDesconocida() => Error.Validacion("peticion_oferta.linea_desconocida", "Una de las líneas no es de esta petición de oferta.");

    private static Error ProveedorDesconocido() => Error.Validacion("peticion_oferta.proveedor_desconocido", "El proveedor no está en esta petición de oferta.");
}
