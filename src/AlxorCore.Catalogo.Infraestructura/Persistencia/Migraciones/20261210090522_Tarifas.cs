using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Tarifas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "precio_tarifa",
                schema: "catalogo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tarifa_id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    precio = table.Column<decimal>(type: "numeric(14,4)", nullable: false),
                    descuento_porcentaje = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_precio_tarifa", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "tarifa",
                schema: "catalogo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    codigo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    es_defecto = table.Column<bool>(type: "boolean", nullable: false),
                    fecha_inicio = table.Column<DateOnly>(type: "date", nullable: true),
                    fecha_fin = table.Column<DateOnly>(type: "date", nullable: true),
                    activa = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tarifa", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_precio_tarifa_tarifa_producto",
                schema: "catalogo",
                table: "precio_tarifa",
                columns: new[] { "tarifa_id", "producto_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_tarifa_grupo_codigo",
                schema: "catalogo",
                table: "tarifa",
                columns: new[] { "grupo_id", "codigo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_tarifa_grupo_nombre",
                schema: "catalogo",
                table: "tarifa",
                columns: new[] { "grupo_id", "nombre" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "precio_tarifa",
                schema: "catalogo");

            migrationBuilder.DropTable(
                name: "tarifa",
                schema: "catalogo");
        }
    }
}
