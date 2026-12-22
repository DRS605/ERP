using System.Globalization;

namespace AlxorCore.Api.Comun;

/// <summary>Cuerpo de una importación CSV: el contenido y si es solo previsualización.</summary>
public sealed record ImportarCsvPeticion(string Contenido, bool Previsualizar = true);

/// <summary>Utilidades de conversión de valores CSV (números, IVA, tipo de producto).</summary>
public static class ImportacionCsv
{
    /// <summary>La caducidad de una fila; null si no la trae. False si trae algo que no es una fecha.</summary>
    public static bool TryCaducidad(LectorCsv.FilaCsv fila, out DateOnly? caducidad)
    {
        ArgumentNullException.ThrowIfNull(fila);
        var texto = fila.Campo("caducidad", "fecha caducidad", "fecha de caducidad", "consumo preferente", "f. caducidad");
        caducidad = LectorExcel.FechaDeSerie(texto);
        return texto is null || caducidad is not null;
    }

    /// <summary>El lote o número de serie de una fila; null si no lo trae.</summary>
    public static string? Lote(LectorCsv.FilaCsv fila)
    {
        ArgumentNullException.ThrowIfNull(fila);
        var lote = fila.Campo("lote", "nº lote", "numero de lote", "nº serie", "numero de serie", "serie");
        return string.IsNullOrWhiteSpace(lote) ? null : lote.Trim();
    }

    /// <summary>Interpreta un número admitiendo coma o punto decimal y símbolos como € o %.</summary>
    public static decimal Numero(string? valor, decimal porDefecto = 0m) => TryNumero(valor, out var n) ? n : porDefecto;

    /// <summary>Como <see cref="Numero"/>, pero dice si el texto es un número.</summary>
    public static bool TryNumero(string? valor, out decimal numero)
    {
        numero = 0m;
        if (string.IsNullOrWhiteSpace(valor))
        {
            return false;
        }

        var limpio = valor.Replace("€", string.Empty, StringComparison.Ordinal)
            .Replace("%", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal) // espacio duro
            .Trim();
        if (limpio.Length == 0)
        {
            return false;
        }

        // Normaliza coma/punto admitiendo ambas convenciones (español «1.234,56» e invariante «1234.56»,
        // como la que guarda Excel en las celdas numéricas: siempre punto decimal). Importante: NO se puede
        // suponer que el punto es siempre separador de millares, o un coste de 0.80 € se leería como 80.
        var puntos = limpio.Count(c => c == '.');
        var comas = limpio.Count(c => c == ',');
        if (puntos > 0 && comas > 0)
        {
            // Mixto: el último separador que aparece es el decimal; el otro, de millares.
            if (limpio.LastIndexOf(',') > limpio.LastIndexOf('.'))
            {
                limpio = limpio.Replace(".", string.Empty, StringComparison.Ordinal).Replace(",", ".", StringComparison.Ordinal);
            }
            else
            {
                limpio = limpio.Replace(",", string.Empty, StringComparison.Ordinal);
            }
        }
        else if (comas > 0)
        {
            // Una sola coma → decimal; varias → separadores de millares.
            limpio = comas == 1
                ? limpio.Replace(",", ".", StringComparison.Ordinal)
                : limpio.Replace(",", string.Empty, StringComparison.Ordinal);
        }
        else if (puntos > 1)
        {
            // Varios puntos → separadores de millares (p. ej. «1.234.567»).
            limpio = limpio.Replace(".", string.Empty, StringComparison.Ordinal);
        }
        // Un solo punto se deja como decimal invariante (p. ej. «0.80», «1234.56»).

        return decimal.TryParse(limpio, NumberStyles.Any, CultureInfo.InvariantCulture, out numero);
    }

    /// <summary>Casilla de sí/no: «sí», «si», «s», «x», «1», «yes», «true» cuentan como sí.</summary>
    public static bool Si(string? valor) =>
        valor?.Trim().ToUpperInvariant() is "SÍ" or "SI" or "S" or "X" or "1" or "YES" or "Y" or "TRUE" or "VERDADERO";

    /// <summary>Condición de portes: «pagados» o «debidos» (basta el principio); lo demás, sin indicar.</summary>
    public static Nucleo.Comun.CondicionPortes Portes(string? valor)
    {
        var v = valor?.Trim().ToUpperInvariant() ?? string.Empty;
        return v.StartsWith("PAG", StringComparison.Ordinal) ? Nucleo.Comun.CondicionPortes.Pagados
            : v.StartsWith("DEB", StringComparison.Ordinal) ? Nucleo.Comun.CondicionPortes.Debidos
            : Nucleo.Comun.CondicionPortes.NoAplica;
    }

    /// <summary>
    /// Régimen de IVA del cliente: vacío o «general»; «intracomunitario»/«UE»; «exportación»; «exento»;
    /// «ISP»/«inversión del sujeto pasivo» (basta el principio, sin importar tildes). Un valor que no
    /// encaja devuelve un régimen inexistente para que la fila se rechace con el motivo.
    /// </summary>
    public static Terceros.Dominio.RegimenIvaCliente RegimenIva(string? valor)
    {
        var v = LectorCsv.Normalizar(valor ?? string.Empty).ToUpperInvariant();
        return v.Length == 0 || v.StartsWith("GEN", StringComparison.Ordinal) ? Terceros.Dominio.RegimenIvaCliente.General
            : v.StartsWith("INTRA", StringComparison.Ordinal) || v == "UE" ? Terceros.Dominio.RegimenIvaCliente.Intracomunitario
            : v.StartsWith("EXPORT", StringComparison.Ordinal) ? Terceros.Dominio.RegimenIvaCliente.Exportacion
            : v.StartsWith("EXENT", StringComparison.Ordinal) ? Terceros.Dominio.RegimenIvaCliente.Exento
            : v == "ISP" || v.StartsWith("INVERSION", StringComparison.Ordinal) ? Terceros.Dominio.RegimenIvaCliente.InversionSujetoPasivo
            : (Terceros.Dominio.RegimenIvaCliente)(-1);
    }

    /// <summary>
    /// Régimen de IVA del proveedor: vacío o «general»; «intracomunitario»/«UE»; «importación»; «exento»;
    /// «ISP»/«inversión del sujeto pasivo»; «REAGP»/«agricultura» (basta el principio, sin importar tildes).
    /// Un valor que no encaja devuelve un régimen inexistente para que la fila se rechace con el motivo.
    /// </summary>
    public static Terceros.Dominio.RegimenIvaProveedor RegimenIvaProveedor(string? valor)
    {
        var v = LectorCsv.Normalizar(valor ?? string.Empty).ToUpperInvariant();
        return v.Length == 0 || v.StartsWith("GEN", StringComparison.Ordinal) ? Terceros.Dominio.RegimenIvaProveedor.General
            : v.StartsWith("INTRA", StringComparison.Ordinal) || v == "UE" ? Terceros.Dominio.RegimenIvaProveedor.Intracomunitario
            : v.StartsWith("IMPORT", StringComparison.Ordinal) ? Terceros.Dominio.RegimenIvaProveedor.Importacion
            : v.StartsWith("EXENT", StringComparison.Ordinal) ? Terceros.Dominio.RegimenIvaProveedor.Exento
            : v == "ISP" || v.StartsWith("INVERSION", StringComparison.Ordinal) ? Terceros.Dominio.RegimenIvaProveedor.InversionSujetoPasivo
            : v.StartsWith("REAGP", StringComparison.Ordinal) || v.StartsWith("AGRIC", StringComparison.Ordinal) ? Terceros.Dominio.RegimenIvaProveedor.Agricultura
            : (Terceros.Dominio.RegimenIvaProveedor)(-1);
    }

    /// <summary>
    /// Tipo de acreedor: «servicios», «profesional», «arrendador»/«alquiler», «suministros»,
    /// «transportista»/«transporte», «comisionista»/«agente», «aseguradora»/«seguros», «financiera»/«banco»,
    /// «administración» (basta el principio, sin importar tildes). Vacío = sin tipo; un valor que no encaja
    /// devuelve un tipo inexistente para que la fila se rechace con el motivo.
    /// </summary>
    public static Terceros.Dominio.TipoAcreedor? TipoAcreedor(string? valor)
    {
        var v = LectorCsv.Normalizar(valor ?? string.Empty).ToUpperInvariant();
        if (v.Length == 0)
        {
            return null;
        }

        return v.StartsWith("SERVIC", StringComparison.Ordinal) ? Terceros.Dominio.TipoAcreedor.Servicios
            : v.StartsWith("PROFES", StringComparison.Ordinal) ? Terceros.Dominio.TipoAcreedor.Profesional
            : v.StartsWith("ARREND", StringComparison.Ordinal) || v.StartsWith("ALQUIL", StringComparison.Ordinal) ? Terceros.Dominio.TipoAcreedor.Arrendador
            : v.StartsWith("SUMINIS", StringComparison.Ordinal) ? Terceros.Dominio.TipoAcreedor.Suministros
            : v.StartsWith("TRANSPOR", StringComparison.Ordinal) ? Terceros.Dominio.TipoAcreedor.Transportista
            : v.StartsWith("COMISION", StringComparison.Ordinal) || v.StartsWith("AGENTE", StringComparison.Ordinal) ? Terceros.Dominio.TipoAcreedor.Comisionista
            : v.StartsWith("ASEGUR", StringComparison.Ordinal) || v.StartsWith("SEGURO", StringComparison.Ordinal) ? Terceros.Dominio.TipoAcreedor.Aseguradora
            : v.StartsWith("FINANC", StringComparison.Ordinal) || v.StartsWith("BANC", StringComparison.Ordinal) ? Terceros.Dominio.TipoAcreedor.Financiera
            : v.StartsWith("ADMINIS", StringComparison.Ordinal) ? Terceros.Dominio.TipoAcreedor.Administracion
            : (Terceros.Dominio.TipoAcreedor)(-1);
    }

    /// <summary>
    /// Normaliza un valor de IVA (21, "21%", "IVA21") al código del catálogo de la empresa. Un porcentaje sin tipo en el
    /// catálogo se devuelve como «IVA» y el número: al validarlo dará el error de tipo desconocido con ese código.
    /// </summary>
    public static string? CodigoIva(string? valor, AlxorCore.Catalogo.Aplicacion.CatalogoIva catalogo)
    {
        ArgumentNullException.ThrowIfNull(catalogo);
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var v = valor.Trim().ToUpperInvariant().Replace(" ", string.Empty, StringComparison.Ordinal).Replace("%", string.Empty, StringComparison.Ordinal);
        if (v.StartsWith("IVA", StringComparison.Ordinal))
        {
            return v;
        }

        // «Exento» es el IVA0; otro código del catálogo que no es un porcentaje (INTRA, ISP, REAGP12,
        // NOSUJETO…) se respeta tal cual.
        if (v.StartsWith("EXENT", StringComparison.Ordinal))
        {
            return catalogo.PorPorcentaje(0m) ?? "IVA0";
        }

        if (v.Any(char.IsAsciiLetter))
        {
            return v;
        }

        var porcentaje = Numero(v);
        return catalogo.PorPorcentaje(porcentaje) ?? "IVA" + porcentaje.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
    }
}
