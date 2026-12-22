namespace AlxorCore.Terceros.Infraestructura;

/// <summary>
/// Relleno de la migración <c>MandatosSepa</c>: el mandato que cada cliente tenía en su ficha (referencia y
/// fecha de firma, uno por cliente y para todo el grupo) pasa a ser un mandato SEPA CORE recurrente de su
/// sujeto en <b>cada empresa</b> del grupo, cargando en la cuenta predeterminada para cobrarle. Si dos
/// clientes del mismo sujeto tenían la misma referencia queda un solo mandato; si dos sujetos distintos
/// compartían referencia (no debería pasar), el segundo recibe un sufijo para no repetirla en la empresa.
/// Una fecha de firma futura se descarta (queda pendiente de firma). Después la migración borra las columnas.
/// </summary>
public static class MandatosDeFichas
{
    /// <summary>Tablas que el relleno lee o escribe (para levantar su RLS mientras corre).</summary>
    public static readonly string[] Tablas =
    [
        "terceros.mandato_sepa", "terceros.cliente", "terceros.cuenta_bancaria_sujeto", "organizacion.empresa",
    ];

    /// <summary>Sentencias del relleno (van dentro de un bloque PL/pgSQL).</summary>
    public const string Sentencias = """
          WITH fichas AS (
            SELECT c.id, c.sujeto_id, c.grupo_id, c.creado_en, c.mandato_fecha,
                   left(regexp_replace(c.mandato_referencia, '\s', '', 'g'), 35) AS referencia
              FROM terceros.cliente c
             WHERE c.sujeto_id IS NOT NULL AND regexp_replace(coalesce(c.mandato_referencia, ''), '\s', '', 'g') <> ''
          ),
          unicas AS (
            SELECT DISTINCT ON (sujeto_id, referencia) * FROM fichas ORDER BY sujeto_id, referencia, creado_en, id
          ),
          por_empresa AS (
            SELECT e.id AS empresa_id, u.*,
                   row_number() OVER (PARTITION BY e.id, u.referencia ORDER BY u.creado_en, u.id) AS n
              FROM unicas u JOIN organizacion.empresa e ON e.grupo_id = u.grupo_id
          )
          INSERT INTO terceros.mandato_sepa (id, empresa_id, sujeto_id, cuenta_id, referencia, esquema, tipo, fecha_firma, notas, creado_en, actualizado_en)
          SELECT gen_random_uuid(), p.empresa_id, p.sujeto_id,
                 (SELECT cb.id FROM terceros.cuenta_bancaria_sujeto cb
                   WHERE cb.sujeto_id = p.sujeto_id AND cb.activa AND cb.predeterminada_cobros
                   ORDER BY cb.creado_en LIMIT 1),
                 CASE WHEN p.n = 1 THEN p.referencia ELSE left(p.referencia, 30) || '-' || p.n END,
                 'Core', 'Recurrente',
                 CASE WHEN p.mandato_fecha <= (now() AT TIME ZONE 'Europe/Madrid')::date THEN p.mandato_fecha END,
                 'Traído de la ficha del cliente.', now(), now()
            FROM por_empresa p;
        """;

    /// <summary>Al deshacer: cada cliente recupera el mandato de su sujeto (el activo más antiguo de cualquier empresa).</summary>
    public const string SentenciasDeVuelta = """
          UPDATE terceros.cliente c
             SET mandato_referencia = m.referencia, mandato_fecha = m.fecha_firma
            FROM (SELECT DISTINCT ON (sujeto_id) sujeto_id, referencia, fecha_firma
                    FROM terceros.mandato_sepa WHERE fecha_baja IS NULL
                   ORDER BY sujeto_id, creado_en, id) m
           WHERE m.sujeto_id = c.sujeto_id;
        """;
}
