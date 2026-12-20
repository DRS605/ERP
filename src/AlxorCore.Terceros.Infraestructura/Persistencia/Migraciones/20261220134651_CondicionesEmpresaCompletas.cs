using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CondicionesEmpresaCompletas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Días de pago: el antiguo «día de vencimiento fijo» pasa a ser el primero de hasta tres.
            migrationBuilder.RenameColumn(
                name: "dia_vencimiento_fijo",
                schema: "terceros",
                table: "condiciones_tercero_empresa",
                newName: "dia_pago_1");

            migrationBuilder.AddColumn<int>(
                name: "dia_pago_2",
                schema: "terceros",
                table: "condiciones_tercero_empresa",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "dia_pago_3",
                schema: "terceros",
                table: "condiciones_tercero_empresa",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "cuenta_bancaria_sujeto_id",
                schema: "terceros",
                table: "condiciones_tercero_empresa",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "cuenta_bancaria_empresa_id",
                schema: "terceros",
                table: "condiciones_tercero_empresa",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cuenta_gasto",
                schema: "terceros",
                table: "condiciones_tercero_empresa",
                type: "character varying(15)",
                maxLength: 15,
                nullable: true);

            // El IBAN suelto de las condiciones pasa a ser una cuenta de la pestaña Bancos del tercero (la que
            // ya tuviera con ese IBAN o una nueva) y las condiciones apuntan a ella.
            migrationBuilder.Sql("""
                WITH roles AS (
                    SELECT id, sujeto_id, 'Cliente' AS tipo FROM terceros.cliente WHERE sujeto_id IS NOT NULL
                    UNION ALL
                    SELECT id, sujeto_id, 'Proveedor' AS tipo FROM terceros.proveedor WHERE sujeto_id IS NOT NULL
                ),
                pendientes AS (
                    SELECT DISTINCT r.sujeto_id, s.grupo_id, upper(replace(c.iban_domiciliacion, ' ', '')) AS iban
                    FROM terceros.condiciones_tercero_empresa c
                    JOIN roles r ON r.id = c.tercero_id AND r.tipo = c.tipo
                    JOIN terceros.sujeto s ON s.id = r.sujeto_id
                    WHERE btrim(coalesce(c.iban_domiciliacion, '')) <> ''
                )
                INSERT INTO terceros.cuenta_bancaria_sujeto
                    (id, grupo_id, sujeto_id, iban, predeterminada_cobros, predeterminada_pagos, activa, notas, creado_en, actualizado_en)
                SELECT gen_random_uuid(), p.grupo_id, p.sujeto_id, p.iban, false, false, true,
                       'Cuenta que figuraba en las condiciones por empresa.', now(), now()
                FROM pendientes p
                WHERE NOT EXISTS (SELECT 1 FROM terceros.cuenta_bancaria_sujeto b WHERE b.sujeto_id = p.sujeto_id AND b.iban = p.iban);

                -- Si el sujeto no tenía cuentas, la nueva es su predeterminada para cobros y pagos.
                UPDATE terceros.cuenta_bancaria_sujeto b SET predeterminada_cobros = true
                WHERE b.id IN (
                    SELECT DISTINCT ON (x.sujeto_id) x.id FROM terceros.cuenta_bancaria_sujeto x
                    WHERE x.activa AND NOT EXISTS (SELECT 1 FROM terceros.cuenta_bancaria_sujeto y WHERE y.sujeto_id = x.sujeto_id AND y.activa AND y.predeterminada_cobros)
                    ORDER BY x.sujeto_id, x.creado_en, x.id);
                UPDATE terceros.cuenta_bancaria_sujeto b SET predeterminada_pagos = true
                WHERE b.id IN (
                    SELECT DISTINCT ON (x.sujeto_id) x.id FROM terceros.cuenta_bancaria_sujeto x
                    WHERE x.activa AND NOT EXISTS (SELECT 1 FROM terceros.cuenta_bancaria_sujeto y WHERE y.sujeto_id = x.sujeto_id AND y.activa AND y.predeterminada_pagos)
                    ORDER BY x.sujeto_id, x.creado_en, x.id);

                WITH roles AS (
                    SELECT id, sujeto_id, 'Cliente' AS tipo FROM terceros.cliente WHERE sujeto_id IS NOT NULL
                    UNION ALL
                    SELECT id, sujeto_id, 'Proveedor' AS tipo FROM terceros.proveedor WHERE sujeto_id IS NOT NULL
                )
                UPDATE terceros.condiciones_tercero_empresa c
                SET cuenta_bancaria_sujeto_id = b.id
                FROM roles r, terceros.cuenta_bancaria_sujeto b
                WHERE r.id = c.tercero_id AND r.tipo = c.tipo
                  AND b.sujeto_id = r.sujeto_id AND b.iban = upper(replace(c.iban_domiciliacion, ' ', ''))
                  AND btrim(coalesce(c.iban_domiciliacion, '')) <> '';
                """);

            // La cuenta contable suelta duplicaba la subcuenta del tercero, que es de Contabilidad: si en esa
            // empresa existe esa subcuenta y no es de nadie, queda enlazada al tercero (si este no tenía otra).
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF to_regclass('contabilidad.cuenta') IS NOT NULL THEN
                        UPDATE contabilidad.cuenta k
                        SET tercero_id = c.tercero_id, tipo_tercero = c.tipo
                        FROM terceros.condiciones_tercero_empresa c
                        WHERE c.cuenta_contable IS NOT NULL
                          AND k.empresa_id = c.empresa_id
                          AND k.codigo = btrim(c.cuenta_contable)
                          AND length(k.codigo) > 4
                          AND left(k.codigo, 1) = '4'
                          AND k.tercero_id IS NULL
                          AND NOT EXISTS (SELECT 1 FROM contabilidad.cuenta o WHERE o.empresa_id = c.empresa_id AND o.tercero_id = c.tercero_id);
                    END IF;
                END $$;
                """);

            migrationBuilder.DropColumn(
                name: "iban_domiciliacion",
                schema: "terceros",
                table: "condiciones_tercero_empresa");

            migrationBuilder.DropColumn(
                name: "cuenta_contable",
                schema: "terceros",
                table: "condiciones_tercero_empresa");

            migrationBuilder.CreateIndex(
                name: "ix_condiciones_tercero_cuenta_sujeto",
                schema: "terceros",
                table: "condiciones_tercero_empresa",
                column: "cuenta_bancaria_sujeto_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_condiciones_tercero_cuenta_sujeto",
                schema: "terceros",
                table: "condiciones_tercero_empresa");

            migrationBuilder.AddColumn<string>(
                name: "cuenta_contable",
                schema: "terceros",
                table: "condiciones_tercero_empresa",
                type: "character varying(15)",
                maxLength: 15,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "iban_domiciliacion",
                schema: "terceros",
                table: "condiciones_tercero_empresa",
                type: "character varying(34)",
                maxLength: 34,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE terceros.condiciones_tercero_empresa c
                SET iban_domiciliacion = b.iban
                FROM terceros.cuenta_bancaria_sujeto b
                WHERE b.id = c.cuenta_bancaria_sujeto_id;
                """);

            migrationBuilder.DropColumn(
                name: "cuenta_gasto",
                schema: "terceros",
                table: "condiciones_tercero_empresa");

            migrationBuilder.DropColumn(
                name: "cuenta_bancaria_empresa_id",
                schema: "terceros",
                table: "condiciones_tercero_empresa");

            migrationBuilder.DropColumn(
                name: "cuenta_bancaria_sujeto_id",
                schema: "terceros",
                table: "condiciones_tercero_empresa");

            migrationBuilder.DropColumn(
                name: "dia_pago_2",
                schema: "terceros",
                table: "condiciones_tercero_empresa");

            migrationBuilder.DropColumn(
                name: "dia_pago_3",
                schema: "terceros",
                table: "condiciones_tercero_empresa");

            migrationBuilder.RenameColumn(
                name: "dia_pago_1",
                schema: "terceros",
                table: "condiciones_tercero_empresa",
                newName: "dia_vencimiento_fijo");
        }
    }
}
