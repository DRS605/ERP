using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class HusoDeLosRegistrosVerifactu : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "huso_anulacion",
                schema: "facturacion",
                table: "factura",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "huso_gen_registro",
                schema: "facturacion",
                table: "factura",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "huso_anulacion",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "huso_gen_registro",
                schema: "facturacion",
                table: "factura");
        }
    }
}
