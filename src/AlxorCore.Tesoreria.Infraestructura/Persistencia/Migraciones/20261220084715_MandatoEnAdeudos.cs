using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Tesoreria.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class MandatoEnAdeudos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "secuencia",
                schema: "tesoreria",
                table: "remesa_adeudos",
                type: "character varying(8)",
                maxLength: 8,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(4)",
                oldMaxLength: 4);

            migrationBuilder.AddColumn<string>(
                name: "iban",
                schema: "tesoreria",
                table: "linea_remesa_adeudos",
                type: "character varying(34)",
                maxLength: 34,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "mandato_id",
                schema: "tesoreria",
                table: "linea_remesa_adeudos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "mandato_referencia",
                schema: "tesoreria",
                table: "linea_remesa_adeudos",
                type: "character varying(35)",
                maxLength: 35,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "secuencia",
                schema: "tesoreria",
                table: "linea_remesa_adeudos",
                type: "character varying(4)",
                maxLength: 4,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_linea_remesa_mandato",
                schema: "tesoreria",
                table: "linea_remesa_adeudos",
                column: "mandato_id");

            // Los adeudos SEPA ya presentados, a su mandato (para que el siguiente vaya como RCUR).
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(MandatosEnRemesas.Tablas, MandatosEnRemesas.Sentencias));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_linea_remesa_mandato",
                schema: "tesoreria",
                table: "linea_remesa_adeudos");

            migrationBuilder.DropColumn(
                name: "iban",
                schema: "tesoreria",
                table: "linea_remesa_adeudos");

            migrationBuilder.DropColumn(
                name: "mandato_id",
                schema: "tesoreria",
                table: "linea_remesa_adeudos");

            migrationBuilder.DropColumn(
                name: "mandato_referencia",
                schema: "tesoreria",
                table: "linea_remesa_adeudos");

            migrationBuilder.DropColumn(
                name: "secuencia",
                schema: "tesoreria",
                table: "linea_remesa_adeudos");

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(MandatosEnRemesas.Tablas,
                "UPDATE tesoreria.remesa_adeudos SET secuencia = 'RCUR' WHERE length(secuencia) > 4;"));

            migrationBuilder.AlterColumn<string>(
                name: "secuencia",
                schema: "tesoreria",
                table: "remesa_adeudos",
                type: "character varying(4)",
                maxLength: 4,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(8)",
                oldMaxLength: 8);
        }
    }
}
