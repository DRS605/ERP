using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class TarifasCompletas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_tarifa_grupo_codigo",
                schema: "catalogo",
                table: "tarifa");

            migrationBuilder.DropIndex(
                name: "ux_tarifa_grupo_nombre",
                schema: "catalogo",
                table: "tarifa");

            migrationBuilder.AddColumn<string>(
                name: "descripcion",
                schema: "catalogo",
                table: "tarifa",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "divisa",
                schema: "catalogo",
                table: "tarifa",
                type: "character varying(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "EUR");

            migrationBuilder.AddColumn<Guid>(
                name: "empresa_id",
                schema: "catalogo",
                table: "tarifa",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "permite_cambiar_precio",
                schema: "catalogo",
                table: "tarifa",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "precios_con_iva",
                schema: "catalogo",
                table: "tarifa",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "cambio_precio_venta",
                schema: "catalogo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tarifa_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    familia_id = table.Column<Guid>(type: "uuid", nullable: true),
                    desde = table.Column<DateOnly>(type: "date", nullable: true),
                    hasta = table.Column<DateOnly>(type: "date", nullable: true),
                    cantidad_desde = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    precio_anterior = table.Column<decimal>(type: "numeric(14,4)", nullable: true),
                    variacion_anterior = table.Column<decimal>(type: "numeric(14,4)", nullable: true),
                    descuento_anterior = table.Column<decimal>(type: "numeric(5,2)", nullable: true),
                    unidad_anterior = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    precio_por_anterior = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    precio_nuevo = table.Column<decimal>(type: "numeric(14,4)", nullable: true),
                    variacion_nueva = table.Column<decimal>(type: "numeric(14,4)", nullable: true),
                    descuento_nuevo = table.Column<decimal>(type: "numeric(5,2)", nullable: true),
                    unidad_nueva = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    precio_por_nuevo = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    proceso = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    usuario = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    registrado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cambio_precio_venta", x => x.id);
                    table.ForeignKey(
                        name: "FK_cambio_precio_venta_familia_familia_id",
                        column: x => x.familia_id,
                        principalSchema: "catalogo",
                        principalTable: "familia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_cambio_precio_venta_producto_producto_id",
                        column: x => x.producto_id,
                        principalSchema: "catalogo",
                        principalTable: "producto",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_cambio_precio_venta_tarifa_tarifa_id",
                        column: x => x.tarifa_id,
                        principalSchema: "catalogo",
                        principalTable: "tarifa",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "linea_precio_venta",
                schema: "catalogo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tarifa_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    familia_id = table.Column<Guid>(type: "uuid", nullable: true),
                    unidad = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    precio_por = table.Column<decimal>(type: "numeric(18,6)", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_linea_precio_venta", x => x.id);
                    table.ForeignKey(
                        name: "FK_linea_precio_venta_tarifa_tarifa_id",
                        column: x => x.tarifa_id,
                        principalSchema: "catalogo",
                        principalTable: "tarifa",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "precio_venta",
                schema: "catalogo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    desde = table.Column<DateOnly>(type: "date", nullable: false),
                    hasta = table.Column<DateOnly>(type: "date", nullable: true),
                    cantidad_desde = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    precio = table.Column<decimal>(type: "numeric(14,4)", nullable: true),
                    variacion = table.Column<decimal>(type: "numeric(14,4)", nullable: false),
                    descuento = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    proceso = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    linea_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_precio_venta", x => x.id);
                    table.ForeignKey(
                        name: "FK_precio_venta_linea_precio_venta_linea_id",
                        column: x => x.linea_id,
                        principalSchema: "catalogo",
                        principalTable: "linea_precio_venta",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ux_tarifa_codigo",
                schema: "catalogo",
                table: "tarifa",
                columns: new[] { "grupo_id", "empresa_id", "codigo" },
                unique: true,
                filter: "codigo IS NOT NULL")
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ux_tarifa_nombre",
                schema: "catalogo",
                table: "tarifa",
                columns: new[] { "grupo_id", "empresa_id", "nombre" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_cambio_precio_venta_familia",
                schema: "catalogo",
                table: "cambio_precio_venta",
                column: "familia_id");

            migrationBuilder.CreateIndex(
                name: "ix_cambio_precio_venta_producto",
                schema: "catalogo",
                table: "cambio_precio_venta",
                column: "producto_id");

            migrationBuilder.CreateIndex(
                name: "ix_cambio_precio_venta_tarifa",
                schema: "catalogo",
                table: "cambio_precio_venta",
                columns: new[] { "tarifa_id", "registrado_en" });

            migrationBuilder.CreateIndex(
                name: "ix_linea_precio_venta_producto",
                schema: "catalogo",
                table: "linea_precio_venta",
                column: "producto_id");

            migrationBuilder.CreateIndex(
                name: "ux_linea_precio_venta_familia",
                schema: "catalogo",
                table: "linea_precio_venta",
                columns: new[] { "tarifa_id", "familia_id" },
                unique: true,
                filter: "familia_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_linea_precio_venta_producto",
                schema: "catalogo",
                table: "linea_precio_venta",
                columns: new[] { "tarifa_id", "producto_id" },
                unique: true,
                filter: "producto_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_linea_precio_venta_todos",
                schema: "catalogo",
                table: "linea_precio_venta",
                column: "tarifa_id",
                unique: true,
                filter: "producto_id IS NULL AND familia_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_precio_venta",
                schema: "catalogo",
                table: "precio_venta",
                columns: new[] { "linea_id", "desde", "cantidad_desde" },
                unique: true);

            // Cada precio que había pasa a ser la línea de su artículo, en su unidad base y desde siempre.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["catalogo.precio_tarifa", "catalogo.tarifa", "catalogo.producto"],
                """
                INSERT INTO catalogo.linea_precio_venta (id, grupo_id, tarifa_id, producto_id, unidad, precio_por, creado_en, actualizado_en)
                SELECT v.id, v.grupo_id, v.tarifa_id, v.producto_id, p.unidad, 1, v.creado_en, v.actualizado_en
                  FROM catalogo.precio_tarifa v
                  JOIN catalogo.tarifa t ON t.id = v.tarifa_id
                  JOIN catalogo.producto p ON p.id = v.producto_id;
                INSERT INTO catalogo.precio_venta (id, linea_id, desde, cantidad_desde, precio, variacion, descuento, proceso, actualizado_en)
                SELECT v.id, l.id, '-infinity', 0, v.precio, 0, v.descuento_porcentaje, 'Manual', v.actualizado_en
                  FROM catalogo.precio_tarifa v
                  JOIN catalogo.linea_precio_venta l ON l.id = v.id;
                """));

            migrationBuilder.DropTable(
                name: "precio_tarifa",
                schema: "catalogo");

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ActivarPorGrupo("catalogo", "linea_precio_venta"));
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ActivarPorGrupo("catalogo", "cambio_precio_venta"));

            // La tarifa de una empresa solo la ve ella; las demás, todo el grupo.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.DesactivarDelTodo("catalogo", "tarifa"));
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ActivarSi("catalogo", "tarifa", "grupo_id = @grupo AND (empresa_id IS NULL OR empresa_id = @empresa)"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // El nombre y el código vuelven a ser únicos en todo el grupo: el de una empresa que se repita lleva un sufijo.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.DesactivarDelTodo("catalogo", "tarifa"));
            migrationBuilder.Sql("""
                UPDATE catalogo.tarifa t
                   SET nombre = left(t.nombre, 95) || '-' || left(t.id::text, 4), codigo = left(t.codigo, 15) || '-' || upper(left(t.id::text, 4))
                 WHERE t.empresa_id IS NOT NULL
                   AND EXISTS (SELECT 1 FROM catalogo.tarifa o WHERE o.grupo_id = t.grupo_id AND o.id <> t.id AND (o.nombre = t.nombre OR o.codigo = t.codigo));
                """);

            migrationBuilder.DropIndex(
                name: "ux_tarifa_codigo",
                schema: "catalogo",
                table: "tarifa");

            migrationBuilder.DropIndex(
                name: "ux_tarifa_nombre",
                schema: "catalogo",
                table: "tarifa");

            migrationBuilder.DropColumn(
                name: "descripcion",
                schema: "catalogo",
                table: "tarifa");

            migrationBuilder.DropColumn(
                name: "divisa",
                schema: "catalogo",
                table: "tarifa");

            migrationBuilder.DropColumn(
                name: "empresa_id",
                schema: "catalogo",
                table: "tarifa");

            migrationBuilder.DropColumn(
                name: "permite_cambiar_precio",
                schema: "catalogo",
                table: "tarifa");

            migrationBuilder.DropColumn(
                name: "precios_con_iva",
                schema: "catalogo",
                table: "tarifa");

            migrationBuilder.CreateTable(
                name: "precio_tarifa",
                schema: "catalogo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    descuento_porcentaje = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    precio = table.Column<decimal>(type: "numeric(14,4)", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tarifa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_precio_tarifa", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_tarifa_grupo_codigo",
                schema: "catalogo",
                table: "tarifa",
                columns: new[] { "grupo_id", "codigo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_tarifa_grupo_nombre",
                schema: "catalogo",
                table: "tarifa",
                columns: new[] { "grupo_id", "nombre" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_precio_tarifa_tarifa_producto",
                schema: "catalogo",
                table: "precio_tarifa",
                columns: new[] { "tarifa_id", "producto_id" },
                unique: true);

            // Solo cabe un precio por artículo: el de una unidad que vale hoy para la menor cantidad.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["catalogo.linea_precio_venta"],
                """
                INSERT INTO catalogo.precio_tarifa (id, grupo_id, tarifa_id, producto_id, precio, descuento_porcentaje, creado_en, actualizado_en)
                SELECT DISTINCT ON (l.id) l.id, l.grupo_id, l.tarifa_id, l.producto_id, round(v.precio / l.precio_por, 4), v.descuento, l.creado_en, l.actualizado_en
                  FROM catalogo.linea_precio_venta l
                  JOIN catalogo.precio_venta v ON v.linea_id = l.id
                 WHERE l.producto_id IS NOT NULL AND v.precio IS NOT NULL AND v.desde <= CURRENT_DATE AND (v.hasta IS NULL OR v.hasta >= CURRENT_DATE)
                 ORDER BY l.id, v.cantidad_desde, v.desde DESC;
                """));
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ActivarPorGrupo("catalogo", "precio_tarifa"));
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ActivarPorGrupo("catalogo", "tarifa"));

            migrationBuilder.DropTable(
                name: "cambio_precio_venta",
                schema: "catalogo");

            migrationBuilder.DropTable(
                name: "precio_venta",
                schema: "catalogo");

            migrationBuilder.DropTable(
                name: "linea_precio_venta",
                schema: "catalogo");
        }
    }
}
