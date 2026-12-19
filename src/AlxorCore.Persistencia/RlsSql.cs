namespace AlxorCore.Persistencia;

/// <summary>
/// Genera el SQL para activar Row-Level Security por empresa en una tabla. Se usa desde las
/// migraciones. La política compara <c>empresa_id</c> con el parámetro de sesión
/// <c>app.empresa_actual</c> (fijado por <see cref="InterceptorEmpresa"/>).
/// </summary>
/// <remarks>
/// La RLS solo se aplica si la aplicación se conecta con un rol <b>sin</b> privilegios de
/// superusuario y sin BYPASSRLS. En desarrollo/tests se usa el rol <c>postgres</c> (superusuario),
/// que la ignora; el aislamiento queda garantizado por el filtro global de EF Core. En producción
/// debe usarse un rol de aplicación restringido para que esta segunda barrera sea efectiva.
/// </remarks>
public static class RlsSql
{
    /// <summary>SQL que activa (y fuerza) la RLS y crea la política de aislamiento por empresa.</summary>
    public static string Activar(string esquema, string tabla)
    {
        var cualificada = $"\"{esquema}\".\"{tabla}\"";
        var nombrePolitica = $"pol_empresa_{tabla}";

        return $"""
            ALTER TABLE {cualificada} ENABLE ROW LEVEL SECURITY;
            ALTER TABLE {cualificada} FORCE ROW LEVEL SECURITY;
            DROP POLICY IF EXISTS "{nombrePolitica}" ON {cualificada};
            CREATE POLICY "{nombrePolitica}" ON {cualificada}
                USING (empresa_id = NULLIF(current_setting('app.empresa_actual', true), '')::uuid)
                WITH CHECK (empresa_id = NULLIF(current_setting('app.empresa_actual', true), '')::uuid);
            """;
    }

    /// <summary>
    /// SQL que activa (y fuerza) la RLS de una tabla de <b>maestros compartidos</b>, aislando por
    /// <c>grupo_id</c> contra el parámetro de sesión <c>app.grupo_actual</c>.
    /// </summary>
    public static string ActivarPorGrupo(string esquema, string tabla)
    {
        var cualificada = $"\"{esquema}\".\"{tabla}\"";
        var nombrePolitica = $"pol_grupo_{tabla}";

        return $"""
            ALTER TABLE {cualificada} ENABLE ROW LEVEL SECURITY;
            ALTER TABLE {cualificada} FORCE ROW LEVEL SECURITY;
            DROP POLICY IF EXISTS "{nombrePolitica}" ON {cualificada};
            CREATE POLICY "{nombrePolitica}" ON {cualificada}
                USING (grupo_id = NULLIF(current_setting('app.grupo_actual', true), '')::uuid)
                WITH CHECK (grupo_id = NULLIF(current_setting('app.grupo_actual', true), '')::uuid);
            """;
    }

    /// <summary>
    /// SQL que activa (y fuerza) la RLS de una tabla <b>compartible por grupo</b> (modelo híbrido por
    /// fila): las filas privadas (<c>es_compartido = false</c>) se aíslan por <c>empresa_id</c> contra
    /// <c>app.empresa_actual</c>; las compartidas (<c>es_compartido = true</c>) por <c>grupo_id</c>
    /// contra <c>app.grupo_actual</c>.
    /// </summary>
    public static string ActivarCompartible(string esquema, string tabla)
    {
        var cualificada = $"\"{esquema}\".\"{tabla}\"";
        var nombrePolitica = $"pol_compartible_{tabla}";
        const string condicion =
            "((es_compartido AND grupo_id = NULLIF(current_setting('app.grupo_actual', true), '')::uuid) "
            + "OR (NOT es_compartido AND empresa_id = NULLIF(current_setting('app.empresa_actual', true), '')::uuid))";

        return $"""
            ALTER TABLE {cualificada} ENABLE ROW LEVEL SECURITY;
            ALTER TABLE {cualificada} FORCE ROW LEVEL SECURITY;
            DROP POLICY IF EXISTS "{nombrePolitica}" ON {cualificada};
            CREATE POLICY "{nombrePolitica}" ON {cualificada}
                USING {condicion}
                WITH CHECK {condicion};
            """;
    }

    /// <summary>
    /// Bloque <c>DO</c> para que una migración rellene datos de <b>todas</b> las empresas. Con
    /// <c>FORCE ROW LEVEL SECURITY</c> la política obliga también al propietario y, como al migrar no hay
    /// empresa ni grupo activos, un <c>UPDATE</c> no vería ninguna fila y no haría nada sin avisar (solo
    /// un superusuario se la salta). El bloque quita el FORCE de las <paramref name="tablas"/> que lo
    /// tengan (las que no existan se ignoran), ejecuta <paramref name="sentencias"/> (PL/pgSQL) y lo
    /// vuelve a poner; todo en la transacción de la migración.
    /// </summary>
    public static string ConTodasLasEmpresas(IReadOnlyCollection<string> tablas, string sentencias)
    {
        ArgumentNullException.ThrowIfNull(tablas);
        var lista = string.Join(", ", tablas.Select(t => $"'{t}'"));
        return $"""
            DO $rls$
            DECLARE
              forzadas regclass[] := ARRAY[]::regclass[];
              t text;
              r regclass;
            BEGIN
              FOREACH t IN ARRAY ARRAY[{lista}]::text[] LOOP
                r := to_regclass(t);
                IF r IS NOT NULL AND (SELECT relforcerowsecurity FROM pg_class WHERE oid = r) THEN
                  EXECUTE format('ALTER TABLE %s NO FORCE ROW LEVEL SECURITY', r);
                  forzadas := forzadas || r;
                END IF;
              END LOOP;

            {sentencias}

              FOREACH r IN ARRAY forzadas LOOP
                EXECUTE format('ALTER TABLE %s FORCE ROW LEVEL SECURITY', r);
              END LOOP;
            END $rls$;
            """;
    }

    /// <summary>SQL que desactiva la RLS de la tabla (para revertir la migración).</summary>
    public static string Desactivar(string esquema, string tabla)
    {
        var cualificada = $"\"{esquema}\".\"{tabla}\"";
        var nombrePolitica = $"pol_empresa_{tabla}";

        return $"""
            DROP POLICY IF EXISTS "{nombrePolitica}" ON {cualificada};
            ALTER TABLE {cualificada} DISABLE ROW LEVEL SECURITY;
            """;
    }
}
