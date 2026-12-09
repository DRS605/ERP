using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ContactabilidadSujeto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "contacto_sujeto",
                schema: "terceros",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sujeto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    cargo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    telefono = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    movil = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    email = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    principal = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contacto_sujeto", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "cuenta_bancaria_sujeto",
                schema: "terceros",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sujeto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    iban = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: false),
                    bic = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    titular = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    predeterminada = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cuenta_bancaria_sujeto", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "direccion_sujeto",
                schema: "terceros",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sujeto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    uso = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    calle = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    cp = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    poblacion = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    provincia = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    pais = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    predeterminada = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_direccion_sujeto", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_contacto_sujeto_sujeto",
                schema: "terceros",
                table: "contacto_sujeto",
                column: "sujeto_id");

            migrationBuilder.CreateIndex(
                name: "ix_cuenta_bancaria_sujeto_sujeto",
                schema: "terceros",
                table: "cuenta_bancaria_sujeto",
                column: "sujeto_id");

            migrationBuilder.CreateIndex(
                name: "ix_direccion_sujeto_sujeto",
                schema: "terceros",
                table: "direccion_sujeto",
                column: "sujeto_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "contacto_sujeto",
                schema: "terceros");

            migrationBuilder.DropTable(
                name: "cuenta_bancaria_sujeto",
                schema: "terceros");

            migrationBuilder.DropTable(
                name: "direccion_sujeto",
                schema: "terceros");
        }
    }
}
