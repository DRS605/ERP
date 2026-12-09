using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Personalizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CamposEstandarObligatorios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "regla_campo_estandar",
                schema: "personalizacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    entidad = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    clave = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    obligatorio = table.Column<bool>(type: "boolean", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_regla_campo_estandar", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_regla_campo_estandar_empresa_entidad_clave",
                schema: "personalizacion",
                table: "regla_campo_estandar",
                columns: new[] { "empresa_id", "entidad", "clave" },
                unique: true);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("personalizacion", "regla_campo_estandar"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Desactivar("personalizacion", "regla_campo_estandar"));

            migrationBuilder.DropTable(
                name: "regla_campo_estandar",
                schema: "personalizacion");
        }
    }
}
