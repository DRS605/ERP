using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Contabilidad.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RepartoPorLineas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "cuenta_manual",
                schema: "contabilidad",
                table: "documento_pendiente",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "cuota_igic",
                schema: "contabilidad",
                table: "documento_pendiente",
                type: "numeric(14,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "lineas",
                schema: "contabilidad",
                table: "documento_pendiente",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            // Los pendientes de antes no van repartidos por artículos: el que ya tenía una cuenta (del proveedor o puesta por
            // el contable) la conserva para toda su base, como hasta ahora.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["contabilidad.documento_pendiente"],
                "UPDATE contabilidad.documento_pendiente SET cuenta_manual = true WHERE estado = 'Pendiente' AND cuenta_resultado IS NOT NULL;"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cuenta_manual",
                schema: "contabilidad",
                table: "documento_pendiente");

            migrationBuilder.DropColumn(
                name: "cuota_igic",
                schema: "contabilidad",
                table: "documento_pendiente");

            migrationBuilder.DropColumn(
                name: "lineas",
                schema: "contabilidad",
                table: "documento_pendiente");
        }
    }
}
