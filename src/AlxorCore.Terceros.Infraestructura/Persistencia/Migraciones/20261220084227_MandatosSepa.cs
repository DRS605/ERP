using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class MandatosSepa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mandato_sepa",
                schema: "terceros",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sujeto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cuenta_id = table.Column<Guid>(type: "uuid", nullable: true),
                    referencia = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: false),
                    esquema = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    tipo = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    fecha_firma = table.Column<DateOnly>(type: "date", nullable: true),
                    fecha_baja = table.Column<DateOnly>(type: "date", nullable: true),
                    motivo_baja = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    notas = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mandato_sepa", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_mandato_sepa_cuenta",
                schema: "terceros",
                table: "mandato_sepa",
                column: "cuenta_id");

            migrationBuilder.CreateIndex(
                name: "ix_mandato_sepa_sujeto",
                schema: "terceros",
                table: "mandato_sepa",
                columns: new[] { "empresa_id", "sujeto_id" });

            migrationBuilder.CreateIndex(
                name: "ux_mandato_sepa_referencia",
                schema: "terceros",
                table: "mandato_sepa",
                columns: new[] { "empresa_id", "referencia" },
                unique: true);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("terceros", "mandato_sepa"));

            // El mandato de la ficha de cada cliente pasa a ser un mandato de su sujeto en cada empresa del grupo.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(MandatosDeFichas.Tablas, MandatosDeFichas.Sentencias));

            migrationBuilder.DropColumn(
                name: "mandato_fecha",
                schema: "terceros",
                table: "cliente");

            migrationBuilder.DropColumn(
                name: "mandato_referencia",
                schema: "terceros",
                table: "cliente");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "mandato_fecha",
                schema: "terceros",
                table: "cliente",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "mandato_referencia",
                schema: "terceros",
                table: "cliente",
                type: "character varying(35)",
                maxLength: 35,
                nullable: true);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(MandatosDeFichas.Tablas, MandatosDeFichas.SentenciasDeVuelta));

            migrationBuilder.DropTable(
                name: "mandato_sepa",
                schema: "terceros");
        }
    }
}
