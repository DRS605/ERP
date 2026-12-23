using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PresupuestoPorPartes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "pedido_cargos_id",
                schema: "facturacion",
                table: "presupuesto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cantidad_cerrada",
                schema: "facturacion",
                table: "linea_presupuesto",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "cantidad_pedida",
                schema: "facturacion",
                table: "linea_presupuesto",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "motivo_cerrada",
                schema: "facturacion",
                table: "linea_presupuesto",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cantidad_presupuesto",
                schema: "facturacion",
                table: "linea_pedido_venta",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "linea_presupuesto_id",
                schema: "facturacion",
                table: "linea_pedido_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "presupuesto_id",
                schema: "facturacion",
                table: "linea_pedido_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_linea_pedido_venta_presupuesto",
                schema: "facturacion",
                table: "linea_pedido_venta",
                column: "presupuesto_id",
                filter: "presupuesto_id IS NOT NULL");

            // Los datos de antes: de qué línea de su presupuesto sale cada una de los pedidos que ya había. Después sobran las columnas viejas.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(RellenoPresupuestosPorPartes.Tablas, RellenoPresupuestosPorPartes.Sentencias));

            migrationBuilder.DropColumn(
                name: "presupuesto_origen_id",
                schema: "facturacion",
                table: "pedido_venta");

            migrationBuilder.DropColumn(
                name: "pedido_venta_id",
                schema: "facturacion",
                table: "presupuesto");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "presupuesto_origen_id",
                schema: "facturacion",
                table: "pedido_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "pedido_venta_id",
                schema: "facturacion",
                table: "presupuesto",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(RellenoPresupuestosPorPartes.Tablas, RellenoPresupuestosPorPartes.VueltaAtras));

            migrationBuilder.DropColumn(
                name: "pedido_cargos_id",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropIndex(
                name: "ix_linea_pedido_venta_presupuesto",
                schema: "facturacion",
                table: "linea_pedido_venta");

            migrationBuilder.DropColumn(
                name: "cantidad_cerrada",
                schema: "facturacion",
                table: "linea_presupuesto");

            migrationBuilder.DropColumn(
                name: "cantidad_pedida",
                schema: "facturacion",
                table: "linea_presupuesto");

            migrationBuilder.DropColumn(
                name: "motivo_cerrada",
                schema: "facturacion",
                table: "linea_presupuesto");

            migrationBuilder.DropColumn(
                name: "cantidad_presupuesto",
                schema: "facturacion",
                table: "linea_pedido_venta");

            migrationBuilder.DropColumn(
                name: "linea_presupuesto_id",
                schema: "facturacion",
                table: "linea_pedido_venta");

            migrationBuilder.DropColumn(
                name: "presupuesto_id",
                schema: "facturacion",
                table: "linea_pedido_venta");
        }
    }
}
