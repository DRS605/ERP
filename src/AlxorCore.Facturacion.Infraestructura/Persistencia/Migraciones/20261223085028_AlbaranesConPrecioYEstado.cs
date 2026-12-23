using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class AlbaranesConPrecioYEstado : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "cantidad_sin_factura",
                schema: "facturacion",
                table: "linea_pedido_venta",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateOnly>(
                name: "albaran_fecha",
                schema: "facturacion",
                table: "linea_factura",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "albaran_id",
                schema: "facturacion",
                table: "linea_factura",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "albaran_numero",
                schema: "facturacion",
                table: "linea_factura",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "linea_pedido_id",
                schema: "facturacion",
                table: "linea_albaran_venta",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<decimal>(
                name: "cantidad_facturada",
                schema: "facturacion",
                table: "linea_albaran_venta",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "codigo_iva",
                schema: "facturacion",
                table: "linea_albaran_venta",
                type: "character varying(15)",
                maxLength: 15,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<decimal>(
                name: "coste_unitario",
                schema: "facturacion",
                table: "linea_albaran_venta",
                type: "numeric(14,4)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "descuento",
                schema: "facturacion",
                table: "linea_albaran_venta",
                type: "numeric(5,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "pedido_id",
                schema: "facturacion",
                table: "linea_albaran_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "precio_unitario",
                schema: "facturacion",
                table: "linea_albaran_venta",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "pedido_id",
                schema: "facturacion",
                table: "albaran_venta",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<int>(
                name: "bultos",
                schema: "facturacion",
                table: "albaran_venta",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "cerrado_en",
                schema: "facturacion",
                table: "albaran_venta",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "contable_id",
                schema: "facturacion",
                table: "albaran_venta",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "estado",
                schema: "facturacion",
                table: "albaran_venta",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "motivo_cierre",
                schema: "facturacion",
                table: "albaran_venta",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "notas_internas",
                schema: "facturacion",
                table: "albaran_venta",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "peso_kg",
                schema: "facturacion",
                table: "albaran_venta",
                type: "numeric(14,3)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "facturacion_albaran_venta",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    factura_id = table.Column<Guid>(type: "uuid", nullable: false),
                    linea_albaran_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    albaran_venta_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_facturacion_albaran_venta", x => x.id);
                    table.ForeignKey(
                        name: "FK_facturacion_albaran_venta_albaran_venta_albaran_venta_id",
                        column: x => x.albaran_venta_id,
                        principalSchema: "facturacion",
                        principalTable: "albaran_venta",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_linea_albaran_venta_pedido",
                schema: "facturacion",
                table: "linea_albaran_venta",
                column: "pedido_id");

            migrationBuilder.CreateIndex(
                name: "ix_albaran_venta_empresa_cliente_estado",
                schema: "facturacion",
                table: "albaran_venta",
                columns: new[] { "empresa_id", "cliente_id", "estado" });

            migrationBuilder.CreateIndex(
                name: "IX_facturacion_albaran_venta_albaran_venta_id",
                schema: "facturacion",
                table: "facturacion_albaran_venta",
                column: "albaran_venta_id");

            migrationBuilder.CreateIndex(
                name: "ix_facturacion_albaran_venta_factura",
                schema: "facturacion",
                table: "facturacion_albaran_venta",
                column: "factura_id");

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(RellenoAlbaranes.Tablas, RellenoAlbaranes.Sentencias));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "facturacion_albaran_venta",
                schema: "facturacion");

            migrationBuilder.DropIndex(
                name: "ix_linea_albaran_venta_pedido",
                schema: "facturacion",
                table: "linea_albaran_venta");

            migrationBuilder.DropIndex(
                name: "ix_albaran_venta_empresa_cliente_estado",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "cantidad_sin_factura",
                schema: "facturacion",
                table: "linea_pedido_venta");

            migrationBuilder.DropColumn(
                name: "albaran_fecha",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "albaran_id",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "albaran_numero",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "cantidad_facturada",
                schema: "facturacion",
                table: "linea_albaran_venta");

            migrationBuilder.DropColumn(
                name: "codigo_iva",
                schema: "facturacion",
                table: "linea_albaran_venta");

            migrationBuilder.DropColumn(
                name: "coste_unitario",
                schema: "facturacion",
                table: "linea_albaran_venta");

            migrationBuilder.DropColumn(
                name: "descuento",
                schema: "facturacion",
                table: "linea_albaran_venta");

            migrationBuilder.DropColumn(
                name: "pedido_id",
                schema: "facturacion",
                table: "linea_albaran_venta");

            migrationBuilder.DropColumn(
                name: "precio_unitario",
                schema: "facturacion",
                table: "linea_albaran_venta");

            migrationBuilder.DropColumn(
                name: "bultos",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "cerrado_en",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "contable_id",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "estado",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "motivo_cierre",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "notas_internas",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.DropColumn(
                name: "peso_kg",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.AlterColumn<Guid>(
                name: "linea_pedido_id",
                schema: "facturacion",
                table: "linea_albaran_venta",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "pedido_id",
                schema: "facturacion",
                table: "albaran_venta",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
