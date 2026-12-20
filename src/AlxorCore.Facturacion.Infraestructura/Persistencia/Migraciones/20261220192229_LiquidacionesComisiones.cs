using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class LiquidacionesComisiones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "liquidacion_comisiones",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    comercial_id = table.Column<Guid>(type: "uuid", nullable: false),
                    comercial_nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    comercial_codigo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    agente = table.Column<bool>(type: "boolean", nullable: false),
                    al_cobrar = table.Column<bool>(type: "boolean", nullable: false),
                    ejercicio = table.Column<int>(type: "integer", nullable: false),
                    numero = table.Column<int>(type: "integer", nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    desde = table.Column<DateOnly>(type: "date", nullable: false),
                    hasta = table.Column<DateOnly>(type: "date", nullable: false),
                    estado = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    observaciones = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    gasto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    numero_factura_agente = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    motivo_anulacion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    anulada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_liquidacion_comisiones", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "linea_liquidacion_comisiones",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    factura_id = table.Column<Guid>(type: "uuid", nullable: false),
                    factura_numero = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    fecha_factura = table.Column<DateOnly>(type: "date", nullable: false),
                    cliente = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    base_venta = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    comision_factura = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    porcentaje_devengado = table.Column<decimal>(type: "numeric(7,2)", nullable: false),
                    ya_liquidado = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    importe = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    liquidacion_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_linea_liquidacion_comisiones", x => x.id);
                    table.ForeignKey(
                        name: "FK_linea_liquidacion_comisiones_liquidacion_comisiones_liquida~",
                        column: x => x.liquidacion_id,
                        principalSchema: "facturacion",
                        principalTable: "liquidacion_comisiones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_linea_liquidacion_comisiones_liquidacion_id",
                schema: "facturacion",
                table: "linea_liquidacion_comisiones",
                column: "liquidacion_id");

            migrationBuilder.CreateIndex(
                name: "ix_linea_liquidacion_comisiones_factura",
                schema: "facturacion",
                table: "linea_liquidacion_comisiones",
                column: "factura_id");

            migrationBuilder.CreateIndex(
                name: "ix_liquidacion_comisiones_comercial",
                schema: "facturacion",
                table: "liquidacion_comisiones",
                columns: new[] { "empresa_id", "comercial_id" });

            migrationBuilder.CreateIndex(
                name: "ix_liquidacion_comisiones_gasto",
                schema: "facturacion",
                table: "liquidacion_comisiones",
                column: "gasto_id");

            migrationBuilder.CreateIndex(
                name: "ux_liquidacion_comisiones_empresa_ejercicio_numero",
                schema: "facturacion",
                table: "liquidacion_comisiones",
                columns: new[] { "empresa_id", "ejercicio", "numero" },
                unique: true);

            // La liquidación es de una empresa: solo la ve esa empresa (sus líneas van con ella).
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("facturacion", "liquidacion_comisiones"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "linea_liquidacion_comisiones",
                schema: "facturacion");

            migrationBuilder.DropTable(
                name: "liquidacion_comisiones",
                schema: "facturacion");
        }
    }
}
