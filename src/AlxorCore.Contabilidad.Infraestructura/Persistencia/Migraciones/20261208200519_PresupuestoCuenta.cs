using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Contabilidad.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PresupuestoCuenta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "presupuesto_cuenta",
                schema: "contabilidad",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    ejercicio = table.Column<int>(type: "integer", nullable: false),
                    cuenta_codigo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    importe_anual = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_presupuesto_cuenta", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_presupuesto_empresa_ejercicio_cuenta",
                schema: "contabilidad",
                table: "presupuesto_cuenta",
                columns: new[] { "empresa_id", "ejercicio", "cuenta_codigo" },
                unique: true);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("contabilidad", "presupuesto_cuenta"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "presupuesto_cuenta",
                schema: "contabilidad");
        }
    }
}
