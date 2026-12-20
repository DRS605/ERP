using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ClienteCondicionesVenta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "descuento_pronto_pago",
                schema: "terceros",
                table: "cliente",
                type: "numeric(5,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "es_potencial",
                schema: "terceros",
                table: "cliente",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "incoterm",
                schema: "terceros",
                table: "cliente",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "terceros",
                table: "cliente",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones_documentos",
                schema: "terceros",
                table: "cliente",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "portes",
                schema: "terceros",
                table: "cliente",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "NoAplica");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "descuento_pronto_pago",
                schema: "terceros",
                table: "cliente");

            migrationBuilder.DropColumn(
                name: "es_potencial",
                schema: "terceros",
                table: "cliente");

            migrationBuilder.DropColumn(
                name: "incoterm",
                schema: "terceros",
                table: "cliente");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "terceros",
                table: "cliente");

            migrationBuilder.DropColumn(
                name: "observaciones_documentos",
                schema: "terceros",
                table: "cliente");

            migrationBuilder.DropColumn(
                name: "portes",
                schema: "terceros",
                table: "cliente");
        }
    }
}
