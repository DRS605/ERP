using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Cómo se hace el transporte de una carta de porte.</summary>
public enum ModalidadTransporte
{
    /// <summary>Transporte público por carretera: la carta es su documento de control.</summary>
    Carretera = 1,

    /// <summary>Agencia o paquetería: el vehículo lo pone la agencia y puede no conocerse.</summary>
    Agencia = 2,

    /// <summary>Transporte privado complementario con medios propios: no necesita documento de control.</summary>
    MediosPropios = 3,
}

/// <summary>Estado de una carta de porte.</summary>
public enum EstadoCartaPorte
{
    /// <summary>Emitida: vale como documento del transporte y se puede corregir.</summary>
    Emitida = 1,

    /// <summary>Anulada: conserva su número, pero ya no vale ni se puede editar.</summary>
    Anulada = 2,
}

/// <summary>Mercancía de una carta de porte tal como llega para crearla o corregirla.</summary>
/// <param name="Cantidad">Lo que se vende de ella («40 botes»), con su unidad. Opcional.</param>
/// <param name="Adr">Null = no es mercancía peligrosa.</param>
public sealed record DatosLineaCartaPorte(string? Descripcion, int Bultos, decimal PesoKg, string? Lote = null, string? Embalaje = null, Guid? ProductoId = null, decimal? Cantidad = null, string? Unidad = null,
    decimal? VolumenM3 = null, AdrLineaCarta? Adr = null);

/// <summary>
/// Datos de una carta de porte ya resueltos (el transportista, el vehículo, el remolque y el conductor llegan copiados de
/// su ficha o escritos a mano): lo que se guarda en la carta tal como se imprime.
/// </summary>
public sealed record DatosCartaPorte(
    DateOnly FechaExpedicion,
    Guid? DestinatarioClienteId,
    string? DestinatarioNombre,
    string? DestinatarioNif,
    string? DestinatarioDomicilio,
    string? LugarOrigen,
    string? LugarDestino,
    IReadOnlyList<DatosLineaCartaPorte> Lineas)
{
    public ModalidadTransporte Modalidad { get; init; } = ModalidadTransporte.Carretera;

    public Guid? TransportistaId { get; init; }

    public string? TransportistaNombre { get; init; }

    public string? TransportistaNif { get; init; }

    public string? TransportistaDomicilio { get; init; }

    public string? TransportistaAutorizacion { get; init; }

    /// <summary>Matrícula del vehículo (en un conjunto articulado, la de la cabeza tractora).</summary>
    public string? Matricula { get; init; }

    /// <summary>Clase, marca y modelo del vehículo (de su ficha).</summary>
    public string? VehiculoDescripcion { get; init; }

    /// <summary>El vehículo es una cabeza tractora: el documento de control lleva también la matrícula del semirremolque.</summary>
    public bool RequiereRemolque { get; init; }

    public string? MatriculaRemolque { get; init; }

    public string? RemolqueDescripcion { get; init; }

    public string? ConductorNombre { get; init; }

    public string? ConductorDocumento { get; init; }

    /// <summary>Hasta cuándo vale el certificado ADR del conductor. Null = no tiene o no se sabe.</summary>
    public DateOnly? ConductorAdrHasta { get; init; }

    public DateOnly? FechaCarga { get; init; }

    public DateOnly? FechaEntrega { get; init; }

    public PortesFactura Portes { get; init; } = PortesFactura.NoAplica;

    /// <summary>Temperatura de transporte de la mercancía refrigerada (p. ej. «0 a 4 °C»).</summary>
    public string? Temperatura { get; init; }

    public string? Observaciones { get; init; }

    public Guid? AlbaranId { get; init; }

    public string? AlbaranNumero { get; init; }

    /// <summary>Autorización especial de circulación (transportes que pasan de las medidas o del peso normales).</summary>
    public string? AutorizacionEspecial { get; init; }

    /// <summary>Por qué no necesita documento de control, si es que no lo necesita.</summary>
    public ExencionDeca ExencionDeca { get; init; }
}

/// <summary>Línea de mercancía de una carta de porte: qué se transporta, en qué embalaje, cuántos bultos, su peso y su volumen.</summary>
public sealed partial class LineaCartaPorte
{
    public const int LongitudMaximaDescripcion = 300;
    public const int LongitudMaximaLote = 500;
    public const int LongitudMaximaEmbalaje = 40;
    public const int LongitudMaximaUnidad = 20;

    private LineaCartaPorte() => Descripcion = null!;

    internal LineaCartaPorte(Guid id, int orden, string descripcion, int bultos, decimal pesoKg, string? lote, string? embalaje, Guid? productoId, decimal? cantidad, string? unidad, decimal? volumenM3)
    {
        Id = id;
        Orden = orden;
        Descripcion = descripcion;
        Bultos = bultos;
        PesoKg = pesoKg;
        Lote = lote;
        Embalaje = embalaje;
        ProductoId = productoId;
        Cantidad = cantidad;
        Unidad = unidad;
        VolumenM3 = volumenM3;
    }

    public Guid Id { get; private set; }

    /// <summary>Posición de la línea en la carta (1, 2, 3…), para listarlas siempre en el orden en que se escribieron.</summary>
    public int Orden { get; private set; }

    /// <summary>El artículo del que salieron sus datos. Null = se escribió.</summary>
    public Guid? ProductoId { get; private set; }

    /// <summary>Naturaleza de la mercancía.</summary>
    public string Descripcion { get; private set; }

    /// <summary>Lo que va de ella en la unidad en que se vende. Opcional.</summary>
    public decimal? Cantidad { get; private set; }

    public string? Unidad { get; private set; }

    /// <summary>Número de bultos (unidades de carga).</summary>
    public int Bultos { get; private set; }

    /// <summary>Peso bruto de la línea en kilogramos.</summary>
    public decimal PesoKg { get; private set; }

    /// <summary>Lo que ocupa, en metros cúbicos. Opcional.</summary>
    public decimal? VolumenM3 { get; private set; }

    /// <summary>Lote/partida de la mercancía expedida (trazabilidad hasta el cliente; paso adelante). Opcional.</summary>
    public string? Lote { get; private set; }

    /// <summary>Clase de embalaje o unidad de carga (palé, caja, saco, granel…). Opcional.</summary>
    public string? Embalaje { get; private set; }
}

/// <summary>
/// <b>Carta de porte</b>: documento de control del transporte de mercancías por carretera (Orden FOM/2861/2012):
/// cargador contractual (la empresa, con NIF y domicilio), destinatario, transportista efectivo (con NIF), vehículo
/// (y semirremolque), conductor, origen y destino, fechas, naturaleza y peso de la mercancía. Es por empresa
/// (documento operativo, no maestro compartido), se numera por serie y ejercicio, se corrige mientras está emitida y
/// se anula conservando el número.
/// </summary>
public sealed partial class CartaPorte : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaTexto = 200;
    public const int LongitudMaximaNif = 25;
    public const int LongitudMaximaMatricula = 20;
    public const int LongitudMaximaDescripcionVehiculo = 120;
    public const int LongitudMaximaConductor = 120;
    public const int LongitudMaximaDocumento = 20;
    public const int LongitudMaximaAutorizacion = 30;
    public const int LongitudMaximaTemperatura = 40;
    public const int LongitudMaximaObservaciones = 1000;
    public const int LongitudMaximaMotivo = 300;
    public const int LongitudMaximaAlbaran = 40;
    public const int MaximoLineas = 200;

    private readonly List<LineaCartaPorte> _lineas = new();

    private CartaPorte(Guid id)
        : base(id, Guid.Empty)
    {
        RemitenteNombre = null!;
        DestinatarioNombre = null!;
        LugarOrigen = null!;
        LugarDestino = null!;
    }

    private CartaPorte(Guid id, Guid empresaId, string? serie, int ejercicio, int numero,
        string remitenteNombre, string? remitenteNif, string? remitenteDomicilio, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Serie = string.IsNullOrWhiteSpace(serie) ? null : serie.Trim().ToUpperInvariant();
        Ejercicio = ejercicio;
        Numero = numero;
        RemitenteNombre = remitenteNombre;
        RemitenteNif = remitenteNif;
        RemitenteDomicilio = remitenteDomicilio;
        DestinatarioNombre = string.Empty;
        LugarOrigen = string.Empty;
        LugarDestino = string.Empty;
        Estado = EstadoCartaPorte.Emitida;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public string? Serie { get; private set; }

    public int Ejercicio { get; private set; }

    public int Numero { get; private set; }

    public string NumeroCompleto => Serie is { Length: > 0 } ? $"{Serie}{Ejercicio}/{Numero:D5}" : $"{Ejercicio}/{Numero:D5}";

    public DateOnly FechaExpedicion { get; private set; }

    public EstadoCartaPorte Estado { get; private set; }

    public string? MotivoAnulacion { get; private set; }

    public DateTimeOffset? AnuladaEn { get; private set; }

    // --- Cargador contractual (remitente): la empresa emisora ---
    public string RemitenteNombre { get; private set; }

    public string? RemitenteNif { get; private set; }

    public string? RemitenteDomicilio { get; private set; }

    // --- Destinatario: el cliente que recibe la mercancía ---
    public Guid? DestinatarioClienteId { get; private set; }

    public string DestinatarioNombre { get; private set; }

    public string? DestinatarioNif { get; private set; }

    public string? DestinatarioDomicilio { get; private set; }

    // --- Transportista efectivo, vehículo y conductor ---
    public ModalidadTransporte Modalidad { get; private set; }

    public Guid? TransportistaId { get; private set; }

    public string? TransportistaNombre { get; private set; }

    public string? TransportistaNif { get; private set; }

    public string? TransportistaDomicilio { get; private set; }

    public string? TransportistaAutorizacion { get; private set; }

    public string? Matricula { get; private set; }

    public string? VehiculoDescripcion { get; private set; }

    public bool RequiereRemolque { get; private set; }

    public string? MatriculaRemolque { get; private set; }

    public string? RemolqueDescripcion { get; private set; }

    public string? ConductorNombre { get; private set; }

    public string? ConductorDocumento { get; private set; }

    /// <summary>Último día en que vale el certificado ADR del conductor, para llevar mercancías peligrosas.</summary>
    public DateOnly? ConductorAdrHasta { get; private set; }

    // --- Ruta y condiciones ---
    public string LugarOrigen { get; private set; }

    public string LugarDestino { get; private set; }

    public DateOnly? FechaCarga { get; private set; }

    public DateOnly? FechaEntrega { get; private set; }

    public PortesFactura Portes { get; private set; }

    public string? Temperatura { get; private set; }

    public string? Observaciones { get; private set; }

    /// <summary>Albarán de entrega del que procede la carta de porte (opcional).</summary>
    public Guid? AlbaranId { get; private set; }

    public string? AlbaranNumero { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>Mercancías en el orden en que se escribieron.</summary>
    public IReadOnlyList<LineaCartaPorte> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    /// <summary>Total de bultos de la carta de porte.</summary>
    public int TotalBultos => _lineas.Sum(l => l.Bultos);

    /// <summary>Peso total transportado (kg), a 3 decimales.</summary>
    public decimal TotalPesoKg => Math.Round(_lineas.Sum(l => l.PesoKg), 3, MidpointRounding.AwayFromZero);

    /// <summary>Lo que ocupa lo que se sabe cuánto ocupa (m³). Null = no se sabe de nada.</summary>
    public decimal? TotalVolumenM3 => _lineas.Exists(l => l.VolumenM3 is not null) ? _lineas.Sum(l => l.VolumenM3 ?? 0m) : null;

    /// <summary>
    /// Datos del documento de control que faltan para que el transporte pueda circular (vacío si está completo, si se
    /// hace con medios propios, si no lo necesita o si está anulada): NIF y domicilio del cargador, transportista y su NIF, origen,
    /// destino, peso, matrícula (salvo agencia) y la del semirremolque si el vehículo es una tractora. Lo que pide el ADR a las
    /// mercancías peligrosas falta también con medios propios.
    /// </summary>
    public IReadOnlyList<string> DatosPendientes
    {
        get
        {
            var faltan = new List<string>();
            if (Estado == EstadoCartaPorte.Anulada)
            {
                return faltan;
            }

            if (Modalidad == ModalidadTransporte.MediosPropios || ExencionDeca != ExencionDeca.Ninguna)
            {
                return PendientesAdr().ToList();
            }

            if (string.IsNullOrWhiteSpace(RemitenteNif))
            {
                faltan.Add("NIF del cargador");
            }

            if (string.IsNullOrWhiteSpace(RemitenteDomicilio))
            {
                faltan.Add("domicilio del cargador");
            }

            if (string.IsNullOrWhiteSpace(TransportistaNombre))
            {
                faltan.Add("transportista");
            }
            else if (string.IsNullOrWhiteSpace(TransportistaNif))
            {
                faltan.Add("NIF del transportista");
            }

            if (string.IsNullOrWhiteSpace(LugarOrigen))
            {
                faltan.Add("lugar de origen");
            }

            if (string.IsNullOrWhiteSpace(LugarDestino))
            {
                faltan.Add("lugar de destino");
            }

            if (NecesitaDeca && FechaCarga is null)
            {
                faltan.Add("fecha de carga");
            }

            if (TotalPesoKg <= 0)
            {
                faltan.Add("peso de la mercancía");
            }
            else
            {
                // Con una línea sin peso, el total no es lo que lleva el vehículo.
                faltan.AddRange(_lineas.Where(l => l.PesoKg <= 0).OrderBy(l => l.Orden).Select(l => $"peso de {l.Descripcion}"));
            }

            if (Modalidad != ModalidadTransporte.Agencia && string.IsNullOrWhiteSpace(Matricula))
            {
                faltan.Add("matrícula del vehículo");
            }

            if (RequiereRemolque && string.IsNullOrWhiteSpace(MatriculaRemolque))
            {
                faltan.Add("matrícula del semirremolque");
            }

            faltan.AddRange(PendientesAdr());
            return faltan;
        }
    }

    /// <summary>
    /// Crea una carta de porte emitida con su número (correlativo por empresa, serie y ejercicio). El cargador es la
    /// empresa emisora; el resto de datos llega en <paramref name="datos"/>.
    /// </summary>
    public static Resultado<CartaPorte> Crear(
        Guid empresaId, string? serie, int numero, string? remitenteNombre, string? remitenteNif, string? remitenteDomicilio,
        DatosCartaPorte datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);

        var carta = new CartaPorte(Guid.NewGuid(), empresaId, serie, datos.FechaExpedicion.Year, numero,
            Recortar(remitenteNombre, LongitudMaximaTexto) ?? string.Empty, Recortar(NifLimpio(remitenteNif), LongitudMaximaNif), Recortar(remitenteDomicilio, LongitudMaximaTexto), reloj.AhoraUtc);
        var r = carta.Aplicar(datos, reloj);
        return r.EsCorrecto ? Resultado.Ok(carta) : Resultado.Fallo<CartaPorte>(r.Error);
    }

    /// <summary>
    /// Corrige los datos de una carta emitida (el número, el ejercicio y el cargador no cambian). Con el DeCA ya emitido, lo que
    /// cambia queda anotado en él con su motivo.
    /// </summary>
    public Resultado Actualizar(DatosCartaPorte datos, IReloj reloj, string? motivoCambio = null)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado == EstadoCartaPorte.Anulada)
        {
            return Fallo("anulada", "La carta de porte está anulada: no se puede modificar.");
        }

        if (datos.FechaExpedicion.Year != Ejercicio)
        {
            return Fallo("ejercicio", $"La fecha de expedición ha de ser de {Ejercicio}, el ejercicio de su número.");
        }

        if (DecaEmitidoEn is null)
        {
            return Aplicar(datos, reloj);
        }

        var cambios = RevisarCambiosDeca(datos, motivoCambio, reloj);
        if (cambios.EsFallo)
        {
            return Resultado.Fallo(cambios.Error);
        }

        var r = Aplicar(datos, reloj);
        if (r.EsCorrecto)
        {
            AnotarCambiosDeca(cambios.Valor, motivoCambio ?? string.Empty, reloj);
        }

        return r;
    }

    /// <summary>Anula la carta: conserva su número y sus datos, deja de valer y ya no se puede corregir.</summary>
    public Resultado Anular(string? motivo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado == EstadoCartaPorte.Anulada)
        {
            return Fallo("ya_anulada", "La carta de porte ya está anulada.");
        }

        var texto = motivo?.Trim();
        if (string.IsNullOrEmpty(texto))
        {
            return Fallo("motivo_vacio", "Indica por qué se anula la carta de porte.");
        }

        if (texto.Length > LongitudMaximaMotivo)
        {
            return Fallo("motivo_largo", $"El motivo no puede pasar de {LongitudMaximaMotivo} caracteres.");
        }

        Estado = EstadoCartaPorte.Anulada;
        MotivoAnulacion = texto;
        AnuladaEn = reloj.AhoraUtc;
        ActualizadoEn = reloj.AhoraUtc;
        if (DecaEmitidoEn is not null)
        {
            AnotarCambiosDeca([("Documento", "En vigor", "Anulado")], texto, reloj);
        }

        return Resultado.Ok();
    }

    /// <summary>
    /// Completa el NIF y el domicilio del cargador si la carta no los tenía (cartas hechas antes de llevar el documento de
    /// control completo). Lo que ya tiene no se toca: el cargador es el de la fecha de la carta.
    /// </summary>
    public void CompletarCargador(string? nif, string? domicilio)
    {
        if (Estado == EstadoCartaPorte.Anulada)
        {
            return;
        }

        RemitenteNif ??= Recortar(NifLimpio(nif), LongitudMaximaNif);
        RemitenteDomicilio ??= Recortar(domicilio, LongitudMaximaTexto);
    }

    /// <summary>Matrícula sin espacios ni guiones, en mayúsculas («1234 abc» → «1234ABC»); null si queda vacía.</summary>
    public static string? NormalizarMatricula(string? matricula)
    {
        var limpia = new string((matricula ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        return limpia.Length == 0 ? null : limpia;
    }

    private Resultado Aplicar(DatosCartaPorte datos, IReloj reloj)
    {
        if (string.IsNullOrWhiteSpace(datos.DestinatarioNombre))
        {
            return Fallo("destinatario_vacio", "El destinatario es obligatorio.");
        }

        var lineas = (datos.Lineas ?? Array.Empty<DatosLineaCartaPorte>()).Where(l => !string.IsNullOrWhiteSpace(l.Descripcion)).ToList();
        if (lineas.Count == 0)
        {
            return Fallo("sin_lineas", "La carta de porte necesita al menos una mercancía.");
        }

        if (lineas.Count > MaximoLineas)
        {
            return Fallo("demasiadas_lineas", $"Una carta de porte lleva como mucho {MaximoLineas} mercancías.");
        }

        if (lineas.Any(l => l.Bultos < 0 || l.PesoKg < 0))
        {
            return Fallo("cantidades", "Los bultos y el peso no pueden ser negativos.");
        }

        if (lineas.Any(l => l.PesoKg >= 100_000_000m))
        {
            return Fallo("peso_excesivo", "El peso de una mercancía no puede llegar a 100.000 toneladas.");
        }

        if (lineas.Any(l => l.VolumenM3 is < 0 or >= 1_000_000m || l.Cantidad is < 0 or >= 100_000_000m))
        {
            return Fallo("volumen", "La cantidad o el volumen de una mercancía no son válidos.");
        }

        if (lineas.Select((l, i) => LineaCartaPorte.RevisarAdr(l.Adr, i + 1)).FirstOrDefault(e => e is not null) is { } adr)
        {
            return Resultado.Fallo(adr);
        }

        var matricula = NormalizarMatricula(datos.Matricula);
        var remolque = NormalizarMatricula(datos.MatriculaRemolque);
        if (matricula is { Length: > LongitudMaximaMatricula } || remolque is { Length: > LongitudMaximaMatricula })
        {
            return Fallo("matricula_invalida", "La matrícula es demasiado larga.");
        }

        if (matricula is not null && matricula == remolque)
        {
            return Fallo("remolque_igual", "El semirremolque no puede tener la misma matrícula que el vehículo.");
        }

        var documento = NifLimpio(datos.ConductorDocumento);
        if (documento is { Length: > LongitudMaximaDocumento })
        {
            return Fallo("conductor_documento_largo", "El documento del conductor es demasiado largo.");
        }

        if (documento is not null && PareceNifEspanol(documento) && Nif.Clasificar(documento) is null)
        {
            return Fallo("conductor_documento_invalido", $"El DNI o NIE del conductor «{documento}» no es válido (revisa la letra).");
        }

        if (documento is not null && string.IsNullOrWhiteSpace(datos.ConductorNombre))
        {
            return Fallo("conductor_sin_nombre", "Indica el nombre del conductor.");
        }

        var carga = datos.FechaCarga ?? datos.FechaExpedicion;
        if (datos.FechaEntrega is { } entrega && entrega < carga)
        {
            return Fallo("fechas", "La entrega no puede ser anterior a la carga.");
        }

        if (datos.Temperatura?.Trim() is { Length: > LongitudMaximaTemperatura })
        {
            return Fallo("temperatura_larga", $"La temperatura no puede pasar de {LongitudMaximaTemperatura} caracteres.");
        }

        if (datos.Observaciones?.Trim() is { Length: > LongitudMaximaObservaciones })
        {
            return Fallo("observaciones_largas", $"Las observaciones no pueden pasar de {LongitudMaximaObservaciones} caracteres.");
        }

        if (datos.AutorizacionEspecial?.Trim() is { Length: > LongitudMaximaAutorizacionEspecial })
        {
            return Fallo("autorizacion_especial_larga", $"La autorización especial de circulación no puede pasar de {LongitudMaximaAutorizacionEspecial} caracteres.");
        }

        if (!Enum.IsDefined(datos.ExencionDeca))
        {
            return Fallo("exencion_invalida", "El motivo por el que no necesita DeCA no es válido.");
        }

        if (!Enum.IsDefined(datos.Modalidad) || !Enum.IsDefined(datos.Portes))
        {
            return Fallo("modalidad_invalida", "La modalidad de transporte o los portes no son válidos.");
        }

        FechaExpedicion = datos.FechaExpedicion;
        DestinatarioClienteId = datos.DestinatarioClienteId;
        DestinatarioNombre = Recortar(datos.DestinatarioNombre, LongitudMaximaTexto)!;
        DestinatarioNif = Recortar(NifLimpio(datos.DestinatarioNif), LongitudMaximaNif);
        DestinatarioDomicilio = Recortar(datos.DestinatarioDomicilio, LongitudMaximaTexto);
        Modalidad = datos.Modalidad;
        TransportistaId = datos.TransportistaId;
        TransportistaNombre = Recortar(datos.TransportistaNombre, LongitudMaximaTexto);
        TransportistaNif = Recortar(NifLimpio(datos.TransportistaNif), LongitudMaximaNif);
        TransportistaDomicilio = Recortar(datos.TransportistaDomicilio, LongitudMaximaTexto);
        TransportistaAutorizacion = Recortar(datos.TransportistaAutorizacion, LongitudMaximaAutorizacion);
        Matricula = matricula;
        VehiculoDescripcion = matricula is null ? null : Recortar(datos.VehiculoDescripcion, LongitudMaximaDescripcionVehiculo);
        RequiereRemolque = matricula is not null && datos.RequiereRemolque;
        MatriculaRemolque = remolque;
        RemolqueDescripcion = remolque is null ? null : Recortar(datos.RemolqueDescripcion, LongitudMaximaDescripcionVehiculo);
        ConductorNombre = Recortar(datos.ConductorNombre, LongitudMaximaConductor);
        ConductorDocumento = ConductorNombre is null ? null : documento;
        ConductorAdrHasta = ConductorNombre is null ? null : datos.ConductorAdrHasta;
        LugarOrigen = Recortar(datos.LugarOrigen, LongitudMaximaTexto) ?? string.Empty;
        LugarDestino = Recortar(datos.LugarDestino, LongitudMaximaTexto) ?? string.Empty;
        FechaCarga = datos.FechaCarga;
        FechaEntrega = datos.FechaEntrega;
        Portes = datos.Portes;
        Temperatura = Recortar(datos.Temperatura, LongitudMaximaTemperatura);
        Observaciones = Recortar(datos.Observaciones, LongitudMaximaObservaciones);
        AutorizacionEspecial = Recortar(datos.AutorizacionEspecial, LongitudMaximaAutorizacionEspecial);
        ExencionDeca = datos.Modalidad == ModalidadTransporte.Carretera ? datos.ExencionDeca : ExencionDeca.Ninguna;
        AlbaranId = datos.AlbaranId;
        AlbaranNumero = datos.AlbaranId is null ? null : Recortar(datos.AlbaranNumero, LongitudMaximaAlbaran);

        _lineas.Clear();
        foreach (var (l, i) in lineas.Select((l, i) => (l, i)))
        {
            var linea = new LineaCartaPorte(Guid.NewGuid(), i + 1, Recortar(l.Descripcion, LineaCartaPorte.LongitudMaximaDescripcion)!, l.Bultos,
                Math.Round(l.PesoKg, 3, MidpointRounding.AwayFromZero), Recortar(l.Lote, LineaCartaPorte.LongitudMaximaLote),
                Recortar(l.Embalaje, LineaCartaPorte.LongitudMaximaEmbalaje), l.ProductoId is { } p && p != Guid.Empty ? p : null,
                l.Cantidad is { } cantidad ? Math.Round(cantidad, 4, MidpointRounding.AwayFromZero) : null, l.Cantidad is null ? null : Recortar(l.Unidad, LineaCartaPorte.LongitudMaximaUnidad),
                l.VolumenM3 is { } volumen ? Math.Round(volumen, 3, MidpointRounding.AwayFromZero) : null);
            linea.FijarAdr(l.Adr);
            _lineas.Add(linea);
        }

        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    // DNI (8 cifras y letra) o NIE (X/Y/Z, 7 cifras y letra): se valida su letra; un pasaporte se deja tal cual.
    private static bool PareceNifEspanol(string documento) =>
        documento.Length == 9 && (char.IsDigit(documento[0]) || "XYZ".Contains(documento[0], StringComparison.Ordinal)) && documento[1..8].All(char.IsDigit);

    private static string? NifLimpio(string? valor)
    {
        var limpio = Nif.Compactar(valor);
        return limpio.Length == 0 ? null : limpio;
    }

    private static string? Recortar(string? valor, int maximo)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var limpio = valor.Trim();
        return limpio.Length > maximo ? limpio[..maximo] : limpio;
    }

    private static Resultado Fallo(string codigo, string mensaje) => Resultado.Fallo(Error.Validacion("cartaporte." + codigo, mensaje));
}
