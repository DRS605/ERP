using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Tesoreria.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RemesasAdeudosPorVencimiento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "remesa_adeudos",
                schema: "tesoreria",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<int>(type: "integer", nullable: false),
                    formato = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    esquema = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    secuencia = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    estado = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    nombre_archivo = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    fichero = table.Column<string>(type: "text", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    fecha_cobro = table.Column<DateOnly>(type: "date", nullable: true),
                    anulada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    motivo_anulacion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_remesa_adeudos", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "linea_remesa_adeudos",
                schema: "tesoreria",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    remesa_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo_documento = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    documento_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero_vencimiento = table.Column<int>(type: "integer", nullable: false),
                    total_vencimientos = table.Column<int>(type: "integer", nullable: false),
                    referencia = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cliente_nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    fecha_vencimiento = table.Column<DateOnly>(type: "date", nullable: false),
                    fecha_cargo = table.Column<DateOnly>(type: "date", nullable: false),
                    importe = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    identificador_adeudo = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: false),
                    estado = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    movimiento_id = table.Column<Guid>(type: "uuid", nullable: true),
                    motivo_devolucion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    devuelta_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_linea_remesa_adeudos", x => x.id);
                    table.ForeignKey(
                        name: "FK_linea_remesa_adeudos_remesa_adeudos_remesa_id",
                        column: x => x.remesa_id,
                        principalSchema: "tesoreria",
                        principalTable: "remesa_adeudos",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_linea_remesa_adeudos_remesa_id",
                schema: "tesoreria",
                table: "linea_remesa_adeudos",
                column: "remesa_id");

            migrationBuilder.CreateIndex(
                name: "ix_linea_remesa_documento",
                schema: "tesoreria",
                table: "linea_remesa_adeudos",
                column: "documento_id");

            migrationBuilder.CreateIndex(
                name: "ix_linea_remesa_movimiento",
                schema: "tesoreria",
                table: "linea_remesa_adeudos",
                column: "movimiento_id");

            migrationBuilder.CreateIndex(
                name: "ux_linea_remesa_vencimiento_vivo",
                schema: "tesoreria",
                table: "linea_remesa_adeudos",
                columns: new[] { "tipo_documento", "documento_id", "numero_vencimiento" },
                unique: true,
                filter: "estado = 'Incluida'");

            migrationBuilder.CreateIndex(
                name: "ux_remesa_adeudos_numero",
                schema: "tesoreria",
                table: "remesa_adeudos",
                columns: new[] { "empresa_id", "numero" },
                unique: true);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("tesoreria", "remesa_adeudos"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Desactivar("tesoreria", "remesa_adeudos"));
            migrationBuilder.DropTable(
                name: "linea_remesa_adeudos",
                schema: "tesoreria");

            migrationBuilder.DropTable(
                name: "remesa_adeudos",
                schema: "tesoreria");
        }
    }
}
