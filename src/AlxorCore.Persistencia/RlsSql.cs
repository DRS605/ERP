namespace AlxorCore.Persistencia;

/// <summary>
/// Genera el SQL para activar Row-Level Security por empresa en una tabla. Se usa desde las
/// migraciones. La política compara <c>empresa_id</c> con el parámetro de sesión
/// <c>app.empresa_actual</c> (fijado por <see cref="InterceptorEmpresa"/>).
/// </summary>
/// <remarks>
/// La RLS solo se aplica si la aplicación se conecta con un rol <b>sin</b> privilegios de
/// superusuario y sin BYPASSRLS. En cloud se conecta directamente con uno así; en un equipo, en desarrollo y en
/// las pruebas se conecta con <c>postgres</c> y cada conexión pasa a <see cref="RolDatos.Nombre"/> al abrirse.
/// Toda tabla con <c>empresa_id</c> o <c>grupo_id</c> tiene que llevarla (lo comprueba <c>AislamientoBaseDatosTests</c>).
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
    /// SQL que activa (y fuerza) la RLS de una tabla que es de cada empresa pero cuelga de un maestro del grupo: al
    /// eliminar el maestro o una de sus cuentas hay que alcanzar las filas de todas las empresas de ese grupo.
    /// </summary>
    public static string ActivarPorEmpresasDelGrupo(string esquema, string tabla)
    {
        const string condicion = "empresa_id = @empresa OR empresa_id IN (SELECT e.id FROM organizacion.empresa e WHERE e.grupo_id = @grupo)";
        return ActivarSi(esquema, tabla, condicion);
    }

    /// <summary>SQL que activa (y fuerza) la RLS con una condición propia: <c>@empresa</c>, <c>@grupo</c> y <c>@usuario</c> son los de la sesión.</summary>
    public static string ActivarSi(string esquema, string tabla, string condicion) =>
        Politica(esquema, tabla, $"pol_empresa_{tabla}", DeSesion(condicion));

    /// <summary>
    /// Política añadida, solo para leer, para las filas del grupo activo. La tabla ya debe tener la RLS activada.
    /// </summary>
    public static string PermitirLeerAlGrupo(string esquema, string tabla) =>
        PoliticaDeLectura(esquema, tabla, $"pol_grupo_{tabla}", DeSesion("grupo_id = @grupo"));

    /// <summary>
    /// Política añadida, solo para leer, con la que un usuario ve <paramref name="condicion"/> antes de elegir empresa
    /// (sus accesos, las empresas a las que puede entrar y su rol en ellas). La tabla ya debe tener la RLS activada.
    /// </summary>
    public static string PermitirAlUsuario(string esquema, string tabla, string condicion) =>
        PoliticaDeLectura(esquema, tabla, $"pol_usuario_{tabla}", DeSesion(condicion));

    /// <summary>
    /// Política añadida, solo para leer, que deja ver todas las filas mientras dura una <see cref="LecturaGlobal"/>.
    /// La tabla ya debe tener la RLS activada.
    /// </summary>
    public static string PermitirLecturaGlobal(string esquema, string tabla) =>
        PoliticaDeLectura(esquema, tabla, $"pol_lectura_global_{tabla}", "current_setting('app.lectura_global', true) = 'si'");

    /// <summary>SQL que quita la política de <see cref="PermitirLecturaGlobal"/> (para revertir una migración).</summary>
    public static string QuitarLecturaGlobal(string esquema, string tabla) =>
        $"""DROP POLICY IF EXISTS "pol_lectura_global_{tabla}" ON "{esquema}"."{tabla}";""";

    /// <summary>SQL que quita todas las políticas de la tabla y desactiva su RLS (para revertir una migración).</summary>
    public static string DesactivarDelTodo(string esquema, string tabla) => $"""
        DO $rls$
        DECLARE p record;
        BEGIN
            FOR p IN SELECT policyname FROM pg_policies WHERE schemaname = '{esquema}' AND tablename = '{tabla}' LOOP
                EXECUTE format('DROP POLICY %I ON "{esquema}"."{tabla}"', p.policyname);
            END LOOP;
            ALTER TABLE "{esquema}"."{tabla}" NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE "{esquema}"."{tabla}" DISABLE ROW LEVEL SECURITY;
        END $rls$;
        """;

    private static string DeSesion(string condicion) => condicion
        .Replace("@empresa", "NULLIF(current_setting('app.empresa_actual', true), '')::uuid", StringComparison.Ordinal)
        .Replace("@grupo", "NULLIF(current_setting('app.grupo_actual', true), '')::uuid", StringComparison.Ordinal)
        .Replace("@usuario", "NULLIF(current_setting('app.usuario_actual', true), '')::uuid", StringComparison.Ordinal);

    private static string Politica(string esquema, string tabla, string nombre, string condicion) => $"""
        ALTER TABLE "{esquema}"."{tabla}" ENABLE ROW LEVEL SECURITY;
        ALTER TABLE "{esquema}"."{tabla}" FORCE ROW LEVEL SECURITY;
        DROP POLICY IF EXISTS "{nombre}" ON "{esquema}"."{tabla}";
        CREATE POLICY "{nombre}" ON "{esquema}"."{tabla}"
            USING ({condicion})
            WITH CHECK ({condicion});
        """;

    private static string PoliticaDeLectura(string esquema, string tabla, string nombre, string condicion) => $"""
        DROP POLICY IF EXISTS "{nombre}" ON "{esquema}"."{tabla}";
        CREATE POLICY "{nombre}" ON "{esquema}"."{tabla}" FOR SELECT USING ({condicion});
        """;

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
