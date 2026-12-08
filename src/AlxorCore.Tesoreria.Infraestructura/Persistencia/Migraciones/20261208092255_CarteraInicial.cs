using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Tesoreria.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CarteraInicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cartera_inicial",
                schema: "tesoreria",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sentido = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    tercero_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tercero_nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    referencia = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    importe = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    fecha_emision = table.Column<DateOnly>(type: "date", nullable: false),
                    vencimiento = table.Column<DateOnly>(type: "date", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cartera_inicial", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cartera_inicial_tercero",
                schema: "tesoreria",
                table: "cartera_inicial",
                columns: new[] { "empresa_id", "sentido", "tercero_id" });

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("tesoreria", "cartera_inicial"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Desactivar("tesoreria", "cartera_inicial"));
            migrationBuilder.DropTable(
                name: "cartera_inicial",
                schema: "tesoreria");
        }
    }
}
