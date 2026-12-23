using System;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class TraspasosConDocumento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "para_traspasos",
                schema: "inventario",
                table: "motivo_almacen",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "devuelta",
                schema: "inventario",
                table: "linea_documento_almacen",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "perdida",
                schema: "inventario",
                table: "linea_documento_almacen",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "recibida",
                schema: "inventario",
                table: "linea_documento_almacen",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "ubicacion_destino_id",
                schema: "inventario",
                table: "linea_documento_almacen",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "almacen_destino_id",
                schema: "inventario",
                table: "documento_almacen",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "almacen_transito_id",
                schema: "inventario",
                table: "documento_almacen",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "bultos",
                schema: "inventario",
                table: "documento_almacen",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "matricula",
                schema: "inventario",
                table: "documento_almacen",
                type: "character varying(15)",
                maxLength: 15,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "recepcion_aparte",
                schema: "inventario",
                table: "documento_almacen",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "transportista_id",
                schema: "inventario",
                table: "documento_almacen",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "recepcion_traspaso",
                schema: "inventario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    documento_id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    persona = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    motivo_baja = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_recepcion_traspaso", x => x.id);
                    table.ForeignKey(
                        name: "FK_recepcion_traspaso_documento_almacen_documento_id",
                        column: x => x.documento_id,
                        principalSchema: "inventario",
                        principalTable: "documento_almacen",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "linea_recepcion_traspaso",
                schema: "inventario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    recepcion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    linea_id = table.Column<Guid>(type: "uuid", nullable: false),
                    recibida = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    ubicacion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    perdida = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    devuelta = table.Column<decimal>(type: "numeric(14,3)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_linea_recepcion_traspaso", x => x.id);
                    table.ForeignKey(
                        name: "FK_linea_recepcion_traspaso_recepcion_traspaso_recepcion_id",
                        column: x => x.recepcion_id,
                        principalSchema: "inventario",
                        principalTable: "recepcion_traspaso",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_linea_recepcion_traspaso_recepcion",
                schema: "inventario",
                table: "linea_recepcion_traspaso",
                column: "recepcion_id");

            migrationBuilder.CreateIndex(
                name: "ix_recepcion_traspaso_documento",
                schema: "inventario",
                table: "recepcion_traspaso",
                column: "documento_id");

            // Los grupos que ya tienen sus motivos reciben los de los traspasos; los demás los tendrán la primera vez que hagan falta.
            migrationBuilder.Sql(RlsSql.ConTodasLasEmpresas(["inventario.motivo_almacen"], """
                  UPDATE inventario.motivo_almacen SET para_traspasos = true WHERE codigo = 'OTRO';
                  INSERT INTO inventario.motivo_almacen (id, grupo_id, codigo, nombre, clase, para_entradas, para_salidas, para_regularizaciones, para_consumos, para_traspasos, pide_explicacion, activo)
                  SELECT gen_random_uuid(), g.grupo_id, n.codigo, n.nombre, 'General', false, false, false, false, true, false, true
                  FROM (SELECT DISTINCT grupo_id FROM inventario.motivo_almacen) g
                  CROSS JOIN (VALUES ('TRASPASO', 'Traspaso entre almacenes'), ('REPONER', 'Reposición')) n (codigo, nombre)
                  ON CONFLICT (grupo_id, codigo) DO UPDATE SET para_traspasos = true;
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "linea_recepcion_traspaso",
                schema: "inventario");

            migrationBuilder.DropTable(
                name: "recepcion_traspaso",
                schema: "inventario");

            migrationBuilder.DropColumn(
                name: "para_traspasos",
                schema: "inventario",
                table: "motivo_almacen");

            migrationBuilder.DropColumn(
                name: "devuelta",
                schema: "inventario",
                table: "linea_documento_almacen");

            migrationBuilder.DropColumn(
                name: "perdida",
                schema: "inventario",
                table: "linea_documento_almacen");

            migrationBuilder.DropColumn(
                name: "recibida",
                schema: "inventario",
                table: "linea_documento_almacen");

            migrationBuilder.DropColumn(
                name: "ubicacion_destino_id",
                schema: "inventario",
                table: "linea_documento_almacen");

            migrationBuilder.DropColumn(
                name: "almacen_destino_id",
                schema: "inventario",
                table: "documento_almacen");

            migrationBuilder.DropColumn(
                name: "almacen_transito_id",
                schema: "inventario",
                table: "documento_almacen");

            migrationBuilder.DropColumn(
                name: "bultos",
                schema: "inventario",
                table: "documento_almacen");

            migrationBuilder.DropColumn(
                name: "matricula",
                schema: "inventario",
                table: "documento_almacen");

            migrationBuilder.DropColumn(
                name: "recepcion_aparte",
                schema: "inventario",
                table: "documento_almacen");

            migrationBuilder.DropColumn(
                name: "transportista_id",
                schema: "inventario",
                table: "documento_almacen");
        }
    }
}
