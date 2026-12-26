using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Tesoreria.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RemesasDePago : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "version_sepa",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "V2009");

            migrationBuilder.CreateTable(
                name: "remesa_pago",
                schema: "tesoreria",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<int>(type: "integer", nullable: false),
                    formato = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    cuenta_bancaria_id = table.Column<Guid>(type: "uuid", nullable: true),
                    iban_cargo = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: false),
                    fecha_ejecucion = table.Column<DateOnly>(type: "date", nullable: false),
                    agrupada = table.Column<bool>(type: "boolean", nullable: false),
                    cargo_unico = table.Column<bool>(type: "boolean", nullable: false),
                    inmediata = table.Column<bool>(type: "boolean", nullable: false),
                    nombre_archivo = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    fichero = table.Column<string>(type: "text", nullable: false),
                    identificador_mensaje = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: true),
                    fecha_presentacion = table.Column<DateOnly>(type: "date", nullable: true),
                    fecha_pago = table.Column<DateOnly>(type: "date", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    creado_por_id = table.Column<Guid>(type: "uuid", nullable: true),
                    creado_por = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    anulada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    motivo_anulacion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    liquidaciones = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    facturas = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    notas = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_remesa_pago", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "linea_remesa_pago",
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
                    registro = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    proveedor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    proveedor_nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    fecha_documento = table.Column<DateOnly>(type: "date", nullable: false),
                    fecha_vencimiento = table.Column<DateOnly>(type: "date", nullable: false),
                    fecha_cargo = table.Column<DateOnly>(type: "date", nullable: false),
                    importe = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    transferencia = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: false),
                    iban = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: true),
                    bic = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    titular = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    estado = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    movimiento_id = table.Column<Guid>(type: "uuid", nullable: true),
                    fecha_rechazo = table.Column<DateOnly>(type: "date", nullable: true),
                    codigo_rechazo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    motivo_rechazo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    gastos_rechazo = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    operacion_rechazo_id = table.Column<Guid>(type: "uuid", nullable: true),
                    movimiento_rechazo_id = table.Column<Guid>(type: "uuid", nullable: true),
                    avisado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_linea_remesa_pago", x => x.id);
                    table.ForeignKey(
                        name: "FK_linea_remesa_pago_remesa_pago_remesa_id",
                        column: x => x.remesa_id,
                        principalSchema: "tesoreria",
                        principalTable: "remesa_pago",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_linea_remesa_pago_remesa_id",
                schema: "tesoreria",
                table: "linea_remesa_pago",
                column: "remesa_id");

            migrationBuilder.CreateIndex(
                name: "ix_linea_remesa_pago_documento",
                schema: "tesoreria",
                table: "linea_remesa_pago",
                column: "documento_id");

            migrationBuilder.CreateIndex(
                name: "ix_linea_remesa_pago_movimiento",
                schema: "tesoreria",
                table: "linea_remesa_pago",
                column: "movimiento_id");

            migrationBuilder.CreateIndex(
                name: "ix_linea_remesa_pago_proveedor",
                schema: "tesoreria",
                table: "linea_remesa_pago",
                column: "proveedor_id");

            migrationBuilder.CreateIndex(
                name: "ux_linea_remesa_pago_vencimiento",
                schema: "tesoreria",
                table: "linea_remesa_pago",
                columns: new[] { "tipo_documento", "documento_id", "numero_vencimiento" },
                unique: true,
                filter: "estado = 'Incluida' AND movimiento_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_remesa_pago_mensaje",
                schema: "tesoreria",
                table: "remesa_pago",
                columns: new[] { "empresa_id", "identificador_mensaje" });

            migrationBuilder.CreateIndex(
                name: "ux_remesa_pago_numero",
                schema: "tesoreria",
                table: "remesa_pago",
                columns: new[] { "empresa_id", "numero" },
                unique: true);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("tesoreria", "remesa_pago"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Los pagos registrados siguen siendo válidos sin su remesa.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["tesoreria.operacion"],
                "UPDATE tesoreria.operacion SET origen = 'Manual' WHERE origen = 'RemesaPago';"));

            migrationBuilder.DropTable(
                name: "linea_remesa_pago",
                schema: "tesoreria");

            migrationBuilder.DropTable(
                name: "remesa_pago",
                schema: "tesoreria");

            migrationBuilder.DropColumn(
                name: "version_sepa",
                schema: "tesoreria",
                table: "cuenta_bancaria");
        }
    }
}
