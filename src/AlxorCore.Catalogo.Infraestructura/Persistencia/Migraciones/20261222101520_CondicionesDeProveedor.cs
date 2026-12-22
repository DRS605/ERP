using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CondicionesDeProveedor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "actualizado_en",
                schema: "catalogo",
                table: "proveedor_articulo",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "creado_en",
                schema: "catalogo",
                table: "proveedor_articulo",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<string>(
                name: "descripcion_proveedor",
                schema: "catalogo",
                table: "proveedor_articulo",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "divisa",
                schema: "catalogo",
                table: "proveedor_articulo",
                type: "character varying(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "EUR");

            migrationBuilder.AddColumn<Guid>(
                name: "grupo_id",
                schema: "catalogo",
                table: "proveedor_articulo",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<decimal>(
                name: "multiplo",
                schema: "catalogo",
                table: "proveedor_articulo",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "catalogo",
                table: "proveedor_articulo",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "precio_por",
                schema: "catalogo",
                table: "proveedor_articulo",
                type: "numeric(18,6)",
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<string>(
                name: "unidad_pedido",
                schema: "catalogo",
                table: "proveedor_articulo",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "unidad_precio",
                schema: "catalogo",
                table: "proveedor_articulo",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "precio_proveedor_articulo",
                schema: "catalogo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    desde = table.Column<DateOnly>(type: "date", nullable: false),
                    hasta = table.Column<DateOnly>(type: "date", nullable: true),
                    cantidad_desde = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    precio = table.Column<decimal>(type: "numeric(14,4)", nullable: false),
                    descuento = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    descuento2 = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    pvp_recomendado = table.Column<decimal>(type: "numeric(14,4)", nullable: true),
                    origen = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    documento = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    proveedor_articulo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_precio_proveedor_articulo", x => x.id);
                    table.ForeignKey(
                        name: "FK_precio_proveedor_articulo_proveedor_articulo_proveedor_arti~",
                        column: x => x.proveedor_articulo_id,
                        principalSchema: "catalogo",
                        principalTable: "proveedor_articulo",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_proveedor_articulo_proveedor",
                schema: "catalogo",
                table: "proveedor_articulo",
                columns: new[] { "grupo_id", "proveedor_id" });

            migrationBuilder.CreateIndex(
                name: "ux_precio_proveedor_articulo",
                schema: "catalogo",
                table: "precio_proveedor_articulo",
                columns: new[] { "proveedor_articulo_id", "desde", "cantidad_desde" },
                unique: true);

            // El preferente era otra forma de decir el proveedor habitual: queda solo este, el de la ficha. El precio que había
            // pasa a ser el de la unidad base desde el alta del artículo, y el mínimo, que iba en la unidad base, a la de compra.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["catalogo.producto"], """
                  UPDATE catalogo.producto p SET proveedor_habitual_id = pa.proveedor_id
                    FROM catalogo.proveedor_articulo pa
                   WHERE pa.producto_id = p.id AND pa.preferente AND p.proveedor_habitual_id IS NULL;

                  UPDATE catalogo.proveedor_articulo pa
                     SET grupo_id = p.grupo_id, creado_en = p.creado_en, actualizado_en = p.creado_en, unidad_precio = p.unidad,
                         unidad_pedido = COALESCE(NULLIF(btrim(p.unidad_compra), ''), p.unidad),
                         cantidad_minima = CASE WHEN p.factor_compra IN (0, 1) THEN pa.cantidad_minima ELSE ceil(pa.cantidad_minima / p.factor_compra) END,
                         preferente = true
                    FROM catalogo.producto p
                   WHERE p.id = pa.producto_id;

                  INSERT INTO catalogo.precio_proveedor_articulo (id, proveedor_articulo_id, desde, cantidad_desde, precio, descuento, descuento2, origen, actualizado_en)
                  SELECT gen_random_uuid(), id, (creado_en AT TIME ZONE 'UTC')::date, 0, precio_compra, 0, 0, 'Manual', creado_en
                    FROM catalogo.proveedor_articulo WHERE precio_compra > 0;
                """));

            migrationBuilder.DropColumn(
                name: "precio_compra",
                schema: "catalogo",
                table: "proveedor_articulo");

            migrationBuilder.RenameColumn(
                name: "preferente",
                schema: "catalogo",
                table: "proveedor_articulo",
                newName: "activo");

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ActivarPorGrupo("catalogo", "proveedor_articulo"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.DesactivarDelTodo("catalogo", "proveedor_articulo"));

            migrationBuilder.AddColumn<decimal>(
                name: "precio_compra",
                schema: "catalogo",
                table: "proveedor_articulo",
                type: "numeric(14,4)",
                nullable: false,
                defaultValue: 0m);

            // De vuelta, el precio que vale hoy por unidad base (en su divisa) y el mínimo en la unidad base.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["catalogo.producto", "catalogo.unidad_articulo"], """
                  UPDATE catalogo.proveedor_articulo pa
                     SET activo = (pa.proveedor_id IS NOT DISTINCT FROM p.proveedor_habitual_id),
                         cantidad_minima = round(pa.cantidad_minima * COALESCE((SELECT factor FROM catalogo.unidad_articulo u
                                                                                 WHERE u.producto_id = p.id AND lower(u.unidad) = lower(pa.unidad_pedido)), 1), 3),
                         precio_compra = COALESCE((SELECT round(x.precio * (1 - x.descuento / 100) * (1 - x.descuento2 / 100) / pa.precio_por
                                                                / COALESCE((SELECT factor FROM catalogo.unidad_articulo u
                                                                             WHERE u.producto_id = p.id AND lower(u.unidad) = lower(pa.unidad_precio)), 1), 4)
                                                     FROM catalogo.precio_proveedor_articulo x
                                                    WHERE x.proveedor_articulo_id = pa.id AND x.desde <= CURRENT_DATE AND (x.hasta IS NULL OR x.hasta >= CURRENT_DATE)
                                                    ORDER BY x.desde DESC, x.cantidad_desde LIMIT 1), 0)
                    FROM catalogo.producto p
                   WHERE p.id = pa.producto_id;
                """));

            migrationBuilder.DropTable(
                name: "precio_proveedor_articulo",
                schema: "catalogo");

            migrationBuilder.DropIndex(
                name: "ix_proveedor_articulo_proveedor",
                schema: "catalogo",
                table: "proveedor_articulo");

            migrationBuilder.DropColumn(
                name: "actualizado_en",
                schema: "catalogo",
                table: "proveedor_articulo");

            migrationBuilder.DropColumn(
                name: "creado_en",
                schema: "catalogo",
                table: "proveedor_articulo");

            migrationBuilder.DropColumn(
                name: "descripcion_proveedor",
                schema: "catalogo",
                table: "proveedor_articulo");

            migrationBuilder.DropColumn(
                name: "divisa",
                schema: "catalogo",
                table: "proveedor_articulo");

            migrationBuilder.DropColumn(
                name: "grupo_id",
                schema: "catalogo",
                table: "proveedor_articulo");

            migrationBuilder.DropColumn(
                name: "multiplo",
                schema: "catalogo",
                table: "proveedor_articulo");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "catalogo",
                table: "proveedor_articulo");

            migrationBuilder.DropColumn(
                name: "precio_por",
                schema: "catalogo",
                table: "proveedor_articulo");

            migrationBuilder.DropColumn(
                name: "unidad_pedido",
                schema: "catalogo",
                table: "proveedor_articulo");

            migrationBuilder.DropColumn(
                name: "unidad_precio",
                schema: "catalogo",
                table: "proveedor_articulo");

            migrationBuilder.RenameColumn(
                name: "activo",
                schema: "catalogo",
                table: "proveedor_articulo",
                newName: "preferente");
        }
    }
}
