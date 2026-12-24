using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Gastos.Infraestructura.Persistencia.Migraciones
{
    /// <summary>El recibo de compensación y la autofactura guardan su serie, su año y su número por separado, para saber cuál toca.</summary>
    public partial class NumeroDelDocumentoExpedido : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);

            migrationBuilder.AddColumn<int>(
                name: "expedido_ejercicio",
                schema: "gastos",
                table: "gasto",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "expedido_numero",
                schema: "gastos",
                table: "gasto",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "expedido_serie",
                schema: "gastos",
                table: "gasto",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["gastos.gasto"], """
                  UPDATE gastos.gasto SET expedido_serie = substring(numero_factura_proveedor from '^(.{1,10})\d{4}/\d+$'), expedido_ejercicio = substring(numero_factura_proveedor from '(\d{4})/\d+$')::int,
                    expedido_numero = substring(numero_factura_proveedor from '/(\d{1,9})$')::int WHERE documento_expedido IS NOT NULL;
                """));

            migrationBuilder.CreateIndex(
                name: "ux_gasto_documento_expedido",
                schema: "gastos",
                table: "gasto",
                columns: new[] { "empresa_id", "documento_expedido", "expedido_serie", "expedido_ejercicio", "expedido_numero" },
                unique: true,
                filter: "documento_expedido IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);

            migrationBuilder.DropIndex(
                name: "ux_gasto_documento_expedido",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "expedido_ejercicio",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "expedido_numero",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "expedido_serie",
                schema: "gastos",
                table: "gasto");
        }
    }
}
