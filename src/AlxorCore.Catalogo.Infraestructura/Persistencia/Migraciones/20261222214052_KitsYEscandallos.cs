using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class KitsYEscandallos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ajuste_precio_componentes",
                schema: "catalogo",
                table: "producto",
                type: "numeric(6,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "coste_segun_componentes",
                schema: "catalogo",
                table: "producto",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "desglosar_en_documentos",
                schema: "catalogo",
                table: "producto",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "precio_segun_componentes",
                schema: "catalogo",
                table: "producto",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "tipo_composicion",
                schema: "catalogo",
                table: "producto",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Fabricacion");

            migrationBuilder.AlterColumn<decimal>(
                name: "cantidad",
                schema: "catalogo",
                table: "componente_articulo",
                type: "numeric(18,6)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,3)");

            migrationBuilder.AddColumn<decimal>(
                name: "ajuste_precio",
                schema: "catalogo",
                table: "componente_articulo",
                type: "numeric(6,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "merma",
                schema: "catalogo",
                table: "componente_articulo",
                type: "numeric(6,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "orden",
                schema: "catalogo",
                table: "componente_articulo",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Las listas que ya había se quedan por orden alfabético, que es como se veían.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["catalogo.producto", "catalogo.componente_articulo"],
                AlxorCore.Persistencia.OrdenLineasSql.Numerar("catalogo.componente_articulo", "producto_id", "p.nombre", "LEFT JOIN catalogo.producto p ON p.id = l.componente_id")));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ajuste_precio_componentes",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "coste_segun_componentes",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "desglosar_en_documentos",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "precio_segun_componentes",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "tipo_composicion",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "ajuste_precio",
                schema: "catalogo",
                table: "componente_articulo");

            migrationBuilder.DropColumn(
                name: "merma",
                schema: "catalogo",
                table: "componente_articulo");

            migrationBuilder.DropColumn(
                name: "orden",
                schema: "catalogo",
                table: "componente_articulo");

            migrationBuilder.AlterColumn<decimal>(
                name: "cantidad",
                schema: "catalogo",
                table: "componente_articulo",
                type: "numeric(14,3)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,6)");
        }
    }
}
