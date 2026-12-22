using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class SustituyeYUsuarioEnPrecios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "usuario",
                schema: "catalogo",
                table: "historico_precio",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "usuario_id",
                schema: "catalogo",
                table: "historico_precio",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "sustituye",
                schema: "catalogo",
                table: "cambio_precio_venta",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "ix_historico_precio_fecha",
                schema: "catalogo",
                table: "historico_precio",
                columns: new[] { "grupo_id", "registrado_en" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_historico_precio_fecha",
                schema: "catalogo",
                table: "historico_precio");

            migrationBuilder.DropColumn(
                name: "usuario",
                schema: "catalogo",
                table: "historico_precio");

            migrationBuilder.DropColumn(
                name: "usuario_id",
                schema: "catalogo",
                table: "historico_precio");

            migrationBuilder.DropColumn(
                name: "sustituye",
                schema: "catalogo",
                table: "cambio_precio_venta");
        }
    }
}
