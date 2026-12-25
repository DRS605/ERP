using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Gastos.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CorreccionYAdjuntosDeFactura : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "anulado_en",
                schema: "gastos",
                table: "gasto",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "anulado_por",
                schema: "gastos",
                table: "gasto",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "motivo_anulacion",
                schema: "gastos",
                table: "gasto",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "adjunto_gasto",
                schema: "gastos",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    gasto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    tipo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    contenido = table.Column<byte[]>(type: "bytea", nullable: false),
                    tamano = table.Column<int>(type: "integer", nullable: false),
                    usuario = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_adjunto_gasto", x => x.id);
                    table.ForeignKey(
                        name: "FK_adjunto_gasto_gasto_gasto_id",
                        column: x => x.gasto_id,
                        principalSchema: "gastos",
                        principalTable: "gasto",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_adjunto_gasto_gasto",
                schema: "gastos",
                table: "adjunto_gasto",
                column: "gasto_id");

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("gastos", "adjunto_gasto"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "adjunto_gasto",
                schema: "gastos");

            migrationBuilder.DropColumn(
                name: "anulado_en",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "anulado_por",
                schema: "gastos",
                table: "gasto");

            migrationBuilder.DropColumn(
                name: "motivo_anulacion",
                schema: "gastos",
                table: "gasto");
        }
    }
}
