using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CartaPorteDesdeAlbaran : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "lote",
                schema: "facturacion",
                table: "linea_carta_porte",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(80)",
                oldMaxLength: 80,
                oldNullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "adr_cantidad",
                schema: "facturacion",
                table: "linea_carta_porte",
                type: "numeric(14,3)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "adr_categoria",
                schema: "facturacion",
                table: "linea_carta_porte",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "adr_medida",
                schema: "facturacion",
                table: "linea_carta_porte",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "adr_numero_onu",
                schema: "facturacion",
                table: "linea_carta_porte",
                type: "character varying(4)",
                maxLength: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "adr_regimen",
                schema: "facturacion",
                table: "linea_carta_porte",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "adr_texto",
                schema: "facturacion",
                table: "linea_carta_porte",
                type: "character varying(800)",
                maxLength: 800,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cantidad",
                schema: "facturacion",
                table: "linea_carta_porte",
                type: "numeric(18,4)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "producto_id",
                schema: "facturacion",
                table: "linea_carta_porte",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "unidad",
                schema: "facturacion",
                table: "linea_carta_porte",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "volumen_m3",
                schema: "facturacion",
                table: "linea_carta_porte",
                type: "numeric(12,3)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "orden",
                schema: "facturacion",
                table: "linea_albaran_venta",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "albaran_numero",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "conductor_adr_hasta",
                schema: "facturacion",
                table: "carta_porte",
                type: "date",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_linea_carta_porte_producto",
                schema: "facturacion",
                table: "linea_carta_porte",
                column: "producto_id");

            migrationBuilder.CreateIndex(
                name: "ix_carta_porte_albaran",
                schema: "facturacion",
                table: "carta_porte",
                column: "albaran_id");

            // Las cartas que ya guardaban de qué albarán salieron pasan a llevar también su número, como se imprime.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["facturacion.carta_porte", "facturacion.albaran_venta"], """
                UPDATE facturacion.carta_porte c
                SET albaran_numero = CASE WHEN coalesce(a.serie, '') = '' THEN a.numero::text
                                          ELSE a.serie || extract(year FROM a.fecha)::int || '/' || lpad(a.numero::text, greatest(5, length(a.numero::text)), '0') END
                FROM facturacion.albaran_venta a
                WHERE a.id = c.albaran_id AND a.empresa_id = c.empresa_id;
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_linea_carta_porte_producto",
                schema: "facturacion",
                table: "linea_carta_porte");

            migrationBuilder.DropIndex(
                name: "ix_carta_porte_albaran",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "adr_cantidad",
                schema: "facturacion",
                table: "linea_carta_porte");

            migrationBuilder.DropColumn(
                name: "adr_categoria",
                schema: "facturacion",
                table: "linea_carta_porte");

            migrationBuilder.DropColumn(
                name: "adr_medida",
                schema: "facturacion",
                table: "linea_carta_porte");

            migrationBuilder.DropColumn(
                name: "adr_numero_onu",
                schema: "facturacion",
                table: "linea_carta_porte");

            migrationBuilder.DropColumn(
                name: "adr_regimen",
                schema: "facturacion",
                table: "linea_carta_porte");

            migrationBuilder.DropColumn(
                name: "adr_texto",
                schema: "facturacion",
                table: "linea_carta_porte");

            migrationBuilder.DropColumn(
                name: "cantidad",
                schema: "facturacion",
                table: "linea_carta_porte");

            migrationBuilder.DropColumn(
                name: "producto_id",
                schema: "facturacion",
                table: "linea_carta_porte");

            migrationBuilder.DropColumn(
                name: "unidad",
                schema: "facturacion",
                table: "linea_carta_porte");

            migrationBuilder.DropColumn(
                name: "volumen_m3",
                schema: "facturacion",
                table: "linea_carta_porte");

            migrationBuilder.DropColumn(
                name: "orden",
                schema: "facturacion",
                table: "linea_albaran_venta");

            migrationBuilder.DropColumn(
                name: "albaran_numero",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "conductor_adr_hasta",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.AlterColumn<string>(
                name: "lote",
                schema: "facturacion",
                table: "linea_carta_porte",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(500)",
                oldMaxLength: 500,
                oldNullable: true);
        }
    }
}
