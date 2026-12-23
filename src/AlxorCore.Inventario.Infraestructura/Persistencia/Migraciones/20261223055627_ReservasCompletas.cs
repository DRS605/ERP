using System;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ReservasCompletas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "cliente_id",
                schema: "inventario",
                table: "reserva_stock",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "documento_id",
                schema: "inventario",
                table: "reserva_stock",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "inventario",
                table: "reserva_stock",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "resuelta_por",
                schema: "inventario",
                table: "reserva_stock",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "servido",
                schema: "inventario",
                table: "reserva_stock",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "usuario_id",
                schema: "inventario",
                table: "reserva_stock",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "vence_el",
                schema: "inventario",
                table: "reserva_stock",
                type: "date",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_reserva_empresa_creada",
                schema: "inventario",
                table: "reserva_stock",
                columns: new[] { "empresa_id", "creado_en" });

            migrationBuilder.CreateIndex(
                name: "ix_reserva_origen",
                schema: "inventario",
                table: "reserva_stock",
                column: "origen_id",
                filter: "origen_id IS NOT NULL");

            // Las que ya había: el cliente es el de su pedido, y lo que se sirvió a mano de una vez pasa a lo servido.
            migrationBuilder.Sql(RlsSql.ConTodasLasEmpresas(["inventario.reserva_stock", "facturacion.pedido_venta"], """
                UPDATE inventario.reserva_stock SET servido = cantidad, cantidad = 0 WHERE estado = 'Servida' AND cantidad > 0;
                IF to_regclass('facturacion.pedido_venta') IS NOT NULL THEN
                  UPDATE inventario.reserva_stock r SET cliente_id = p.cliente_id FROM facturacion.pedido_venta p WHERE r.origen_tipo = 'PedidoVenta' AND r.origen_id = p.id AND r.empresa_id = p.empresa_id;
                END IF;
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_reserva_empresa_creada",
                schema: "inventario",
                table: "reserva_stock");

            migrationBuilder.DropIndex(
                name: "ix_reserva_origen",
                schema: "inventario",
                table: "reserva_stock");

            migrationBuilder.DropColumn(
                name: "cliente_id",
                schema: "inventario",
                table: "reserva_stock");

            migrationBuilder.DropColumn(
                name: "documento_id",
                schema: "inventario",
                table: "reserva_stock");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "inventario",
                table: "reserva_stock");

            migrationBuilder.DropColumn(
                name: "resuelta_por",
                schema: "inventario",
                table: "reserva_stock");

            migrationBuilder.DropColumn(
                name: "servido",
                schema: "inventario",
                table: "reserva_stock");

            migrationBuilder.DropColumn(
                name: "usuario_id",
                schema: "inventario",
                table: "reserva_stock");

            migrationBuilder.DropColumn(
                name: "vence_el",
                schema: "inventario",
                table: "reserva_stock");
        }
    }
}
