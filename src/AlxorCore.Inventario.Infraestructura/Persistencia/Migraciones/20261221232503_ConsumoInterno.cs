using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ConsumoInterno : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "anula_movimiento_id",
                schema: "inventario",
                table: "movimiento_inventario",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "imputacion_id",
                schema: "inventario",
                table: "movimiento_inventario",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "mensaje_salida",
                schema: "inventario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    carga = table.Column<string>(type: "jsonb", nullable: false),
                    procesado = table.Column<bool>(type: "boolean", nullable: false),
                    intentos = table.Column<int>(type: "integer", nullable: false),
                    ultimo_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    procesado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mensaje_salida", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_movimiento_empresa_tipo_fecha",
                schema: "inventario",
                table: "movimiento_inventario",
                columns: new[] { "empresa_id", "tipo", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ux_movimiento_anula",
                schema: "inventario",
                table: "movimiento_inventario",
                column: "anula_movimiento_id",
                unique: true,
                filter: "anula_movimiento_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_mensaje_salida_empresa_procesado",
                schema: "inventario",
                table: "mensaje_salida",
                columns: new[] { "empresa_id", "procesado" });

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("inventario", "mensaje_salida"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mensaje_salida",
                schema: "inventario");

            migrationBuilder.DropIndex(
                name: "ix_movimiento_empresa_tipo_fecha",
                schema: "inventario",
                table: "movimiento_inventario");

            migrationBuilder.DropIndex(
                name: "ux_movimiento_anula",
                schema: "inventario",
                table: "movimiento_inventario");

            migrationBuilder.DropColumn(
                name: "anula_movimiento_id",
                schema: "inventario",
                table: "movimiento_inventario");

            migrationBuilder.DropColumn(
                name: "imputacion_id",
                schema: "inventario",
                table: "movimiento_inventario");
        }
    }
}
