using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FechaBajaTerceros : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "fecha_baja",
                schema: "terceros",
                table: "proveedor",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "fecha_baja",
                schema: "terceros",
                table: "cliente",
                type: "timestamp with time zone",
                nullable: true);

            // Los que ya estaban de baja: la última modificación es la mejor fecha de baja que se tiene.
            migrationBuilder.Sql("UPDATE terceros.cliente SET fecha_baja = actualizado_en WHERE NOT activo AND fecha_baja IS NULL;");
            migrationBuilder.Sql("UPDATE terceros.proveedor SET fecha_baja = actualizado_en WHERE NOT activo AND fecha_baja IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "fecha_baja",
                schema: "terceros",
                table: "proveedor");

            migrationBuilder.DropColumn(
                name: "fecha_baja",
                schema: "terceros",
                table: "cliente");
        }
    }
}
