using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Compras.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ConceptosPorDefectoDeCompra : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "concepto_defecto",
                schema: "compras",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    concepto = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    concepto_idiomas = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    valor = table.Column<decimal>(type: "numeric(14,4)", nullable: false),
                    codigo_iva = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                    calculo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    es_abono = table.Column<bool>(type: "boolean", nullable: false),
                    destino = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reparto = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    @base = table.Column<string>(name: "base", type: "character varying(20)", maxLength: 20, nullable: false),
                    cuenta_contable = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    acreedor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    acreedor_nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    en_coste = table.Column<bool>(type: "boolean", nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    ambito = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    tipo_proveedor_destino = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    proveedor_destino_id = table.Column<Guid>(type: "uuid", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_concepto_defecto", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_concepto_defecto_empresa",
                schema: "compras",
                table: "concepto_defecto",
                columns: new[] { "empresa_id", "orden" });
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("compras", "concepto_defecto"));

            // Los de un tipo de proveedor cuentan como uso del tipo y se renombran con él.
            migrationBuilder.Sql(AlxorCore.Persistencia.ComprobacionUsoSql.FuncionUsoTipoTercero);
            migrationBuilder.Sql(AlxorCore.Persistencia.ComprobacionUsoSql.FuncionRenombrarTipoTercero);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "concepto_defecto",
                schema: "compras");
        }
    }
}
