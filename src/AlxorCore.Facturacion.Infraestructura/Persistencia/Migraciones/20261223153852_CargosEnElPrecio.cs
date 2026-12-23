using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CargosEnElPrecio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "factura_cargos_id",
                schema: "facturacion",
                table: "presupuesto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cargos",
                schema: "facturacion",
                table: "linea_presupuesto",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<decimal>(
                name: "kilos_por_unidad",
                schema: "facturacion",
                table: "linea_presupuesto",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "unidades_por_bulto",
                schema: "facturacion",
                table: "linea_presupuesto",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "unidades_por_pale",
                schema: "facturacion",
                table: "linea_presupuesto",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cargos",
                schema: "facturacion",
                table: "linea_pedido_venta",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<decimal>(
                name: "kilos_por_unidad",
                schema: "facturacion",
                table: "linea_pedido_venta",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "unidades_por_bulto",
                schema: "facturacion",
                table: "linea_pedido_venta",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "unidades_por_pale",
                schema: "facturacion",
                table: "linea_pedido_venta",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "coste_unitario",
                schema: "facturacion",
                table: "linea_factura",
                type: "numeric(18,6)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,4)");

            migrationBuilder.AddColumn<string>(
                name: "cargos",
                schema: "facturacion",
                table: "linea_factura",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<decimal>(
                name: "kilos_por_unidad",
                schema: "facturacion",
                table: "linea_factura",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "unidades_por_bulto",
                schema: "facturacion",
                table: "linea_factura",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "unidades_por_pale",
                schema: "facturacion",
                table: "linea_factura",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "base",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Neto");

            migrationBuilder.AddColumn<string>(
                name: "calculo",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Importe");

            migrationBuilder.AddColumn<string>(
                name: "destino",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Aparte");

            migrationBuilder.AddColumn<bool>(
                name: "por_defecto",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "porcentaje_iva",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta",
                type: "numeric(5,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reparto",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "PorImporte");

            migrationBuilder.AddColumn<string>(
                name: "cargos",
                schema: "facturacion",
                table: "linea_albaran_venta",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<decimal>(
                name: "kilos_por_unidad",
                schema: "facturacion",
                table: "linea_albaran_venta",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "unidades_por_bulto",
                schema: "facturacion",
                table: "linea_albaran_venta",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "unidades_por_pale",
                schema: "facturacion",
                table: "linea_albaran_venta",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "concepto",
                schema: "facturacion",
                table: "cargo_abono_defecto",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(100)",
                oldMaxLength: 100);

            migrationBuilder.AddColumn<string>(
                name: "base",
                schema: "facturacion",
                table: "cargo_abono_defecto",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Neto");

            migrationBuilder.AddColumn<string>(
                name: "calculo",
                schema: "facturacion",
                table: "cargo_abono_defecto",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Importe");

            migrationBuilder.AddColumn<string>(
                name: "destino",
                schema: "facturacion",
                table: "cargo_abono_defecto",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Aparte");

            migrationBuilder.AddColumn<string>(
                name: "reparto",
                schema: "facturacion",
                table: "cargo_abono_defecto",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "PorImporte");

            // Los que ya había iban todos aparte: un importe o un tanto por ciento del neto.
            migrationBuilder.Sql("UPDATE facturacion.linea_cargo_pedido_venta SET calculo = 'Porcentaje' WHERE porcentaje;");
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["facturacion.cargo_abono_defecto"],
                "UPDATE facturacion.cargo_abono_defecto SET calculo = 'Porcentaje' WHERE porcentaje;"));

            migrationBuilder.DropColumn(
                name: "porcentaje",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta");

            migrationBuilder.DropColumn(
                name: "porcentaje",
                schema: "facturacion",
                table: "cargo_abono_defecto");

            migrationBuilder.AddColumn<Guid>(
                name: "factura_cargos_id",
                schema: "facturacion",
                table: "albaran_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "linea_cargo_albaran_venta",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    concepto = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    valor = table.Column<decimal>(type: "numeric(14,4)", nullable: false),
                    codigo_iva = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    porcentaje_iva = table.Column<decimal>(type: "numeric(5,2)", nullable: true),
                    calculo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    es_abono = table.Column<bool>(type: "boolean", nullable: false),
                    destino = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reparto = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    @base = table.Column<string>(name: "base", type: "character varying(20)", maxLength: 20, nullable: false),
                    por_defecto = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    albaran_venta_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_linea_cargo_albaran_venta", x => x.id);
                    table.ForeignKey(
                        name: "FK_linea_cargo_albaran_venta_albaran_venta_albaran_venta_id",
                        column: x => x.albaran_venta_id,
                        principalSchema: "facturacion",
                        principalTable: "albaran_venta",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "linea_cargo_presupuesto",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    concepto = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    valor = table.Column<decimal>(type: "numeric(14,4)", nullable: false),
                    codigo_iva = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    porcentaje_iva = table.Column<decimal>(type: "numeric(5,2)", nullable: true),
                    calculo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    es_abono = table.Column<bool>(type: "boolean", nullable: false),
                    destino = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reparto = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    @base = table.Column<string>(name: "base", type: "character varying(20)", maxLength: 20, nullable: false),
                    por_defecto = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    presupuesto_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_linea_cargo_presupuesto", x => x.id);
                    table.ForeignKey(
                        name: "FK_linea_cargo_presupuesto_presupuesto_presupuesto_id",
                        column: x => x.presupuesto_id,
                        principalSchema: "facturacion",
                        principalTable: "presupuesto",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_linea_cargo_albaran_venta_albaran_venta_id",
                schema: "facturacion",
                table: "linea_cargo_albaran_venta",
                column: "albaran_venta_id");

            migrationBuilder.CreateIndex(
                name: "IX_linea_cargo_presupuesto_presupuesto_id",
                schema: "facturacion",
                table: "linea_cargo_presupuesto",
                column: "presupuesto_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "linea_cargo_albaran_venta",
                schema: "facturacion");

            migrationBuilder.DropTable(
                name: "linea_cargo_presupuesto",
                schema: "facturacion");

            migrationBuilder.DropColumn(
                name: "factura_cargos_id",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "cargos",
                schema: "facturacion",
                table: "linea_presupuesto");

            migrationBuilder.DropColumn(
                name: "kilos_por_unidad",
                schema: "facturacion",
                table: "linea_presupuesto");

            migrationBuilder.DropColumn(
                name: "unidades_por_bulto",
                schema: "facturacion",
                table: "linea_presupuesto");

            migrationBuilder.DropColumn(
                name: "unidades_por_pale",
                schema: "facturacion",
                table: "linea_presupuesto");

            migrationBuilder.DropColumn(
                name: "cargos",
                schema: "facturacion",
                table: "linea_pedido_venta");

            migrationBuilder.DropColumn(
                name: "kilos_por_unidad",
                schema: "facturacion",
                table: "linea_pedido_venta");

            migrationBuilder.DropColumn(
                name: "unidades_por_bulto",
                schema: "facturacion",
                table: "linea_pedido_venta");

            migrationBuilder.DropColumn(
                name: "unidades_por_pale",
                schema: "facturacion",
                table: "linea_pedido_venta");

            migrationBuilder.DropColumn(
                name: "cargos",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "kilos_por_unidad",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "unidades_por_bulto",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "unidades_por_pale",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.AddColumn<bool>(
                name: "porcentaje",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "porcentaje",
                schema: "facturacion",
                table: "cargo_abono_defecto",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Antes solo había importes y tantos por ciento aparte. Los que entran en el precio ya están en el de cada línea; los que se cobran por kilos,
            // bultos… no se pueden decir de otra forma.
            const string soloLosDeAntes = "destino <> 'Aparte' OR calculo NOT IN ('Importe', 'Porcentaje')";
            migrationBuilder.Sql($"DELETE FROM facturacion.linea_cargo_pedido_venta WHERE {soloLosDeAntes};");
            migrationBuilder.Sql("UPDATE facturacion.linea_cargo_pedido_venta SET porcentaje = TRUE WHERE calculo = 'Porcentaje';");
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["facturacion.cargo_abono_defecto"], $"""
                DELETE FROM facturacion.cargo_abono_defecto WHERE {soloLosDeAntes};
                UPDATE facturacion.cargo_abono_defecto SET porcentaje = calculo = 'Porcentaje', concepto = left(concepto, 100);
                """));

            migrationBuilder.DropColumn(
                name: "base",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta");

            migrationBuilder.DropColumn(
                name: "calculo",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta");

            migrationBuilder.DropColumn(
                name: "destino",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta");

            migrationBuilder.DropColumn(
                name: "por_defecto",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta");

            migrationBuilder.DropColumn(
                name: "porcentaje_iva",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta");

            migrationBuilder.DropColumn(
                name: "reparto",
                schema: "facturacion",
                table: "linea_cargo_pedido_venta");

            migrationBuilder.DropColumn(
                name: "cargos",
                schema: "facturacion",
                table: "linea_albaran_venta");

            migrationBuilder.DropColumn(
                name: "kilos_por_unidad",
                schema: "facturacion",
                table: "linea_albaran_venta");

            migrationBuilder.DropColumn(
                name: "unidades_por_bulto",
                schema: "facturacion",
                table: "linea_albaran_venta");

            migrationBuilder.DropColumn(
                name: "unidades_por_pale",
                schema: "facturacion",
                table: "linea_albaran_venta");

            migrationBuilder.DropColumn(
                name: "base",
                schema: "facturacion",
                table: "cargo_abono_defecto");

            migrationBuilder.DropColumn(
                name: "calculo",
                schema: "facturacion",
                table: "cargo_abono_defecto");

            migrationBuilder.DropColumn(
                name: "destino",
                schema: "facturacion",
                table: "cargo_abono_defecto");

            migrationBuilder.DropColumn(
                name: "reparto",
                schema: "facturacion",
                table: "cargo_abono_defecto");

            migrationBuilder.DropColumn(
                name: "factura_cargos_id",
                schema: "facturacion",
                table: "albaran_venta");

            migrationBuilder.AlterColumn<decimal>(
                name: "coste_unitario",
                schema: "facturacion",
                table: "linea_factura",
                type: "numeric(14,4)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,6)");

            migrationBuilder.AlterColumn<string>(
                name: "concepto",
                schema: "facturacion",
                table: "cargo_abono_defecto",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200);
        }
    }
}
