using System.Globalization;
using System.Text;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>
/// Genera CSV con las <b>casillas</b> de los modelos que se presentan por formulario (303, 390, 111),
/// para pasárselas a la gestoría. Formato español: separador «;», decimales con coma.
/// </summary>
public static class ExportadorModelosCsv
{
    public static string Modelo303(Modelo303Dto m)
    {
        ArgumentNullException.ThrowIfNull(m);
        var sb = Cabecera($"Modelo 303 · IVA · {m.Anio} · {m.Trimestre}T");
        Fila(sb, "IVA devengado — base", m.IvaDevengadoBase);
        Fila(sb, "IVA devengado — cuota", m.IvaDevengadoCuota);
        Fila(sb, "De ello, rectificativas — base (casilla 14)", m.RectificativasBase);
        Fila(sb, "De ello, rectificativas — cuota (casilla 15)", m.RectificativasCuota);
        Fila(sb, "Adquisiciones intracomunitarias — base (casilla 10)", m.IntracomunitariaBase);
        Fila(sb, "Adquisiciones intracomunitarias — cuota (casilla 11)", m.IntracomunitariaCuota);
        Fila(sb, "Inversión del sujeto pasivo — base (casilla 12)", m.InversionBase);
        Fila(sb, "Inversión del sujeto pasivo — cuota (casilla 13)", m.InversionCuota);
        Fila(sb, "Compras autoliquidadas rectificadas — base (casilla 14)", m.ComprasRectificadasBase);
        Fila(sb, "Compras autoliquidadas rectificadas — cuota (casilla 15)", m.ComprasRectificadasCuota);
        Fila(sb, "Total devengado", m.TotalDevengado);
        Fila(sb, "IVA deducible en operaciones interiores — base (casilla 28)", m.IvaDeducibleBase);
        Fila(sb, "IVA deducible en operaciones interiores — cuota (casilla 29)", m.IvaDeducibleCuota);
        Fila(sb, "IVA deducible en importaciones — base (casilla 32)", m.ImportacionBase);
        Fila(sb, "IVA deducible en importaciones — cuota (casilla 33)", m.ImportacionCuota);
        Fila(sb, "IVA deducible en adquisiciones intracomunitarias — base (casilla 36)", m.IntracomunitariaDeducibleBase);
        Fila(sb, "IVA deducible en adquisiciones intracomunitarias — cuota (casilla 37)", m.IntracomunitariaDeducibleCuota);
        Fila(sb, "Rectificación de deducciones — base (casilla 40)", m.DeduccionesRectificadasBase);
        Fila(sb, "Rectificación de deducciones — cuota (casilla 41)", m.DeduccionesRectificadasCuota);
        Fila(sb, "Compras a agricultores del REAGP — base", m.ComprasReagpBase);
        Fila(sb, "Compensaciones régimen especial A.G. y P. (casilla 42)", m.CompensacionesReagp);
        Fila(sb, "Total a deducir", m.TotalADeducir);
        Fila(sb, "IVA a la importación liquidado por la aduana pendiente de ingreso (casilla 77)", m.ImportacionDiferida);
        Fila(sb, "Resultado", m.Resultado);
        return sb.ToString();
    }

    public static string Modelo390(Modelo390Dto m)
    {
        ArgumentNullException.ThrowIfNull(m);
        var sb = Cabecera($"Modelo 390 · Resumen anual de IVA · {m.Anio}");
        Fila(sb, "IVA devengado — base", m.IvaDevengadoBase);
        Fila(sb, "IVA devengado — cuota", m.IvaDevengadoCuota);
        Fila(sb, "De ello, rectificativas — base (casilla 29)", m.RectificativasBase);
        Fila(sb, "De ello, rectificativas — cuota (casilla 30)", m.RectificativasCuota);
        Fila(sb, "Adquisiciones intracomunitarias — base", m.IntracomunitariaBase);
        Fila(sb, "Adquisiciones intracomunitarias — cuota", m.IntracomunitariaCuota);
        Fila(sb, "Inversión del sujeto pasivo — base", m.InversionBase);
        Fila(sb, "Inversión del sujeto pasivo — cuota", m.InversionCuota);
        Fila(sb, "Compras autoliquidadas rectificadas — base (casilla 29)", m.ComprasRectificadasBase);
        Fila(sb, "Compras autoliquidadas rectificadas — cuota (casilla 30)", m.ComprasRectificadasCuota);
        Fila(sb, "Total devengado", m.TotalDevengado);
        Fila(sb, "IVA deducible en operaciones interiores — base", m.IvaDeducibleBase);
        Fila(sb, "IVA deducible en operaciones interiores — cuota", m.IvaDeducibleCuota);
        Fila(sb, "IVA deducible en importaciones — base", m.ImportacionBase);
        Fila(sb, "IVA deducible en importaciones — cuota", m.ImportacionCuota);
        Fila(sb, "IVA deducible en adquisiciones intracomunitarias — base", m.IntracomunitariaDeducibleBase);
        Fila(sb, "IVA deducible en adquisiciones intracomunitarias — cuota", m.IntracomunitariaDeducibleCuota);
        Fila(sb, "Rectificación de deducciones — base (casilla 639)", m.DeduccionesRectificadasBase);
        Fila(sb, "Rectificación de deducciones — cuota (casilla 62)", m.DeduccionesRectificadasCuota);
        Fila(sb, "Compras que originan compensaciones REAGP (casilla 60)", m.ComprasReagpBase);
        Fila(sb, "Compensaciones REAGP (casilla 61)", m.CompensacionesReagp);
        Fila(sb, "Total a deducir", m.TotalADeducir);
        Fila(sb, "IVA a la importación liquidado por la aduana pendiente de ingreso", m.ImportacionDiferida);
        Fila(sb, "Resultado anual", m.Resultado);
        return sb.ToString();
    }

    /// <summary>Liquidación del IGIC de un trimestre o de un año (<paramref name="periodo"/>: «2026 · 1T»).</summary>
    public static string Igic(ResumenIgicDto? m, string modelo, string periodo)
    {
        var sb = Cabecera($"{modelo} · IGIC · {periodo}");
        Fila(sb, "IGIC devengado — base", m?.DevengadoBase ?? 0m);
        Fila(sb, "IGIC devengado — cuota", m?.DevengadoCuota ?? 0m);
        Fila(sb, "IGIC deducible — base", m?.DeducibleBase ?? 0m);
        Fila(sb, "IGIC deducible — cuota", m?.DeducibleCuota ?? 0m);
        Fila(sb, "Resultado", m?.Resultado ?? 0m);
        return sb.ToString();
    }

    public static string Modelo111(Modelo111Dto m)
    {
        ArgumentNullException.ThrowIfNull(m);
        var sb = Cabecera($"Modelo 111 · Retenciones IRPF · {m.Anio} · {m.Trimestre}T");
        sb.Append("Nº de perceptores;").Append(m.NumeroPerceptores.ToString(CultureInfo.InvariantCulture)).Append('\n');
        Fila(sb, "Base de las percepciones", m.BasePercepciones);
        Fila(sb, "Retenciones", m.Retenciones);
        Fila(sb, "Resultado a ingresar", m.TotalAIngresar);
        return sb.ToString();
    }

    public static string Modelo115(Modelo115Dto m)
    {
        ArgumentNullException.ThrowIfNull(m);
        var sb = Cabecera($"Modelo 115 · Retenciones sobre arrendamientos · {m.Anio} · {m.Trimestre}T");
        sb.Append("Nº de perceptores;").Append(m.NumeroPerceptores.ToString(CultureInfo.InvariantCulture)).Append('\n');
        Fila(sb, "Base de las retenciones", m.BaseRetenciones);
        Fila(sb, "Retenciones", m.Retenciones);
        Fila(sb, "Resultado a ingresar", m.TotalAIngresar);
        return sb.ToString();
    }

    private static StringBuilder Cabecera(string titulo)
    {
        var sb = new StringBuilder();
        sb.Append(Escapar(titulo)).Append('\n');
        sb.Append("Concepto;Importe\n");
        return sb;
    }

    private static void Fila(StringBuilder sb, string concepto, decimal importe) =>
        sb.Append(Escapar(concepto)).Append(';').Append(Redondeo.Formatear(importe)).Append('\n');

    private static string Escapar(string valor) =>
        valor.Contains(';', StringComparison.Ordinal) || valor.Contains('"', StringComparison.Ordinal)
            ? "\"" + valor.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : valor;
}
