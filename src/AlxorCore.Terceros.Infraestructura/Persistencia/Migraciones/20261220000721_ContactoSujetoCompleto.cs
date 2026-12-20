using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ContactoSujetoCompleto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "fax",
                schema: "terceros",
                table: "sujeto",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "movil",
                schema: "terceros",
                table: "sujeto",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "telefono",
                schema: "terceros",
                table: "sujeto",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "web",
                schema: "terceros",
                table: "sujeto",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "contacto",
                schema: "terceros",
                table: "direccion_sujeto",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "terceros",
                table: "direccion_sujeto",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "telefono",
                schema: "terceros",
                table: "direccion_sujeto",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "email",
                schema: "terceros",
                table: "contacto_sujeto",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "departamento",
                schema: "terceros",
                table: "contacto_sujeto",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "notas",
                schema: "terceros",
                table: "contacto_sujeto",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "email_sujeto",
                schema: "terceros",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sujeto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    uso = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    descripcion = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_email_sujeto", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_email_sujeto_sujeto",
                schema: "terceros",
                table: "email_sujeto",
                column: "sujeto_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "email_sujeto",
                schema: "terceros");

            migrationBuilder.DropColumn(
                name: "fax",
                schema: "terceros",
                table: "sujeto");

            migrationBuilder.DropColumn(
                name: "movil",
                schema: "terceros",
                table: "sujeto");

            migrationBuilder.DropColumn(
                name: "telefono",
                schema: "terceros",
                table: "sujeto");

            migrationBuilder.DropColumn(
                name: "web",
                schema: "terceros",
                table: "sujeto");

            migrationBuilder.DropColumn(
                name: "contacto",
                schema: "terceros",
                table: "direccion_sujeto");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "terceros",
                table: "direccion_sujeto");

            migrationBuilder.DropColumn(
                name: "telefono",
                schema: "terceros",
                table: "direccion_sujeto");

            migrationBuilder.DropColumn(
                name: "departamento",
                schema: "terceros",
                table: "contacto_sujeto");

            migrationBuilder.DropColumn(
                name: "notas",
                schema: "terceros",
                table: "contacto_sujeto");

            migrationBuilder.AlterColumn<string>(
                name: "email",
                schema: "terceros",
                table: "contacto_sujeto",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(254)",
                oldMaxLength: 254,
                oldNullable: true);
        }
    }
}
