using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ClienteSeFacturaA : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "facturar_a_id",
                schema: "terceros",
                table: "cliente",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_cliente_facturar_a",
                schema: "terceros",
                table: "cliente",
                column: "facturar_a_id",
                filter: "facturar_a_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_cliente_facturar_a",
                schema: "terceros",
                table: "cliente");

            migrationBuilder.DropColumn(
                name: "facturar_a_id",
                schema: "terceros",
                table: "cliente");
        }
    }
}
