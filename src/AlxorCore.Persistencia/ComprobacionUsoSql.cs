namespace AlxorCore.Persistencia;

/// <summary>
/// Funciones SQL para saber si un maestro del grupo (cliente, proveedor…) se ha usado y para soltar lo que otros
/// módulos guardan de él al eliminarlo. Los maestros son del grupo y se usan en documentos de cualquiera de sus
/// empresas, así que recorren <b>las empresas del grupo actual</b> (<c>app.grupo_actual</c>) fijando cada una como
/// <c>app.empresa_actual</c> de forma local: la RLS sigue actuando y nunca se mira fuera del grupo del usuario.
/// </summary>
public static class ComprobacionUsoSql
{
    /// <summary>
    /// <c>alxor_en_uso(referencias, id)</c>: la primera referencia («esquema.tabla.columna») en la que aparece el
    /// identificador, o NULL. La subcuenta de un tercero (<c>contabilidad.cuenta.tercero_id</c>) solo cuenta como uso
    /// si tiene apuntes. Si el identificador está dentro de una columna jsonb, detrás de ella va por dónde se llega a él, como en una ruta de PostgreSQL:
    /// «esquema.tabla.columna$[*].acreedor.id».
    /// </summary>
    public const string FuncionEnUso = """
        DROP FUNCTION IF EXISTS public.alxor_en_uso(text[], uuid);
        CREATE FUNCTION public.alxor_en_uso(p_referencias text[], p_id uuid) RETURNS text
        LANGUAGE plpgsql VOLATILE SET search_path = pg_catalog, public AS $f$
        DECLARE
            original text := coalesce(current_setting('app.empresa_actual', true), '');
            grupo uuid := NULLIF(current_setting('app.grupo_actual', true), '')::uuid;
            emp uuid;
            r text;
            columna text;
            hay boolean;
        BEGIN
            IF grupo IS NULL THEN
                RAISE EXCEPTION 'alxor_en_uso necesita un grupo seleccionado (app.grupo_actual).';
            END IF;
            FOR emp IN SELECT e.id FROM organizacion.empresa e WHERE e.grupo_id = grupo LOOP
                PERFORM set_config('app.empresa_actual', emp::text, true);
                FOREACH r IN ARRAY p_referencias LOOP
                    IF r = 'contabilidad.cuenta.tercero_id' THEN
                        SELECT EXISTS (
                            SELECT 1 FROM contabilidad.cuenta c
                            JOIN contabilidad.asiento s ON s.empresa_id = c.empresa_id
                            JOIN contabilidad.apunte a ON a.asiento_id = s.id AND a.cuenta_codigo = c.codigo
                            WHERE c.tercero_id = p_id) INTO hay;
                    ELSIF strpos(r, '$') > 0 THEN
                        columna := split_part(r, '$', 1);
                        IF array_length(string_to_array(columna, '.'), 1) <> 3 THEN
                            RAISE EXCEPTION 'Referencia no válida: %', r;
                        END IF;
                        EXECUTE format('SELECT EXISTS (SELECT 1 FROM %I.%I WHERE jsonb_path_exists(%I, $1, $2))',
                            split_part(columna, '.', 1), split_part(columna, '.', 2), split_part(columna, '.', 3))
                            INTO hay USING (substr(r, strpos(r, '$')) || ' ? (@ == $id)')::jsonpath, jsonb_build_object('id', p_id::text);
                    ELSE
                        IF array_length(string_to_array(r, '.'), 1) <> 3 THEN
                            RAISE EXCEPTION 'Referencia no válida: %', r;
                        END IF;
                        EXECUTE format('SELECT EXISTS (SELECT 1 FROM %I.%I WHERE %I = $1)',
                            split_part(r, '.', 1), split_part(r, '.', 2), split_part(r, '.', 3)) INTO hay USING p_id;
                    END IF;
                    IF hay THEN
                        PERFORM set_config('app.empresa_actual', original, true);
                        RETURN r;
                    END IF;
                END LOOP;
            END LOOP;
            PERFORM set_config('app.empresa_actual', original, true);
            RETURN NULL;
        END $f$;
        """;

    /// <summary>
    /// <c>alxor_soltar_tercero(id)</c>: tras eliminar un tercero sin uso, sus subcuentas sin apuntes dejan de estar
    /// ligadas a él en todas las empresas del grupo (se quedan en el plan y se pueden asignar a otro) y se quitan sus precios
    /// especiales de venta y las referencias que da a los artículos.
    /// </summary>
    public const string FuncionSoltarTercero = """
        DROP FUNCTION IF EXISTS public.alxor_soltar_tercero(uuid);
        CREATE FUNCTION public.alxor_soltar_tercero(p_id uuid) RETURNS void
        LANGUAGE plpgsql VOLATILE SET search_path = pg_catalog, public AS $f$
        DECLARE
            original text := coalesce(current_setting('app.empresa_actual', true), '');
            grupo uuid := NULLIF(current_setting('app.grupo_actual', true), '')::uuid;
            emp uuid;
        BEGIN
            IF grupo IS NULL THEN
                RAISE EXCEPTION 'alxor_soltar_tercero necesita un grupo seleccionado (app.grupo_actual).';
            END IF;
            FOR emp IN SELECT e.id FROM organizacion.empresa e WHERE e.grupo_id = grupo LOOP
                PERFORM set_config('app.empresa_actual', emp::text, true);
                UPDATE contabilidad.cuenta c SET tercero_id = NULL, tipo_tercero = NULL
                WHERE c.tercero_id = p_id
                  AND NOT EXISTS (SELECT 1 FROM contabilidad.asiento s
                                  JOIN contabilidad.apunte a ON a.asiento_id = s.id AND a.cuenta_codigo = c.codigo
                                  WHERE s.empresa_id = c.empresa_id);
                DELETE FROM catalogo.tarifa t WHERE t.grupo_id = grupo AND t.cliente_id = p_id;
            END LOOP;
            DELETE FROM catalogo.referencia_cliente r WHERE r.grupo_id = grupo AND r.cliente_id = p_id;
            PERFORM set_config('app.empresa_actual', original, true);
        END $f$;
        """;

    /// <summary>
    /// <c>alxor_soltar_articulo(id)</c>: tras eliminar un artículo o una familia sin uso, quita sus ubicaciones por defecto y
    /// sus niveles de stock en todas las empresas del grupo.
    /// </summary>
    public const string FuncionSoltarArticulo = """
        DROP FUNCTION IF EXISTS public.alxor_soltar_articulo(uuid);
        CREATE FUNCTION public.alxor_soltar_articulo(p_id uuid) RETURNS void
        LANGUAGE plpgsql VOLATILE SET search_path = pg_catalog, public AS $f$
        DECLARE
            original text := coalesce(current_setting('app.empresa_actual', true), '');
            grupo uuid := NULLIF(current_setting('app.grupo_actual', true), '')::uuid;
            emp uuid;
        BEGIN
            IF grupo IS NULL THEN
                RAISE EXCEPTION 'alxor_soltar_articulo necesita un grupo seleccionado (app.grupo_actual).';
            END IF;
            FOR emp IN SELECT e.id FROM organizacion.empresa e WHERE e.grupo_id = grupo LOOP
                PERFORM set_config('app.empresa_actual', emp::text, true);
                DELETE FROM inventario.ubicacion_defecto u WHERE u.empresa_id = emp AND (u.producto_id = p_id OR u.familia_id = p_id);
                IF to_regclass('inventario.nivel_stock') IS NOT NULL THEN
                    DELETE FROM inventario.nivel_stock n WHERE n.empresa_id = emp AND n.producto_id = p_id;
                END IF;
            END LOOP;
            PERFORM set_config('app.empresa_actual', original, true);
        END $f$;
        """;

    /// <summary>
    /// <c>alxor_uso_tipo_tercero(nombre)</c>: dónde guardan otros módulos, por su nombre, un tipo de cliente/proveedor,
    /// en cada empresa del grupo: reglas de contabilización de ventas (<c>regla_venta</c>) y de compras
    /// (<c>regla_compra</c>), conceptos adicionales por defecto de ese tipo de cliente (<c>cargo_defecto</c>) o de proveedor (<c>concepto_compra</c>), cuentas de
    /// artículos y familias para ese tipo (<c>cuenta_venta</c>, <c>cuenta_compra</c>), sus precios especiales
    /// (<c>precio_especial</c>) y las referencias que da a los artículos (<c>referencia_articulo</c>), con la empresa
    /// «todas las empresas» si son del grupo. Una fila por
    /// sitio y empresa con su cantidad. Compara sin distinguir mayúsculas y filtra la empresa también a mano, para no
    /// depender de que la RLS se aplique al rol de la conexión.
    /// </summary>
    public const string FuncionUsoTipoTercero = """
        DROP FUNCTION IF EXISTS public.alxor_uso_tipo_tercero(text);
        CREATE FUNCTION public.alxor_uso_tipo_tercero(p_nombre text)
        RETURNS TABLE (o_origen text, o_empresa text, o_cantidad integer)
        LANGUAGE plpgsql VOLATILE SET search_path = pg_catalog, public AS $f$
        DECLARE
            original text := coalesce(current_setting('app.empresa_actual', true), '');
            grupo uuid := NULLIF(current_setting('app.grupo_actual', true), '')::uuid;
            emp record;
            n integer;
        BEGIN
            IF grupo IS NULL THEN
                RAISE EXCEPTION 'alxor_uso_tipo_tercero necesita un grupo seleccionado (app.grupo_actual).';
            END IF;
            FOR emp IN SELECT e.id, e.razon_social FROM organizacion.empresa e WHERE e.grupo_id = grupo ORDER BY e.razon_social LOOP
                PERFORM set_config('app.empresa_actual', emp.id::text, true);
                SELECT count(*) INTO n FROM contabilidad.regla_contabilizacion r
                WHERE r.empresa_id = emp.id AND r.sentido = 'Venta' AND lower(r.tipo_tercero) = lower(p_nombre);
                IF n > 0 THEN o_origen := 'regla_venta'; o_empresa := emp.razon_social; o_cantidad := n; RETURN NEXT; END IF;
                SELECT count(*) INTO n FROM contabilidad.regla_contabilizacion r
                WHERE r.empresa_id = emp.id AND r.sentido = 'Compra' AND lower(r.tipo_tercero) = lower(p_nombre);
                IF n > 0 THEN o_origen := 'regla_compra'; o_empresa := emp.razon_social; o_cantidad := n; RETURN NEXT; END IF;
                SELECT count(*) INTO n FROM facturacion.cargo_abono_defecto c
                WHERE c.empresa_id = emp.id AND c.ambito = 'TipoCliente' AND lower(c.tipo_cliente_destino) = lower(p_nombre);
                IF n > 0 THEN o_origen := 'cargo_defecto'; o_empresa := emp.razon_social; o_cantidad := n; RETURN NEXT; END IF;
                IF to_regclass('compras.concepto_defecto') IS NOT NULL THEN
                    SELECT count(*) INTO n FROM compras.concepto_defecto c
                    WHERE c.empresa_id = emp.id AND c.ambito = 'TipoProveedor' AND lower(c.tipo_proveedor_destino) = lower(p_nombre);
                    IF n > 0 THEN o_origen := 'concepto_compra'; o_empresa := emp.razon_social; o_cantidad := n; RETURN NEXT; END IF;
                END IF;
                SELECT count(*) INTO n FROM catalogo.cuenta_articulo c
                WHERE c.empresa_id = emp.id AND c.uso IN ('Ventas', 'DevolucionVentas') AND lower(c.tipo_tercero) = lower(p_nombre);
                IF n > 0 THEN o_origen := 'cuenta_venta'; o_empresa := emp.razon_social; o_cantidad := n; RETURN NEXT; END IF;
                SELECT count(*) INTO n FROM catalogo.cuenta_articulo c
                WHERE c.empresa_id = emp.id AND c.uso IN ('Compras', 'DevolucionCompras') AND lower(c.tipo_tercero) = lower(p_nombre);
                IF n > 0 THEN o_origen := 'cuenta_compra'; o_empresa := emp.razon_social; o_cantidad := n; RETURN NEXT; END IF;
                SELECT count(*) INTO n FROM catalogo.linea_precio_venta l JOIN catalogo.tarifa t ON t.id = l.tarifa_id
                JOIN terceros.categoria_tercero x ON x.id = t.tipo_cliente_id
                WHERE t.empresa_id = emp.id AND x.grupo_id = grupo AND lower(x.nombre) = lower(p_nombre);
                IF n > 0 THEN o_origen := 'precio_especial'; o_empresa := emp.razon_social; o_cantidad := n; RETURN NEXT; END IF;
            END LOOP;
            PERFORM set_config('app.empresa_actual', original, true);
            SELECT count(*) INTO n FROM catalogo.linea_precio_venta l JOIN catalogo.tarifa t ON t.id = l.tarifa_id
            JOIN terceros.categoria_tercero x ON x.id = t.tipo_cliente_id
            WHERE t.empresa_id IS NULL AND t.grupo_id = grupo AND x.grupo_id = grupo AND lower(x.nombre) = lower(p_nombre);
            IF n > 0 THEN o_origen := 'precio_especial'; o_empresa := 'todas las empresas'; o_cantidad := n; RETURN NEXT; END IF;
            SELECT count(*) INTO n FROM catalogo.referencia_cliente r JOIN terceros.categoria_tercero x ON x.id = r.tipo_cliente_id
            WHERE r.grupo_id = grupo AND x.grupo_id = grupo AND lower(x.nombre) = lower(p_nombre);
            IF n > 0 THEN o_origen := 'referencia_articulo'; o_empresa := 'todas las empresas'; o_cantidad := n; RETURN NEXT; END IF;
        END $f$;
        """;

    /// <summary>
    /// <c>alxor_renombrar_tipo_tercero(anterior, nuevo)</c>: lleva el nombre nuevo de un tipo de cliente/proveedor a lo
    /// que otros módulos guardan con el anterior en todas las empresas del grupo: reglas de contabilización, cuentas de
    /// artículos y familias, cargos y abonos por defecto y documentos aún pendientes de contabilizar (para que sigan casando con sus reglas). Los ya
    /// contabilizados conservan el nombre con el que se contabilizaron. Va en la misma transacción que el cambio del
    /// tipo y los clientes y proveedores.
    /// </summary>
    public const string FuncionRenombrarTipoTercero = """
        DROP FUNCTION IF EXISTS public.alxor_renombrar_tipo_tercero(text, text);
        CREATE FUNCTION public.alxor_renombrar_tipo_tercero(p_anterior text, p_nuevo text) RETURNS integer
        LANGUAGE plpgsql VOLATILE SET search_path = pg_catalog, public AS $f$
        DECLARE
            original text := coalesce(current_setting('app.empresa_actual', true), '');
            grupo uuid := NULLIF(current_setting('app.grupo_actual', true), '')::uuid;
            emp uuid;
            n integer;
            total integer := 0;
        BEGIN
            IF grupo IS NULL THEN
                RAISE EXCEPTION 'alxor_renombrar_tipo_tercero necesita un grupo seleccionado (app.grupo_actual).';
            END IF;
            IF coalesce(btrim(p_nuevo), '') = '' THEN
                RAISE EXCEPTION 'alxor_renombrar_tipo_tercero necesita el nombre nuevo.';
            END IF;
            FOR emp IN SELECT e.id FROM organizacion.empresa e WHERE e.grupo_id = grupo LOOP
                PERFORM set_config('app.empresa_actual', emp::text, true);
                UPDATE contabilidad.regla_contabilizacion SET tipo_tercero = p_nuevo
                WHERE empresa_id = emp AND lower(tipo_tercero) = lower(p_anterior);
                GET DIAGNOSTICS n = ROW_COUNT; total := total + n;
                UPDATE facturacion.cargo_abono_defecto SET tipo_cliente_destino = p_nuevo
                WHERE empresa_id = emp AND lower(tipo_cliente_destino) = lower(p_anterior);
                GET DIAGNOSTICS n = ROW_COUNT; total := total + n;
                IF to_regclass('compras.concepto_defecto') IS NOT NULL THEN
                    UPDATE compras.concepto_defecto SET tipo_proveedor_destino = p_nuevo
                    WHERE empresa_id = emp AND lower(tipo_proveedor_destino) = lower(p_anterior);
                    GET DIAGNOSTICS n = ROW_COUNT; total := total + n;
                END IF;
                UPDATE catalogo.cuenta_articulo SET tipo_tercero = p_nuevo
                WHERE empresa_id = emp AND tipo_tercero <> '' AND lower(tipo_tercero) = lower(p_anterior);
                GET DIAGNOSTICS n = ROW_COUNT; total := total + n;
                UPDATE contabilidad.documento_pendiente SET tipo_tercero = p_nuevo
                WHERE empresa_id = emp AND estado = 'Pendiente' AND lower(tipo_tercero) = lower(p_anterior);
                GET DIAGNOSTICS n = ROW_COUNT; total := total + n;
            END LOOP;
            PERFORM set_config('app.empresa_actual', original, true);
            RETURN total;
        END $f$;
        """;

    /// <summary>
    /// <c>alxor_reglas_de_familia(nombre)</c>: cuántas reglas de contabilización, en todas las empresas del grupo, son para
    /// una familia de artículos con ese nombre (se guardan por el nombre, sin distinguir mayúsculas).
    /// </summary>
    public const string FuncionReglasDeFamilia = """
        DROP FUNCTION IF EXISTS public.alxor_reglas_de_familia(text);
        CREATE FUNCTION public.alxor_reglas_de_familia(p_nombre text) RETURNS integer
        LANGUAGE plpgsql VOLATILE SET search_path = pg_catalog, public AS $f$
        DECLARE
            original text := coalesce(current_setting('app.empresa_actual', true), '');
            grupo uuid := NULLIF(current_setting('app.grupo_actual', true), '')::uuid;
            emp uuid;
            n integer;
            total integer := 0;
        BEGIN
            IF grupo IS NULL THEN
                RAISE EXCEPTION 'alxor_reglas_de_familia necesita un grupo seleccionado (app.grupo_actual).';
            END IF;
            FOR emp IN SELECT e.id FROM organizacion.empresa e WHERE e.grupo_id = grupo LOOP
                PERFORM set_config('app.empresa_actual', emp::text, true);
                SELECT count(*) INTO n FROM contabilidad.regla_contabilizacion r WHERE r.empresa_id = emp AND lower(r.familia) = lower(p_nombre);
                total := total + n;
            END LOOP;
            PERFORM set_config('app.empresa_actual', original, true);
            RETURN total;
        END $f$;
        """;

    /// <summary>
    /// <c>alxor_renombrar_familia(anterior, nuevo, queda_otra)</c>: lleva el nombre nuevo de una familia de artículos a las
    /// reglas de contabilización y a los documentos pendientes de contabilizar de todas las empresas del grupo. Si otra
    /// familia se sigue llamando como antes, sus reglas y sus documentos se quedan y la renombrada recibe una copia de las
    /// reglas. Una regla que ya exista con el nombre nuevo (mismo sentido y tipo de tercero) no se duplica. Va en la misma
    /// transacción que el cambio de la familia.
    /// </summary>
    public const string FuncionRenombrarFamilia = """
        DROP FUNCTION IF EXISTS public.alxor_renombrar_familia(text, text, boolean);
        CREATE FUNCTION public.alxor_renombrar_familia(p_anterior text, p_nuevo text, p_queda_otra boolean) RETURNS integer
        LANGUAGE plpgsql VOLATILE SET search_path = pg_catalog, public AS $f$
        DECLARE
            original text := coalesce(current_setting('app.empresa_actual', true), '');
            grupo uuid := NULLIF(current_setting('app.grupo_actual', true), '')::uuid;
            emp uuid;
            n integer;
            total integer := 0;
        BEGIN
            IF grupo IS NULL THEN
                RAISE EXCEPTION 'alxor_renombrar_familia necesita un grupo seleccionado (app.grupo_actual).';
            END IF;
            IF coalesce(btrim(p_nuevo), '') = '' THEN
                RAISE EXCEPTION 'alxor_renombrar_familia necesita el nombre nuevo.';
            END IF;
            FOR emp IN SELECT e.id FROM organizacion.empresa e WHERE e.grupo_id = grupo LOOP
                PERFORM set_config('app.empresa_actual', emp::text, true);
                IF p_queda_otra THEN
                    INSERT INTO contabilidad.regla_contabilizacion (id, empresa_id, sentido, familia, tipo_tercero, cuenta_codigo)
                    SELECT gen_random_uuid(), r.empresa_id, r.sentido, p_nuevo, r.tipo_tercero, r.cuenta_codigo
                    FROM contabilidad.regla_contabilizacion r
                    WHERE r.empresa_id = emp AND lower(r.familia) = lower(p_anterior) AND lower(p_anterior) <> lower(p_nuevo)
                      AND NOT EXISTS (SELECT 1 FROM contabilidad.regla_contabilizacion x
                                      WHERE x.empresa_id = emp AND x.sentido = r.sentido AND lower(x.familia) = lower(p_nuevo)
                                        AND lower(coalesce(x.tipo_tercero, '')) = lower(coalesce(r.tipo_tercero, '')));
                    GET DIAGNOSTICS n = ROW_COUNT; total := total + n;
                ELSE
                    UPDATE contabilidad.regla_contabilizacion r SET familia = p_nuevo
                    WHERE r.empresa_id = emp AND lower(r.familia) = lower(p_anterior)
                      AND NOT EXISTS (SELECT 1 FROM contabilidad.regla_contabilizacion x
                                      WHERE x.empresa_id = emp AND x.id <> r.id AND x.sentido = r.sentido
                                        AND lower(p_anterior) <> lower(p_nuevo) AND lower(x.familia) = lower(p_nuevo)
                                        AND lower(coalesce(x.tipo_tercero, '')) = lower(coalesce(r.tipo_tercero, '')));
                    GET DIAGNOSTICS n = ROW_COUNT; total := total + n;
                    UPDATE contabilidad.documento_pendiente SET familia = p_nuevo
                    WHERE empresa_id = emp AND estado = 'Pendiente' AND lower(familia) = lower(p_anterior);
                    GET DIAGNOSTICS n = ROW_COUNT; total := total + n;
                END IF;
            END LOOP;
            PERFORM set_config('app.empresa_actual', original, true);
            RETURN total;
        END $f$;
        """;

    /// <summary>
    /// <c>alxor_articulos_con_existencias(ids)</c>: cuáles de esos artículos tienen existencias (también negativas) en alguna
    /// empresa del grupo: en ellos no se cambia si llevan stock ni el lote.
    /// </summary>
    public const string FuncionArticulosConExistencias = """
        DROP FUNCTION IF EXISTS public.alxor_articulos_con_existencias(uuid[]);
        CREATE FUNCTION public.alxor_articulos_con_existencias(p_ids uuid[]) RETURNS SETOF uuid
        LANGUAGE plpgsql VOLATILE SET search_path = pg_catalog, public AS $f$
        DECLARE
            original text := coalesce(current_setting('app.empresa_actual', true), '');
            grupo uuid := NULLIF(current_setting('app.grupo_actual', true), '')::uuid;
            emp uuid;
        BEGIN
            IF grupo IS NULL THEN
                RAISE EXCEPTION 'alxor_articulos_con_existencias necesita un grupo seleccionado (app.grupo_actual).';
            END IF;
            FOR emp IN SELECT e.id FROM organizacion.empresa e WHERE e.grupo_id = grupo LOOP
                PERFORM set_config('app.empresa_actual', emp::text, true);
                RETURN QUERY SELECT DISTINCT x.producto_id FROM inventario.existencia x
                    WHERE x.empresa_id = emp AND x.producto_id = ANY (p_ids) AND x.cantidad <> 0;
            END LOOP;
            PERFORM set_config('app.empresa_actual', original, true);
        END $f$;
        """;

    /// <summary>
    /// <c>alxor_stock_en_almacen(almacen, ubicaciones)</c>: las empresas del grupo con existencias (también negativas) o reservas en un
    /// almacén o, si se indican, en alguna de esas ubicaciones, con cuántos artículos. El almacén se comparte, pero cada empresa solo ve
    /// las suyas, y con las de cualquiera no se da de baja.
    /// </summary>
    public const string FuncionStockEnAlmacen = """
        DROP FUNCTION IF EXISTS public.alxor_stock_en_almacen(uuid, uuid[]);
        CREATE FUNCTION public.alxor_stock_en_almacen(p_almacen uuid, p_ubicaciones uuid[])
        RETURNS TABLE (o_empresa_id uuid, o_empresa text, o_articulos integer)
        LANGUAGE plpgsql VOLATILE SET search_path = pg_catalog, public AS $f$
        DECLARE
            original text := coalesce(current_setting('app.empresa_actual', true), '');
            grupo uuid := NULLIF(current_setting('app.grupo_actual', true), '')::uuid;
            emp record;
            n integer;
        BEGIN
            IF grupo IS NULL THEN
                RAISE EXCEPTION 'alxor_stock_en_almacen necesita un grupo seleccionado (app.grupo_actual).';
            END IF;
            FOR emp IN SELECT e.id, e.razon_social FROM organizacion.empresa e WHERE e.grupo_id = grupo ORDER BY e.razon_social LOOP
                PERFORM set_config('app.empresa_actual', emp.id::text, true);
                SELECT count(*) INTO n FROM (
                    SELECT x.producto_id FROM inventario.existencia x
                    WHERE x.empresa_id = emp.id AND x.almacen_id = p_almacen AND x.cantidad <> 0
                      AND (p_ubicaciones IS NULL OR x.ubicacion_id = ANY (p_ubicaciones))
                    UNION
                    SELECT r.producto_id FROM inventario.reserva_stock r
                    WHERE r.empresa_id = emp.id AND r.almacen_id = p_almacen AND r.estado = 'Activa'
                      AND (p_ubicaciones IS NULL OR r.ubicacion_id = ANY (p_ubicaciones))) a;
                IF n > 0 THEN o_empresa_id := emp.id; o_empresa := emp.razon_social; o_articulos := n; RETURN NEXT; END IF;
            END LOOP;
            PERFORM set_config('app.empresa_actual', original, true);
        END $f$;
        """;

    /// <summary>
    /// <c>alxor_codigo_de_almacen(codigo, excepto)</c>: ¿hay ya otro almacén en el grupo con ese código, aunque sea de otra empresa y no
    /// lo comparta? El código es único en el grupo.
    /// </summary>
    public const string FuncionCodigoDeAlmacen = """
        DROP FUNCTION IF EXISTS public.alxor_codigo_de_almacen(text, uuid);
        CREATE FUNCTION public.alxor_codigo_de_almacen(p_codigo text, p_excepto uuid) RETURNS boolean
        LANGUAGE plpgsql VOLATILE SET search_path = pg_catalog, public AS $f$
        DECLARE
            original text := coalesce(current_setting('app.empresa_actual', true), '');
            grupo uuid := NULLIF(current_setting('app.grupo_actual', true), '')::uuid;
            emp uuid;
            hay boolean := false;
        BEGIN
            IF grupo IS NULL THEN
                RAISE EXCEPTION 'alxor_codigo_de_almacen necesita un grupo seleccionado (app.grupo_actual).';
            END IF;
            FOR emp IN SELECT e.id FROM organizacion.empresa e WHERE e.grupo_id = grupo LOOP
                PERFORM set_config('app.empresa_actual', emp::text, true);
                SELECT EXISTS (SELECT 1 FROM inventario.almacen a
                               WHERE a.grupo_id = grupo AND lower(a.codigo) = lower(p_codigo) AND a.id IS DISTINCT FROM p_excepto) INTO hay;
                EXIT WHEN hay;
            END LOOP;
            PERFORM set_config('app.empresa_actual', original, true);
            RETURN hay;
        END $f$;
        """;
}
