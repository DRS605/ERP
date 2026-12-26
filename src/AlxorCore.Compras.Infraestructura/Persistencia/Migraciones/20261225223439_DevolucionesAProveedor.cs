using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Compras.Infraestructura.Persistencia.Migraciones
{
    /// <summary>Las devoluciones a proveedor, con lo que se les abona y se les repone, y lo devuelto de cada línea de albarán.</summary>
    public partial class DevolucionesAProveedor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);
            migrationBuilder.AddColumn<decimal>(
                name: "cantidad_devuelta",
                schema: "compras",
                table: "linea_albaran",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "coste_repuesto",
                schema: "compras",
                table: "linea_albaran",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "devolucion_id",
                schema: "compras",
                table: "albaran_compra",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "devolucion_numero",
                schema: "compras",
                table: "albaran_compra",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "devolucion_compra",
                schema: "compras",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    proveedor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    proveedor_texto = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    proveedor_nif = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    proveedor_domicilio = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    serie = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    ejercicio = table.Column<int>(type: "integer", nullable: false),
                    numero = table.Column<int>(type: "integer", nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    compensacion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fecha_salida = table.Column<DateOnly>(type: "date", nullable: true),
                    divisa = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false, defaultValue: "EUR"),
                    cambio = table.Column<decimal>(type: "numeric(24,14)", nullable: false, defaultValue: 1m),
                    causa = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    explicacion = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    autorizacion = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    referencia = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    almacen_id = table.Column<Guid>(type: "uuid", nullable: true),
                    almacen_nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    transportista_id = table.Column<Guid>(type: "uuid", nullable: true),
                    transportista_nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    portes = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    matricula = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    bultos = table.Column<int>(type: "integer", nullable: true),
                    peso_kg = table.Column<decimal>(type: "numeric(14,3)", nullable: true),
                    observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    notas_internas = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    motivo_cierre = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    cerrada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_devolucion_compra", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "abono_devolucion_compra",
                schema: "compras",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    factura_id = table.Column<Guid>(type: "uuid", nullable: false),
                    factura_numero = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    linea_factura_id = table.Column<Guid>(type: "uuid", nullable: true),
                    linea_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    devolucion_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_abono_devolucion_compra", x => x.id);
                    table.ForeignKey(
                        name: "FK_abono_devolucion_compra_devolucion_compra_devolucion_id",
                        column: x => x.devolucion_id,
                        principalSchema: "compras",
                        principalTable: "devolucion_compra",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "linea_devolucion_compra",
                schema: "compras",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    albaran_id = table.Column<Guid>(type: "uuid", nullable: true),
                    linea_albaran_id = table.Column<Guid>(type: "uuid", nullable: true),
                    albaran_numero = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    albaran_fecha = table.Column<DateOnly>(type: "date", nullable: true),
                    albaran_referencia = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    lotes = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    sin_valorar = table.Column<bool>(type: "boolean", nullable: false),
                    causa = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    cantidad_descontada = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    cantidad_abonada = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    cantidad_repuesta = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    devolucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    referencia_proveedor = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    descripcion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    unidad = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    factor_unidad = table.Column<decimal>(type: "numeric(18,6)", nullable: false, defaultValue: 1m),
                    precio_unitario = table.Column<decimal>(type: "numeric(18,6)", nullable: false),
                    conceptos = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    kilos_por_unidad = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    unidades_por_bulto = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    unidades_por_pale = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    descuento = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    descuento2 = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    codigo_iva = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    almacen_id = table.Column<Guid>(type: "uuid", nullable: true),
                    almacen_nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_linea_devolucion_compra", x => x.id);
                    table.ForeignKey(
                        name: "FK_linea_devolucion_compra_devolucion_compra_devolucion_id",
                        column: x => x.devolucion_id,
                        principalSchema: "compras",
                        principalTable: "devolucion_compra",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "reposicion_devolucion_compra",
                schema: "compras",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    albaran_id = table.Column<Guid>(type: "uuid", nullable: false),
                    albaran_numero = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    linea_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    devolucion_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reposicion_devolucion_compra", x => x.id);
                    table.ForeignKey(
                        name: "FK_reposicion_devolucion_compra_devolucion_compra_devolucion_id",
                        column: x => x.devolucion_id,
                        principalSchema: "compras",
                        principalTable: "devolucion_compra",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_abono_devolucion_compra_devolucion_id",
                schema: "compras",
                table: "abono_devolucion_compra",
                column: "devolucion_id");

            migrationBuilder.CreateIndex(
                name: "ix_abono_devolucion_compra_factura",
                schema: "compras",
                table: "abono_devolucion_compra",
                column: "factura_id");

            migrationBuilder.CreateIndex(
                name: "ix_devolucion_compra_empresa_fecha",
                schema: "compras",
                table: "devolucion_compra",
                columns: new[] { "empresa_id", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ix_devolucion_compra_empresa_proveedor",
                schema: "compras",
                table: "devolucion_compra",
                columns: new[] { "empresa_id", "proveedor_id" });

            migrationBuilder.CreateIndex(
                name: "ux_devolucion_compra_serie_numero",
                schema: "compras",
                table: "devolucion_compra",
                columns: new[] { "empresa_id", "serie", "ejercicio", "numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_linea_devolucion_compra_devolucion_id",
                schema: "compras",
                table: "linea_devolucion_compra",
                column: "devolucion_id");

            migrationBuilder.CreateIndex(
                name: "ix_linea_devolucion_compra_albaran",
                schema: "compras",
                table: "linea_devolucion_compra",
                column: "albaran_id");

            migrationBuilder.CreateIndex(
                name: "IX_reposicion_devolucion_compra_devolucion_id",
                schema: "compras",
                table: "reposicion_devolucion_compra",
                column: "devolucion_id");

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("compras", "devolucion_compra"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);

            // Sin las devoluciones no hay albaranes devueltos: vuelven a estar pendientes de facturar.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["compras.albaran_compra"], """
                  UPDATE compras.albaran_compra SET estado = 'PendienteFacturar' WHERE estado = 'Devuelto';
                """));

            migrationBuilder.DropTable(
                name: "abono_devolucion_compra",
                schema: "compras");

            migrationBuilder.DropTable(
                name: "linea_devolucion_compra",
                schema: "compras");

            migrationBuilder.DropTable(
                name: "reposicion_devolucion_compra",
                schema: "compras");

            migrationBuilder.DropTable(
                name: "devolucion_compra",
                schema: "compras");

            migrationBuilder.DropColumn(
                name: "cantidad_devuelta",
                schema: "compras",
                table: "linea_albaran");

            migrationBuilder.DropColumn(
                name: "coste_repuesto",
                schema: "compras",
                table: "linea_albaran");

            migrationBuilder.DropColumn(
                name: "devolucion_id",
                schema: "compras",
                table: "albaran_compra");

            migrationBuilder.DropColumn(
                name: "devolucion_numero",
                schema: "compras",
                table: "albaran_compra");
        }
    }
}
