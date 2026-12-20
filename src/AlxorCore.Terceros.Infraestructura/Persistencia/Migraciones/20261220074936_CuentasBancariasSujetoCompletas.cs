using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CuentasBancariasSujetoCompletas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_cuenta_bancaria_sujeto_sujeto",
                schema: "terceros",
                table: "cuenta_bancaria_sujeto");

            // La antigua «predeterminada» valía para todo: pasa a serlo para pagos y (abajo) para cobros.
            migrationBuilder.RenameColumn(
                name: "predeterminada",
                schema: "terceros",
                table: "cuenta_bancaria_sujeto",
                newName: "predeterminada_pagos");

            migrationBuilder.AddColumn<bool>(
                name: "activa",
                schema: "terceros",
                table: "cuenta_bancaria_sujeto",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "entidad",
                schema: "terceros",
                table: "cuenta_bancaria_sujeto",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "notas",
                schema: "terceros",
                table: "cuenta_bancaria_sujeto",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "predeterminada_cobros",
                schema: "terceros",
                table: "cuenta_bancaria_sujeto",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Una sola fuente de IBAN: el de cada ficha pasa a ser una cuenta de su sujeto (la predeterminada
            // para cobrarle al cliente y para pagarle al proveedor/agricultor) antes de borrar la columna.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(UnificacionCuentasBancarias.Tablas, UnificacionCuentasBancarias.Sentencias));

            migrationBuilder.DropColumn(
                name: "iban",
                schema: "terceros",
                table: "proveedor");

            migrationBuilder.DropColumn(
                name: "iban",
                schema: "terceros",
                table: "cliente");

            migrationBuilder.DropColumn(
                name: "iban",
                schema: "terceros",
                table: "agricultor");

            migrationBuilder.CreateIndex(
                name: "ux_cuenta_bancaria_sujeto_iban",
                schema: "terceros",
                table: "cuenta_bancaria_sujeto",
                columns: new[] { "sujeto_id", "iban" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_cuenta_bancaria_sujeto_iban",
                schema: "terceros",
                table: "cuenta_bancaria_sujeto");

            migrationBuilder.AddColumn<string>(
                name: "iban",
                schema: "terceros",
                table: "proveedor",
                type: "character varying(34)",
                maxLength: 34,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "iban",
                schema: "terceros",
                table: "cliente",
                type: "character varying(34)",
                maxLength: 34,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "iban",
                schema: "terceros",
                table: "agricultor",
                type: "character varying(34)",
                maxLength: 34,
                nullable: true);

            // Cada ficha recupera el IBAN de la cuenta predeterminada de su uso.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(UnificacionCuentasBancarias.Tablas, UnificacionCuentasBancarias.SentenciasDeVuelta));

            migrationBuilder.DropColumn(
                name: "activa",
                schema: "terceros",
                table: "cuenta_bancaria_sujeto");

            migrationBuilder.DropColumn(
                name: "entidad",
                schema: "terceros",
                table: "cuenta_bancaria_sujeto");

            migrationBuilder.DropColumn(
                name: "notas",
                schema: "terceros",
                table: "cuenta_bancaria_sujeto");

            migrationBuilder.DropColumn(
                name: "predeterminada_cobros",
                schema: "terceros",
                table: "cuenta_bancaria_sujeto");

            migrationBuilder.RenameColumn(
                name: "predeterminada_pagos",
                schema: "terceros",
                table: "cuenta_bancaria_sujeto",
                newName: "predeterminada");

            migrationBuilder.CreateIndex(
                name: "ix_cuenta_bancaria_sujeto_sujeto",
                schema: "terceros",
                table: "cuenta_bancaria_sujeto",
                column: "sujeto_id");
        }
    }
}
