using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class SujetoPorTercero : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "nombre_comercial",
                schema: "terceros",
                table: "proveedor",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "nombre_comercial",
                schema: "terceros",
                table: "cliente",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "nombre_comercial",
                schema: "terceros",
                table: "agricultor",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            // Todo cliente, proveedor y agricultor sin sujeto recibe uno (un sujeto por NIF y grupo).
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(VinculacionSujetos.Tablas, VinculacionSujetos.Sentencias));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "nombre_comercial",
                schema: "terceros",
                table: "proveedor");

            migrationBuilder.DropColumn(
                name: "nombre_comercial",
                schema: "terceros",
                table: "cliente");

            migrationBuilder.DropColumn(
                name: "nombre_comercial",
                schema: "terceros",
                table: "agricultor");
        }
    }
}
