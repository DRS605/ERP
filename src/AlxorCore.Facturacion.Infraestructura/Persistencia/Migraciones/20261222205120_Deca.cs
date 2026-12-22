using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Deca : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "autorizacion_especial",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "deca_clave",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "deca_emitido_en",
                schema: "facturacion",
                table: "carta_porte",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "deca_modificado_en",
                schema: "facturacion",
                table: "carta_porte",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "deca_url",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "deca_version",
                schema: "facturacion",
                table: "carta_porte",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "exencion_deca",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Ninguna");

            migrationBuilder.CreateTable(
                name: "cambio_deca",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    momento = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    motivo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    dato = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    antes = table.Column<string>(type: "text", nullable: true),
                    ahora = table.Column<string>(type: "text", nullable: true),
                    carta_porte_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cambio_deca", x => x.id);
                    table.ForeignKey(
                        name: "FK_cambio_deca_carta_porte_carta_porte_id",
                        column: x => x.carta_porte_id,
                        principalSchema: "facturacion",
                        principalTable: "carta_porte",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "fichero_deca",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    carta_porte_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    contenido = table.Column<byte[]>(type: "bytea", nullable: false),
                    generado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fichero_deca", x => x.id);
                    table.ForeignKey(
                        name: "FK_fichero_deca_carta_porte_carta_porte_id",
                        column: x => x.carta_porte_id,
                        principalSchema: "facturacion",
                        principalTable: "carta_porte",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_carta_porte_deca_clave",
                schema: "facturacion",
                table: "carta_porte",
                column: "deca_clave",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cambio_deca_carta_porte_id",
                schema: "facturacion",
                table: "cambio_deca",
                column: "carta_porte_id");

            migrationBuilder.CreateIndex(
                name: "ux_fichero_deca_carta_version",
                schema: "facturacion",
                table: "fichero_deca",
                columns: new[] { "carta_porte_id", "version" },
                unique: true);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("facturacion", "fichero_deca"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cambio_deca",
                schema: "facturacion");

            migrationBuilder.DropTable(
                name: "fichero_deca",
                schema: "facturacion");

            migrationBuilder.DropIndex(
                name: "ux_carta_porte_deca_clave",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "autorizacion_especial",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "deca_clave",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "deca_emitido_en",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "deca_modificado_en",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "deca_url",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "deca_version",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "exencion_deca",
                schema: "facturacion",
                table: "carta_porte");
        }
    }
}
