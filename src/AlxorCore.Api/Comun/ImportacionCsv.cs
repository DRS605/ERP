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
    public static bool TryNumero(string? valor, out decimal numero) => Nucleo.Comun.NumeroEscrito.TryLeer(valor, out numero);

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

    /// <summary>Qué albaranes van juntos en la factura: «dirección», «pedido», «referencia» o «albarán» (basta que lo diga); vacío o «todo», todos.</summary>
    public static Terceros.Dominio.AgrupacionFactura AgrupacionFactura(string? valor)
    {
        var v = LectorCsv.Normalizar(valor ?? string.Empty).ToUpperInvariant();
        return v.Length == 0 || v.Contains("TODO", StringComparison.Ordinal) ? Terceros.Dominio.AgrupacionFactura.TodoJunto
            : v.Contains("DIRECCI", StringComparison.Ordinal) ? Terceros.Dominio.AgrupacionFactura.PorDireccion
            : v.Contains("PEDIDO", StringComparison.Ordinal) ? Terceros.Dominio.AgrupacionFactura.PorPedido
            : v.Contains("REFERENCIA", StringComparison.Ordinal) ? Terceros.Dominio.AgrupacionFactura.PorReferencia
            : v.Contains("ALBARAN", StringComparison.Ordinal) ? Terceros.Dominio.AgrupacionFactura.PorAlbaran
            : (Terceros.Dominio.AgrupacionFactura)(-1);
    }

    /// <summary>Cómo quiere los albaranes: «sí» o «uno por pedido»; «juntos» o «no»; vacío o «indiferente», le da igual.</summary>
    public static Terceros.Dominio.AgrupacionAlbaran AgrupacionAlbaran(string? valor)
    {
        var v = LectorCsv.Normalizar(valor ?? string.Empty).ToUpperInvariant();
        return v.Length == 0 || v.Contains("INDIFER", StringComparison.Ordinal) || v.Contains("IGUAL", StringComparison.Ordinal) ? Terceros.Dominio.AgrupacionAlbaran.Indiferente
            : v.Contains("PEDIDO", StringComparison.Ordinal) || Si(v) ? Terceros.Dominio.AgrupacionAlbaran.UnoPorPedido
            : v is "NO" or "N" || v.Contains("JUNT", StringComparison.Ordinal) ? Terceros.Dominio.AgrupacionAlbaran.Juntos
            : (Terceros.Dominio.AgrupacionAlbaran)(-1);
    }

    /// <summary>Cada cuánto se le factura: «mensual»/«mes», «quincenal», «semanal» o «diaria»; vacío, cada mes. Lo que no encaja hace que la fila se rechace.</summary>
    public static Terceros.Dominio.PeriodicidadFactura PeriodicidadFactura(string? valor)
    {
        var v = LectorCsv.Normalizar(valor ?? string.Empty).ToUpperInvariant();
        return v.Length == 0 || v.Contains("MES", StringComparison.Ordinal) || v.Contains("MENSUAL", StringComparison.Ordinal) ? Terceros.Dominio.PeriodicidadFactura.Mensual
            : v.Contains("QUINCEN", StringComparison.Ordinal) ? Terceros.Dominio.PeriodicidadFactura.Quincenal
            : v.Contains("SEMANA", StringComparison.Ordinal) ? Terceros.Dominio.PeriodicidadFactura.Semanal
            : v.Contains("DIA", StringComparison.Ordinal) ? Terceros.Dominio.PeriodicidadFactura.Diaria
            : (Terceros.Dominio.PeriodicidadFactura)(-1);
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
        return string.IsNullOrWhiteSpace(valor) ? null : catalogo.Leer(valor);
    }
}
