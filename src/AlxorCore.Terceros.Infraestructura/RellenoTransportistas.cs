namespace AlxorCore.Terceros.Infraestructura;

/// <summary>
/// Relleno de T7c2 para las bases ya en uso. Se ejecuta una vez desde la migración <c>TransportistaCompleto</c>, con la
/// RLS levantada para recorrer todos los grupos. Es idempotente.
/// <list type="number">
/// <item>Los códigos se pasan a mayúsculas; si dos transportistas del grupo comparten código, lo conserva el más
///   antiguo. Los que se quedan sin código reciben el correlativo siguiente al mayor código numérico del grupo.</item>
/// <item>Los que tienen NIF se vinculan al sujeto del grupo con ese NIF (el de su cliente o acreedor, si lo hay) o a
///   uno nuevo, y su NIF queda escrito como el del sujeto; los que no, cada uno a su propio sujeto sin identificar
///   (con el mismo id que la ficha). El teléfono de la ficha pasa al sujeto que se crea.</item>
/// <item>Los inactivos quedan de baja desde su última modificación.</item>
/// </list>
/// </summary>
public static class RellenoTransportistas
{
    /// <summary>Tablas que el relleno lee o escribe (para levantar su RLS mientras corre).</summary>
    public static readonly string[] Tablas = ["terceros.transportista", "terceros.sujeto"];

    private const string Bruto = "upper(regexp_replace(coalesce(t.nif_fiscal, ''), '[^A-Za-z0-9]', '', 'g'))";

    // Transportistas sin sujeto con su NIF normalizado (sin el prefijo ES de un NIF español).
    private const string Fichas = $$"""
        fichas AS (
          SELECT t.id, t.grupo_id, t.nombre, t.telefono, t.creado_en,
                 left(CASE WHEN length({{Bruto}}) = 11 AND {{Bruto}} ~ '^ES([0-9]{8}|[A-Z][0-9]{7})[0-9A-Z]$'
                           THEN substr({{Bruto}}, 3) ELSE {{Bruto}} END, 25) AS ident
            FROM terceros.transportista t
           WHERE t.sujeto_id IS NULL
        )
        """;

    /// <summary>Sentencias del relleno (van dentro de un bloque PL/pgSQL).</summary>
    public const string Sentencias = $$"""
          -- 1) Códigos en mayúsculas y sin repetir dentro del grupo (lo conserva el más antiguo).
          UPDATE terceros.transportista SET codigo = nullif(left(upper(btrim(codigo)), 20), '')
           WHERE codigo IS NOT NULL AND codigo IS DISTINCT FROM nullif(left(upper(btrim(codigo)), 20), '');
          UPDATE terceros.transportista t SET codigo = NULL
            FROM (SELECT id, row_number() OVER (PARTITION BY grupo_id, codigo ORDER BY creado_en, nombre, id) AS orden
                    FROM terceros.transportista WHERE codigo IS NOT NULL) d
           WHERE t.id = d.id AND d.orden > 1;

          -- 2) Correlativo, por antigüedad, a los que no tienen código: después del mayor código numérico del grupo.
          UPDATE terceros.transportista t
             SET codigo = (coalesce(m.maximo, 0) + n.orden)::text
            FROM (SELECT id, grupo_id, row_number() OVER (PARTITION BY grupo_id ORDER BY creado_en, nombre, id) AS orden
                    FROM terceros.transportista WHERE codigo IS NULL) n
            LEFT JOIN (SELECT grupo_id, max(codigo::numeric) AS maximo
                         FROM terceros.transportista WHERE codigo ~ '^[0-9]{1,18}$' GROUP BY grupo_id) m ON m.grupo_id = n.grupo_id
           WHERE t.id = n.id;

          -- 3) Un sujeto por grupo y NIF si aún no lo hay (el del cliente o el acreedor con ese NIF sirve).
          WITH {{Fichas}},
          unicas AS (
            SELECT DISTINCT ON (grupo_id, ident) grupo_id, ident, nombre, telefono
              FROM fichas WHERE ident <> ''
             ORDER BY grupo_id, ident, creado_en, id
          )
          INSERT INTO terceros.sujeto (id, grupo_id, tipo, tipo_identificador, identificador, nombre, pais_emisor, telefono, activo, creado_en, actualizado_en)
          SELECT gen_random_uuid(), u.grupo_id,
                 CASE WHEN u.ident ~ '^([0-9]{8}|[XYZKLM][0-9]{7})[A-Z]$' THEN 'Fisica' ELSE 'Juridica' END,
                 CASE WHEN u.ident ~ '^[XYZ][0-9]{7}[A-Z]$' THEN 'Nie'
                      WHEN u.ident ~ '^([0-9]{8}[A-Z]|[KLM][0-9]{7}[A-Z]|[ABCDEFGHJNPQRSUVW][0-9]{7}[0-9A-J])$' THEN 'Nif'
                      ELSE 'Otro' END,
                 u.ident, left(u.nombre, 200),
                 CASE WHEN u.ident ~ '^([0-9]{8}[A-Z]|[XYZKLM][0-9]{7}[A-Z]|[ABCDEFGHJNPQRSUVW][0-9]{7}[0-9A-J])$' THEN 'ES'
                      WHEN u.ident ~ '^[A-Z]{2}' AND substr(u.ident, 1, 2) <> 'ES' THEN substr(u.ident, 1, 2)
                      ELSE 'ES' END,
                 left(u.telefono, 30), true, now(), now()
            FROM unicas u
           WHERE NOT EXISTS (SELECT 1 FROM terceros.sujeto s WHERE s.grupo_id = u.grupo_id AND s.identificador = u.ident);
          WITH {{Fichas}}
          UPDATE terceros.transportista t SET sujeto_id = s.id
            FROM fichas f JOIN terceros.sujeto s ON s.grupo_id = f.grupo_id AND s.identificador = f.ident
           WHERE f.id = t.id AND f.ident <> '';
          UPDATE terceros.transportista t SET nif_fiscal = s.identificador
            FROM terceros.sujeto s
           WHERE s.id = t.sujeto_id AND s.identificador IS NOT NULL AND t.nif_fiscal IS DISTINCT FROM s.identificador;

          -- 4) Los que no tienen NIF, cada uno con su propio sujeto sin identificar.
          WITH {{Fichas}}
          INSERT INTO terceros.sujeto (id, grupo_id, tipo, tipo_identificador, identificador, nombre, pais_emisor, telefono, activo, creado_en, actualizado_en)
          SELECT f.id, f.grupo_id, 'Juridica', 'SinIdentificar', NULL, left(f.nombre, 200), 'ES', left(f.telefono, 30), true, now(), now()
            FROM fichas f
           WHERE f.ident = '' AND NOT EXISTS (SELECT 1 FROM terceros.sujeto s WHERE s.id = f.id);
          UPDATE terceros.transportista t SET sujeto_id = t.id
           WHERE t.sujeto_id IS NULL AND EXISTS (SELECT 1 FROM terceros.sujeto s WHERE s.id = t.id);

          -- 5) Los inactivos pasan a estar de baja desde su última modificación.
          UPDATE terceros.transportista SET fecha_baja = actualizado_en WHERE NOT activo AND fecha_baja IS NULL;
        """;
}
