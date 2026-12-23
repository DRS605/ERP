using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Contabilidad.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ImpuestoPlastico : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "apunte_plastico",
                schema: "contabilidad",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actividad = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    concepto = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    clave = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    articulo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    kg = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    kg_no_reciclado = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    regimen = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    justificante = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    tercero = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    nif = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    documento_id = table.Column<Guid>(type: "uuid", nullable: true),
                    motivo = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_apunte_plastico", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "configuracion_plastico",
                schema: "contabilidad",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cip_fabricante = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    cip_adquirente = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: true),
                    mensual = table.Column<bool>(type: "boolean", nullable: false),
                    contacto_nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    contacto_telefono = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    contacto_email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_configuracion_plastico", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "liquidacion_plastico",
                schema: "contabilidad",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    actividad = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    ejercicio = table.Column<int>(type: "integer", nullable: false),
                    periodo = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    desde = table.Column<DateOnly>(type: "date", nullable: false),
                    hasta = table.Column<DateOnly>(type: "date", nullable: false),
                    cip = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                    kg = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    kg_no_reciclado = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    tipo = table.Column<decimal>(type: "numeric(6,4)", nullable: false),
                    cuota = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    deduccion = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    compensacion = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    resultado = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    destino = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    justificante = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    nrc = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    iban = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: true),
                    libro = table.Column<string>(type: "jsonb", nullable: false),
                    compensaciones = table.Column<string>(type: "jsonb", nullable: false),
                    estado = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    asiento_id = table.Column<Guid>(type: "uuid", nullable: true),
                    asiento_numero = table.Column<int>(type: "integer", nullable: true),
                    fecha_pago = table.Column<DateOnly>(type: "date", nullable: true),
                    pago_id = table.Column<Guid>(type: "uuid", nullable: true),
                    pago_numero = table.Column<int>(type: "integer", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_liquidacion_plastico", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_apunte_plastico_fecha",
                schema: "contabilidad",
                table: "apunte_plastico",
                columns: new[] { "empresa_id", "actividad", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ux_apunte_plastico_documento",
                schema: "contabilidad",
                table: "apunte_plastico",
                columns: new[] { "empresa_id", "actividad", "documento_id", "producto_id" },
                unique: true,
                filter: "documento_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_configuracion_plastico_empresa",
                schema: "contabilidad",
                table: "configuracion_plastico",
                column: "empresa_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_liquidacion_plastico_periodo",
                schema: "contabilidad",
                table: "liquidacion_plastico",
                columns: new[] { "empresa_id", "actividad", "ejercicio", "periodo" },
                unique: true,
                filter: "estado = 'Presentada'");

            // Cada empresa solo ve lo suyo, también si se consulta la base de datos directamente.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("contabilidad", "configuracion_plastico"));
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("contabilidad", "apunte_plastico"));
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("contabilidad", "liquidacion_plastico"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "apunte_plastico",
                schema: "contabilidad");

            migrationBuilder.DropTable(
                name: "configuracion_plastico",
                schema: "contabilidad");

            migrationBuilder.DropTable(
                name: "liquidacion_plastico",
                schema: "contabilidad");
        }
    }
}
