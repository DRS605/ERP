using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class TipoTerceroCodigo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "codigo",
                schema: "terceros",
                table: "categoria_tercero",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "terceros",
                table: "categoria_tercero",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_categoria_tercero_grupo_codigo",
                schema: "terceros",
                table: "categoria_tercero",
                columns: new[] { "grupo_id", "codigo" },
                unique: true,
                filter: "codigo IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_categoria_tercero_grupo_codigo",
                schema: "terceros",
                table: "categoria_tercero");

            migrationBuilder.DropColumn(
                name: "codigo",
                schema: "terceros",
                table: "categoria_tercero");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "terceros",
                table: "categoria_tercero");
        }
    }
}
