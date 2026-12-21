using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ArticuloIdentificacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "alias",
                schema: "catalogo",
                table: "producto",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "clase",
                schema: "catalogo",
                table: "producto",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Mercaderia");

            migrationBuilder.AddColumn<string>(
                name: "descripcion",
                schema: "catalogo",
                table: "producto",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "descripcion_corta",
                schema: "catalogo",
                table: "producto",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "catalogo",
                table: "producto",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "se_compra",
                schema: "catalogo",
                table: "producto",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "se_vende",
                schema: "catalogo",
                table: "producto",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "tiene_imagen",
                schema: "catalogo",
                table: "producto",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Datos anteriores: la clase sale del tipo; los artículos sin código reciben el siguiente número libre de su
            // grupo, y los códigos repetidos (sin distinguir mayúsculas) se distinguen con un sufijo «-2», «-3»… en los
            // más recientes. Después el código es obligatorio y único.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["catalogo.producto"],
                """
                UPDATE catalogo.producto SET clase = 'Servicio' WHERE tipo = 'Servicio';
                UPDATE catalogo.producto SET referencia = btrim(referencia) WHERE referencia IS NOT NULL AND referencia <> btrim(referencia);

                WITH base AS (
                  SELECT grupo_id,
                         COALESCE(MAX(CASE WHEN referencia ~ '^[0-9]{1,18}$' THEN referencia::bigint END), 0) AS mayor,
                         COALESCE(MAX(CASE WHEN referencia ~ '^[0-9]{1,18}$' THEN length(referencia) END), 0) AS anchura
                    FROM catalogo.producto
                   GROUP BY grupo_id),
                sin_codigo AS (
                  SELECT id, grupo_id, row_number() OVER (PARTITION BY grupo_id ORDER BY creado_en, id) AS n
                    FROM catalogo.producto
                   WHERE NULLIF(referencia, '') IS NULL)
                UPDATE catalogo.producto p
                   SET referencia = lpad((b.mayor + s.n)::text, greatest(b.anchura, length((b.mayor + s.n)::text)), '0')
                  FROM sin_codigo s JOIN base b ON b.grupo_id = s.grupo_id
                 WHERE p.id = s.id;

                DECLARE
                  d record;
                  k int;
                  candidato text;
                BEGIN
                  FOR d IN
                    SELECT id, grupo_id, referencia
                      FROM (SELECT id, grupo_id, referencia,
                                   row_number() OVER (PARTITION BY grupo_id, lower(referencia) ORDER BY creado_en, id) AS rn
                              FROM catalogo.producto) x
                     WHERE rn > 1
                  LOOP
                    k := 2;
                    LOOP
                      candidato := left(d.referencia, 55) || '-' || k;
                      EXIT WHEN NOT EXISTS (SELECT 1 FROM catalogo.producto
                                             WHERE grupo_id = d.grupo_id AND lower(referencia) = lower(candidato));
                      k := k + 1;
                    END LOOP;
                    UPDATE catalogo.producto SET referencia = candidato WHERE id = d.id;
                  END LOOP;
                END;
                """));

            migrationBuilder.AlterColumn<string>(
                name: "referencia",
                schema: "catalogo",
                table: "producto",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(60)",
                oldMaxLength: 60,
                oldNullable: true);

            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_producto_grupo_codigo ON catalogo.producto (grupo_id, lower(referencia));");

            migrationBuilder.CreateTable(
                name: "imagen_articulo",
                schema: "catalogo",
                columns: table => new
                {
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contenido = table.Column<byte[]>(type: "bytea", nullable: false),
                    tipo_contenido = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_imagen_articulo", x => x.producto_id);
                    table.ForeignKey(
                        name: "FK_imagen_articulo_producto_producto_id",
                        column: x => x.producto_id,
                        principalSchema: "catalogo",
                        principalTable: "producto",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ActivarPorGrupo("catalogo", "imagen_articulo"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "imagen_articulo",
                schema: "catalogo");

            migrationBuilder.Sql("DROP INDEX IF EXISTS catalogo.ux_producto_grupo_codigo;");

            migrationBuilder.DropColumn(
                name: "alias",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "clase",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "descripcion",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "descripcion_corta",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "se_compra",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "se_vende",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "tiene_imagen",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.AlterColumn<string>(
                name: "referencia",
                schema: "catalogo",
                table: "producto",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(60)",
                oldMaxLength: 60);
        }
    }
}
