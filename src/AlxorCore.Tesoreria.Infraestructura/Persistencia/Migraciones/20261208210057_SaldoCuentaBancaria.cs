using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Tesoreria.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class SaldoCuentaBancaria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "saldo_actual",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                type: "numeric(14,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "saldo_actualizado_en",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "saldo_actual",
                schema: "tesoreria",
                table: "cuenta_bancaria");

            migrationBuilder.DropColumn(
                name: "saldo_actualizado_en",
                schema: "tesoreria",
                table: "cuenta_bancaria");
        }
    }
}
