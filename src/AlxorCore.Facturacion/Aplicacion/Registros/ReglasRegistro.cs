using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// Lo que comprueba la AEAT de un registro de alta además de su esquema («Validaciones y errores», versión 1.2.2). Se comprueba antes de expedir la factura:
/// un registro rechazado obliga a corregirla cuando ya la tiene el cliente.
/// </summary>
internal static class ReglasRegistro
{
    public const int MaximoDesgloses = 12;
    public const int LongitudMaximaNumero = 60;

    private const decimal LimiteSimplificada = 3_010m;

    /// <summary>El día en que entró en vigor la Orden HAC/1177/2024: la AEAT no admite facturas anteriores.</summary>
    private static readonly DateOnly Primera = new(2024, 10, 28);

    /// <summary>Tipos de IVA admitidos y entre qué días.</summary>
    private static readonly (decimal Tipo, DateOnly Desde, DateOnly Hasta)[] Tipos =
    [
        (0m, DateOnly.MinValue, DateOnly.MaxValue), (4m, DateOnly.MinValue, DateOnly.MaxValue), (10m, DateOnly.MinValue, DateOnly.MaxValue), (21m, DateOnly.MinValue, DateOnly.MaxValue),
        (5m, new(2022, 7, 1), new(2024, 9, 30)), (2m, new(2024, 10, 1), new(2024, 12, 31)), (7.5m, new(2024, 10, 1), new(2024, 12, 31)),
    ];

    /// <summary>Los recargos de equivalencia de cada tipo.</summary>
    private static readonly (decimal Tipo, decimal[] Recargos)[] Recargos =
        [(21m, [5.2m, 1.75m]), (10m, [1.4m]), (7.5m, [1m]), (5m, [0.5m, 0.62m]), (4m, [0.5m]), (2m, [0.26m]), (0m, [0m])];

    /// <summary>El primer motivo por el que la AEAT no lo admitiría. Null si no hay ninguno.</summary>
    public static Error? Comprobar(AltaRegistro a, DateOnly hoy)
    {
        ArgumentNullException.ThrowIfNull(a);
        return Numero(a.Factura.Numero) ?? Fechas(a, hoy) ?? Destinatario(a) ?? Desglose(a);
    }

    /// <summary>La AEAT solo admite en el número cifras, letras sin acento y algunos signos.</summary>
    public static Error? Numero(string numero) =>
        numero.Length is 0 or > LongitudMaximaNumero || numero.Any(c => c is < ' ' or > '~' or '"' or '\'' or '<' or '>' or '=')
            ? No("numero", $"El número «{numero}» no es válido para la AEAT: la serie solo puede tener letras sin acento, cifras y signos como / - . _") : null;

    private static Error? Fechas(AltaRegistro a, DateOnly hoy)
    {
        var fecha = a.Factura.Fecha;
        if (fecha > hoy)
        {
            return No("fecha_posterior", $"La AEAT no admite facturas con fecha posterior al día en curso ({fecha:dd/MM/yyyy}).");
        }

        if (fecha < Primera)
        {
            return No("fecha_anterior", $"La AEAT no admite facturas con fecha anterior al {Primera:dd/MM/yyyy}.");
        }

        if (a.FechaOperacion is not { } operacion)
        {
            return null;
        }

        return operacion > fecha && a.Desglose.All(d => d.ClaveRegimen is not ("14" or "15"))
                ? No("fecha_operacion", $"La fecha de operación ({operacion:dd/MM/yyyy}) no puede ser posterior a la de expedición ({fecha:dd/MM/yyyy}).")
            : operacion < hoy.AddYears(-20) ? No("fecha_operacion", $"La AEAT no admite operaciones de hace más de veinte años ({operacion:dd/MM/yyyy}).") : null;
    }

    private static Error? Destinatario(AltaRegistro a)
    {
        if (a.TipoFactura is "F2" or "R5")
        {
            return a is { TipoFactura: "F2", SinIdentificar: false } && a.ImporteTotal > LimiteSimplificada
                ? No("limite_simplificada", "Una factura simplificada no puede superar los 3.000 €: expide una factura completa.") : null;
        }

        if (a.Destinatario is not { } d)
        {
            return No("sin_destinatario", "Falta el NIF del destinatario.");
        }

        if (d.Nif is { } nif)
        {
            return Nif.Clasificar(nif) is null || nif.Length != 9 ? No("nif_destinatario", $"El NIF {nif}, de {d.Nombre}, no es válido.")
                : nif == a.Factura.Nif ? No("nif_emisor", $"El NIF {nif} es el de la empresa que expide la factura.") : null;
        }

        return a.TipoFactura == "R3" && d.TipoId != CorreccionDeRegistro.TipoNoCensado ? No("impago_extranjero", $"La recuperación del IVA de una factura impagada requiere que {d.Nombre} tenga NIF español.") : null;
    }

    private static Error? Desglose(AltaRegistro a)
    {
        if (a.Desglose.Count > MaximoDesgloses)
        {
            return No("desgloses", $"La AEAT admite {MaximoDesgloses} tipos y claves distintos en una factura, y esta tiene {a.Desglose.Count}: repártela en varias.");
        }

        var dia = a.FechaOperacion ?? a.Factura.Fecha;
        foreach (var d in a.Desglose)
        {
            if (Detalle(a, d, dia) is { } error)
            {
                return error;
            }
        }

        return null;
    }

    private static Error? Detalle(AltaRegistro a, DetalleDesglose d, DateOnly dia)
    {
        if (d.ClaveRegimen == "19" && d.Impuesto == "01" && d.Cuota is not null and not 0m)
        {
            return No("compensacion_agraria", "La compensación agraria se documenta en el recibo que expide el comprador, no en una factura de venta.");
        }

        if (d.Calificacion == "E5" && a.Destinatario?.TipoId != "02")
        {
            return No("nif_iva", "Una entrega intracomunitaria exenta requiere el NIF-IVA del cliente en otro Estado de la Unión.");
        }

        if (d.Calificacion == "S2" && a.TipoFactura is "F2" or "R5")
        {
            return No("inversion_sin_destinatario", "La inversión del sujeto pasivo requiere el NIF del cliente.");
        }

        if (d is { ClaveRegimen: "10" } && (a.TipoFactura != "F1" || a.Destinatario?.Nif is null))
        {
            return No("cobro_terceros", "Los cobros por cuenta de terceros (clave de régimen 10) se declaran con una factura completa a un cliente con NIF español.");
        }

        if (d is not { Impuesto: "01", Calificacion: "S1", Tipo: { } tipo })
        {
            return null;
        }

        if (!Tipos.Any(t => t.Tipo == tipo && t.Desde <= dia && dia <= t.Hasta))
        {
            return No("tipo_iva", $"La AEAT no admite el tipo de IVA del {tipo.EnEspanol()} % en una operación del {dia:dd/MM/yyyy}.");
        }

        return d.TipoRecargo is { } recargo && !Recargos.Any(r => r.Tipo == tipo && r.Recargos.Contains(recargo))
            ? No("recargo", $"La AEAT no admite un recargo de equivalencia del {recargo.EnEspanol()} % con el tipo de IVA del {tipo.EnEspanol()} %.") : null;
    }

    private static Error No(string codigo, string mensaje) => Error.Validacion($"verifactu.{codigo}", mensaje);
}
