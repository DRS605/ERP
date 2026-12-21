using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Recepcion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CodigoIvaQuince : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "codigo_iva",
                schema: "recepcion",
                table: "factura_recibida",
                type: "character varying(15)",
                maxLength: 15,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(10)",
                oldMaxLength: 10,
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "codigo_iva",
                schema: "recepcion",
                table: "factura_recibida",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(15)",
                oldMaxLength: 15,
                oldNullable: true);
        }
    }
}
