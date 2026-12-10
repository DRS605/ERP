using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Agricultores : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "agricultor",
                schema: "terceros",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    codigo = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    nif_fiscal = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    direccion_calle = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    direccion_cp = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    direccion_poblacion = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    direccion_provincia = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    direccion_pais = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    irpf_defecto = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    iban = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: true),
                    es_socio = table.Column<bool>(type: "boolean", nullable: false),
                    numero_socio = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    fecha_alta = table.Column<DateOnly>(type: "date", nullable: true),
                    actividad_negocio_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sujeto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_agricultor", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_agricultor_grupo_nombre",
                schema: "terceros",
                table: "agricultor",
                columns: new[] { "grupo_id", "nombre" });

            migrationBuilder.CreateIndex(
                name: "ux_agricultor_grupo_codigo",
                schema: "terceros",
                table: "agricultor",
                columns: new[] { "grupo_id", "codigo" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "agricultor",
                schema: "terceros");
        }
    }
}
