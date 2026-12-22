using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PreciosEspeciales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_tarifa_nombre",
                schema: "catalogo",
                table: "tarifa");

            migrationBuilder.AddColumn<Guid>(
                name: "cliente_id",
                schema: "catalogo",
                table: "tarifa",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "suma_descuentos",
                schema: "catalogo",
                table: "tarifa",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<Guid>(
                name: "tipo_cliente_id",
                schema: "catalogo",
                table: "tarifa",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_tarifa_cliente",
                schema: "catalogo",
                table: "tarifa",
                columns: new[] { "cliente_id", "empresa_id" },
                unique: true,
                filter: "cliente_id IS NOT NULL")
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ux_tarifa_nombre",
                schema: "catalogo",
                table: "tarifa",
                columns: new[] { "grupo_id", "empresa_id", "nombre" },
                unique: true,
                filter: "cliente_id IS NULL AND tipo_cliente_id IS NULL")
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ux_tarifa_tipo_cliente",
                schema: "catalogo",
                table: "tarifa",
                columns: new[] { "tipo_cliente_id", "empresa_id" },
                unique: true,
                filter: "tipo_cliente_id IS NOT NULL")
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Los precios especiales no caben en la versión anterior: serían tarifas repetidas.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["catalogo.tarifa", "catalogo.linea_precio_venta", "catalogo.cambio_precio_venta"],
                "DELETE FROM catalogo.tarifa WHERE cliente_id IS NOT NULL OR tipo_cliente_id IS NOT NULL;"));

            migrationBuilder.DropIndex(
                name: "ux_tarifa_cliente",
                schema: "catalogo",
                table: "tarifa");

            migrationBuilder.DropIndex(
                name: "ux_tarifa_nombre",
                schema: "catalogo",
                table: "tarifa");

            migrationBuilder.DropIndex(
                name: "ux_tarifa_tipo_cliente",
                schema: "catalogo",
                table: "tarifa");

            migrationBuilder.DropColumn(
                name: "cliente_id",
                schema: "catalogo",
                table: "tarifa");

            migrationBuilder.DropColumn(
                name: "suma_descuentos",
                schema: "catalogo",
                table: "tarifa");

            migrationBuilder.DropColumn(
                name: "tipo_cliente_id",
                schema: "catalogo",
                table: "tarifa");

            migrationBuilder.CreateIndex(
                name: "ux_tarifa_nombre",
                schema: "catalogo",
                table: "tarifa",
                columns: new[] { "grupo_id", "empresa_id", "nombre" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }
    }
}
