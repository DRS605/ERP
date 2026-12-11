using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CargoAbonoAmbito : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ambito",
                schema: "facturacion",
                table: "cargo_abono_defecto",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Global");

            migrationBuilder.AddColumn<Guid>(
                name: "cliente_destino_id",
                schema: "facturacion",
                table: "cargo_abono_defecto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tipo_cliente_destino",
                schema: "facturacion",
                table: "cargo_abono_defecto",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ambito",
                schema: "facturacion",
                table: "cargo_abono_defecto");

            migrationBuilder.DropColumn(
                name: "cliente_destino_id",
                schema: "facturacion",
                table: "cargo_abono_defecto");

            migrationBuilder.DropColumn(
                name: "tipo_cliente_destino",
                schema: "facturacion",
                table: "cargo_abono_defecto");
        }
    }
}
