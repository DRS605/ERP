using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CodigoTercero : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "codigo",
                schema: "terceros",
                table: "proveedor",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "codigo",
                schema: "terceros",
                table: "cliente",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_proveedor_grupo_codigo",
                schema: "terceros",
                table: "proveedor",
                columns: new[] { "grupo_id", "codigo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_cliente_grupo_codigo",
                schema: "terceros",
                table: "cliente",
                columns: new[] { "grupo_id", "codigo" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_proveedor_grupo_codigo",
                schema: "terceros",
                table: "proveedor");

            migrationBuilder.DropIndex(
                name: "ux_cliente_grupo_codigo",
                schema: "terceros",
                table: "cliente");

            migrationBuilder.DropColumn(
                name: "codigo",
                schema: "terceros",
                table: "proveedor");

            migrationBuilder.DropColumn(
                name: "codigo",
                schema: "terceros",
                table: "cliente");
        }
    }
}
