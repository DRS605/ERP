using System.Globalization;
using System.Text.RegularExpressions;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Recepcion.Dominio;

namespace AlxorCore.Recepcion.Aplicacion.Lectura;

/// <summary>
/// Lee los datos de una factura del texto de su PDF. El número, las fechas y el total se buscan por sus rótulos; las bases y las cuotas, por cálculo: son los importes del documento que cumplen
/// base × tipo = cuota y que, sumados, dan el total. Lo que no cumple no se propone.
/// </summary>
public static partial class LectorFacturaPdf
{
    /// <summary>Los tipos, por el orden en que se prueban: los de IVA, los de IGIC y los que hubo o hay en pocos casos. Con todos a la vez, una suma sale por casualidad.</summary>
    private static readonly decimal[][] Tipos = [[21m, 10m, 4m], [7m, 3m, 9.5m, 15m, 5m, 20m], [21m, 10m, 4m, 5m, 7.5m, 2m, 7m, 3m, 9.5m, 15m, 20m, 1m]];

    /// <summary>El recargo de equivalencia que acompaña a cada tipo.</summary>
    private static readonly Dictionary<decimal, decimal> Recargos = new() { [21m] = 5.2m, [10m] = 1.4m, [4m] = 0.5m };

    private static readonly decimal[] Retenciones = [15m, 7m, 19m, 1m, 2m, 24m, 9m, 35m];

    private static readonly string[] Meses = ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"];

    private static readonly string[] RotulosTotal =
        ["total factura", "total a pagar", "importe total", "total importe", "total eur", "total euros", "total €", "total (€)", "total con iva", "total iva incluido", "liquido a percibir", "total liquido", "importe a pagar", "total invoice", "invoice total", "amount due", "total amount", "total"];

    private static readonly string[] RotulosFecha = ["fecha factura", "fecha de factura", "fecha de la factura", "fecha de emision", "fecha emision", "fecha de expedicion", "fecha expedicion", "invoice date", "date of issue", "fecha", "date"];

    private static readonly string[] RotulosOperacion = ["fecha de operacion", "fecha operacion", "fecha de entrega", "fecha de la operacion"];

    private static readonly string[] RotulosVencimiento = ["fecha de vencimiento", "fecha vencimiento", "vencimiento", "vencimientos", "vto", "due date"];

    /// <param name="nifPropio">El de la empresa que la recibe: no es el de quien la expide.</param>
    public static FacturaLeida Leer(DocumentoPdf documento, string? nifPropio)
    {
        ArgumentNullException.ThrowIfNull(documento);
        var lineas = documento.Lineas;
        var texto = documento.Texto;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return new FacturaLeida { Formato = FormatoFactura.Ninguno };
        }

        var propio = SinPais(nifPropio);
        var aeat = documento.Enlaces.Append(texto).Select(QrDeLaAeat).FirstOrDefault(q => q is not null);
        var nifs = Nifs(texto).Where(n => SinPais(n) != propio).ToList();
        var importes = lineas.SelectMany(l => l.Trozos.SelectMany(t => Importes(t.Texto))).ToList();
        var rotulado = aeat?.Total ?? Total(lineas);
        var cuentas = Desglose(importes, rotulado);
        var rectificativa = Rectificativa().IsMatch(TextoPlano.SinAcentos(texto));
        var numero = aeat?.Numero ?? Numero(lineas);
        var nif = aeat?.Nif ?? nifs.FirstOrDefault();
        var (nombre, domicilio) = ExpedidorPdf.Leer(lineas, SinPais(nif), propio);
        return new FacturaLeida
        {
            Formato = FormatoFactura.Pdf,
            Nif = nif,
            Nombre = nombre,
            Domicilio = domicilio,
            Numero = numero,
            Fecha = aeat?.Fecha ?? FechaDe(lineas, RotulosFecha, [.. RotulosOperacion, .. RotulosVencimiento]) ?? Fechas(texto).Select(f => (DateOnly?)f).FirstOrDefault(),
            FechaOperacion = FechaDe(lineas, RotulosOperacion, []),
            Divisa = DivisaDe(texto),
            Base = cuentas?.Impuestos.Sum(i => i.Base),
            Total = cuentas?.Total ?? rotulado,
            PorcentajeRetencion = cuentas is { Retencion: not 0m } ? cuentas.PorcentajeRetencion : null,
            Retencion = cuentas is { Retencion: not 0m } ? cuentas.Retencion : null,
            Rectificativa = rectificativa,
            Iban = Iban(texto),
            Impuestos = cuentas?.Impuestos ?? [],
            Vencimientos = (cuentas?.Total ?? rotulado) is { } total && FechaDe(lineas, RotulosVencimiento, []) is { } vence ? [new VencimientoLeido(vence, total, Iban(texto))] : [],
        };
    }

    /// <summary>Todos los NIF válidos del texto, en su orden y sin repetir: también los de otros países de la Unión.</summary>
    public static IReadOnlyList<string> Nifs(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        return NifEspanol().Matches(texto.ToUpperInvariant()).Select(m => Nif.Compactar(m.Value)).Where(n => Nif.Crear(SinPais(n)).EsCorrecto).Select(n => SinPais(n)!)
            .Concat(NifIva().Matches(texto.ToUpperInvariant()).Select(m => Nif.Compactar(m.Value)).Where(n => PaisesUe.Contiene(n[..2]) && n.Skip(2).Count(char.IsDigit) >= 7))
            .Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>Los importes de un texto, escritos a la española («1.234,56») o a la inglesa («1,234.56»): siempre con dos decimales.</summary>
    public static IEnumerable<decimal> Importes(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        foreach (Match m in Importe().Matches(texto))
        {
            var (entera, decimales) = (m.Groups["e"].Value, m.Groups["d"].Value);
            if (decimal.TryParse($"{string.Concat(entera.Where(char.IsDigit))}.{decimales}", NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n))
            {
                yield return m.Groups["s"].Success || m.Groups["f"].Success ? -n : n;
            }
        }
    }

    /// <summary>Las fechas de un texto: «26/12/2026», «26-12-26», «2026-12-26», «26 de diciembre de 2026».</summary>
    public static IEnumerable<DateOnly> Fechas(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        foreach (Match m in Fecha().Matches(TextoPlano.SinAcentos(texto)))
        {
            var mes = m.Groups["mm"].Success ? Array.FindIndex(Meses, x => x.StartsWith(m.Groups["mm"].Value[..3], StringComparison.OrdinalIgnoreCase)) + 1
                : int.Parse(m.Groups[m.Groups["a1"].Success ? "m1" : "m2"].Value, CultureInfo.InvariantCulture);
            var (dia, anio) = m.Groups["a1"].Success ? (m.Groups["d1"].Value, m.Groups["a1"].Value) : m.Groups["mm"].Success ? (m.Groups["d3"].Value, m.Groups["a3"].Value) : (m.Groups["d2"].Value, m.Groups["a2"].Value);
            var (d, a) = (int.Parse(dia, CultureInfo.InvariantCulture), int.Parse(anio, CultureInfo.InvariantCulture));
            a += a < 100 ? 2000 : 0;
            if (mes is >= 1 and <= 12 && a is >= 2000 and <= 2100 && d >= 1 && d <= DateTime.DaysInMonth(a, mes))
            {
                yield return new DateOnly(a, mes, d);
            }
        }
    }

    // ---- El desglose

    internal sealed record Cuentas(IReadOnlyList<ImpuestoLeido> Impuestos, decimal Retencion, decimal PorcentajeRetencion, decimal Total);

    private readonly record struct Pareja(decimal Tipo, decimal Base, decimal Cuota, decimal Recargo);

    /// <summary>
    /// Las bases y cuotas del documento que suman su total. Primero con un solo tipo; si no, con dos y con tres. Sin un total rotulado, el mayor que cumpla con un solo tipo.
    /// </summary>
    internal static Cuentas? Desglose(IReadOnlyList<decimal> importes, decimal? total)
    {
        var veces = importes.Select(Math.Abs).Where(i => i > 0m).GroupBy(i => i).ToDictionary(g => g.Key, g => g.Count());
        var negativo = total < 0m || (total is null && importes.Count > 0 && importes.Count(i => i < 0m) > importes.Count / 2);
        if (veces.Count is 0 or > 2000)
        {
            return null;
        }

        foreach (var tipos in Tipos)
        {
            if (ConTipos(tipos, veces, total, negativo) is { } cuentas)
            {
                return cuentas;
            }
        }

        // Sin impuestos: una sola base, con retención.
        foreach (var r in total is null ? [] : Retenciones)
        {
            foreach (var b in veces.Keys.Where(b => b > Math.Abs(total!.Value) && Math.Abs(b - Redondeo.Dos(b * r / 100m) - Math.Abs(total.Value)) <= 0.01m && veces.ContainsKey(Redondeo.Dos(b * r / 100m))))
            {
                return Con([new Pareja(0m, b, 0m, 0m)], Redondeo.Dos(b * r / 100m), r, Math.Abs(total!.Value), negativo);
            }
        }

        return null;
    }

    private static Cuentas Con(IReadOnlyList<Pareja> grupo, decimal retencion, decimal porcentaje, decimal suma, bool negativo)
    {
        var signo = negativo ? -1m : 1m;
        return new Cuentas(grupo.Select(p => new ImpuestoLeido(p.Tipo, signo * p.Base, signo * p.Cuota, signo * p.Recargo)).ToList(), signo * retencion, porcentaje, signo * suma);
    }

    private static Cuentas? ConTipos(decimal[] tipos, Dictionary<decimal, int> veces, decimal? total, bool negativo)
    {
        var positivos = veces.Keys;
        var parejas = positivos.SelectMany(b => tipos.Select(t => (Base: b, Tipo: t, Cuota: Redondeo.Dos(b * t / 100m))))
            .SelectMany(x => new[] { x.Cuota, x.Cuota + 0.01m, x.Cuota - 0.01m }.Where(c => c > 0m && positivos.Contains(c)).Take(1).SelectMany(c =>
            {
                var recargo = Recargos.TryGetValue(x.Tipo, out var r) ? Redondeo.Dos(x.Base * r / 100m) : 0m;
                return recargo > 0m && positivos.Contains(recargo) ? new[] { new Pareja(x.Tipo, x.Base, c, 0m), new Pareja(x.Tipo, x.Base, c, recargo) } : [new Pareja(x.Tipo, x.Base, c, 0m)];
            }))
            .OrderByDescending(p => p.Base).Take(60).ToList();
        if (total is not { } escrito)
        {
            var mejor = parejas.Where(p => positivos.Contains(p.Base + p.Cuota + p.Recargo)).Select(p => (Pareja?)p).FirstOrDefault();
            return mejor is { } unica ? Con([unica], 0m, 0m, unica.Base + unica.Cuota + unica.Recargo, negativo) : null;
        }

        var objetivo = Math.Abs(escrito);
        var grupos = Grupos(parejas).Where(CadaUnaLaSuya).ToList();
        foreach (var grupo in grupos)
        {
            var (suma, bases) = (grupo.Sum(p => p.Base + p.Cuota + p.Recargo), grupo.Sum(p => p.Base));
            if (Math.Abs(suma - objetivo) <= 0.01m)
            {
                return Con(grupo, 0m, 0m, objetivo, negativo);
            }

            // Con retención, se paga menos.
            foreach (var r in Retenciones)
            {
                var retenido = Redondeo.Dos(bases * r / 100m);
                if (positivos.Contains(retenido) && Math.Abs(suma - retenido - objetivo) <= 0.01m)
                {
                    return Con(grupo, retenido, r, objetivo, negativo);
                }
            }
        }

        // O una parte está exenta.
        foreach (var grupo in grupos.Where(g => g.Length < 3))
        {
            var exento = objetivo - grupo.Sum(p => p.Base + p.Cuota + p.Recargo);
            if (exento > 0.05m && veces.ContainsKey(exento))
            {
                return Con([.. grupo, new Pareja(0m, exento, 0m, 0m)], 0m, 0m, objetivo, negativo);
            }
        }

        return null;

        // Dos bases distintas no comparten una misma cuota si el documento solo la escribe una vez.
        bool CadaUnaLaSuya(Pareja[] grupo) => grupo.Length == 1 || grupo.GroupBy(p => p.Cuota).All(g => g.Count() <= veces[g.Key]);
    }

    /// <summary>De una pareja, de dos y de tres, cada una de un tipo distinto.</summary>
    private static IEnumerable<Pareja[]> Grupos(List<Pareja> parejas)
    {
        foreach (var a in parejas)
        {
            yield return [a];
        }

        for (var i = 0; i < parejas.Count; i++)
        {
            for (var j = i + 1; j < parejas.Count; j++)
            {
                if (parejas[i].Tipo != parejas[j].Tipo)
                {
                    yield return [parejas[i], parejas[j]];
                }
            }
        }

        for (var i = 0; i < parejas.Count; i++)
        {
            for (var j = i + 1; j < parejas.Count; j++)
            {
                for (var k = j + 1; k < parejas.Count; k++)
                {
                    if (parejas[i].Tipo != parejas[j].Tipo && parejas[j].Tipo != parejas[k].Tipo && parejas[i].Tipo != parejas[k].Tipo)
                    {
                        yield return [parejas[i], parejas[j], parejas[k]];
                    }
                }
            }
        }
    }

    // ---- Los rótulos

    /// <summary>El valor de un rótulo: detrás de él, en el texto siguiente de su línea o debajo, en la misma columna.</summary>
    private static IEnumerable<string> Valores(IReadOnlyList<LineaPdf> lineas, IReadOnlyList<string> rotulos, IReadOnlyList<string> salvo)
    {
        foreach (var rotulo in rotulos)
        {
            for (var i = 0; i < lineas.Count; i++)
            {
                var trozos = lineas[i].Trozos;
                for (var j = 0; j < trozos.Count; j++)
                {
                    var plano = Plano(trozos[j].Texto);
                    if (Posicion(plano, rotulo) is not (>= 0 and var en) || salvo.Any(s => Posicion(plano, s) >= 0))
                    {
                        continue;
                    }

                    var detras = trozos[j].Texto[Math.Min(trozos[j].Texto.Length, en + rotulo.Length)..].TrimStart(' ', ':', '.', '-', 'º', 'ª', '°', '#', '\t');
                    if (detras.Length > 0)
                    {
                        yield return detras;
                    }

                    if (j + 1 < trozos.Count)
                    {
                        yield return trozos[j + 1].Texto;
                    }

                    for (var k = i + 1; k < Math.Min(lineas.Count, i + 3); k++)
                    {
                        foreach (var debajo in lineas[k].Trozos.Where(t => t.Izquierda < trozos[j].Derecha && t.Derecha > trozos[j].Izquierda))
                        {
                            yield return debajo.Texto;
                        }
                    }
                }
            }
        }
    }

    /// <summary>Dónde está un rótulo, como palabra entera.</summary>
    private static int Posicion(string plano, string rotulo)
    {
        for (var en = plano.IndexOf(rotulo, StringComparison.Ordinal); en >= 0; en = plano.IndexOf(rotulo, en + 1, StringComparison.Ordinal))
        {
            if ((en == 0 || !char.IsLetterOrDigit(plano[en - 1])) && (en + rotulo.Length >= plano.Length || !char.IsLetterOrDigit(plano[en + rotulo.Length]) || !char.IsLetterOrDigit(rotulo[^1])))
            {
                return en;
            }
        }

        return -1;
    }

    /// <summary>Sin acentos y en minúsculas, con la misma longitud.</summary>
#pragma warning disable CA1308 // Para comparar con los rótulos.
    private static string Plano(string texto) => TextoPlano.SinAcentos(texto) is var t && t.Length == texto.Length ? t.ToLowerInvariant() : texto.ToLowerInvariant();
#pragma warning restore CA1308

    private static DateOnly? FechaDe(IReadOnlyList<LineaPdf> lineas, IReadOnlyList<string> rotulos, IReadOnlyList<string> salvo) =>
        Valores(lineas, rotulos, salvo).SelectMany(v => Fechas(v).Take(1)).Select(f => (DateOnly?)f).FirstOrDefault();

    /// <summary>El último de su rótulo: antes puede haber totales de página o de cada parte.</summary>
    private static decimal? Total(IReadOnlyList<LineaPdf> lineas)
    {
        foreach (var rotulo in RotulosTotal)
        {
            var valores = Valores(lineas, [rotulo], ["subtotal", "total base", "total iva", "total cuota", "base imponible", "total bruto", "total neto"]).Select(v => Importes(v).Select(i => (decimal?)i).LastOrDefault()).Where(i => i is not null and not 0m).ToList();
            if (valores.Count > 0)
            {
                // El general es, además, el mayor de los suyos.
                return valores.MaxBy(v => Math.Abs(v!.Value));
            }
        }

        return null;
    }

    private static string? Numero(IReadOnlyList<LineaPdf> lineas)
    {
        foreach (var linea in lineas)
        {
            if (RotuloNumero().Match(linea.Texto) is { Success: true } m && EsNumero(m.Groups["n"].Value) is { } numero)
            {
                return numero;
            }
        }

        string[] rotulos = ["numero de factura", "numero factura", "num. factura", "num factura", "n. factura", "n factura", "no factura", "nº factura", "nº de factura", "n.º factura", "n.º de factura", "n° factura", "factura nº", "factura n.º", "factura no", "factura num", "nº fra", "fra. nº", "invoice number", "invoice no", "invoice #", "numero", "factura", "invoice"];
        return Valores(lineas, rotulos, ["fecha", "total", "vencimiento"]).Select(v => EsNumero(v.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty)).FirstOrDefault(n => n is not null);
    }

    /// <summary>Tiene alguna cifra y no es una fecha, un NIF ni un importe.</summary>
    private static string? EsNumero(string texto)
    {
        var limpio = texto.Trim(' ', ':', '.', ',', ';', '#', '(', ')');
        return limpio.Length is >= 1 and <= 30 && limpio.Any(char.IsDigit) && limpio.All(c => char.IsLetterOrDigit(c) || c is '-' or '/' or '.' or '_' or '\\') && !Fecha().IsMatch(limpio) && !Nif.Crear(SinPais(Nif.Compactar(limpio))).EsCorrecto
            && !Importe().IsMatch(limpio) ? limpio : null;
    }

    // ---- Datos sueltos

    private sealed record DatosQr(string? Nif, string? Numero, DateOnly? Fecha, decimal? Total);

    /// <summary>Lo que dice la dirección de comprobación de la AEAT, que llevan las facturas de VERI*FACTU en su código QR.</summary>
    private static DatosQr? QrDeLaAeat(string texto)
    {
        if (DireccionAeat().Match(texto) is not { Success: true } m)
        {
            return null;
        }

        var datos = m.Groups["q"].Value.Split('&').Select(p => p.Split('=', 2)).Where(p => p.Length == 2).GroupBy(p => p[0].ToLowerInvariant()).ToDictionary(g => g.Key, g => Uri.UnescapeDataString(g.First()[1].Replace('+', ' ')));
        return datos.TryGetValue("nif", out var nif) && datos.TryGetValue("numserie", out var numero)
            ? new DatosQr(nif, numero, DateOnly.TryParseExact(datos.GetValueOrDefault("fecha"), "dd-MM-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : null,
                decimal.TryParse(datos.GetValueOrDefault("importe"), NumberStyles.Float, CultureInfo.InvariantCulture, out var i) ? i : null)
            : null;
    }

    private static string DivisaDe(string texto) => texto.Contains('€', StringComparison.Ordinal) || Euros().IsMatch(texto) ? DivisasConocidas.Euro
        : CodigoDivisa().Match(texto) is { Success: true } m ? m.Value : texto.Contains('$', StringComparison.Ordinal) ? "USD" : texto.Contains('£', StringComparison.Ordinal) ? "GBP" : DivisasConocidas.Euro;

    private static string? Iban(string texto) => IbanEscrito().Matches(texto.ToUpperInvariant()).Select(m => Nif.Compactar(m.Value)).FirstOrDefault(CuentaIban.EsValido);

    /// <summary>Un NIF español, sin el «ES» del NIF-IVA.</summary>
    private static string? SinPais(string? nif) => nif is { Length: 11 } && nif.StartsWith("ES", StringComparison.OrdinalIgnoreCase) ? nif[2..] : nif;

    [GeneratedRegex(@"(?<![A-Z0-9])(?:ES[\s\-]?)?(?:[A-HJNP-SUVW][\s\-\.]?\d{2}[\s\-\.]?\d{3}[\s\-\.]?\d{2}[\s\-\.]?[0-9A-J]|\d{2}[\.\s]?\d{3}[\.\s]?\d{3}[\s\-]?[A-Z]|[XYZ][\s\-\.]?\d{1}[\.\s]?\d{3}[\.\s]?\d{3}[\s\-]?[A-Z])(?![A-Z0-9])")]
    private static partial Regex NifEspanol();

    [GeneratedRegex(@"(?<![A-Z0-9])(?!ES)[A-Z]{2}[\s\-]?[0-9A-Z]{8,12}(?![A-Z0-9])")]
    private static partial Regex NifIva();

    [GeneratedRegex(@"(?<![\d.,])(?<s>-\s?|−\s?)?(?:€\s?|\$\s?|£\s?)?(?<e>\d{1,3}(?:[.,\s\u00A0]\d{3})+|\d+)[.,](?<d>\d{2})(?![\d]|[.,]\d)(?<f>-)?")]
    private static partial Regex Importe();

    [GeneratedRegex(@"(?<!\d)(?:(?<a1>\d{4})[-/.](?<m1>\d{1,2})[-/.](?<d1>\d{1,2})|(?<d2>\d{1,2})[-/.](?<m2>\d{1,2})[-/.](?<a2>\d{4}|\d{2})|(?<d3>\d{1,2})(?:\s+de)?[\s\-/.]+(?<mm>ene|feb|mar|abr|may|jun|jul|ago|sep|oct|nov|dic)[a-z]*\.?(?:\s+de(?:l)?)?[\s\-/.]+(?<a3>\d{4}))(?!\d)", RegexOptions.IgnoreCase)]
    private static partial Regex Fecha();

    [GeneratedRegex(@"(?:factura|fra\.?|invoice)\s*(?:simplificada|rectificativa|electr[oó]nica)?\s*(?:n[ºo°\.]*|n[uú]m(?:ero)?\.?|number|no\.?|#)\s*[:.\-]?\s*(?<n>[A-Z0-9][A-Z0-9\-/._\\]{0,29})", RegexOptions.IgnoreCase)]
    private static partial Regex RotuloNumero();

    [GeneratedRegex(@"\b(factura rectificativa|factura de abono|nota de abono|nota de credito|credit note|abono n)", RegexOptions.IgnoreCase)]
    private static partial Regex Rectificativa();

    [GeneratedRegex(@"TIKE-CONT/ValidarQR(?:NoVerifactu)?\?(?<q>[^\s""']+)", RegexOptions.IgnoreCase)]
    private static partial Regex DireccionAeat();

    [GeneratedRegex(@"\b(EUR|euros?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Euros();

    [GeneratedRegex(@"\b(USD|GBP|CHF|MAD|PLN|SEK|DKK|NOK)\b")]
    private static partial Regex CodigoDivisa();

    [GeneratedRegex(@"(?<![A-Z0-9])[A-Z]{2}\d{2}(?:[\s\-]?[0-9A-Z]{4}){3,7}(?:[\s\-]?[0-9A-Z]{1,3})?(?![A-Z0-9])")]
    private static partial Regex IbanEscrito();
}
