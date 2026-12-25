using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Compras.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ConceptosDePedidoDeCompra : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "conceptos",
                schema: "compras",
                table: "linea_pedido",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<decimal>(
                name: "kilos_por_unidad",
                schema: "compras",
                table: "linea_pedido",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "unidades_por_bulto",
                schema: "compras",
                table: "linea_pedido",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "unidades_por_pale",
                schema: "compras",
                table: "linea_pedido",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "linea_pedido_id",
                schema: "compras",
                table: "facturacion_pedido_compra",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "concepto_id",
                schema: "compras",
                table: "facturacion_pedido_compra",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "importe",
                schema: "compras",
                table: "facturacion_pedido_compra",
                type: "numeric(14,2)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "concepto_pedido_compra",
                schema: "compras",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    concepto = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    valor = table.Column<decimal>(type: "numeric(14,4)", nullable: false),
                    codigo_iva = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    calculo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    es_abono = table.Column<bool>(type: "boolean", nullable: false),
                    destino = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reparto = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    @base = table.Column<string>(name: "base", type: "character varying(20)", maxLength: 20, nullable: false),
                    por_defecto = table.Column<bool>(type: "boolean", nullable: false),
                    cuenta_contable = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    acreedor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    acreedor_nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    en_coste = table.Column<bool>(type: "boolean", nullable: false),
                    linea_id = table.Column<Guid>(type: "uuid", nullable: true),
                    pedido_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_concepto_pedido_compra", x => x.id);
                    table.ForeignKey(
                        name: "FK_concepto_pedido_compra_pedido_compra_pedido_id",
                        column: x => x.pedido_id,
                        principalSchema: "compras",
                        principalTable: "pedido_compra",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_concepto_pedido_compra_pedido_id",
                schema: "compras",
                table: "concepto_pedido_compra",
                column: "pedido_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Lo facturado de un concepto no tiene línea: no cabe en la tabla de antes.
            migrationBuilder.Sql("DELETE FROM compras.facturacion_pedido_compra WHERE linea_pedido_id IS NULL;");

            migrationBuilder.DropTable(
                name: "concepto_pedido_compra",
                schema: "compras");

            migrationBuilder.DropColumn(
                name: "conceptos",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.DropColumn(
                name: "kilos_por_unidad",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.DropColumn(
                name: "unidades_por_bulto",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.DropColumn(
                name: "unidades_por_pale",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.DropColumn(
                name: "concepto_id",
                schema: "compras",
                table: "facturacion_pedido_compra");

            migrationBuilder.DropColumn(
                name: "importe",
                schema: "compras",
                table: "facturacion_pedido_compra");

            migrationBuilder.AlterColumn<Guid>(
                name: "linea_pedido_id",
                schema: "compras",
                table: "facturacion_pedido_compra",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
