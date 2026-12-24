using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class DevolucionesDeVenta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "linea_albaran_id",
                schema: "facturacion",
                table: "linea_factura",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cantidad_abonada",
                schema: "facturacion",
                table: "linea_albaran_venta",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "cantidad_devuelta",
                schema: "facturacion",
                table: "linea_albaran_venta",
                type: "numeric(14,3)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "devolucion_venta_id",
                schema: "facturacion",
                table: "factura",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "devolucion_venta_numero",
                schema: "facturacion",
                table: "factura",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "devolucion_albaran_venta",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    devolucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    linea_devolucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    linea_albaran_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    abonada = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    albaran_venta_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_devolucion_albaran_venta", x => x.id);
                    table.ForeignKey(
                        name: "FK_devolucion_albaran_venta_albaran_venta_albaran_venta_id",
                        column: x => x.albaran_venta_id,
                        principalSchema: "facturacion",
                        principalTable: "albaran_venta",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "devolucion_venta",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cliente_nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    facturar_a_id = table.Column<Guid>(type: "uuid", nullable: true),
                    facturar_a_nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    serie = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    ejercicio = table.Column<int>(type: "integer", nullable: false),
                    numero = table.Column<int>(type: "integer", nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fecha_recepcion = table.Column<DateOnly>(type: "date", nullable: true),
                    divisa = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    cambio = table.Column<decimal>(type: "numeric(24,14)", nullable: false),
                    motivo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    motivo_nombre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    es_de_envases = table.Column<bool>(type: "boolean", nullable: false),
                    explicacion = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    referencia = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    almacen_id = table.Column<Guid>(type: "uuid", nullable: true),
                    almacen_nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    transportista_id = table.Column<Guid>(type: "uuid", nullable: true),
                    transportista_nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    matricula = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    bultos = table.Column<int>(type: "integer", nullable: true),
                    observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    notas_internas = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    motivo_cierre = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    cerrada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_devolucion_venta", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "motivo_incidencia",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nombre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    para_devoluciones = table.Column<bool>(type: "boolean", nullable: false),
                    para_reclamaciones = table.Column<bool>(type: "boolean", nullable: false),
                    destino = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    es_de_envases = table.Column<bool>(type: "boolean", nullable: false),
                    pide_explicacion = table.Column<bool>(type: "boolean", nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_motivo_incidencia", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "abono_devolucion_venta",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    factura_id = table.Column<Guid>(type: "uuid", nullable: false),
                    factura_numero = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    linea_devolucion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    devolucion_venta_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_abono_devolucion_venta", x => x.id);
                    table.ForeignKey(
                        name: "FK_abono_devolucion_venta_devolucion_venta_devolucion_venta_id",
                        column: x => x.devolucion_venta_id,
                        principalSchema: "facturacion",
                        principalTable: "devolucion_venta",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "linea_devolucion_venta",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    albaran_id = table.Column<Guid>(type: "uuid", nullable: true),
                    linea_albaran_id = table.Column<Guid>(type: "uuid", nullable: true),
                    albaran_numero = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    albaran_fecha = table.Column<DateOnly>(type: "date", nullable: true),
                    factura_id = table.Column<Guid>(type: "uuid", nullable: true),
                    linea_factura_id = table.Column<Guid>(type: "uuid", nullable: true),
                    factura_numero = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    factura_fecha = table.Column<DateOnly>(type: "date", nullable: true),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    descripcion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    destino = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    lote = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    precio_unitario = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    descuento = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    codigo_iva = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    kit = table.Column<string>(type: "jsonb", nullable: true),
                    referencia_cliente = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    kilos_por_unidad = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    unidades_por_bulto = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    unidades_por_pale = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    plastico = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    motivo_id = table.Column<Guid>(type: "uuid", nullable: true),
                    motivo_nombre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    cantidad_descontada = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    cantidad_abonada = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    devolucion_venta_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_linea_devolucion_venta", x => x.id);
                    table.ForeignKey(
                        name: "FK_linea_devolucion_venta_devolucion_venta_devolucion_venta_id",
                        column: x => x.devolucion_venta_id,
                        principalSchema: "facturacion",
                        principalTable: "devolucion_venta",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_factura_devolucion_venta",
                schema: "facturacion",
                table: "factura",
                column: "devolucion_venta_id",
                filter: "devolucion_venta_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_abono_devolucion_venta_devolucion_venta_id",
                schema: "facturacion",
                table: "abono_devolucion_venta",
                column: "devolucion_venta_id");

            migrationBuilder.CreateIndex(
                name: "ix_abono_devolucion_venta_factura",
                schema: "facturacion",
                table: "abono_devolucion_venta",
                column: "factura_id");

            migrationBuilder.CreateIndex(
                name: "IX_devolucion_albaran_venta_albaran_venta_id",
                schema: "facturacion",
                table: "devolucion_albaran_venta",
                column: "albaran_venta_id");

            migrationBuilder.CreateIndex(
                name: "ix_devolucion_albaran_venta_devolucion",
                schema: "facturacion",
                table: "devolucion_albaran_venta",
                column: "devolucion_id");

            migrationBuilder.CreateIndex(
                name: "ix_devolucion_venta_empresa_cliente",
                schema: "facturacion",
                table: "devolucion_venta",
                columns: new[] { "empresa_id", "cliente_id" });

            migrationBuilder.CreateIndex(
                name: "ix_devolucion_venta_empresa_fecha",
                schema: "facturacion",
                table: "devolucion_venta",
                columns: new[] { "empresa_id", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ux_devolucion_venta_numero",
                schema: "facturacion",
                table: "devolucion_venta",
                columns: new[] { "empresa_id", "serie", "ejercicio", "numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_linea_devolucion_venta_devolucion_venta_id",
                schema: "facturacion",
                table: "linea_devolucion_venta",
                column: "devolucion_venta_id");

            migrationBuilder.CreateIndex(
                name: "ix_linea_devolucion_venta_albaran",
                schema: "facturacion",
                table: "linea_devolucion_venta",
                column: "albaran_id",
                filter: "albaran_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_linea_devolucion_venta_factura",
                schema: "facturacion",
                table: "linea_devolucion_venta",
                column: "factura_id",
                filter: "factura_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_motivo_incidencia_codigo",
                schema: "facturacion",
                table: "motivo_incidencia",
                columns: new[] { "grupo_id", "codigo" },
                unique: true);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("facturacion", "devolucion_venta"));
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ActivarPorGrupo("facturacion", "motivo_incidencia"));

            // Las facturas de antes solo dicen de qué albarán es cada línea, no cuál de las suyas: se pone cuando no hay duda. En las demás se busca por el artículo.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["facturacion.linea_factura"], """
                UPDATE facturacion.linea_factura l SET linea_albaran_id = suya.linea_albaran_id
                FROM (SELECT f.id, min(x.linea_albaran_id::text)::uuid AS linea_albaran_id
                      FROM facturacion.linea_factura f
                      JOIN facturacion.facturacion_albaran_venta x ON x.factura_id = f.factura_id AND x.albaran_venta_id = f.albaran_id AND x.cantidad = f.cantidad
                      JOIN facturacion.linea_albaran_venta a ON a.id = x.linea_albaran_id AND a.producto_id IS NOT DISTINCT FROM f.producto_id AND a.descripcion = f.descripcion
                      WHERE f.albaran_id IS NOT NULL
                      GROUP BY f.id
                      HAVING count(*) = 1) suya
                WHERE l.id = suya.id;
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "abono_devolucion_venta",
                schema: "facturacion");

            migrationBuilder.DropTable(
                name: "devolucion_albaran_venta",
                schema: "facturacion");

            migrationBuilder.DropTable(
                name: "linea_devolucion_venta",
                schema: "facturacion");

            migrationBuilder.DropTable(
                name: "motivo_incidencia",
                schema: "facturacion");

            migrationBuilder.DropTable(
                name: "devolucion_venta",
                schema: "facturacion");

            migrationBuilder.DropIndex(
                name: "ix_factura_devolucion_venta",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "linea_albaran_id",
                schema: "facturacion",
                table: "linea_factura");

            migrationBuilder.DropColumn(
                name: "cantidad_abonada",
                schema: "facturacion",
                table: "linea_albaran_venta");

            migrationBuilder.DropColumn(
                name: "cantidad_devuelta",
                schema: "facturacion",
                table: "linea_albaran_venta");

            migrationBuilder.DropColumn(
                name: "devolucion_venta_id",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "devolucion_venta_numero",
                schema: "facturacion",
                table: "factura");
        }
    }
}
