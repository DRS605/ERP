using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class DisenoPorProveedor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "proveedor_id",
                schema: "organizacion",
                table: "asignacion_diseno",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_asignacion_diseno_proveedor",
                schema: "organizacion",
                table: "asignacion_diseno",
                columns: new[] { "empresa_id", "documento", "proveedor_id" },
                unique: true,
                filter: "proveedor_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Sin la columna no se sabría de qué proveedor es.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["organizacion.asignacion_diseno"], "DELETE FROM organizacion.asignacion_diseno WHERE ambito = 'Proveedor';"));

            migrationBuilder.DropIndex(
                name: "ux_asignacion_diseno_proveedor",
                schema: "organizacion",
                table: "asignacion_diseno");

            migrationBuilder.DropColumn(
                name: "proveedor_id",
                schema: "organizacion",
                table: "asignacion_diseno");
        }
    }
}
