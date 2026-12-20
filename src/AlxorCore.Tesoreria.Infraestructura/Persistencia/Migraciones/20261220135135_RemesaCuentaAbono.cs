using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Tesoreria.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RemesaCuentaAbono : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "cuenta_bancaria_id",
                schema: "tesoreria",
                table: "remesa_adeudos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "iban_abono",
                schema: "tesoreria",
                table: "remesa_adeudos",
                type: "character varying(34)",
                maxLength: 34,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cuenta_bancaria_id",
                schema: "tesoreria",
                table: "remesa_adeudos");

            migrationBuilder.DropColumn(
                name: "iban_abono",
                schema: "tesoreria",
                table: "remesa_adeudos");
        }
    }
}
