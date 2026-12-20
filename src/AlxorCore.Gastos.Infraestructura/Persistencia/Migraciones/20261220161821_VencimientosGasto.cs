using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Gastos.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class VencimientosGasto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_vencimiento",
                schema: "gastos",
                table: "gasto",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<Guid>(
                name: "forma_pago_id",
                schema: "gastos",
                table: "gasto",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "vencimiento_gasto",
                schema: "gastos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<int>(type: "integer", nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    importe = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    gasto_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vencimiento_gasto", x => x.id);
                    table.ForeignKey(
                        name: "FK_vencimiento_gasto_gasto_gasto_id",
                        column: x => x.gasto_id,
                        principalSchema: "gastos",
                        principalTable: "gasto",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_vencimiento_gasto_gasto",
                schema: "gastos",
                table: "vencimiento_gasto",
                column: "gasto_id");

            // Los gastos ya registrados vencían en su fecha (así los ponía la previsión de tesorería): un único
            // plazo por el total en esa fecha.
            migrationBuilder.Sql("""
                UPDATE gastos.gasto SET fecha_vencimiento = fecha;
                INSERT INTO gastos.vencimiento_gasto (id, empresa_id, numero, fecha, importe, gasto_id)
                SELECT gen_random_uuid(), empresa_id, 1, fecha, total, id FROM gastos.gasto;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "vencimiento_gasto",
                schema: "gastos");

            migrationBuilder.DropColumn(
                name: "fecha_vencimiento",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "forma_pago_id",
                schema: "gastos",
                table: "gasto");
        }
    }
}
