using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Tesoreria.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PagaresYCheques : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "efecto",
                schema: "tesoreria",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sentido = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    clase = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    registro = table.Column<int>(type: "integer", nullable: false),
                    numero = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                    tercero_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tercero = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    importe = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    vencimiento = table.Column<DateOnly>(type: "date", nullable: false),
                    a_la_orden = table.Column<bool>(type: "boolean", nullable: false),
                    cruzado = table.Column<bool>(type: "boolean", nullable: false),
                    entidad = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    iban = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: true),
                    cuenta_bancaria_id = table.Column<Guid>(type: "uuid", nullable: true),
                    notas = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    estado = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    fecha_entrega = table.Column<DateOnly>(type: "date", nullable: true),
                    fecha_liquidacion = table.Column<DateOnly>(type: "date", nullable: true),
                    operacion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    fecha_devolucion = table.Column<DateOnly>(type: "date", nullable: true),
                    motivo_devolucion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    gastos_devolucion = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    operacion_devolucion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cargo_gastos_id = table.Column<Guid>(type: "uuid", nullable: true),
                    fecha_renovacion = table.Column<DateOnly>(type: "date", nullable: true),
                    renueva = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    renovado_por = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    contable_id = table.Column<Guid>(type: "uuid", nullable: true),
                    fecha_contable = table.Column<DateOnly>(type: "date", nullable: false),
                    creado_por_id = table.Column<Guid>(type: "uuid", nullable: true),
                    creado_por = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    anulado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    motivo_anulacion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_efecto", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "partida_efecto",
                schema: "tesoreria",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    efecto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo_documento = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    documento_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero_vencimiento = table.Column<int>(type: "integer", nullable: false),
                    total_vencimientos = table.Column<int>(type: "integer", nullable: false),
                    referencia = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    importe = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    movimiento_id = table.Column<Guid>(type: "uuid", nullable: true),
                    movimiento_devolucion_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_partida_efecto", x => x.id);
                    table.ForeignKey(
                        name: "FK_partida_efecto_efecto_efecto_id",
                        column: x => x.efecto_id,
                        principalSchema: "tesoreria",
                        principalTable: "efecto",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_efecto_operacion",
                schema: "tesoreria",
                table: "efecto",
                column: "operacion_id");

            migrationBuilder.CreateIndex(
                name: "ix_efecto_operacion_devolucion",
                schema: "tesoreria",
                table: "efecto",
                column: "operacion_devolucion_id");

            migrationBuilder.CreateIndex(
                name: "ix_efecto_tercero",
                schema: "tesoreria",
                table: "efecto",
                column: "tercero_id");

            migrationBuilder.CreateIndex(
                name: "ix_efecto_vencimiento",
                schema: "tesoreria",
                table: "efecto",
                columns: new[] { "empresa_id", "sentido", "estado", "vencimiento" });

            migrationBuilder.CreateIndex(
                name: "ux_efecto_registro",
                schema: "tesoreria",
                table: "efecto",
                columns: new[] { "empresa_id", "sentido", "registro" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_partida_efecto_efecto_id",
                schema: "tesoreria",
                table: "partida_efecto",
                column: "efecto_id");

            migrationBuilder.CreateIndex(
                name: "ix_partida_efecto_documento",
                schema: "tesoreria",
                table: "partida_efecto",
                column: "documento_id");

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("tesoreria", "efecto"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "partida_efecto",
                schema: "tesoreria");

            migrationBuilder.DropTable(
                name: "efecto",
                schema: "tesoreria");
        }
    }
}
