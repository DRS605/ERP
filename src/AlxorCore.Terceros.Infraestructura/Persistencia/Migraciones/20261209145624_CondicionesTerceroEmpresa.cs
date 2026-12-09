using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CondicionesTerceroEmpresa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "condiciones_tercero_empresa",
                schema: "terceros",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    tercero_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cuenta_contable = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                    forma_pago_id = table.Column<Guid>(type: "uuid", nullable: true),
                    dias_vencimiento = table.Column<int>(type: "integer", nullable: false),
                    dia_vencimiento_fijo = table.Column<int>(type: "integer", nullable: false),
                    iban_domiciliacion = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_condiciones_tercero_empresa", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_condiciones_tercero_empresa",
                schema: "terceros",
                table: "condiciones_tercero_empresa",
                columns: new[] { "empresa_id", "tipo", "tercero_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "condiciones_tercero_empresa",
                schema: "terceros");
        }
    }
}
