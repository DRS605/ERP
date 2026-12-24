using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Uno de los envíos de una carta de porte tal como llega para crearla o corregirla: a quién, a dónde y qué se le lleva.</summary>
/// <param name="LugarDestino">Vacío = no se sabe todavía: falta para el documento de control.</param>
public sealed record DatosEnvioCarta(string? DestinatarioNombre, string? LugarDestino, IReadOnlyList<DatosLineaCartaPorte> Lineas)
{
    public Guid? DestinatarioClienteId { get; init; }

    public string? DestinatarioNif { get; init; }

    public string? DestinatarioDomicilio { get; init; }

    /// <summary>Null = se carga donde dice la carta.</summary>
    public string? LugarOrigen { get; init; }

    /// <summary>Null = el día que dice la carta.</summary>
    public DateOnly? FechaEntrega { get; init; }

    /// <summary>Null = los de la carta.</summary>
    public PortesFactura? Portes { get; init; }

    /// <summary>El albarán que se entrega con él.</summary>
    public Guid? AlbaranId { get; init; }

    public string? AlbaranNumero { get; init; }

    /// <summary>La factura con la que se entrega, cuando se factura sin albarán.</summary>
    public Guid? FacturaId { get; init; }

    public string? FacturaNumero { get; init; }

    /// <summary>El número de pedido o de expediente del destinatario.</summary>
    public string? Referencia { get; init; }
}

/// <summary>
/// Un envío de una carta de porte. En un mismo vehículo pueden ir los de varios destinatarios: el documento de control vale para todos mientras el
/// cargador y el transportista sean los mismos, y dice de cada uno su origen, su destino, la naturaleza y el peso de su mercancía (Resolución de 5 de
/// junio de 2026, apartado sexto). El orden no dice en cuál se entregan.
/// </summary>
public sealed class EnvioCarta
{
    public const int LongitudMaximaReferencia = 60;

    private EnvioCarta()
    {
        DestinatarioNombre = null!;
        LugarDestino = null!;
    }

    internal EnvioCarta(int orden, DatosEnvioCarta datos, Func<string?, int, string?> recortar, Func<string?, string?> limpiarNif)
    {
        Id = Guid.NewGuid();
        Orden = orden;
        DestinatarioClienteId = datos.DestinatarioClienteId;
        DestinatarioNombre = recortar(datos.DestinatarioNombre, CartaPorte.LongitudMaximaTexto)!;
        DestinatarioNif = recortar(limpiarNif(datos.DestinatarioNif), CartaPorte.LongitudMaximaNif);
        DestinatarioDomicilio = recortar(datos.DestinatarioDomicilio, CartaPorte.LongitudMaximaTexto);
        LugarOrigen = recortar(datos.LugarOrigen, CartaPorte.LongitudMaximaTexto);
        LugarDestino = recortar(datos.LugarDestino, CartaPorte.LongitudMaximaTexto) ?? string.Empty;
        FechaEntrega = datos.FechaEntrega;
        Portes = datos.Portes;
        AlbaranId = datos.AlbaranId;
        AlbaranNumero = datos.AlbaranId is null ? null : recortar(datos.AlbaranNumero, CartaPorte.LongitudMaximaAlbaran);
        FacturaId = datos.FacturaId;
        FacturaNumero = datos.FacturaId is null ? null : recortar(datos.FacturaNumero, CartaPorte.LongitudMaximaAlbaran);
        Referencia = recortar(datos.Referencia, LongitudMaximaReferencia);
    }

    public Guid Id { get; private set; }

    /// <summary>1, 2, 3… Las mercancías dicen de cuál son.</summary>
    public int Orden { get; private set; }

    public Guid? DestinatarioClienteId { get; private set; }

    public string DestinatarioNombre { get; private set; }

    public string? DestinatarioNif { get; private set; }

    public string? DestinatarioDomicilio { get; private set; }

    /// <summary>Null = se carga donde dice la carta.</summary>
    public string? LugarOrigen { get; private set; }

    public string LugarDestino { get; private set; }

    /// <summary>Null = el día que dice la carta.</summary>
    public DateOnly? FechaEntrega { get; private set; }

    /// <summary>Null = los de la carta.</summary>
    public PortesFactura? Portes { get; private set; }

    public Guid? AlbaranId { get; private set; }

    public string? AlbaranNumero { get; private set; }

    public Guid? FacturaId { get; private set; }

    public string? FacturaNumero { get; private set; }

    public string? Referencia { get; private set; }
}

// Los envíos: uno en la carta de siempre, varios cuando el vehículo hace un reparto.
public sealed partial class CartaPorte
{
    public const int MaximoEnvios = 100;

    private readonly List<EnvioCarta> _envios = new();

    /// <summary>Al menos uno.</summary>
    public IReadOnlyList<EnvioCarta> Envios => _envios.OrderBy(e => e.Orden).ToList();

    /// <summary>La mercancía de uno de los envíos.</summary>
    public IReadOnlyList<LineaCartaPorte> LineasDe(EnvioCarta envio)
    {
        ArgumentNullException.ThrowIfNull(envio);
        return _lineas.Where(l => l.Envio == envio.Orden).OrderBy(l => l.Orden).ToList();
    }

    /// <summary>
    /// Lo que un envío repite de la carta no se escribe dos veces, y si solo hay uno es la carta la que lo dice. Devuelve los datos ya ordenados o por qué no valen.
    /// </summary>
    private static Resultado<DatosCartaPorte> OrdenarEnvios(DatosCartaPorte datos)
    {
        var envios = datos.Envios;
        if (envios.Count is 0)
        {
            return FalloDatos("sin_envios", "La carta de porte necesita un destinatario y al menos una mercancía.");
        }

        if (envios.Count > MaximoEnvios)
        {
            return FalloDatos("demasiados_envios", $"Una carta de porte admite {MaximoEnvios} envíos como máximo.");
        }

        for (var i = 0; i < envios.Count; i++)
        {
            var e = envios[i];
            var cual = envios.Count == 1 ? string.Empty : $"Envío {i + 1}: ";
            if (string.IsNullOrWhiteSpace(e.DestinatarioNombre))
            {
                return FalloDatos("destinatario_vacio", cual.Length == 0 ? "El destinatario es obligatorio." : $"{cual}falta el destinatario.");
            }

            if (!e.Lineas.Any(l => !string.IsNullOrWhiteSpace(l.Descripcion)))
            {
                return FalloDatos("sin_lineas", cual.Length == 0 ? "La carta de porte necesita al menos una mercancía." : $"{cual}no contiene ninguna mercancía.");
            }

            if (e.Portes is { } portes && !Enum.IsDefined(portes))
            {
                return FalloDatos("modalidad_invalida", $"{cual}los portes no son válidos.");
            }

            if (e.FechaEntrega is { } entrega && entrega < (datos.FechaCarga ?? datos.FechaExpedicion))
            {
                return FalloDatos("fechas", cual.Length == 0 ? "La entrega no puede ser anterior a la carga." : $"{cual}la entrega no puede ser anterior a la carga.");
            }
        }

        if (Repetido(e => e.AlbaranId, e => e.AlbaranNumero) is { } albaran)
        {
            return FalloDatos("documento_repetido", $"El albarán {albaran} está en dos envíos de la carta.");
        }

        if (Repetido(e => e.FacturaId, e => e.FacturaNumero) is { } factura)
        {
            return FalloDatos("documento_repetido", $"La factura {factura} está en dos envíos de la carta.");
        }

        if (envios is [{ } unico])
        {
            return Resultado.Ok(datos with
            {
                LugarOrigen = string.IsNullOrWhiteSpace(unico.LugarOrigen) ? datos.LugarOrigen : unico.LugarOrigen, FechaEntrega = unico.FechaEntrega ?? datos.FechaEntrega, Portes = unico.Portes ?? datos.Portes,
                Envios = [unico with { LugarOrigen = null, FechaEntrega = null, Portes = null }],
            });
        }

        return Resultado.Ok(datos with
        {
            Envios = envios.Select(e => e with
            {
                LugarOrigen = e.LugarOrigen?.Trim() is { Length: > 0 } origen && origen != datos.LugarOrigen?.Trim() ? origen : null,
                FechaEntrega = e.FechaEntrega == datos.FechaEntrega ? null : e.FechaEntrega,
                Portes = e.Portes == datos.Portes ? null : e.Portes,
            }).ToList(),
        });

        string? Repetido(Func<DatosEnvioCarta, Guid?> documento, Func<DatosEnvioCarta, string?> numero) =>
            envios.Where(e => documento(e) is not null).GroupBy(documento).FirstOrDefault(g => g.Count() > 1) is { } g ? numero(g.First()) ?? string.Empty : null;
    }

    private static Resultado<DatosCartaPorte> FalloDatos(string codigo, string mensaje) => Resultado.Fallo<DatosCartaPorte>(Fallo(codigo, mensaje).Error);

    /// <summary>« del envío 2 (Bar La Plaza)» cuando hay varios.</summary>
    private string DelEnvio(EnvioCarta e) => _envios.Count == 1 ? string.Empty : $" del envío {e.Orden} ({e.DestinatarioNombre})";
}
