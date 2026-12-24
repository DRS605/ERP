using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Suplidos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "justificante",
                schema: "facturacion",
                table: "linea_cargo_presupuesto",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "justificante",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "justificante",
                schema: "facturacion",
                table: "linea_cargo_albaran_venta",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "suplidos_divisa",
                schema: "facturacion",
                table: "factura",
                type: "numeric(14,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "total_suplidos",
                schema: "facturacion",
                table: "factura",
                type: "numeric(14,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "suplido_factura",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    concepto = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    justificante = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    importe = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    importe_divisa = table.Column<decimal>(type: "numeric(14,2)", nullable: true),
                    cuenta_contable = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    acreedor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    acreedor_nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    rectifica_factura_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rectifica_suplido_id = table.Column<Guid>(type: "uuid", nullable: true),
                    factura_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_suplido_factura", x => x.id);
                    table.ForeignKey(
                        name: "FK_suplido_factura_factura_factura_id",
                        column: x => x.factura_id,
                        principalSchema: "facturacion",
                        principalTable: "factura",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_suplido_factura_factura",
                schema: "facturacion",
                table: "suplido_factura",
                column: "factura_id");

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("facturacion", "suplido_factura"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "suplido_factura",
                schema: "facturacion");

            migrationBuilder.DropColumn(
                name: "justificante",
                schema: "facturacion",
                table: "linea_cargo_presupuesto");

            migrationBuilder.DropColumn(
                name: "justificante",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta");

            migrationBuilder.DropColumn(
                name: "justificante",
                schema: "facturacion",
                table: "linea_cargo_albaran_venta");

            migrationBuilder.DropColumn(
                name: "suplidos_divisa",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "total_suplidos",
                schema: "facturacion",
                table: "factura");
        }
    }
}
