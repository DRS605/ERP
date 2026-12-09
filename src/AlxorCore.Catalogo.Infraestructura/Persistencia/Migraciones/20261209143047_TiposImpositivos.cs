using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class TiposImpositivos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tipo_impositivo",
                schema: "catalogo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo_iva_id = table.Column<Guid>(type: "uuid", nullable: false),
                    centro_id = table.Column<Guid>(type: "uuid", nullable: true),
                    fecha_aplicacion = table.Column<DateOnly>(type: "date", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    porcentaje_iva = table.Column<decimal>(type: "numeric(8,5)", nullable: false),
                    porcentaje_recargo = table.Column<decimal>(type: "numeric(8,5)", nullable: false),
                    territorio = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    regimen = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                    libro = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    es_deducible = table.Column<bool>(type: "boolean", nullable: false),
                    es_operacion_asimilada = table.Column<bool>(type: "boolean", nullable: false),
                    cuenta_iva = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    cuenta_recargo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    cuenta_gastos_ingresos = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tipo_impositivo", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_tipo_impositivo_tipoiva_fecha",
                schema: "catalogo",
                table: "tipo_impositivo",
                columns: new[] { "tipo_iva_id", "fecha_aplicacion" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tipo_impositivo",
                schema: "catalogo");
        }
    }
}
