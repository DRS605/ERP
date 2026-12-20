namespace AlxorCore.Terceros.Infraestructura;

/// <summary>
/// Relleno de la migración <c>CuentasBancariasSujetoCompletas</c>: deja una sola fuente de IBAN por
/// tercero. Hasta ahora el cliente, el proveedor y el agricultor guardaban cada uno su IBAN y el sujeto
/// tenía además sus cuentas. Aquí se normalizan las cuentas (sin espacios, en mayúsculas), se funden las
/// repetidas, el IBAN de cada ficha pasa a ser una cuenta de su sujeto —la predeterminada para cobrarle
/// (cliente) o para pagarle (proveedor, si no agricultor)— y cada uso que se quede sin cuenta
/// predeterminada toma la primera activa. Después la migración borra las columnas <c>iban</c> de las fichas.
/// </summary>
public static class UnificacionCuentasBancarias
{
    /// <summary>Tablas que el relleno lee o escribe (para levantar su RLS mientras corre).</summary>
    public static readonly string[] Tablas =
    [
        "terceros.cuenta_bancaria_sujeto", "terceros.cliente", "terceros.proveedor", "terceros.agricultor",
    ];

    private const string Cuentas = "terceros.cuenta_bancaria_sujeto";

    private static string Normal(string columna) => $"left(upper(regexp_replace(coalesce({columna}, ''), '[^A-Za-z0-9]', '', 'g')), 34)";

    // IBAN de las fichas: el del cliente para cobros; para pagos el del proveedor y, si no, el del agricultor.
    private static readonly string FichasCobros = $"""
        SELECT DISTINCT ON (sujeto_id) sujeto_id, grupo_id, {Normal("iban")} AS iban
          FROM terceros.cliente
         WHERE sujeto_id IS NOT NULL AND {Normal("iban")} <> ''
         ORDER BY sujeto_id, creado_en, id
        """;

    private static readonly string FichasPagos = $"""
        SELECT DISTINCT ON (sujeto_id) sujeto_id, grupo_id, iban
          FROM (SELECT sujeto_id, grupo_id, {Normal("iban")} AS iban, 1 AS orden, creado_en, id FROM terceros.proveedor
                UNION ALL
                SELECT sujeto_id, grupo_id, {Normal("iban")}, 2, creado_en, id FROM terceros.agricultor) f
         WHERE sujeto_id IS NOT NULL AND iban <> ''
         ORDER BY sujeto_id, orden, creado_en, id
        """;

    // Todos los IBAN escritos en fichas (aunque un sujeto tenga varias fichas con IBAN distinto, ninguno se pierde).
    private static readonly string TodasLasFichas = $"""
        SELECT sujeto_id, grupo_id, {Normal("iban")} AS iban FROM terceros.cliente WHERE sujeto_id IS NOT NULL AND {Normal("iban")} <> ''
        UNION ALL
        SELECT sujeto_id, grupo_id, {Normal("iban")} FROM terceros.proveedor WHERE sujeto_id IS NOT NULL AND {Normal("iban")} <> ''
        UNION ALL
        SELECT sujeto_id, grupo_id, {Normal("iban")} FROM terceros.agricultor WHERE sujeto_id IS NOT NULL AND {Normal("iban")} <> ''
        """;

    /// <summary>Sentencias del relleno (van dentro de un bloque PL/pgSQL).</summary>
    public static readonly string Sentencias = $"""
          -- 1. Cuentas existentes: IBAN y BIC normalizados; la antigua «predeterminada» vale también para cobros.
          UPDATE {Cuentas}
             SET iban = {Normal("iban")},
                 bic = nullif(left(upper(regexp_replace(coalesce(bic, ''), '\s', '', 'g')), 11), ''),
                 predeterminada_cobros = predeterminada_pagos;
          DELETE FROM {Cuentas} WHERE iban = '';

          -- 2. Repetidas (mismo sujeto e IBAN): se queda la más antigua con las marcas y datos de todas.
          UPDATE {Cuentas} c
             SET predeterminada_cobros = x.cobros, predeterminada_pagos = x.pagos,
                 bic = coalesce(c.bic, x.bic), titular = coalesce(c.titular, x.titular)
            FROM (SELECT sujeto_id, iban, (array_agg(id ORDER BY creado_en, id))[1] AS queda,
                         bool_or(predeterminada_cobros) AS cobros, bool_or(predeterminada_pagos) AS pagos,
                         max(bic) AS bic, max(titular) AS titular
                    FROM {Cuentas} GROUP BY sujeto_id, iban HAVING count(*) > 1) x
           WHERE c.id = x.queda;
          DELETE FROM {Cuentas} c
           USING (SELECT id, row_number() OVER (PARTITION BY sujeto_id, iban ORDER BY creado_en, id) AS n FROM {Cuentas}) r
           WHERE c.id = r.id AND r.n > 1;

          -- 3. El IBAN de cada ficha es una cuenta de su sujeto.
          INSERT INTO {Cuentas} (id, grupo_id, sujeto_id, iban, predeterminada_cobros, predeterminada_pagos, activa, creado_en, actualizado_en)
          SELECT gen_random_uuid(), f.grupo_id, f.sujeto_id, f.iban, false, false, true, now(), now()
            FROM (SELECT DISTINCT ON (sujeto_id, iban) sujeto_id, grupo_id, iban
                    FROM ({TodasLasFichas}) t
                   ORDER BY sujeto_id, iban) f
           WHERE NOT EXISTS (SELECT 1 FROM {Cuentas} x WHERE x.sujeto_id = f.sujeto_id AND x.iban = f.iban);

          -- 4. Y es la predeterminada de su uso (la de la ficha manda sobre la marca antigua).
          UPDATE {Cuentas} c SET predeterminada_cobros = (c.iban = f.iban), activa = c.activa OR c.iban = f.iban
            FROM ({FichasCobros}) f WHERE c.sujeto_id = f.sujeto_id;
          UPDATE {Cuentas} c SET predeterminada_pagos = (c.iban = f.iban), activa = c.activa OR c.iban = f.iban
            FROM ({FichasPagos}) f WHERE c.sujeto_id = f.sujeto_id;

          -- 5. Una sola predeterminada por uso, y si no hay ninguna, la primera activa.
          UPDATE {Cuentas} SET predeterminada_cobros = false
           WHERE predeterminada_cobros AND id NOT IN (
                 SELECT DISTINCT ON (sujeto_id) id FROM {Cuentas} WHERE predeterminada_cobros ORDER BY sujeto_id, creado_en, iban);
          UPDATE {Cuentas} SET predeterminada_pagos = false
           WHERE predeterminada_pagos AND id NOT IN (
                 SELECT DISTINCT ON (sujeto_id) id FROM {Cuentas} WHERE predeterminada_pagos ORDER BY sujeto_id, creado_en, iban);
          UPDATE {Cuentas} SET predeterminada_cobros = true
           WHERE id IN (SELECT DISTINCT ON (x.sujeto_id) x.id FROM {Cuentas} x
                         WHERE x.activa AND NOT EXISTS (SELECT 1 FROM {Cuentas} y WHERE y.sujeto_id = x.sujeto_id AND y.activa AND y.predeterminada_cobros)
                         ORDER BY x.sujeto_id, x.creado_en, x.iban);
          UPDATE {Cuentas} SET predeterminada_pagos = true
           WHERE id IN (SELECT DISTINCT ON (x.sujeto_id) x.id FROM {Cuentas} x
                         WHERE x.activa AND NOT EXISTS (SELECT 1 FROM {Cuentas} y WHERE y.sujeto_id = x.sujeto_id AND y.activa AND y.predeterminada_pagos)
                         ORDER BY x.sujeto_id, x.creado_en, x.iban);
        """;

    /// <summary>Vuelta atrás: cada ficha recupera el IBAN de la cuenta predeterminada de su uso.</summary>
    public static readonly string SentenciasDeVuelta = $"""
          UPDATE terceros.cliente f SET iban = c.iban
            FROM {Cuentas} c WHERE c.sujeto_id = f.sujeto_id AND c.activa AND c.predeterminada_cobros;
          UPDATE terceros.proveedor f SET iban = c.iban
            FROM {Cuentas} c WHERE c.sujeto_id = f.sujeto_id AND c.activa AND c.predeterminada_pagos;
          UPDATE terceros.agricultor f SET iban = c.iban
            FROM {Cuentas} c WHERE c.sujeto_id = f.sujeto_id AND c.activa AND c.predeterminada_pagos;
          UPDATE {Cuentas} SET predeterminada_pagos = predeterminada_pagos OR predeterminada_cobros;
        """;
}
