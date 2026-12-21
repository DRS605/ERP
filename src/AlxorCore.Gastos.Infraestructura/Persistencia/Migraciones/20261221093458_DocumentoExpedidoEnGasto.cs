using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Gastos.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class DocumentoExpedidoEnGasto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "documento_expedido",
                schema: "gastos",
                table: "gasto",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "firmado_en",
                schema: "gastos",
                table: "gasto",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "lugar_operacion",
                schema: "gastos",
                table: "gasto",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "documento_expedido",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "firmado_en",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "lugar_operacion",
                schema: "gastos",
                table: "gasto");
        }
    }
}
