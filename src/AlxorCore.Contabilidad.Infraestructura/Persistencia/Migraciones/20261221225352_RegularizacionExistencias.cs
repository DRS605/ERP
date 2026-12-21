using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Contabilidad.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RegularizacionExistencias : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "regularizacion_existencias",
                schema: "contabilidad",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    metodo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    inicial = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    final = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    asiento_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asiento_numero = table.Column<int>(type: "integer", nullable: false),
                    anulacion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    anulacion_numero = table.Column<int>(type: "integer", nullable: true),
                    lineas = table.Column<string>(type: "jsonb", nullable: false),
                    articulos = table.Column<string>(type: "jsonb", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_regularizacion_existencias", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_regularizacion_existencias_fecha",
                schema: "contabilidad",
                table: "regularizacion_existencias",
                columns: new[] { "empresa_id", "fecha" },
                unique: true,
                filter: "estado = 'Contabilizada'");

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("contabilidad", "regularizacion_existencias"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "regularizacion_existencias",
                schema: "contabilidad");
        }
    }
}
