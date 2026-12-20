namespace AlxorCore.Tesoreria.Infraestructura;

/// <summary>
/// Relleno de la migración <c>MandatoEnAdeudos</c>: los adeudos SEPA ya presentados quedan ligados al mandato
/// que ahora tiene su cliente en la empresa (el que salió de su ficha), con su referencia, la cuenta del
/// mandato y la secuencia de la remesa. Así el siguiente adeudo de un mandato ya usado va como RCUR (y no
/// como FRST) y cuenta su caducidad desde el último cargo. Si Terceros aún no tiene mandatos, no hace nada.
/// </summary>
public static class MandatosEnRemesas
{
    /// <summary>Tablas que el relleno lee o escribe (para levantar su RLS mientras corre).</summary>
    public static readonly string[] Tablas =
    [
        "tesoreria.remesa_adeudos", "tesoreria.linea_remesa_adeudos", "terceros.cliente", "terceros.mandato_sepa", "terceros.cuenta_bancaria_sujeto",
    ];

    /// <summary>Sentencias del relleno (van dentro de un bloque PL/pgSQL).</summary>
    public const string Sentencias = """
          IF to_regclass('terceros.mandato_sepa') IS NOT NULL THEN
            UPDATE tesoreria.linea_remesa_adeudos l
               SET mandato_id = x.mandato_id, mandato_referencia = x.referencia, iban = x.iban,
                   secuencia = CASE WHEN x.secuencia IN ('OOFF', 'FRST', 'RCUR', 'FNAL') THEN x.secuencia END
              FROM (SELECT DISTINCT ON (l2.id) l2.id AS linea_id, m.id AS mandato_id, m.referencia, cb.iban, r.secuencia
                      FROM tesoreria.linea_remesa_adeudos l2
                      JOIN tesoreria.remesa_adeudos r ON r.id = l2.remesa_id AND r.formato = 'SepaXml'
                      JOIN terceros.cliente c ON c.id = l2.cliente_id
                      JOIN terceros.mandato_sepa m ON m.sujeto_id = c.sujeto_id AND m.empresa_id = r.empresa_id
                      LEFT JOIN terceros.cuenta_bancaria_sujeto cb ON cb.id = m.cuenta_id
                     WHERE l2.mandato_id IS NULL
                     ORDER BY l2.id, (m.fecha_baja IS NULL) DESC, m.creado_en) x
             WHERE l.id = x.linea_id;
          END IF;
        """;
}
