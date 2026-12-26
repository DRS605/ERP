using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Tesoreria.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RemesasDeCobroCompletas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "facturas",
                schema: "tesoreria",
                table: "remesa_adeudos",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_anticipo",
                schema: "tesoreria",
                table: "remesa_adeudos",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_presentacion",
                schema: "tesoreria",
                table: "remesa_adeudos",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "identificador_mensaje",
                schema: "tesoreria",
                table: "remesa_adeudos",
                type: "character varying(35)",
                maxLength: 35,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "liquidaciones",
                schema: "tesoreria",
                table: "remesa_adeudos",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "modalidad",
                schema: "tesoreria",
                table: "remesa_adeudos",
                type: "character varying(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "Cobro");

            migrationBuilder.AddColumn<string>(
                name: "notas",
                schema: "tesoreria",
                table: "remesa_adeudos",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "cargo_gastos_id",
                schema: "tesoreria",
                table: "linea_remesa_adeudos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "codigo_devolucion",
                schema: "tesoreria",
                table: "linea_remesa_adeudos",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_devolucion",
                schema: "tesoreria",
                table: "linea_remesa_adeudos",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "gastos_devolucion",
                schema: "tesoreria",
                table: "linea_remesa_adeudos",
                type: "numeric(14,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "movimiento_devolucion_id",
                schema: "tesoreria",
                table: "linea_remesa_adeudos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "operacion_devolucion_id",
                schema: "tesoreria",
                table: "linea_remesa_adeudos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "origen",
                schema: "tesoreria",
                table: "cartera_inicial",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "SaldoInicial");

            migrationBuilder.CreateIndex(
                name: "ix_remesa_adeudos_mensaje",
                schema: "tesoreria",
                table: "remesa_adeudos",
                columns: new[] { "empresa_id", "identificador_mensaje" });

            // Las que ya hay: el identificador de su mensaje sale del propio fichero, y un adeudo devuelto ya no apunta al cobro que se borró con él.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["tesoreria.remesa_adeudos", "tesoreria.linea_remesa_adeudos", "tesoreria.movimiento"], """
                UPDATE tesoreria.remesa_adeudos SET identificador_mensaje = left(substring(fichero from '<MsgId>([^<]+)</MsgId>'), 35) WHERE formato = 'SepaXml';
                UPDATE tesoreria.linea_remesa_adeudos SET fecha_devolucion = (devuelta_en AT TIME ZONE 'Europe/Madrid')::date WHERE estado = 'Devuelta' AND devuelta_en IS NOT NULL;
                UPDATE tesoreria.linea_remesa_adeudos l SET movimiento_id = NULL
                 WHERE l.estado = 'Devuelta' AND l.movimiento_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM tesoreria.movimiento m WHERE m.id = l.movimiento_id);
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_remesa_adeudos_mensaje",
                schema: "tesoreria",
                table: "remesa_adeudos");

            migrationBuilder.DropColumn(
                name: "facturas",
                schema: "tesoreria",
                table: "remesa_adeudos");

            migrationBuilder.DropColumn(
                name: "fecha_anticipo",
                schema: "tesoreria",
                table: "remesa_adeudos");

            migrationBuilder.DropColumn(
                name: "fecha_presentacion",
                schema: "tesoreria",
                table: "remesa_adeudos");

            migrationBuilder.DropColumn(
                name: "identificador_mensaje",
                schema: "tesoreria",
                table: "remesa_adeudos");

            migrationBuilder.DropColumn(
                name: "liquidaciones",
                schema: "tesoreria",
                table: "remesa_adeudos");

            migrationBuilder.DropColumn(
                name: "modalidad",
                schema: "tesoreria",
                table: "remesa_adeudos");

            migrationBuilder.DropColumn(
                name: "notas",
                schema: "tesoreria",
                table: "remesa_adeudos");

            migrationBuilder.DropColumn(
                name: "cargo_gastos_id",
                schema: "tesoreria",
                table: "linea_remesa_adeudos");

            migrationBuilder.DropColumn(
                name: "codigo_devolucion",
                schema: "tesoreria",
                table: "linea_remesa_adeudos");

            migrationBuilder.DropColumn(
                name: "fecha_devolucion",
                schema: "tesoreria",
                table: "linea_remesa_adeudos");

            migrationBuilder.DropColumn(
                name: "gastos_devolucion",
                schema: "tesoreria",
                table: "linea_remesa_adeudos");

            migrationBuilder.DropColumn(
                name: "movimiento_devolucion_id",
                schema: "tesoreria",
                table: "linea_remesa_adeudos");

            migrationBuilder.DropColumn(
                name: "operacion_devolucion_id",
                schema: "tesoreria",
                table: "linea_remesa_adeudos");

            migrationBuilder.DropColumn(
                name: "origen",
                schema: "tesoreria",
                table: "cartera_inicial");
        }
    }
}
