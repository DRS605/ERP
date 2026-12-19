using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class VerifactuCadenaAnulacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "huella_anterior_anulacion",
                schema: "facturacion",
                table: "factura",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_factura_huella_anterior",
                schema: "facturacion",
                table: "factura",
                columns: new[] { "empresa_id", "huella_anterior" });

            migrationBuilder.CreateIndex(
                name: "ix_factura_huella_anterior_anulacion",
                schema: "facturacion",
                table: "factura",
                columns: new[] { "empresa_id", "huella_anterior_anulacion" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_factura_huella_anterior",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropIndex(
                name: "ix_factura_huella_anterior_anulacion",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "huella_anterior_anulacion",
                schema: "facturacion",
                table: "factura");
        }
    }
}
