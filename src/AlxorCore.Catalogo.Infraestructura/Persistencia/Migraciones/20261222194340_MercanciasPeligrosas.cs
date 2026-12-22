using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class MercanciasPeligrosas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "volumen",
                schema: "catalogo",
                table: "unidad_articulo",
                type: "numeric(14,3)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "adr_cantidad",
                schema: "catalogo",
                table: "producto",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "adr_contaminante",
                schema: "catalogo",
                table: "producto",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "adr_nombre_tecnico",
                schema: "catalogo",
                table: "producto",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "adr_regimen",
                schema: "catalogo",
                table: "producto",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "mercancia_peligrosa_id",
                schema: "catalogo",
                table: "producto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "unidad_bulto",
                schema: "catalogo",
                table: "producto",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "volumen",
                schema: "catalogo",
                table: "producto",
                type: "numeric(14,3)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "mercancia_peligrosa",
                schema: "catalogo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero_onu = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    designacion = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    clase = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    codigo_clasificacion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    grupo_embalaje = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    etiquetas = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    categoria_transporte = table.Column<int>(type: "integer", nullable: true),
                    codigo_tunel = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    cantidad_limitada = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    disposiciones_especiales = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    numero_peligro = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: true),
                    medida = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    activa = table.Column<bool>(type: "boolean", nullable: false),
                    busqueda = table.Column<string>(type: "character varying(640)", maxLength: 640, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mercancia_peligrosa", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_producto_mercancia_peligrosa_id",
                schema: "catalogo",
                table: "producto",
                column: "mercancia_peligrosa_id");

            migrationBuilder.CreateIndex(
                name: "ux_mercancia_peligrosa_grupo_busqueda",
                schema: "catalogo",
                table: "mercancia_peligrosa",
                columns: new[] { "grupo_id", "busqueda" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_producto_mercancia_peligrosa_mercancia_peligrosa_id",
                schema: "catalogo",
                table: "producto",
                column: "mercancia_peligrosa_id",
                principalSchema: "catalogo",
                principalTable: "mercancia_peligrosa",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ActivarPorGrupo("catalogo", "mercancia_peligrosa"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_producto_mercancia_peligrosa_mercancia_peligrosa_id",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropTable(
                name: "mercancia_peligrosa",
                schema: "catalogo");

            migrationBuilder.DropIndex(
                name: "IX_producto_mercancia_peligrosa_id",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "volumen",
                schema: "catalogo",
                table: "unidad_articulo");

            migrationBuilder.DropColumn(
                name: "adr_cantidad",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "adr_contaminante",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "adr_nombre_tecnico",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "adr_regimen",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "mercancia_peligrosa_id",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "unidad_bulto",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "volumen",
                schema: "catalogo",
                table: "producto");
        }
    }
}
