using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Tesoreria.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CajasDelMostrador : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "turno_caja_id",
                schema: "tesoreria",
                table: "movimiento",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "caja",
                schema: "tesoreria",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    nombre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    almacen_id = table.Column<Guid>(type: "uuid", nullable: true),
                    centro_coste_id = table.Column<Guid>(type: "uuid", nullable: true),
                    serie_tickets = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    serie_facturas = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    fondo_habitual = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    efectivo_maximo = table.Column<decimal>(type: "numeric(14,2)", nullable: true),
                    metodos = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    arqueo_ciego = table.Column<bool>(type: "boolean", nullable: false),
                    observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    activa = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_caja", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "turno_caja",
                schema: "tesoreria",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    caja_id = table.Column<Guid>(type: "uuid", nullable: false),
                    caja_nombre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    numero = table.Column<int>(type: "integer", nullable: false),
                    dia = table.Column<DateOnly>(type: "date", nullable: false),
                    abierto_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    abierto_por_id = table.Column<Guid>(type: "uuid", nullable: true),
                    abierto_por = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    fondo = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    fondo_anterior = table.Column<decimal>(type: "numeric(14,2)", nullable: true),
                    cerrado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cerrado_por_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cerrado_por = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    recuento = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    desglose = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    cobrado = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    diferencia = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    fondo_final = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    retirado = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    nota = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    anotaciones = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_turno_caja", x => x.id);
                    table.ForeignKey(
                        name: "fk_turno_caja_caja",
                        column: x => x.caja_id,
                        principalSchema: "tesoreria",
                        principalTable: "caja",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "apunte_caja",
                schema: "tesoreria",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    motivo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    importe = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    concepto = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    quien = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    turno_caja_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_apunte_caja", x => x.id);
                    table.ForeignKey(
                        name: "FK_apunte_caja_turno_caja_turno_caja_id",
                        column: x => x.turno_caja_id,
                        principalSchema: "tesoreria",
                        principalTable: "turno_caja",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_movimiento_turno_caja",
                schema: "tesoreria",
                table: "movimiento",
                column: "turno_caja_id",
                filter: "turno_caja_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_apunte_caja_turno_caja_id",
                schema: "tesoreria",
                table: "apunte_caja",
                column: "turno_caja_id");

            migrationBuilder.CreateIndex(
                name: "ux_caja_codigo",
                schema: "tesoreria",
                table: "caja",
                columns: new[] { "empresa_id", "codigo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_turno_caja_dia",
                schema: "tesoreria",
                table: "turno_caja",
                columns: new[] { "empresa_id", "dia" });

            migrationBuilder.CreateIndex(
                name: "ux_turno_caja_abierto",
                schema: "tesoreria",
                table: "turno_caja",
                column: "caja_id",
                unique: true,
                filter: "cerrado_en IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_turno_caja_numero",
                schema: "tesoreria",
                table: "turno_caja",
                columns: new[] { "caja_id", "numero" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_movimiento_turno_caja",
                schema: "tesoreria",
                table: "movimiento",
                column: "turno_caja_id",
                principalSchema: "tesoreria",
                principalTable: "turno_caja",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("tesoreria", "caja"));
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("tesoreria", "turno_caja"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_movimiento_turno_caja",
                schema: "tesoreria",
                table: "movimiento");

            migrationBuilder.DropTable(
                name: "apunte_caja",
                schema: "tesoreria");

            migrationBuilder.DropTable(
                name: "turno_caja",
                schema: "tesoreria");

            migrationBuilder.DropTable(
                name: "caja",
                schema: "tesoreria");

            migrationBuilder.DropIndex(
                name: "ix_movimiento_turno_caja",
                schema: "tesoreria",
                table: "movimiento");

            migrationBuilder.DropColumn(
                name: "turno_caja_id",
                schema: "tesoreria",
                table: "movimiento");
        }
    }
}
