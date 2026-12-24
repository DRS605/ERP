using System.Globalization;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Por qué un transporte contratado no necesita documento de control (arts. 1 y 2 de la Orden FOM/2861/2012).</summary>
public enum ExencionDeca
{
    /// <summary>Lo necesita.</summary>
    Ninguna = 0,

    /// <summary>Sale de España o entra en ella: lleva la carta de porte internacional (CMR).</summary>
    Internacional = 1,

    /// <summary>Pocos bultos que maneja una persona sola (art. 2.1.d).</summary>
    Paqueteria = 2,

    /// <summary>El vehículo no necesita autorización de transporte (art. 2.1.a).</summary>
    SinAutorizacion = 3,

    /// <summary>Mudanza (art. 2.1.b).</summary>
    Mudanza = 4,

    /// <summary>Vehículos averiados o accidentados, en un vehículo especial para llevarlos (art. 2.1.c).</summary>
    VehiculosAveriados = 5,
}

/// <summary>Cómo está el documento electrónico de control administrativo (DeCA) de una carta de porte.</summary>
public enum EstadoDeca
{
    NoNecesita = 1,
    Pendiente = 2,
    Emitido = 3,
}

/// <summary>Un dato que cambió con el DeCA ya emitido: lo que decía deja de valer, pero se conserva y se imprime.</summary>
public sealed class CambioDeca
{
    private CambioDeca()
    {
        Motivo = null!;
        Dato = null!;
    }

    internal CambioDeca(int version, int orden, DateTimeOffset momento, string motivo, string dato, string? antes, string? ahora)
    {
        Id = Guid.NewGuid();
        Version = version;
        Orden = orden;
        Momento = momento;
        Motivo = motivo;
        Dato = dato;
        Antes = antes;
        Ahora = ahora;
    }

    public Guid Id { get; private set; }

    /// <summary>El fichero en el que sale por primera vez: el emitido es el 1.</summary>
    public int Version { get; private set; }

    public int Orden { get; private set; }

    public DateTimeOffset Momento { get; private set; }

    public string Motivo { get; private set; }

    public string Dato { get; private set; }

    /// <summary>Null = no estaba.</summary>
    public string? Antes { get; private set; }

    /// <summary>Null = se quita.</summary>
    public string? Ahora { get; private set; }
}

/// <summary>
/// Un fichero PDF de un DeCA, tal como se generó. Se guardan todos: el emitido y uno por cada modificación (Resolución de 5 de
/// junio de 2026 de la Dirección General de Transporte por Carretera y Ferrocarril, apartado segundo).
/// </summary>
public sealed class FicheroDeca : RaizAgregadoEmpresa<Guid>
{
    /// <summary>5 MB: lo que admite la resolución (apartado segundo.1).</summary>
    public const int TamanoMaximo = 5 * 1024 * 1024;

    private FicheroDeca(Guid id)
        : base(id, Guid.Empty)
    {
        Contenido = [];
    }

    public FicheroDeca(Guid empresaId, Guid cartaPorteId, int version, byte[] contenido, DateTimeOffset generadoEn)
        : base(Guid.NewGuid(), empresaId)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        CartaPorteId = cartaPorteId;
        Version = version;
        Contenido = contenido;
        GeneradoEn = generadoEn;
    }

    public Guid CartaPorteId { get; private set; }

    public int Version { get; private set; }

#pragma warning disable CA1819 // Es el contenido de un fichero, tal cual.
    public byte[] Contenido { get; private set; }
#pragma warning restore CA1819

    public DateTimeOffset GeneradoEn { get; private set; }
}

// El documento electrónico de control administrativo (DeCA): la carta de porte en un PDF con su código QR y su dirección para descargarlo.
public sealed partial class CartaPorte
{
    public const int LongitudMaximaAutorizacionEspecial = 60;
    public const int LongitudMaximaUrlDeca = 300;
    public const int LongitudMaximaClaveDeca = 40;

    /// <summary>Desde este día el documento de control solo puede ser electrónico (disposición transitoria octava de la Ley 9/2025).</summary>
    public static readonly DateOnly DecaObligatorioDesde = new(2026, 10, 5);

    private static readonly NumberFormatInfo Numeros = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

    private readonly List<CambioDeca> _cambiosDeca = new();

    /// <summary>Autorización especial de circulación, si el vehículo la necesita (art. 6.e).</summary>
    public string? AutorizacionEspecial { get; private set; }

    /// <summary>Por qué no necesita documento de control, si es que no lo necesita.</summary>
    public ExencionDeca ExencionDeca { get; private set; }

    /// <summary>Lo que distingue su dirección de descarga de cualquier otra. Null = no se ha emitido.</summary>
    public string? DecaClave { get; private set; }

    /// <summary>La dirección que lleva su código QR. No cambia al modificarlo.</summary>
    public string? DecaUrl { get; private set; }

    public DateTimeOffset? DecaEmitidoEn { get; private set; }

    /// <summary>Null = sigue como se emitió.</summary>
    public DateTimeOffset? DecaModificadoEn { get; private set; }

    /// <summary>Cuántos ficheros tiene. 0 = no se ha emitido.</summary>
    public int DecaVersion { get; private set; }

    /// <summary>Lo que cambió después de emitirlo, en su orden.</summary>
    public IReadOnlyList<CambioDeca> CambiosDeca => _cambiosDeca.OrderBy(c => c.Version).ThenBy(c => c.Orden).ToList();

    public EstadoDeca EstadoDeca => DecaEmitidoEn is not null ? EstadoDeca.Emitido : Estado == EstadoCartaPorte.Emitida && NecesitaDeca ? EstadoDeca.Pendiente : EstadoDeca.NoNecesita;

    /// <summary>
    /// Último día en que se puede descargar: un año desde que acaba el transporte. La resolución deja cerrar la descarga a los siete días, pero el
    /// transportista ha de conservarlo un año y le basta con poder descargarlo.
    /// </summary>
    public DateOnly? DescargaDecaHasta => DecaEmitidoEn is null ? null
        : _envios.Select(e => e.FechaEntrega ?? FechaEntrega ?? FechaCarga ?? FechaExpedicion).DefaultIfEmpty(FechaExpedicion).Max().AddYears(1);

    /// <summary>Transporte público dentro de España, desde que es obligatorio. El de una agencia lo hace ella, que es quien contrata al transportista efectivo.</summary>
    private bool NecesitaDeca => Modalidad == ModalidadTransporte.Carretera && ExencionDeca == ExencionDeca.Ninguna && (FechaCarga ?? FechaExpedicion) >= DecaObligatorioDesde;

    /// <summary>Emite el DeCA: desde ahora cada cambio de la carta queda en él con su motivo.</summary>
    /// <param name="clave">Imposible de adivinar: quien tiene la dirección lo descarga sin identificarse.</param>
    public Resultado EmitirDeca(string clave, string url, IReloj reloj)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clave);
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        ArgumentNullException.ThrowIfNull(reloj);
        if (PuedeEmitirDeca(reloj) is { EsFallo: true } fallo)
        {
            return fallo;
        }

        if (!url.StartsWith("https://", StringComparison.Ordinal) || url.Length > LongitudMaximaUrlDeca)
        {
            return Fallo("deca_direccion", "La dirección de descarga del DeCA ha de empezar por https:// y no ser tan larga.");
        }

        DecaClave = clave;
        DecaUrl = url;
        DecaEmitidoEn = reloj.AhoraUtc;
        DecaVersion = 1;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Si se puede emitir ahora y, si no, por qué.</summary>
    public Resultado PuedeEmitirDeca(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado == EstadoCartaPorte.Anulada)
        {
            return Fallo("anulada", "La carta de porte está anulada: no se puede emitir su DeCA.");
        }

        if (DecaEmitidoEn is not null)
        {
            return Fallo("deca_ya_emitido", "El DeCA de esta carta ya está emitido.");
        }

        if (Modalidad == ModalidadTransporte.Agencia)
        {
            return Fallo("deca_agencia", "El DeCA de este transporte lo emite la agencia, que contrata con el transportista efectivo.");
        }

        if (Modalidad == ModalidadTransporte.MediosPropios)
        {
            return Fallo("deca_medios_propios", "Un transporte con medios propios no requiere DeCA.");
        }

        if (ExencionDeca != ExencionDeca.Ninguna)
        {
            return Fallo("deca_exento", "La carta de porte indica que este transporte no requiere DeCA.");
        }

        var faltan = DatosPendientes.Concat(FechaCarga is null && !NecesitaDeca ? ["fecha de carga"] : []).ToList();
        if (faltan.Count > 0)
        {
            return Fallo("deca_incompleto", $"Para emitir el DeCA falta: {string.Join(", ", faltan)}.");
        }

        // «Siempre antes del inicio efectivo del servicio»: con la carga ya hecha no valdría.
        return FechaCarga < reloj.Hoy
            ? Fallo("deca_tarde", $"La carga es del {FechaCarga:dd/MM/yyyy} y el DeCA se emite antes de empezar el transporte. Si aún no ha salido, corrige la fecha de carga.")
            : Resultado.Ok();
    }

    /// <summary>Lo que cambiaría en el DeCA con esos datos: no toca la carta.</summary>
    private Resultado<List<(string Dato, string? Antes, string? Ahora)>> RevisarCambiosDeca(DatosCartaPorte datos, string? motivo, IReloj reloj)
    {
        var otra = new CartaPorte(Id, EmpresaId, Serie, Ejercicio, Numero, RemitenteNombre, RemitenteNif, RemitenteDomicilio, reloj.AhoraUtc);
        var aplicada = otra.Aplicar(datos, reloj);
        if (aplicada.EsFallo)
        {
            return Resultado.Fallo<List<(string, string?, string?)>>(aplicada.Error);
        }

        if (otra.Modalidad != ModalidadTransporte.Carretera || otra.ExencionDeca != ExencionDeca.Ninguna)
        {
            return Resultado.Fallo<List<(string, string?, string?)>>(Error.Validacion("cartaporte.deca_emitido",
                "El DeCA ya está emitido. Si el transporte se hace con una agencia, con medios propios o no lo necesita, anula esta carta y crea otra."));
        }

        var faltan = otra.DatosPendientes.Concat(otra.FechaCarga is null ? ["fecha de carga"] : Array.Empty<string>()).Distinct().ToList();
        if (faltan.Count > 0)
        {
            return Resultado.Fallo<List<(string, string?, string?)>>(Error.Validacion("cartaporte.deca_incompleto",
                $"El DeCA ya está emitido y no se puede quedar sin: {string.Join(", ", faltan)}."));
        }

        var cambios = Cambios(this, otra);
        var texto = motivo?.Trim();
        if (cambios.Count > 0 && string.IsNullOrEmpty(texto))
        {
            return Resultado.Fallo<List<(string, string?, string?)>>(Error.Validacion("cartaporte.deca_motivo",
                $"El DeCA ya está emitido: indica el motivo del cambio ({string.Join(", ", cambios.Select(c => PrimeraEnMinuscula(c.Dato)).Distinct())})."));
        }

        return texto is { Length: > LongitudMaximaMotivo }
            ? Resultado.Fallo<List<(string, string?, string?)>>(Error.Validacion("cartaporte.motivo_largo", $"El motivo no puede pasar de {LongitudMaximaMotivo} caracteres."))
            : Resultado.Ok(cambios);
    }

    private void AnotarCambiosDeca(List<(string Dato, string? Antes, string? Ahora)> cambios, string motivo, IReloj reloj)
    {
        if (cambios.Count == 0)
        {
            return;
        }

        DecaVersion++;
        DecaModificadoEn = reloj.AhoraUtc;
        _cambiosDeca.AddRange(cambios.Select((c, i) => new CambioDeca(DecaVersion, i + 1, reloj.AhoraUtc, motivo.Trim(), c.Dato, c.Antes, c.Ahora)));
    }

    private static List<(string Dato, string? Antes, string? Ahora)> Cambios(CartaPorte antes, CartaPorte ahora)
    {
        var cambios = antes.DatosImpresos().Zip(ahora.DatosImpresos()).Where(x => x.First.Valor != x.Second.Valor)
            .Select(x => (x.First.Dato, x.First.Valor, x.Second.Valor)).ToList();

        var unoSolo = antes._envios.Count == 1 && ahora._envios.Count == 1;
        foreach (var (a, b) in Emparejar(antes, ahora, unoSolo))
        {
            if (a is null || b is null)
            {
                cambios.Add((b is null ? "Envío" : $"Envío {b.Orden}", a is null ? null : antes.Resumen(a), b is null ? null : ahora.Resumen(b)));
                continue;
            }

            var cual = unoSolo ? string.Empty : $"Envío {b.Orden} · ";
            cambios.AddRange(DatosImpresos(a).Zip(DatosImpresos(b)).Where(x => x.First.Valor != x.Second.Valor).Select(x => (cual + x.First.Dato, x.First.Valor, x.Second.Valor)));
            cambios.AddRange(CambiosDeMercancia(antes.LineasDe(a), ahora.LineasDe(b)).Select(x => ($"{cual}Mercancía", x.Antes, x.Ahora)));
        }

        return cambios;
    }

    // Cada envío con el que era antes: el de su mismo albarán o factura, el que iba al mismo sitio o, si no, a la misma persona. El orden no cuenta.
    private static List<(EnvioCarta? Antes, EnvioCarta? Ahora)> Emparejar(CartaPorte antes, CartaPorte ahora, bool unoSolo)
    {
        Func<EnvioCarta, EnvioCarta, bool>[] formas =
        [
            (a, b) => (a.AlbaranId is not null && a.AlbaranId == b.AlbaranId) || (a.FacturaId is not null && a.FacturaId == b.FacturaId),
            (a, b) => a.DestinatarioNombre == b.DestinatarioNombre && a.LugarDestino == b.LugarDestino,
            (a, b) => a.DestinatarioNombre == b.DestinatarioNombre,
            (_, _) => unoSolo,
        ];
        var quedan = antes.Envios.ToList();
        var parejas = ahora.Envios.Select(b => (Antes: (EnvioCarta?)null, Ahora: (EnvioCarta?)b)).ToList();
        foreach (var seCorresponden in formas)
        {
            for (var i = 0; i < parejas.Count; i++)
            {
                if (parejas[i] is (null, { } b) && quedan.Find(a => seCorresponden(a, b)) is { } a)
                {
                    parejas[i] = (a, b);
                    quedan.Remove(a);
                }
            }
        }

        return [.. parejas, .. quedan.Select(a => ((EnvioCarta?)a, (EnvioCarta?)null))];
    }

    // Todo lo que se lee de un envío, para que quede escrito lo que decía si se quita.
    private string? Resumen(EnvioCarta e) => Juntos([.. DatosImpresos(e).Select(d => d.Valor), .. LineasDe(e).Select(l => l.Impresa())]);

    // De las mercancías, cada una que ya no está como estaba con la que ocupa su sitio: antes la de su mismo nombre.
    private static List<(string? Antes, string? Ahora)> CambiosDeMercancia(IReadOnlyList<LineaCartaPorte> antes, IReadOnlyList<LineaCartaPorte> ahora)
    {
        var cambios = new List<(string? Antes, string? Ahora)>();
        var quitadas = antes.Select(l => (l.Descripcion, Texto: l.Impresa())).ToList();
        var puestas = new List<(string Descripcion, string Texto)>();
        foreach (var l in ahora.Select(l => (l.Descripcion, Texto: l.Impresa())))
        {
            if (!quitadas.Remove(quitadas.Find(q => q.Texto == l.Texto)))
            {
                puestas.Add(l);
            }
        }

        foreach (var q in quitadas)
        {
            var i = puestas.FindIndex(p => p.Descripcion == q.Descripcion);
            cambios.Add((q.Texto, i < 0 ? null : puestas[i].Texto));
            if (i >= 0)
            {
                puestas.RemoveAt(i);
            }
        }

        cambios.AddRange(puestas.Select(p => ((string?)null, (string?)p.Texto)));
        return cambios;
    }

    // Lo que se lee en el documento de todo el transporte, para saber qué cambia de una versión a otra. Los envíos se comparan aparte.
    private IEnumerable<(string Dato, string? Valor)> DatosImpresos()
    {
        yield return ("Fecha de expedición", Dia(FechaExpedicion));
        yield return ("Transportista efectivo", Juntos(TransportistaNombre, TransportistaNif, TransportistaDomicilio));
        yield return ("Autorización de transporte", TransportistaAutorizacion);
        yield return ("Vehículo", Juntos(Matricula, VehiculoDescripcion));
        yield return ("Semirremolque o remolque", Juntos(MatriculaRemolque, RemolqueDescripcion));
        yield return ("Autorización especial de circulación", AutorizacionEspecial);
        yield return ("Conductor", Juntos(ConductorNombre, ConductorDocumento));
        yield return ("Certificado ADR del conductor", Adr is null ? null : Dia(ConductorAdrHasta));
        yield return ("Lugar de origen", LugarOrigen);
        yield return ("Fecha de carga", Dia(FechaCarga));
        yield return ("Fecha de entrega", Dia(FechaEntrega));
        yield return ("Portes", Escritos(Portes));
        yield return ("Temperatura", Temperatura);
        yield return ("Observaciones", Observaciones);
    }

    // Lo que se lee de un envío, sin sus mercancías.
    private static IEnumerable<(string Dato, string? Valor)> DatosImpresos(EnvioCarta e)
    {
        yield return ("Albarán", e.AlbaranNumero);
        yield return ("Factura", e.FacturaNumero);
        yield return ("Su referencia", e.Referencia);
        yield return ("Destinatario", Juntos(e.DestinatarioNombre, e.DestinatarioNif, e.DestinatarioDomicilio));
        yield return ("Lugar de origen", e.LugarOrigen);
        yield return ("Lugar de destino", e.LugarDestino);
        yield return ("Fecha de entrega", Dia(e.FechaEntrega));
        yield return ("Portes", Escritos(e.Portes ?? PortesFactura.NoAplica));
    }

    private static string? Escritos(PortesFactura portes) => portes == PortesFactura.NoAplica ? null : portes.ToString().ToLowerInvariant();

    private static string? Dia(DateOnly? dia) => dia?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string? Juntos(params string?[] partes) =>
        string.Join(" · ", partes.Where(p => !string.IsNullOrWhiteSpace(p))) is { Length: > 0 } texto ? texto : null;

    private static string PrimeraEnMinuscula(string texto) => char.ToLowerInvariant(texto[0]) + texto[1..];

    internal static string Escribir(decimal n) => n.ToString("#,##0.####", Numeros);
}

public sealed partial class LineaCartaPorte
{
    /// <summary>La línea en un renglón, con todo lo que se lee de ella en el documento.</summary>
    internal string Impresa()
    {
        var partes = new List<string?>
        {
            Descripcion,
            Cantidad is { } c && Unidad is not null ? $"{CartaPorte.Escribir(c)} {Unidad}" : null,
            Lote is null ? null : $"lote {Lote}",
            Embalaje is null ? null : $"en {Embalaje}",
            Bultos == 0 ? null : $"{CartaPorte.Escribir(Bultos)} {(Bultos == 1 ? "bulto" : "bultos")}",
            $"{CartaPorte.Escribir(PesoKg)} kg",
            VolumenM3 is { } v ? $"{CartaPorte.Escribir(v)} m³" : null,
        };
        if (AdrRegimen is { } regimen)
        {
            partes.Add(AdrTexto);
            partes.Add(AdrCantidad is { } a ? $"{CartaPorte.Escribir(a)} {(AdrMedida == MedidaAdr.Litros ? "litros" : "kilos")}" : null);
            partes.Add(AdrCategoria is { } categoria ? $"categoría de transporte {categoria}" : null);
            partes.Add(regimen switch { RegimenAdr.CantidadLimitada => "cantidades limitadas (LQ)", RegimenAdr.Exento => "disposición especial 375", _ => null });
        }

        return string.Join(" · ", partes.Where(p => !string.IsNullOrWhiteSpace(p)));
    }
}
