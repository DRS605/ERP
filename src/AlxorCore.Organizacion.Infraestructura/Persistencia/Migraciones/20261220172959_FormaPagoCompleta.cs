using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FormaPagoCompleta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "codigo",
                schema: "organizacion",
                table: "forma_pago",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "fin_de_mes",
                schema: "organizacion",
                table: "forma_pago",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "medio",
                schema: "organizacion",
                table: "forma_pago",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "NoIndicado");

            migrationBuilder.AddColumn<string>(
                name: "tramos",
                schema: "organizacion",
                table: "forma_pago",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "uso",
                schema: "organizacion",
                table: "forma_pago",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Ambos");

            // Las formas que ya existían reciben un código correlativo por empresa (01, 02…, por nombre) y el medio
            // que dice su nombre; las que no lo dicen quedan «sin indicar», que no restringe nada (como hasta ahora).
            migrationBuilder.Sql("""
                UPDATE organizacion.forma_pago f
                SET codigo = lpad(n.orden::text, 2, '0')
                FROM (SELECT id, row_number() OVER (PARTITION BY empresa_id ORDER BY nombre, id) AS orden
                      FROM organizacion.forma_pago) n
                WHERE f.id = n.id;

                UPDATE organizacion.forma_pago SET medio = CASE
                    WHEN nombre ILIKE '%confirming%' THEN 'Confirming'
                    WHEN nombre ILIKE '%recibo%' OR nombre ILIKE '%domicilia%' OR nombre ILIKE '%adeudo%' THEN 'Domiciliacion'
                    WHEN nombre ILIKE '%transfer%' THEN 'Transferencia'
                    WHEN nombre ILIKE '%pagar%' THEN 'Pagare'
                    WHEN nombre ILIKE '%efectivo%' OR nombre ILIKE '%metálico%' OR nombre ILIKE '%metalico%' THEN 'Efectivo'
                    WHEN nombre ILIKE '%tarjeta%' THEN 'Tarjeta'
                    WHEN nombre ILIKE '%cheque%' OR nombre ILIKE '%talón%' OR nombre ILIKE '%talon%' THEN 'Cheque'
                    ELSE 'NoIndicado' END;
                """);

            migrationBuilder.CreateIndex(
                name: "ux_forma_pago_empresa_codigo",
                schema: "organizacion",
                table: "forma_pago",
                columns: new[] { "empresa_id", "codigo" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_forma_pago_empresa_codigo",
                schema: "organizacion",
                table: "forma_pago");

            migrationBuilder.DropColumn(
                name: "codigo",
                schema: "organizacion",
                table: "forma_pago");

            migrationBuilder.DropColumn(
                name: "fin_de_mes",
                schema: "organizacion",
                table: "forma_pago");

            migrationBuilder.DropColumn(
                name: "medio",
                schema: "organizacion",
                table: "forma_pago");

            migrationBuilder.DropColumn(
                name: "tramos",
                schema: "organizacion",
                table: "forma_pago");

            migrationBuilder.DropColumn(
                name: "uso",
                schema: "organizacion",
                table: "forma_pago");
        }
    }
}
