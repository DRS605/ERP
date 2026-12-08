using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Tesoreria.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CuentaBancaria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cuenta_bancaria",
                schema: "tesoreria",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    alias = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    iban = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: false),
                    bic = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    banco = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    predeterminada = table.Column<bool>(type: "boolean", nullable: false),
                    activa = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cuenta_bancaria", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_cuenta_bancaria_empresa",
                schema: "tesoreria",
                table: "cuenta_bancaria",
                column: "empresa_id");

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("tesoreria", "cuenta_bancaria"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Desactivar("tesoreria", "cuenta_bancaria"));
            migrationBuilder.DropTable(
                name: "cuenta_bancaria",
                schema: "tesoreria");
        }
    }
}
