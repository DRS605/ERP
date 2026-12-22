using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FamiliaCompleta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "clase",
                schema: "catalogo",
                table: "familia",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "codigo_intrastat",
                schema: "catalogo",
                table: "familia",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "controlar_stock",
                schema: "catalogo",
                table: "familia",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "catalogo",
                table: "familia",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pais_origen",
                schema: "catalogo",
                table: "familia",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "prefijo_articulos",
                schema: "catalogo",
                table: "familia",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "se_compra",
                schema: "catalogo",
                table: "familia",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "se_vende",
                schema: "catalogo",
                table: "familia",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "seguimiento",
                schema: "catalogo",
                table: "familia",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "unidad",
                schema: "catalogo",
                table: "familia",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            // Datos anteriores. Familias: las que no tienen código reciben el siguiente número libre de su grupo, y los
            // repetidos (sin distinguir mayúsculas) se distinguen con «-2», «-3»… en las más recientes; después el código es
            // obligatorio y único. Un margen del 100 % no se puede alcanzar: se quita. Artículos: el nombre escrito de su
            // familia vuelve a ser el que tiene ahora; los que solo la tenían escrita se enlazan con ella si no hay otra que
            // se llame igual; y las variantes sin familia toman la de su plantilla.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["catalogo.familia", "catalogo.producto"],
                """
                UPDATE catalogo.familia SET margen_objetivo = NULL WHERE margen_objetivo >= 100 OR margen_objetivo < 0;
                UPDATE catalogo.familia SET codigo = btrim(codigo) WHERE codigo IS NOT NULL AND codigo <> btrim(codigo);

                WITH base AS (
                  SELECT grupo_id,
                         COALESCE(MAX(CASE WHEN codigo ~ '^[0-9]{1,18}$' THEN codigo::bigint END), 0) AS mayor,
                         GREATEST(COALESCE(MAX(CASE WHEN codigo ~ '^[0-9]{1,18}$' THEN length(codigo) END), 0), 3) AS anchura
                    FROM catalogo.familia
                   GROUP BY grupo_id),
                sin_codigo AS (
                  SELECT id, grupo_id, row_number() OVER (PARTITION BY grupo_id ORDER BY creado_en, id) AS n
                    FROM catalogo.familia
                   WHERE NULLIF(codigo, '') IS NULL)
                UPDATE catalogo.familia f
                   SET codigo = lpad((b.mayor + s.n)::text, greatest(b.anchura, length((b.mayor + s.n)::text)), '0')
                  FROM sin_codigo s JOIN base b ON b.grupo_id = s.grupo_id
                 WHERE f.id = s.id;

                DECLARE
                  d record;
                  k int;
                  candidato text;
                BEGIN
                  FOR d IN
                    SELECT id, grupo_id, codigo
                      FROM (SELECT id, grupo_id, codigo,
                                   row_number() OVER (PARTITION BY grupo_id, lower(codigo) ORDER BY creado_en, id) AS rn
                              FROM catalogo.familia) x
                     WHERE rn > 1
                  LOOP
                    k := 2;
                    LOOP
                      candidato := left(d.codigo, 15) || '-' || k;
                      EXIT WHEN NOT EXISTS (SELECT 1 FROM catalogo.familia
                                             WHERE grupo_id = d.grupo_id AND lower(codigo) = lower(candidato));
                      k := k + 1;
                    END LOOP;
                    UPDATE catalogo.familia SET codigo = candidato WHERE id = d.id;
                  END LOOP;
                END;

                UPDATE catalogo.producto p SET familia = f.nombre
                  FROM catalogo.familia f
                 WHERE f.id = p.familia_id AND p.familia IS DISTINCT FROM f.nombre;

                UPDATE catalogo.producto p SET familia_id = f.id, familia = f.nombre
                  FROM catalogo.familia f
                 WHERE p.familia_id IS NULL AND btrim(COALESCE(p.familia, '')) <> ''
                   AND f.grupo_id = p.grupo_id AND lower(f.nombre) = lower(btrim(p.familia))
                   AND NOT EXISTS (SELECT 1 FROM catalogo.familia o
                                    WHERE o.grupo_id = f.grupo_id AND o.id <> f.id AND lower(o.nombre) = lower(f.nombre));

                UPDATE catalogo.producto v SET familia_id = p.familia_id, familia = p.familia
                  FROM catalogo.producto p
                 WHERE v.producto_padre_id = p.id AND v.familia_id IS NULL AND btrim(COALESCE(v.familia, '')) = ''
                   AND (p.familia_id IS NOT NULL OR btrim(COALESCE(p.familia, '')) <> '');
                """));

            migrationBuilder.AlterColumn<string>(
                name: "codigo",
                schema: "catalogo",
                table: "familia",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_familia_grupo_codigo ON catalogo.familia (grupo_id, lower(codigo));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS catalogo.ux_familia_grupo_codigo;");

            migrationBuilder.DropColumn(
                name: "clase",
                schema: "catalogo",
                table: "familia");

            migrationBuilder.DropColumn(
                name: "codigo_intrastat",
                schema: "catalogo",
                table: "familia");

            migrationBuilder.DropColumn(
                name: "controlar_stock",
                schema: "catalogo",
                table: "familia");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "catalogo",
                table: "familia");

            migrationBuilder.DropColumn(
                name: "pais_origen",
                schema: "catalogo",
                table: "familia");

            migrationBuilder.DropColumn(
                name: "prefijo_articulos",
                schema: "catalogo",
                table: "familia");

            migrationBuilder.DropColumn(
                name: "se_compra",
                schema: "catalogo",
                table: "familia");

            migrationBuilder.DropColumn(
                name: "se_vende",
                schema: "catalogo",
                table: "familia");

            migrationBuilder.DropColumn(
                name: "seguimiento",
                schema: "catalogo",
                table: "familia");

            migrationBuilder.DropColumn(
                name: "unidad",
                schema: "catalogo",
                table: "familia");

            migrationBuilder.AlterColumn<string>(
                name: "codigo",
                schema: "catalogo",
                table: "familia",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20);
        }
    }
}
