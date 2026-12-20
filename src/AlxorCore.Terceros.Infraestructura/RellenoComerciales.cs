namespace AlxorCore.Terceros.Infraestructura;

/// <summary>
/// Relleno de T7b1 para las bases ya en uso: los comerciales que ya existían reciben un código correlativo por grupo
/// (por antigüedad) y un sujeto propio sin identificar (con el mismo id que la ficha), como se hizo con clientes,
/// proveedores y agricultores en T1; los inactivos quedan de baja con fecha. Se ejecuta una vez desde la migración
/// <c>ComercialCompleto</c>, con la RLS levantada para recorrer todos los grupos. Es idempotente.
/// </summary>
public static class RellenoComerciales
{
    /// <summary>Tablas que el relleno lee o escribe (para levantar su RLS mientras corre).</summary>
    public static readonly string[] Tablas = ["terceros.comercial", "terceros.sujeto"];

    /// <summary>Sentencias del relleno (van dentro de un bloque PL/pgSQL).</summary>
    public const string Sentencias = """
          -- 1) Código correlativo por grupo, por antigüedad, a los que no lo tienen.
          UPDATE terceros.comercial c
             SET codigo = n.orden::text
            FROM (SELECT id, row_number() OVER (PARTITION BY grupo_id ORDER BY creado_en, nombre, id) AS orden
                    FROM terceros.comercial) n
           WHERE c.id = n.id AND c.codigo IS NULL;

          -- 2) Cada comercial sin sujeto, con su propio sujeto sin identificar (aún no tenían NIF).
          INSERT INTO terceros.sujeto (id, grupo_id, tipo, tipo_identificador, identificador, nombre, pais_emisor, activo, creado_en, actualizado_en)
          SELECT c.id, c.grupo_id, 'Fisica', 'SinIdentificar', NULL, left(c.nombre, 200), 'ES', true, now(), now()
            FROM terceros.comercial c
           WHERE c.sujeto_id IS NULL AND NOT EXISTS (SELECT 1 FROM terceros.sujeto s WHERE s.id = c.id);
          UPDATE terceros.comercial c SET sujeto_id = c.id
           WHERE c.sujeto_id IS NULL AND EXISTS (SELECT 1 FROM terceros.sujeto s WHERE s.id = c.id);

          -- 3) Los inactivos pasan a estar de baja desde su última modificación (como clientes y proveedores en T6a).
          UPDATE terceros.comercial SET fecha_baja = actualizado_en WHERE NOT activo AND fecha_baja IS NULL;
        """;
}
