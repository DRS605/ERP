using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Gastos.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class DeclaracionesDeImportacion : Migration
    {
        // Las de este año de los proveedores de importación. Las de antes ya se declararon: no se piden sus DUA.
        private const string Marcar = """
            UPDATE gastos.gasto g SET importacion = TRUE
            FROM terceros.proveedor p
            WHERE p.id = g.proveedor_id AND p.regimen_iva = 'Importacion' AND g.fecha >= date_trunc('year', now())::date AND g.documento_expedido IS NULL
              AND EXISTS (SELECT 1 FROM gastos.linea_gasto l WHERE l.gasto_id = g.id AND NOT l.suplido AND l.operacion = 'NoSujeta');
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "dua",
                schema: "gastos",
                table: "gasto",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "importacion",
                schema: "gastos",
                table: "gasto",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["gastos.gasto", "terceros.proveedor"], Marcar));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "dua",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "importacion",
                schema: "gastos",
                table: "gasto");
        }
    }
}
