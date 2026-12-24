using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class DatosDeImpagoDelCliente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "concurso",
                schema: "terceros",
                table: "cliente",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "es_particular",
                schema: "terceros",
                table: "cliente",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "es_vinculado",
                schema: "terceros",
                table: "cliente",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "concurso",
                schema: "terceros",
                table: "cliente");

            migrationBuilder.DropColumn(
                name: "es_particular",
                schema: "terceros",
                table: "cliente");

            migrationBuilder.DropColumn(
                name: "es_vinculado",
                schema: "terceros",
                table: "cliente");
        }
    }
}
