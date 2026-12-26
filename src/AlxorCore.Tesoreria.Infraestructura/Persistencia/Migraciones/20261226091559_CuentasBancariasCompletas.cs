using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Tesoreria.Infraestructura.Persistencia.Migraciones
{
    /// <summary>La ficha completa de las cuentas bancarias y la cuenta contable de las cajas.</summary>
    public partial class CuentasBancariasCompletas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);
            migrationBuilder.DropIndex(
                name: "ix_cuenta_bancaria_empresa",
                schema: "tesoreria",
                table: "cuenta_bancaria");

            migrationBuilder.AddColumn<Guid>(
                name: "acreedor_id",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "codigo",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "condiciones",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "email",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_saldo_inicial",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "gestor",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "identificador_acreedor",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                type: "character varying(35)",
                maxLength: 35,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "oficina",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "saldo_inicial",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                type: "numeric(14,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "subcuenta",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "sufijo_ordenante",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "telefono",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tipo",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Corriente");

            migrationBuilder.AddColumn<string>(
                name: "subcuenta",
                schema: "tesoreria",
                table: "caja",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            // El código, por el orden en que se dieron de alta; el saldo del que se parte, el último que se conocía del banco.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["tesoreria.cuenta_bancaria"], """
                  UPDATE tesoreria.cuenta_bancaria c
                    SET codigo = lpad(o.n::text, greatest(2, length(o.n::text)), '0'), saldo_inicial = c.saldo_actual,
                        fecha_saldo_inicial = (c.saldo_actualizado_en AT TIME ZONE 'Europe/Madrid')::date
                    FROM (SELECT id, row_number() OVER (PARTITION BY empresa_id ORDER BY creado_en, id) AS n FROM tesoreria.cuenta_bancaria) o
                    WHERE o.id = c.id;
                """));

            migrationBuilder.CreateIndex(
                name: "ux_cuenta_bancaria_codigo",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                columns: new[] { "empresa_id", "codigo" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_cuenta_bancaria_codigo",
                schema: "tesoreria",
                table: "cuenta_bancaria");

            migrationBuilder.DropColumn(
                name: "acreedor_id",
                schema: "tesoreria",
                table: "cuenta_bancaria");

            migrationBuilder.DropColumn(
                name: "codigo",
                schema: "tesoreria",
                table: "cuenta_bancaria");

            migrationBuilder.DropColumn(
                name: "condiciones",
                schema: "tesoreria",
                table: "cuenta_bancaria");

            migrationBuilder.DropColumn(
                name: "email",
                schema: "tesoreria",
                table: "cuenta_bancaria");

            migrationBuilder.DropColumn(
                name: "fecha_saldo_inicial",
                schema: "tesoreria",
                table: "cuenta_bancaria");

            migrationBuilder.DropColumn(
                name: "gestor",
                schema: "tesoreria",
                table: "cuenta_bancaria");

            migrationBuilder.DropColumn(
                name: "identificador_acreedor",
                schema: "tesoreria",
                table: "cuenta_bancaria");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "tesoreria",
                table: "cuenta_bancaria");

            migrationBuilder.DropColumn(
                name: "oficina",
                schema: "tesoreria",
                table: "cuenta_bancaria");

            migrationBuilder.DropColumn(
                name: "saldo_inicial",
                schema: "tesoreria",
                table: "cuenta_bancaria");

            migrationBuilder.DropColumn(
                name: "subcuenta",
                schema: "tesoreria",
                table: "cuenta_bancaria");

            migrationBuilder.DropColumn(
                name: "sufijo_ordenante",
                schema: "tesoreria",
                table: "cuenta_bancaria");

            migrationBuilder.DropColumn(
                name: "telefono",
                schema: "tesoreria",
                table: "cuenta_bancaria");

            migrationBuilder.DropColumn(
                name: "tipo",
                schema: "tesoreria",
                table: "cuenta_bancaria");

            migrationBuilder.DropColumn(
                name: "subcuenta",
                schema: "tesoreria",
                table: "caja");

            migrationBuilder.CreateIndex(
                name: "ix_cuenta_bancaria_empresa",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                column: "empresa_id");
        }
    }
}
