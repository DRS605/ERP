using System;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class DocumentosDeAlmacen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "coste_estimado",
                schema: "inventario",
                table: "movimiento_inventario",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "origen_id",
                schema: "inventario",
                table: "movimiento_inventario",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "origen_tipo",
                schema: "inventario",
                table: "movimiento_inventario",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "usuario_id",
                schema: "inventario",
                table: "movimiento_inventario",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "motivo_almacen",
                schema: "inventario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nombre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    clase = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    para_entradas = table.Column<bool>(type: "boolean", nullable: false),
                    para_salidas = table.Column<bool>(type: "boolean", nullable: false),
                    para_regularizaciones = table.Column<bool>(type: "boolean", nullable: false),
                    para_consumos = table.Column<bool>(type: "boolean", nullable: false),
                    pide_explicacion = table.Column<bool>(type: "boolean", nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_motivo_almacen", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "documento_almacen",
                schema: "inventario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    estado = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    ejercicio = table.Column<int>(type: "integer", nullable: true),
                    numero = table.Column<int>(type: "integer", nullable: true),
                    almacen_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    motivo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    motivo = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    proveedor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    referencia = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    persona = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    centro_coste_id = table.Column<Guid>(type: "uuid", nullable: true),
                    proyecto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    creado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    registrado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    registrado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    anulado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    anulado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    motivo_anulacion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    numero_completo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_documento_almacen", x => x.id);
                    table.ForeignKey(
                        name: "FK_documento_almacen_motivo_almacen_motivo_id",
                        column: x => x.motivo_id,
                        principalSchema: "inventario",
                        principalTable: "motivo_almacen",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "linea_documento_almacen",
                schema: "inventario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    documento_id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    articulo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    codigo_articulo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    unidad = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    cantidad = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    habia = table.Column<decimal>(type: "numeric(14,3)", nullable: true),
                    ubicacion_id = table.Column<Guid>(type: "uuid", nullable: true),
                    lote = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    caducidad = table.Column<DateOnly>(type: "date", nullable: true),
                    fecha_fabricacion = table.Column<DateOnly>(type: "date", nullable: true),
                    lote_proveedor = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    coste_unitario = table.Column<decimal>(type: "numeric(14,4)", nullable: true),
                    coste_estimado = table.Column<bool>(type: "boolean", nullable: false),
                    exacta = table.Column<bool>(type: "boolean", nullable: false),
                    centro_coste_id = table.Column<Guid>(type: "uuid", nullable: true),
                    observaciones = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_linea_documento_almacen", x => x.id);
                    table.ForeignKey(
                        name: "FK_linea_documento_almacen_documento_almacen_documento_id",
                        column: x => x.documento_id,
                        principalSchema: "inventario",
                        principalTable: "documento_almacen",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_movimiento_empresa_fecha",
                schema: "inventario",
                table: "movimiento_inventario",
                columns: new[] { "empresa_id", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ix_movimiento_origen",
                schema: "inventario",
                table: "movimiento_inventario",
                column: "origen_id",
                filter: "origen_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_documento_almacen_fecha",
                schema: "inventario",
                table: "documento_almacen",
                columns: new[] { "empresa_id", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ix_documento_almacen_motivo",
                schema: "inventario",
                table: "documento_almacen",
                column: "motivo_id");

            migrationBuilder.CreateIndex(
                name: "ux_documento_almacen_numero",
                schema: "inventario",
                table: "documento_almacen",
                columns: new[] { "empresa_id", "tipo", "ejercicio", "numero" },
                unique: true,
                filter: "numero IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_linea_documento_almacen_documento",
                schema: "inventario",
                table: "linea_documento_almacen",
                column: "documento_id");

            migrationBuilder.CreateIndex(
                name: "ix_linea_documento_almacen_producto",
                schema: "inventario",
                table: "linea_documento_almacen",
                column: "producto_id");

            migrationBuilder.CreateIndex(
                name: "ux_motivo_almacen_codigo",
                schema: "inventario",
                table: "motivo_almacen",
                columns: new[] { "grupo_id", "codigo" },
                unique: true);

            migrationBuilder.Sql(RlsSql.ActivarPorGrupo("inventario", "motivo_almacen"));
            migrationBuilder.Sql(RlsSql.Activar("inventario", "documento_almacen"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "linea_documento_almacen",
                schema: "inventario");

            migrationBuilder.DropTable(
                name: "documento_almacen",
                schema: "inventario");

            migrationBuilder.DropTable(
                name: "motivo_almacen",
                schema: "inventario");

            migrationBuilder.DropIndex(
                name: "ix_movimiento_empresa_fecha",
                schema: "inventario",
                table: "movimiento_inventario");

            migrationBuilder.DropIndex(
                name: "ix_movimiento_origen",
                schema: "inventario",
                table: "movimiento_inventario");

            migrationBuilder.DropColumn(
                name: "coste_estimado",
                schema: "inventario",
                table: "movimiento_inventario");

            migrationBuilder.DropColumn(
                name: "origen_id",
                schema: "inventario",
                table: "movimiento_inventario");

            migrationBuilder.DropColumn(
                name: "origen_tipo",
                schema: "inventario",
                table: "movimiento_inventario");

            migrationBuilder.DropColumn(
                name: "usuario_id",
                schema: "inventario",
                table: "movimiento_inventario");
        }
    }
}
