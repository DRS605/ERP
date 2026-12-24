using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ImporteDeclaradoEnVerifactu : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "cuota_registrada",
                schema: "facturacion",
                table: "factura",
                type: "numeric(14,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "importe_registrado",
                schema: "facturacion",
                table: "factura",
                type: "numeric(14,2)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cuota_registrada",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "importe_registrado",
                schema: "facturacion",
                table: "factura");
        }
    }
}
