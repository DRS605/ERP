using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ComercialCompleto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_comercial_grupo_nombre",
                schema: "terceros",
                table: "comercial");

            migrationBuilder.AddColumn<string>(
                name: "codigo",
                schema: "terceros",
                table: "comercial",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "direccion_calle",
                schema: "terceros",
                table: "comercial",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "direccion_cp",
                schema: "terceros",
                table: "comercial",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "direccion_pais",
                schema: "terceros",
                table: "comercial",
                type: "character varying(2)",
                maxLength: 2,
                nullable: false,
                defaultValue: "ES");

            migrationBuilder.AddColumn<string>(
                name: "direccion_poblacion",
                schema: "terceros",
                table: "comercial",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "direccion_provincia",
                schema: "terceros",
                table: "comercial",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "fecha_baja",
                schema: "terceros",
                table: "comercial",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "nif_fiscal",
                schema: "terceros",
                table: "comercial",
                type: "character varying(25)",
                maxLength: 25,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "terceros",
                table: "comercial",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "proveedor_id",
                schema: "terceros",
                table: "comercial",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "responsable_id",
                schema: "terceros",
                table: "comercial",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "sujeto_id",
                schema: "terceros",
                table: "comercial",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tipo",
                schema: "terceros",
                table: "comercial",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Vendedor");

            migrationBuilder.CreateTable(
                name: "comercial_comision",
                schema: "terceros",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: true),
                    familia_id = table.Column<Guid>(type: "uuid", nullable: true),
                    porcentaje = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    comercial_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_comercial_comision", x => x.id);
                    table.ForeignKey(
                        name: "FK_comercial_comision_comercial_comercial_id",
                        column: x => x.comercial_id,
                        principalSchema: "terceros",
                        principalTable: "comercial",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_comercial_grupo_nombre",
                schema: "terceros",
                table: "comercial",
                columns: new[] { "grupo_id", "nombre" });

            migrationBuilder.CreateIndex(
                name: "ix_comercial_sujeto",
                schema: "terceros",
                table: "comercial",
                column: "sujeto_id");

            // Los comerciales que ya existían reciben código correlativo y su propio sujeto (con la RLS levantada).
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(RellenoComerciales.Tablas, RellenoComerciales.Sentencias));

            migrationBuilder.CreateIndex(
                name: "ux_comercial_grupo_codigo",
                schema: "terceros",
                table: "comercial",
                columns: new[] { "grupo_id", "codigo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_comercial_comision_comercial_id",
                schema: "terceros",
                table: "comercial_comision",
                column: "comercial_id");

            migrationBuilder.CreateIndex(
                name: "ix_comercial_comision_cliente",
                schema: "terceros",
                table: "comercial_comision",
                column: "cliente_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "comercial_comision",
                schema: "terceros");

            migrationBuilder.DropIndex(
                name: "ix_comercial_grupo_nombre",
                schema: "terceros",
                table: "comercial");

            migrationBuilder.DropIndex(
                name: "ix_comercial_sujeto",
                schema: "terceros",
                table: "comercial");

            migrationBuilder.DropIndex(
                name: "ux_comercial_grupo_codigo",
                schema: "terceros",
                table: "comercial");

            migrationBuilder.DropColumn(
                name: "codigo",
                schema: "terceros",
                table: "comercial");

            migrationBuilder.DropColumn(
                name: "direccion_calle",
                schema: "terceros",
                table: "comercial");

            migrationBuilder.DropColumn(
                name: "direccion_cp",
                schema: "terceros",
                table: "comercial");

            migrationBuilder.DropColumn(
                name: "direccion_pais",
                schema: "terceros",
                table: "comercial");

            migrationBuilder.DropColumn(
                name: "direccion_poblacion",
                schema: "terceros",
                table: "comercial");

            migrationBuilder.DropColumn(
                name: "direccion_provincia",
                schema: "terceros",
                table: "comercial");

            migrationBuilder.DropColumn(
                name: "fecha_baja",
                schema: "terceros",
                table: "comercial");

            migrationBuilder.DropColumn(
                name: "nif_fiscal",
                schema: "terceros",
                table: "comercial");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "terceros",
                table: "comercial");

            migrationBuilder.DropColumn(
                name: "proveedor_id",
                schema: "terceros",
                table: "comercial");

            migrationBuilder.DropColumn(
                name: "responsable_id",
                schema: "terceros",
                table: "comercial");

            migrationBuilder.DropColumn(
                name: "sujeto_id",
                schema: "terceros",
                table: "comercial");

            migrationBuilder.DropColumn(
                name: "tipo",
                schema: "terceros",
                table: "comercial");

            migrationBuilder.CreateIndex(
                name: "ux_comercial_grupo_nombre",
                schema: "terceros",
                table: "comercial",
                columns: new[] { "grupo_id", "nombre" },
                unique: true);
        }
    }
}
