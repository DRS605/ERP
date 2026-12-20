using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class TransportistaCompleto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_transportista_grupo_nombre",
                schema: "terceros",
                table: "transportista");

            migrationBuilder.AlterColumn<string>(
                name: "nif_fiscal",
                schema: "terceros",
                table: "transportista",
                type: "character varying(25)",
                maxLength: 25,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "autorizacion",
                schema: "terceros",
                table: "transportista",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "direccion_calle",
                schema: "terceros",
                table: "transportista",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "direccion_cp",
                schema: "terceros",
                table: "transportista",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "direccion_pais",
                schema: "terceros",
                table: "transportista",
                type: "character varying(2)",
                maxLength: 2,
                nullable: false,
                defaultValue: "ES");

            migrationBuilder.AddColumn<string>(
                name: "direccion_poblacion",
                schema: "terceros",
                table: "transportista",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "direccion_provincia",
                schema: "terceros",
                table: "transportista",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "fecha_baja",
                schema: "terceros",
                table: "transportista",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "terceros",
                table: "transportista",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "proveedor_id",
                schema: "terceros",
                table: "transportista",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "sujeto_id",
                schema: "terceros",
                table: "transportista",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tipo",
                schema: "terceros",
                table: "transportista",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Carretera");

            migrationBuilder.CreateTable(
                name: "transportista_conductor",
                schema: "terceros",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    documento = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    telefono = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    permiso = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    transportista_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_transportista_conductor", x => x.id);
                    table.ForeignKey(
                        name: "FK_transportista_conductor_transportista_transportista_id",
                        column: x => x.transportista_id,
                        principalSchema: "terceros",
                        principalTable: "transportista",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "transportista_vehiculo",
                schema: "terceros",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    matricula = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    tipo = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    marca_modelo = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    tara_kg = table.Column<int>(type: "integer", nullable: true),
                    mma_kg = table.Column<int>(type: "integer", nullable: true),
                    refrigerado = table.Column<bool>(type: "boolean", nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    transportista_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_transportista_vehiculo", x => x.id);
                    table.ForeignKey(
                        name: "FK_transportista_vehiculo_transportista_transportista_id",
                        column: x => x.transportista_id,
                        principalSchema: "terceros",
                        principalTable: "transportista",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_transportista_grupo_nombre",
                schema: "terceros",
                table: "transportista",
                columns: new[] { "grupo_id", "nombre" });

            migrationBuilder.CreateIndex(
                name: "ix_transportista_sujeto",
                schema: "terceros",
                table: "transportista",
                column: "sujeto_id");

            // Códigos sin repetir, sujeto de cada transportista y fecha de baja de los inactivos (antes del índice único de código).
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(RellenoTransportistas.Tablas, RellenoTransportistas.Sentencias));

            migrationBuilder.CreateIndex(
                name: "ux_transportista_grupo_codigo",
                schema: "terceros",
                table: "transportista",
                columns: new[] { "grupo_id", "codigo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_transportista_conductor_transportista",
                schema: "terceros",
                table: "transportista_conductor",
                column: "transportista_id");

            migrationBuilder.CreateIndex(
                name: "ux_transportista_vehiculo_matricula",
                schema: "terceros",
                table: "transportista_vehiculo",
                columns: new[] { "transportista_id", "matricula" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "transportista_conductor",
                schema: "terceros");

            migrationBuilder.DropTable(
                name: "transportista_vehiculo",
                schema: "terceros");

            migrationBuilder.DropIndex(
                name: "ix_transportista_grupo_nombre",
                schema: "terceros",
                table: "transportista");

            migrationBuilder.DropIndex(
                name: "ix_transportista_sujeto",
                schema: "terceros",
                table: "transportista");

            migrationBuilder.DropIndex(
                name: "ux_transportista_grupo_codigo",
                schema: "terceros",
                table: "transportista");

            migrationBuilder.DropColumn(
                name: "autorizacion",
                schema: "terceros",
                table: "transportista");

            migrationBuilder.DropColumn(
                name: "direccion_calle",
                schema: "terceros",
                table: "transportista");

            migrationBuilder.DropColumn(
                name: "direccion_cp",
                schema: "terceros",
                table: "transportista");

            migrationBuilder.DropColumn(
                name: "direccion_pais",
                schema: "terceros",
                table: "transportista");

            migrationBuilder.DropColumn(
                name: "direccion_poblacion",
                schema: "terceros",
                table: "transportista");

            migrationBuilder.DropColumn(
                name: "direccion_provincia",
                schema: "terceros",
                table: "transportista");

            migrationBuilder.DropColumn(
                name: "fecha_baja",
                schema: "terceros",
                table: "transportista");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "terceros",
                table: "transportista");

            migrationBuilder.DropColumn(
                name: "proveedor_id",
                schema: "terceros",
                table: "transportista");

            migrationBuilder.DropColumn(
                name: "sujeto_id",
                schema: "terceros",
                table: "transportista");

            migrationBuilder.DropColumn(
                name: "tipo",
                schema: "terceros",
                table: "transportista");

            migrationBuilder.AlterColumn<string>(
                name: "nif_fiscal",
                schema: "terceros",
                table: "transportista",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(25)",
                oldMaxLength: 25,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_transportista_grupo_nombre",
                schema: "terceros",
                table: "transportista",
                columns: new[] { "grupo_id", "nombre" },
                unique: true);
        }
    }
}
