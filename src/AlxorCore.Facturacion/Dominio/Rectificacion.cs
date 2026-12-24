using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Por qué se rectifica una factura. Decide con qué clave se declara y en qué periodo va la diferencia.</summary>
public enum CausaRectificacion
{
    /// <summary>El cliente devuelve la mercancía, o parte (LIVA art. 80.Dos).</summary>
    DevolucionMercancia = 1,

    /// <summary>El cliente devuelve envases o embalajes que se le facturaron (LIVA art. 80.Uno.1.º).</summary>
    DevolucionEnvases = 2,

    /// <summary>Un descuento o una bonificación que se concede después de la venta (LIVA art. 80.Uno.2.º).</summary>
    DescuentoPosterior = 3,

    /// <summary>Se acuerda otro precio después de la venta (LIVA art. 80.Dos).</summary>
    CambioDePrecio = 4,

    /// <summary>La venta queda sin efecto, entera o en parte (LIVA art. 80.Dos).</summary>
    OperacionSinEfecto = 5,

    /// <summary>Se aplicó un tipo o un régimen de IVA que no era: un error de derecho.</summary>
    ErrorIva = 6,

    /// <summary>El nombre, el NIF o el domicilio del cliente estaban mal.</summary>
    ErrorDatosCliente = 7,

    /// <summary>La cantidad, el precio o el descuento se escribieron mal.</summary>
    ErrorImporte = 8,

    /// <summary>Cualquier otra, que hay que explicar.</summary>
    Otra = 9,

    /// <summary>El cliente está en concurso y se recupera el IVA de lo que ha dejado a deber (LIVA art. 80.Tres). No cambia la venta.</summary>
    Concurso = 10,

    /// <summary>Lo que el cliente no paga es incobrable y se recupera su IVA (LIVA art. 80.Cuatro). No cambia la venta.</summary>
    Impago = 11,
}

/// <summary>Las claves con las que Hacienda distingue las rectificativas (Orden HAC/1177/2024, lista L2).</summary>
public enum TipoRectificativa
{
    /// <summary>Error fundado en derecho y modificaciones de la base de los apartados Uno, Dos y Seis del artículo 80 de la LIVA.</summary>
    R1 = 1,

    /// <summary>El cliente está en concurso (art. 80.Tres).</summary>
    R2 = 2,

    /// <summary>Lo que el cliente no paga es incobrable (art. 80.Cuatro).</summary>
    R3 = 3,

    /// <summary>Las demás.</summary>
    R4 = 4,

    /// <summary>Las que corrigen facturas simplificadas.</summary>
    R5 = 5,
}

/// <summary>Cómo corrige la rectificativa a la original.</summary>
public enum MetodoRectificacion
{
    /// <summary>Lleva la factura entera como debe quedar, y ocupa el lugar de la original.</summary>
    Sustitucion = 1,

    /// <summary>Lleva solo lo que cambia. La original sigue valiendo por lo demás.</summary>
    Diferencias = 2,
}

/// <summary>Lo que suma una factura en una moneda.</summary>
public sealed record ImportesFactura(decimal Base, decimal Iva, decimal Recargo, decimal Retencion, decimal Total)
{
    /// <summary>Lo pagado por cuenta del cliente: está en el total, pero no en la base ni lleva impuestos.</summary>
    public decimal Suplidos { get; init; }

    public static ImportesFactura Cero { get; } = new(0m, 0m, 0m, 0m, 0m);

    public ImportesFactura Menos(ImportesFactura otro)
    {
        ArgumentNullException.ThrowIfNull(otro);
        return new ImportesFactura(Base - otro.Base, Iva - otro.Iva, Recargo - otro.Recargo, Retencion - otro.Retencion, Total - otro.Total) { Suplidos = Suplidos - otro.Suplidos };
    }

    public ImportesFactura Mas(ImportesFactura otro)
    {
        ArgumentNullException.ThrowIfNull(otro);
        return new ImportesFactura(Base + otro.Base, Iva + otro.Iva, Recargo + otro.Recargo, Retencion + otro.Retencion, Total + otro.Total) { Suplidos = Suplidos + otro.Suplidos };
    }
}

/// <summary>Una factura que corrige una rectificativa, como estaba al corregirla: es lo que hay que decir de ella en el impreso y ante Hacienda.</summary>
/// <param name="FechaDevengo">Decide en qué declaración fue.</param>
/// <param name="Importes">En euros.</param>
/// <param name="EnDivisa">En su moneda. Null si es el euro.</param>
public sealed record FacturaRectificada(
    Guid Id, string Numero, DateOnly Fecha, DateOnly FechaDevengo, string ClienteNombre, string? ClienteNif, ImportesFactura Importes, ImportesFactura? EnDivisa = null)
{
    /// <summary>Lo que le cambia a esta una rectificativa por diferencias, en euros: negativo si baja. Null si la sustituye entera.</summary>
    public ImportesFactura? Cambia { get; init; }

    /// <summary>Lo mismo en su moneda. Null si es el euro.</summary>
    public ImportesFactura? CambiaEnDivisa { get; init; }

    /// <summary>En una por impago, lo que debía el cliente (con sus impuestos y en su moneda) cuyo IVA se recupera. En negativo si se vuelve a repercutir.</summary>
    public decimal? Credito { get; init; }

    public static FacturaRectificada De(Factura factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return new FacturaRectificada(factura.Id, factura.NumeroCompleto, factura.FechaEmision, factura.FechaDevengo, factura.ClienteNombre, factura.ClienteNif, factura.Importes, factura.ImportesDivisa);
    }
}

/// <summary>Lo que corrige una línea de una rectificativa.</summary>
/// <param name="FacturaId">De qué factura. Null si es de todas las que corrige: un descuento por lo que suman.</param>
/// <param name="LineaId">Cuál de sus líneas. Null si no estaba en ella.</param>
public sealed record LineaRectificada(Guid? FacturaId, Guid? LineaId);

/// <summary>Por qué se rectifica.</summary>
/// <param name="Motivo">La explicación, si hace falta más que la causa.</param>
/// <param name="Tipo">La clave con la que se declara. Null = la que le toca a la causa.</param>
public sealed record DatosRectificacion(string? Motivo, CausaRectificacion Causa = CausaRectificacion.Otra, TipoRectificativa? Tipo = null);

/// <summary>Lo que la ley dice de cada causa.</summary>
public static class ReglasRectificacion
{
    /// <summary>Pasado este plazo desde que se devengó el impuesto ya no se puede rectificar (LIVA art. 89.Uno, Reglamento de facturación art. 15.3).</summary>
    public const int AniosParaRectificar = 4;

    /// <summary>Es una factura simplificada, o corrige a una: se rectifica con la clave R5.</summary>
    public static bool EsDeTicket(Factura factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return factura.CodigoTipo is "F2" or nameof(TipoRectificativa.R5);
    }

    /// <summary>La clave que le toca a una causa.</summary>
    /// <param name="deTicket">Corrige una factura simplificada: siempre R5.</param>
    public static TipoRectificativa TipoDe(CausaRectificacion causa, bool deTicket) => causa == CausaRectificacion.Concurso ? TipoRectificativa.R2
        : causa == CausaRectificacion.Impago ? TipoRectificativa.R3
        : deTicket ? TipoRectificativa.R5 : ModificaLaBase(causa) ? TipoRectificativa.R1 : TipoRectificativa.R4;

    /// <summary>
    /// Es de las que modifican la base (LIVA art. 80) o un error de derecho: la diferencia va siempre en la declaración del periodo en que se rectifica. En las
    /// demás, si sube la cuota, va en la del periodo de la original (art. 89.Cinco).
    /// </summary>
    public static bool ModificaLaBase(CausaRectificacion causa) => causa is CausaRectificacion.DevolucionMercancia or CausaRectificacion.DevolucionEnvases
        or CausaRectificacion.DescuentoPosterior or CausaRectificacion.CambioDePrecio or CausaRectificacion.OperacionSinEfecto or CausaRectificacion.ErrorIva
        || EsDeImpago(causa);

    /// <summary>Es de las que recuperan el IVA de lo que el cliente no paga: la venta sigue como estaba y él sigue debiendo la base.</summary>
    public static bool EsDeImpago(CausaRectificacion? causa) => causa is CausaRectificacion.Concurso or CausaRectificacion.Impago;

    public static string Nombre(CausaRectificacion causa) => causa switch
    {
        CausaRectificacion.DevolucionMercancia => "Devolución de mercancía",
        CausaRectificacion.DevolucionEnvases => "Devolución de envases",
        CausaRectificacion.DescuentoPosterior => "Descuento posterior a la venta",
        CausaRectificacion.CambioDePrecio => "Cambio de precio acordado después de la venta",
        CausaRectificacion.OperacionSinEfecto => "La venta queda sin efecto",
        CausaRectificacion.ErrorIva => "Tipo o régimen de IVA mal aplicado",
        CausaRectificacion.ErrorDatosCliente => "Datos del cliente equivocados",
        CausaRectificacion.ErrorImporte => "Cantidad, precio o descuento equivocados",
        CausaRectificacion.Concurso => "Cliente en concurso de acreedores (artículo 80.Tres de la Ley del IVA)",
        CausaRectificacion.Impago => "Crédito incobrable (artículo 80.Cuatro de la Ley del IVA)",
        _ => "Otra causa",
    };

    /// <summary>Null si se puede corregir esa factura: tiene que valer y no ser ya una corrección por diferencias, que solo dice lo que cambió de otra.</summary>
    public static Error? SePuedeCorregir(Factura factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return factura switch
        {
            { Estado: not EstadoFactura.Emitida } => Error.Conflicto("factura.no_rectificable", "Solo una factura emitida puede rectificarse."),
            { EsCanje: true } => Error.Conflicto("rectificativa.de_canje",
                $"La {factura.NumeroCompleto} se hizo a cambio de {(factura.Canjeados.Count == 1 ? $"{factura.Canjeados[0].Numero}: corrige ese ticket" : "varios tickets: corrige el que esté mal")} y saldrá también la factura con lo que cambia. Si lo que está mal son los datos del cliente, anúlala y haz otra."),
            { EsDeImpago: true } => Error.Conflicto("rectificativa.de_impago",
                $"La {factura.NumeroCompleto} no corrige la venta, solo recupera su IVA: si ya no procede, vuelve a repercutirlo desde «IVA de impagados»."),
            { MetodoRectificacion: MetodoRectificacion.Diferencias } => Error.Conflicto("rectificativa.es_diferencia",
                $"La {factura.NumeroCompleto} solo lleva lo que cambia de {(factura.Rectificadas.Count == 1 ? $"la {factura.Rectificadas[0].Numero}: corrige esa" : "otras: corrige esas")}."),
            _ => null,
        };
    }

    /// <summary>Null si una sola rectificativa por diferencias puede corregirlas todas: del mismo cliente, en la misma moneda y con la misma retención.</summary>
    public static Error? SePuedenCorregirJuntas(IReadOnlyList<Factura> facturas)
    {
        ArgumentNullException.ThrowIfNull(facturas);
        if (facturas.Count == 0)
        {
            return Error.Validacion("rectificativa.sin_facturas", "Di qué factura se corrige.");
        }

        if (facturas.Select(SePuedeCorregir).FirstOrDefault(e => e is not null) is { } noSePuede)
        {
            return noSePuede;
        }

        var primera = facturas[0];
        if (facturas.Count == 1)
        {
            return null;
        }

        if (primera.ClienteId is null || facturas.Any(f => f.ClienteId != primera.ClienteId))
        {
            return Error.Validacion("rectificativa.varios_clientes", "Una rectificativa solo puede corregir varias facturas si son del mismo cliente.");
        }

        if (facturas.Any(f => f.Divisa != primera.Divisa || f.Cambio != primera.Cambio))
        {
            return Error.Validacion("rectificativa.varias_monedas", "Las facturas están en monedas o con cambios distintos: corrígelas por separado.");
        }

        if (facturas.Any(f => f.PorcentajeIrpf != primera.PorcentajeIrpf))
        {
            return Error.Validacion("rectificativa.varias_retenciones", "Las facturas llevan retenciones distintas: corrígelas por separado.");
        }

        return facturas.Any(f => EsDeTicket(f) != EsDeTicket(primera))
            ? Error.Validacion("rectificativa.tickets_y_facturas", "Los tickets se corrigen aparte de las demás facturas.")
            : null;
    }

    /// <summary>Null si los datos valen.</summary>
    internal static Error? Comprobar(DatosRectificacion datos, bool deTicket)
    {
        if (!Enum.IsDefined(datos.Causa))
        {
            return Error.Validacion("rectificativa.causa_no_valida", "La causa de la rectificación no es válida.");
        }

        if (EsDeImpago(datos.Causa))
        {
            return Error.Validacion("rectificativa.de_impago", "El IVA de lo que el cliente no paga se recupera desde «IVA de impagados»: la venta no cambia.");
        }

        if (datos.Causa == CausaRectificacion.Otra && string.IsNullOrWhiteSpace(datos.Motivo))
        {
            return Error.Validacion("rectificativa.sin_motivo", "Di por qué se rectifica la factura.");
        }

        if (MotivoLargo(datos.Motivo) is { } largo)
        {
            return largo;
        }

        return datos.Tipo switch
        {
            null => null,
            TipoRectificativa.R5 when !deTicket => Error.Validacion("rectificativa.tipo_no_valido", "La clave R5 es solo para corregir facturas simplificadas."),
            not TipoRectificativa.R5 when deTicket => Error.Validacion("rectificativa.tipo_no_valido", "Una factura simplificada se corrige siempre con la clave R5."),
            TipoRectificativa.R2 or TipoRectificativa.R3 => Error.Validacion("rectificativa.tipo_no_valido",
                "Las claves R2 y R3 son para recuperar el IVA de lo que el cliente no paga, y no corrigen la venta."),
            { } tipo when !Enum.IsDefined(tipo) => Error.Validacion("rectificativa.tipo_no_valido", "La clave de la rectificativa no es válida."),
            _ => null,
        };
    }

    internal static Error? MotivoLargo(string? motivo) => motivo?.Trim().Length > Factura.LongitudMaximaMotivoRectificacion
        ? Error.Validacion("rectificativa.motivo_largo", $"La explicación no puede pasar de {Factura.LongitudMaximaMotivoRectificacion} caracteres.") : null;
}
