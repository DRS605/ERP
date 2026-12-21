using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class UnidadesYCodigosBarras : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "factor_venta",
                schema: "catalogo",
                table: "producto",
                type: "numeric(18,6)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,4)");

            migrationBuilder.AlterColumn<decimal>(
                name: "factor_compra",
                schema: "catalogo",
                table: "producto",
                type: "numeric(18,6)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,4)");

            migrationBuilder.CreateTable(
                name: "codigo_barras_articulo",
                schema: "catalogo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    clave = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    tipo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    unidad = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    principal = table.Column<bool>(type: "boolean", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_codigo_barras_articulo", x => x.id);
                    table.ForeignKey(
                        name: "FK_codigo_barras_articulo_producto_producto_id",
                        column: x => x.producto_id,
                        principalSchema: "catalogo",
                        principalTable: "producto",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "unidad_articulo",
                schema: "catalogo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    unidad = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(18,6)", nullable: false),
                    en_unidad = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    factor = table.Column<decimal>(type: "numeric(18,6)", nullable: false),
                    tara = table.Column<decimal>(type: "numeric(12,3)", nullable: true),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_unidad_articulo", x => x.id);
                    table.ForeignKey(
                        name: "FK_unidad_articulo_producto_producto_id",
                        column: x => x.producto_id,
                        principalSchema: "catalogo",
                        principalTable: "producto",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "unidad_medida",
                schema: "catalogo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    nombre = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    plural = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    sinonimos = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    codigo_edi = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    magnitud = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    equivalencia = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    decimales = table.Column<int>(type: "integer", nullable: false),
                    codigo_estandar = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    activa = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_unidad_medida", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_codigo_barras_articulo_producto_id",
                schema: "catalogo",
                table: "codigo_barras_articulo",
                column: "producto_id");

            migrationBuilder.CreateIndex(
                name: "ux_codigo_barras_grupo_clave",
                schema: "catalogo",
                table: "codigo_barras_articulo",
                columns: new[] { "grupo_id", "clave" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_unidad_articulo_unidad",
                schema: "catalogo",
                table: "unidad_articulo",
                columns: new[] { "producto_id", "unidad" },
                unique: true);

            // Un código de unidad por grupo, sin distinguir mayúsculas. La lista estándar se siembra la primera vez que hace
            // falta (MaestroUnidades), junto con las unidades que ya usen los artículos.
            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_unidad_medida_grupo_codigo ON catalogo.unidad_medida (grupo_id, lower(codigo));");

            // Datos anteriores. Unidades: la de compra y la de venta pasan a ser unidades del artículo con su factor. Un
            // factor sin unidad (o con la base) toma la unidad «envase»; la misma unidad con dos factores distintos se
            // separa: la de venta lleva su cantidad («caja 6»). Códigos de barras: los que cuadran con su dígito de control
            // toman su tipo y los demás quedan como internos. Si lo tienen dos artículos, es del más antiguo y el otro lo
            // lleva apuntado en sus observaciones. Un EAN-13 puesto como código del artículo sirve también para leerlo.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["catalogo.producto"],
                """
                UPDATE catalogo.producto
                   SET unidad_compra = NULLIF(btrim(unidad_compra), ''),
                       unidad_venta = NULLIF(btrim(unidad_venta), ''),
                       factor_compra = CASE WHEN factor_compra > 0 THEN factor_compra ELSE 1 END,
                       factor_venta = CASE WHEN factor_venta > 0 THEN factor_venta ELSE 1 END
                 WHERE unidad_compra IS NOT NULL OR unidad_venta IS NOT NULL OR factor_compra <= 0 OR factor_venta <= 0;

                UPDATE catalogo.producto
                   SET unidad_compra = CASE WHEN factor_compra = 1 THEN NULL WHEN lower(unidad) = 'envase' THEN 'envase compra' ELSE 'envase' END
                 WHERE lower(COALESCE(unidad_compra, unidad)) = lower(unidad) AND (unidad_compra IS NOT NULL OR factor_compra <> 1);
                UPDATE catalogo.producto
                   SET unidad_venta = CASE WHEN factor_venta = 1 THEN NULL WHEN lower(unidad) = 'envase' THEN 'envase venta' ELSE 'envase' END
                 WHERE lower(COALESCE(unidad_venta, unidad)) = lower(unidad) AND (unidad_venta IS NOT NULL OR factor_venta <> 1);

                UPDATE catalogo.producto
                   SET unidad_venta = CASE WHEN factor_venta = factor_compra THEN unidad_compra
                                           ELSE left(unidad_venta, 19 - length(trim_scale(factor_venta)::text)) || ' ' || trim_scale(factor_venta)::text END
                 WHERE lower(unidad_venta) = lower(unidad_compra);

                INSERT INTO catalogo.unidad_articulo (id, grupo_id, unidad, cantidad, en_unidad, factor, tara, producto_id)
                SELECT gen_random_uuid(), grupo_id, unidad_compra, factor_compra, NULL::text, factor_compra, NULL::numeric, id
                  FROM catalogo.producto WHERE unidad_compra IS NOT NULL
                UNION ALL
                SELECT gen_random_uuid(), grupo_id, unidad_venta, factor_venta, NULL::text, factor_venta, NULL::numeric, id
                  FROM catalogo.producto WHERE unidad_venta IS NOT NULL AND unidad_venta IS DISTINCT FROM unidad_compra;

                CREATE TEMP TABLE tmp_codigo_barras ON COMMIT DROP AS
                WITH origen AS (
                  SELECT id, grupo_id, creado_en, 1 AS prioridad, codigo_barras AS texto
                    FROM catalogo.producto WHERE NULLIF(btrim(codigo_barras), '') IS NOT NULL
                  UNION ALL
                  SELECT id, grupo_id, creado_en, 2, referencia
                    FROM catalogo.producto WHERE NULLIF(btrim(codigo_barras), '') IS NULL AND referencia ~ '^[0-9]{13}$'),
                limpio AS (
                  SELECT o.*, CASE WHEN regexp_replace(texto, '[[:space:]-]', '', 'g') ~ '^([0-9]{8}|[0-9]{12,14})$'
                                   THEN regexp_replace(texto, '[[:space:]-]', '', 'g') ELSE btrim(texto) END AS codigo
                    FROM origen o),
                comprobado AS (
                  SELECT l.*, CASE WHEN codigo ~ '^([0-9]{8}|[0-9]{12,14})$'
                                   THEN (SELECT sum(substr(codigo, length(codigo) - g + 1, 1)::int * CASE WHEN g % 2 = 0 THEN 3 ELSE 1 END)
                                           FROM generate_series(1, length(codigo)) g) % 10 = 0
                                   ELSE false END AS gtin
                    FROM limpio l),
                clasificado AS (
                  SELECT c.*, CASE WHEN gtin THEN lpad(codigo, 14, '0') ELSE upper(codigo) END AS clave,
                         CASE WHEN NOT gtin THEN 'Interno'
                              WHEN length(codigo) = 8 THEN 'Ean8' WHEN length(codigo) = 12 THEN 'UpcA'
                              WHEN length(codigo) = 13 THEN 'Ean13' ELSE 'Dun14' END AS tipo
                    FROM comprobado c WHERE gtin OR prioridad = 1)
                SELECT k.*, row_number() OVER (PARTITION BY grupo_id, clave ORDER BY prioridad, creado_en, id) AS puesto FROM clasificado k;

                INSERT INTO catalogo.codigo_barras_articulo (id, grupo_id, codigo, clave, tipo, unidad, principal, producto_id)
                SELECT gen_random_uuid(), grupo_id, codigo, clave, tipo, NULL, true, id FROM tmp_codigo_barras WHERE puesto = 1;

                UPDATE catalogo.producto p
                   SET observaciones = left(concat_ws(E'\n', NULLIF(p.observaciones, ''),
                         'Código de barras ' || t.codigo || ' retirado: lo tiene también «' || d.referencia || ' ' || d.nombre || '».'), 2000)
                  FROM tmp_codigo_barras t
                  JOIN tmp_codigo_barras primero ON primero.grupo_id = t.grupo_id AND primero.clave = t.clave AND primero.puesto = 1
                  JOIN catalogo.producto d ON d.id = primero.id
                 WHERE t.puesto > 1 AND t.prioridad = 1 AND p.id = t.id;

                DROP TABLE tmp_codigo_barras;
                """));

            migrationBuilder.DropColumn(
                name: "codigo_barras",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ActivarPorGrupo("catalogo", "unidad_medida"));
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ActivarPorGrupo("catalogo", "unidad_articulo"));
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ActivarPorGrupo("catalogo", "codigo_barras_articulo"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "codigo_barras",
                schema: "catalogo",
                table: "producto",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["catalogo.producto", "catalogo.codigo_barras_articulo"],
                """
                UPDATE catalogo.producto p SET codigo_barras = c.codigo
                  FROM catalogo.codigo_barras_articulo c
                 WHERE c.producto_id = p.id AND c.principal AND length(c.codigo) <= 20;
                """));

            migrationBuilder.DropTable(
                name: "codigo_barras_articulo",
                schema: "catalogo");

            migrationBuilder.DropTable(
                name: "unidad_articulo",
                schema: "catalogo");

            migrationBuilder.DropTable(
                name: "unidad_medida",
                schema: "catalogo");

            migrationBuilder.AlterColumn<decimal>(
                name: "factor_venta",
                schema: "catalogo",
                table: "producto",
                type: "numeric(14,4)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,6)");

            migrationBuilder.AlterColumn<decimal>(
                name: "factor_compra",
                schema: "catalogo",
                table: "producto",
                type: "numeric(14,4)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,6)");
        }
    }
}
