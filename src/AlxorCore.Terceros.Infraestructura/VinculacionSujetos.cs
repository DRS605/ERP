namespace AlxorCore.Terceros.Infraestructura;

/// <summary>
/// Relleno de T1 (decisión D4, «alta de tercero = sujeto + rol») para las bases ya en uso: todo cliente,
/// proveedor y agricultor sin sujeto recibe uno. Se ejecuta una vez desde la migración
/// <c>SujetoPorTercero</c>, con la RLS levantada para recorrer todos los grupos. Es idempotente.
/// <list type="number">
/// <item>Las fichas con NIF (o NIF-IVA) se agrupan por grupo y NIF normalizado (mayúsculas, sin
///   separadores, sin el prefijo ES): un sujeto por NIF, reutilizando el que ya exista. El nombre es el
///   de la ficha más antigua.</item>
/// <item>Las fichas sin identificador reciben cada una su propio sujeto sin identificar.</item>
/// <item>Si la razón social de una ficha no coincide con la de su sujeto, se guarda como su nombre
///   comercial: así, al editar una de las fichas del mismo NIF, las demás no pierden el nombre con el
///   que se las conocía.</item>
/// </list>
/// No se comprueba aquí la letra o el dígito de control (los NIF incorrectos de fichas antiguas se
/// vinculan igual); la validación se aplica al dar de alta o cambiar un NIF.
/// </summary>
public static class VinculacionSujetos
{
    /// <summary>Tablas que el relleno lee o escribe (para levantar su RLS mientras corre).</summary>
    public static readonly string[] Tablas =
    [
        "terceros.sujeto", "terceros.cliente", "terceros.proveedor", "terceros.agricultor",
    ];

    private const string PaisesUe = "'AT','BE','BG','CY','CZ','DE','DK','EE','EL','GR','FI','FR','HR','HU','IE','IT','LT','LU','LV','MT','NL','PL','PT','RO','SE','SI','SK','XI'";

    private const string Bruto = "upper(regexp_replace(coalesce(nullif(btrim(x.nif), ''), x.nif_iva, ''), '[^A-Za-z0-9]', '', 'g'))";

    // Fichas sin sujeto con su identificador normalizado (sin el prefijo ES de un NIF español) y su país.
    private const string Fichas = $$"""
        fichas AS (
          SELECT x.tabla, x.id, x.grupo_id, x.nombre, x.creado_en,
                 left(CASE WHEN length({{Bruto}}) = 11 AND {{Bruto}} ~ '^ES([0-9]{8}|[A-Z][0-9]{7})[0-9A-Z]$'
                           THEN substr({{Bruto}}, 3) ELSE {{Bruto}} END, 25) AS ident,
                 upper(coalesce(nullif(btrim(x.pais), ''), 'ES')) AS pais
            FROM (SELECT 'cliente' AS tabla, id, grupo_id, nombre, creado_en, nif_fiscal AS nif, nif_iva, direccion_pais AS pais
                    FROM terceros.cliente WHERE sujeto_id IS NULL
                  UNION ALL
                  SELECT 'proveedor', id, grupo_id, nombre, creado_en, nif_fiscal, nif_iva, direccion_pais
                    FROM terceros.proveedor WHERE sujeto_id IS NULL
                  UNION ALL
                  SELECT 'agricultor', id, grupo_id, nombre, creado_en, nif_fiscal, NULL, direccion_pais
                    FROM terceros.agricultor WHERE sujeto_id IS NULL) x
        )
        """;

    /// <summary>Sentencias del relleno (van dentro de un bloque PL/pgSQL).</summary>
    public const string Sentencias = $$"""
          -- 1) Un sujeto por grupo y NIF (si no lo hay ya).
          WITH {{Fichas}},
          unicas AS (
            SELECT DISTINCT ON (grupo_id, ident) grupo_id, ident, nombre, pais
              FROM fichas WHERE ident <> ''
             ORDER BY grupo_id, ident, creado_en, tabla
          )
          INSERT INTO terceros.sujeto (id, grupo_id, tipo, tipo_identificador, identificador, nombre, pais_emisor, activo, creado_en, actualizado_en)
          SELECT gen_random_uuid(), u.grupo_id,
                 CASE WHEN u.ident ~ '^([0-9]{8}|[XYZKLM][0-9]{7})[A-Z]$' THEN 'Fisica' ELSE 'Juridica' END,
                 CASE WHEN u.ident ~ '^[XYZ][0-9]{7}[A-Z]$' THEN 'Nie'
                      WHEN u.ident ~ '^([0-9]{8}[A-Z]|[KLM][0-9]{7}[A-Z]|[ABCDEFGHJNPQRSUVW][0-9]{7}[0-9A-J])$' THEN 'Nif'
                      WHEN substr(u.ident, 1, 2) IN ({{PaisesUe}}) THEN 'NifIva'
                      WHEN u.pais IN ({{PaisesUe}}) AND u.pais <> 'ES' THEN 'NifIva'
                      ELSE 'Otro' END,
                 u.ident, left(u.nombre, 200),
                 CASE WHEN u.ident ~ '^([0-9]{8}[A-Z]|[XYZKLM][0-9]{7}[A-Z]|[ABCDEFGHJNPQRSUVW][0-9]{7}[0-9A-J])$' THEN 'ES'
                      WHEN substr(u.ident, 1, 2) = 'GR' THEN 'EL'
                      WHEN substr(u.ident, 1, 2) IN ({{PaisesUe}}) THEN substr(u.ident, 1, 2)
                      WHEN u.pais = 'GR' THEN 'EL'
                      ELSE left(u.pais, 2) END,
                 true, now(), now()
            FROM unicas u
           WHERE NOT EXISTS (SELECT 1 FROM terceros.sujeto s WHERE s.grupo_id = u.grupo_id AND s.identificador = u.ident);

          -- 2) Cada ficha con NIF, a su sujeto.
          WITH {{Fichas}}
          UPDATE terceros.cliente c SET sujeto_id = s.id
            FROM fichas f JOIN terceros.sujeto s ON s.grupo_id = f.grupo_id AND s.identificador = f.ident
           WHERE f.tabla = 'cliente' AND f.id = c.id AND f.ident <> '';
          WITH {{Fichas}}
          UPDATE terceros.proveedor p SET sujeto_id = s.id
            FROM fichas f JOIN terceros.sujeto s ON s.grupo_id = f.grupo_id AND s.identificador = f.ident
           WHERE f.tabla = 'proveedor' AND f.id = p.id AND f.ident <> '';
          WITH {{Fichas}}
          UPDATE terceros.agricultor a SET sujeto_id = s.id
            FROM fichas f JOIN terceros.sujeto s ON s.grupo_id = f.grupo_id AND s.identificador = f.ident
           WHERE f.tabla = 'agricultor' AND f.id = a.id AND f.ident <> '';

          -- 3) Las fichas sin identificador, cada una con su propio sujeto (mismo id que la ficha).
          WITH {{Fichas}}
          INSERT INTO terceros.sujeto (id, grupo_id, tipo, tipo_identificador, identificador, nombre, pais_emisor, activo, creado_en, actualizado_en)
          SELECT f.id, f.grupo_id, 'Juridica', 'SinIdentificar', NULL, left(f.nombre, 200),
                 CASE WHEN f.pais = 'GR' THEN 'EL' ELSE left(f.pais, 2) END, true, now(), now()
            FROM fichas f
           WHERE f.ident = '' AND NOT EXISTS (SELECT 1 FROM terceros.sujeto s WHERE s.id = f.id);
          UPDATE terceros.cliente c SET sujeto_id = c.id
           WHERE c.sujeto_id IS NULL AND EXISTS (SELECT 1 FROM terceros.sujeto s WHERE s.id = c.id);
          UPDATE terceros.proveedor p SET sujeto_id = p.id
           WHERE p.sujeto_id IS NULL AND EXISTS (SELECT 1 FROM terceros.sujeto s WHERE s.id = p.id);
          UPDATE terceros.agricultor a SET sujeto_id = a.id
           WHERE a.sujeto_id IS NULL AND EXISTS (SELECT 1 FROM terceros.sujeto s WHERE s.id = a.id);

          -- 4) Si la ficha se llama distinto que su sujeto, ese nombre pasa a ser su nombre comercial.
          UPDATE terceros.cliente c SET nombre_comercial = left(c.nombre, 200)
            FROM terceros.sujeto s
           WHERE s.id = c.sujeto_id AND c.nombre_comercial IS NULL
             AND lower(btrim(c.nombre)) <> lower(btrim(concat_ws(' ', s.nombre, s.primer_apellido, s.segundo_apellido)));
          UPDATE terceros.proveedor p SET nombre_comercial = left(p.nombre, 200)
            FROM terceros.sujeto s
           WHERE s.id = p.sujeto_id AND p.nombre_comercial IS NULL
             AND lower(btrim(p.nombre)) <> lower(btrim(concat_ws(' ', s.nombre, s.primer_apellido, s.segundo_apellido)));
          UPDATE terceros.agricultor a SET nombre_comercial = left(a.nombre, 200)
            FROM terceros.sujeto s
           WHERE s.id = a.sujeto_id AND a.nombre_comercial IS NULL
             AND lower(btrim(a.nombre)) <> lower(btrim(concat_ws(' ', s.nombre, s.primer_apellido, s.segundo_apellido)));
        """;
}
