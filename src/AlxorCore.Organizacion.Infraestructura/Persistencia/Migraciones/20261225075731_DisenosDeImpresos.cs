using System;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class DisenosDeImpresos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "diseno_impreso",
                schema: "organizacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    documento = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    nombre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    contenido = table.Column<string>(type: "text", nullable: false),
                    correcto = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    cambiado_por = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_diseno_impreso", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "imagen_impreso",
                schema: "organizacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    contenido = table.Column<byte[]>(type: "bytea", nullable: false),
                    tamano = table.Column<int>(type: "integer", nullable: false),
                    ancho = table.Column<int>(type: "integer", nullable: false),
                    alto = table.Column<int>(type: "integer", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_imagen_impreso", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "asignacion_diseno",
                schema: "organizacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    documento = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ambito = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    serie_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: true),
                    diseno_id = table.Column<Guid>(type: "uuid", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_asignacion_diseno", x => x.id);
                    table.ForeignKey(
                        name: "FK_asignacion_diseno_diseno_impreso_diseno_id",
                        column: x => x.diseno_id,
                        principalSchema: "organizacion",
                        principalTable: "diseno_impreso",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_asignacion_diseno_serie_numeracion_serie_id",
                        column: x => x.serie_id,
                        principalSchema: "organizacion",
                        principalTable: "serie_numeracion",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "version_diseno_impreso",
                schema: "organizacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    diseno_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<int>(type: "integer", nullable: false),
                    contenido = table.Column<string>(type: "text", nullable: false),
                    nota = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    guardado_por = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    guardado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_version_diseno_impreso", x => x.id);
                    table.ForeignKey(
                        name: "FK_version_diseno_impreso_diseno_impreso_diseno_id",
                        column: x => x.diseno_id,
                        principalSchema: "organizacion",
                        principalTable: "diseno_impreso",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_asignacion_diseno_diseno_id",
                schema: "organizacion",
                table: "asignacion_diseno",
                column: "diseno_id");

            migrationBuilder.CreateIndex(
                name: "IX_asignacion_diseno_serie_id",
                schema: "organizacion",
                table: "asignacion_diseno",
                column: "serie_id");

            migrationBuilder.CreateIndex(
                name: "ux_asignacion_diseno_cliente",
                schema: "organizacion",
                table: "asignacion_diseno",
                columns: new[] { "empresa_id", "documento", "cliente_id" },
                unique: true,
                filter: "cliente_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_asignacion_diseno_empresa",
                schema: "organizacion",
                table: "asignacion_diseno",
                columns: new[] { "empresa_id", "documento" },
                unique: true,
                filter: "ambito = 'Empresa'");

            migrationBuilder.CreateIndex(
                name: "ux_asignacion_diseno_serie",
                schema: "organizacion",
                table: "asignacion_diseno",
                columns: new[] { "empresa_id", "documento", "serie_id" },
                unique: true,
                filter: "serie_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_diseno_impreso_nombre",
                schema: "organizacion",
                table: "diseno_impreso",
                columns: new[] { "empresa_id", "documento", "nombre" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_imagen_impreso_empresa",
                schema: "organizacion",
                table: "imagen_impreso",
                column: "empresa_id");

            migrationBuilder.CreateIndex(
                name: "ux_version_diseno_impreso_numero",
                schema: "organizacion",
                table: "version_diseno_impreso",
                columns: new[] { "diseno_id", "numero" },
                unique: true);

            foreach (var tabla in new[] { "diseno_impreso", "version_diseno_impreso", "asignacion_diseno", "imagen_impreso" })
            {
                migrationBuilder.Sql(RlsSql.Activar("organizacion", tabla));
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "asignacion_diseno",
                schema: "organizacion");

            migrationBuilder.DropTable(
                name: "imagen_impreso",
                schema: "organizacion");

            migrationBuilder.DropTable(
                name: "version_diseno_impreso",
                schema: "organizacion");

            migrationBuilder.DropTable(
                name: "diseno_impreso",
                schema: "organizacion");
        }
    }
}
