using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FiscalidadArticulo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "codigo_iva",
                schema: "catalogo",
                table: "producto",
                type: "character varying(15)",
                maxLength: 15,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(10)",
                oldMaxLength: 10);

            migrationBuilder.AddColumn<string>(
                name: "codigo_iva_compra",
                schema: "catalogo",
                table: "producto",
                type: "character varying(15)",
                maxLength: 15,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "sin_recargo",
                schema: "catalogo",
                table: "producto",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "codigo_iva_compra_defecto",
                schema: "catalogo",
                table: "familia",
                type: "character varying(15)",
                maxLength: 15,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "codigo_iva_compra",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "sin_recargo",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "codigo_iva_compra_defecto",
                schema: "catalogo",
                table: "familia");

            migrationBuilder.AlterColumn<string>(
                name: "codigo_iva",
                schema: "catalogo",
                table: "producto",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(15)",
                oldMaxLength: 15);
        }
    }
}
