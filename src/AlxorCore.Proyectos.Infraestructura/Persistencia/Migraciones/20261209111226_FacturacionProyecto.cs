using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Proyectos.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FacturacionProyecto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "factura_id",
                schema: "proyectos",
                table: "proyecto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "importe_facturado",
                schema: "proyectos",
                table: "proyecto",
                type: "numeric(14,2)",
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "factura_id",
                schema: "proyectos",
                table: "proyecto");

            migrationBuilder.DropColumn(
                name: "importe_facturado",
                schema: "proyectos",
                table: "proyecto");
        }
    }
}
