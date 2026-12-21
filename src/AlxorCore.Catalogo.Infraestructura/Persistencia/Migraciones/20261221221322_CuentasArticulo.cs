using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CuentasArticulo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cuenta_articulo",
                schema: "catalogo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    familia_id = table.Column<Guid>(type: "uuid", nullable: true),
                    uso = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                    tipo_tercero = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false, defaultValue: ""),
                    cuenta = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cuenta_articulo", x => x.id);
                    table.CheckConstraint("ck_cuenta_articulo_dueno", "(producto_id IS NULL) <> (familia_id IS NULL)");
                    table.ForeignKey(
                        name: "FK_cuenta_articulo_familia_familia_id",
                        column: x => x.familia_id,
                        principalSchema: "catalogo",
                        principalTable: "familia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_cuenta_articulo_producto_producto_id",
                        column: x => x.producto_id,
                        principalSchema: "catalogo",
                        principalTable: "producto",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_cuenta_articulo_familia_id",
                schema: "catalogo",
                table: "cuenta_articulo",
                column: "familia_id");

            migrationBuilder.CreateIndex(
                name: "IX_cuenta_articulo_producto_id",
                schema: "catalogo",
                table: "cuenta_articulo",
                column: "producto_id");

            migrationBuilder.CreateIndex(
                name: "ux_cuenta_articulo_familia",
                schema: "catalogo",
                table: "cuenta_articulo",
                columns: new[] { "empresa_id", "familia_id", "uso", "tipo_tercero" },
                unique: true,
                filter: "familia_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_cuenta_articulo_producto",
                schema: "catalogo",
                table: "cuenta_articulo",
                columns: new[] { "empresa_id", "producto_id", "uso", "tipo_tercero" },
                unique: true,
                filter: "producto_id IS NOT NULL");

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("catalogo", "cuenta_articulo"));

            // Las cuentas de la familia eran una para todo el grupo (y nadie las usaba): pasan a serlo de cada una de sus
            // empresas. Se dejan atrás las que no son un código de cuenta o son de un grupo que no puede ser de ese uso.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(Tablas, Sentencias));

            migrationBuilder.DropColumn(
                name: "cuenta_compras",
                schema: "catalogo",
                table: "familia");

            migrationBuilder.DropColumn(
                name: "cuenta_ventas",
                schema: "catalogo",
                table: "familia");
        }

        private static readonly string[] Tablas = ["catalogo.familia", "catalogo.cuenta_articulo", "organizacion.empresa"];

        private const string Sentencias = """
              IF to_regclass('organizacion.empresa') IS NOT NULL THEN
                INSERT INTO catalogo.cuenta_articulo (id, empresa_id, producto_id, familia_id, uso, tipo_tercero, cuenta)
                SELECT gen_random_uuid(), e.id, NULL, f.id, v.uso, '', v.cuenta
                FROM catalogo.familia f
                JOIN organizacion.empresa e ON e.grupo_id = f.grupo_id
                CROSS JOIN LATERAL (VALUES
                  ('Ventas', btrim(f.cuenta_ventas), '^[1-9][0-9]{2,11}$', '^[236]'),
                  ('Compras', btrim(f.cuenta_compras), '^[1-9][0-9]{2,11}$', '^7')) AS v(uso, cuenta, valida, impropia)
                WHERE v.cuenta ~ v.valida AND v.cuenta !~ v.impropia;
              END IF;
            """;

        // De vuelta a una cuenta por familia: la general de la primera empresa del grupo que la tenga.
        private const string SentenciasDeVuelta = """
              UPDATE catalogo.familia f SET
                cuenta_ventas = (SELECT c.cuenta FROM catalogo.cuenta_articulo c
                                 WHERE c.familia_id = f.id AND c.uso = 'Ventas' AND c.tipo_tercero = '' ORDER BY c.empresa_id LIMIT 1),
                cuenta_compras = (SELECT c.cuenta FROM catalogo.cuenta_articulo c
                                  WHERE c.familia_id = f.id AND c.uso = 'Compras' AND c.tipo_tercero = '' ORDER BY c.empresa_id LIMIT 1);
            """;

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "cuenta_compras",
                schema: "catalogo",
                table: "familia",
                type: "character varying(15)",
                maxLength: 15,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cuenta_ventas",
                schema: "catalogo",
                table: "familia",
                type: "character varying(15)",
                maxLength: 15,
                nullable: true);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(Tablas, SentenciasDeVuelta));

            migrationBuilder.DropTable(
                name: "cuenta_articulo",
                schema: "catalogo");
        }
    }
}
