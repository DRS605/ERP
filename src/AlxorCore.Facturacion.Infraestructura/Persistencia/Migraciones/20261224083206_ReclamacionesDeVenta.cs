using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ReclamacionesDeVenta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "compensacion",
                schema: "facturacion",
                table: "motivo_incidencia",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "es_falta",
                schema: "facturacion",
                table: "motivo_incidencia",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "es_falta",
                schema: "facturacion",
                table: "devolucion_venta",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "reclamacion_id",
                schema: "facturacion",
                table: "devolucion_venta",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reclamacion_numero",
                schema: "facturacion",
                table: "devolucion_venta",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "reclamacion_venta",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    serie = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    ejercicio = table.Column<int>(type: "integer", nullable: false),
                    numero = table.Column<int>(type: "integer", nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    contestar_antes_de = table.Column<DateOnly>(type: "date", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cliente_nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    facturar_a_id = table.Column<Guid>(type: "uuid", nullable: true),
                    facturar_a_nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    divisa = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    cambio = table.Column<decimal>(type: "numeric(24,14)", nullable: false),
                    motivo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    motivo_nombre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    descripcion = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    canal = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    contacto = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    referencia = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    responsable_id = table.Column<Guid>(type: "uuid", nullable: true),
                    responsable_nombre = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    notas_internas = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    resolucion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    respuesta = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    fecha_resolucion = table.Column<DateOnly>(type: "date", nullable: true),
                    resuelta_por = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    motivo_cierre = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    cerrada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    numero_adjuntos = table.Column<int>(type: "integer", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reclamacion_venta", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "adjunto_reclamacion_venta",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    reclamacion_venta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    tipo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    contenido = table.Column<byte[]>(type: "bytea", nullable: false),
                    tamano = table.Column<int>(type: "integer", nullable: false),
                    usuario = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_adjunto_reclamacion_venta", x => x.id);
                    table.ForeignKey(
                        name: "FK_adjunto_reclamacion_venta_reclamacion_venta_reclamacion_ven~",
                        column: x => x.reclamacion_venta_id,
                        principalSchema: "facturacion",
                        principalTable: "reclamacion_venta",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "apunte_reclamacion_venta",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    usuario = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    texto = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    automatico = table.Column<bool>(type: "boolean", nullable: false),
                    reclamacion_venta_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_apunte_reclamacion_venta", x => x.id);
                    table.ForeignKey(
                        name: "FK_apunte_reclamacion_venta_reclamacion_venta_reclamacion_vent~",
                        column: x => x.reclamacion_venta_id,
                        principalSchema: "facturacion",
                        principalTable: "reclamacion_venta",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "compensacion_reclamacion_venta",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    documento = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    documento_id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    linea_reclamacion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    importe = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    reclamacion_venta_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_compensacion_reclamacion_venta", x => x.id);
                    table.ForeignKey(
                        name: "FK_compensacion_reclamacion_venta_reclamacion_venta_reclamacio~",
                        column: x => x.reclamacion_venta_id,
                        principalSchema: "facturacion",
                        principalTable: "reclamacion_venta",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "linea_reclamacion_venta",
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
                    referencia_cliente = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    mercancia = table.Column<bool>(type: "boolean", nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    vendida = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    precio_unitario = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    descuento = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    codigo_iva = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    lote = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    importe_reclamado = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    motivo_id = table.Column<Guid>(type: "uuid", nullable: true),
                    motivo_nombre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    compensacion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    cantidad_reconocida = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    importe_reconocido = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    cantidad_compensada = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    importe_compensado = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    reclamacion_venta_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_linea_reclamacion_venta", x => x.id);
                    table.ForeignKey(
                        name: "FK_linea_reclamacion_venta_reclamacion_venta_reclamacion_venta~",
                        column: x => x.reclamacion_venta_id,
                        principalSchema: "facturacion",
                        principalTable: "reclamacion_venta",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_adjunto_reclamacion_venta_reclamacion",
                schema: "facturacion",
                table: "adjunto_reclamacion_venta",
                column: "reclamacion_venta_id");

            migrationBuilder.CreateIndex(
                name: "IX_apunte_reclamacion_venta_reclamacion_venta_id",
                schema: "facturacion",
                table: "apunte_reclamacion_venta",
                column: "reclamacion_venta_id");

            migrationBuilder.CreateIndex(
                name: "IX_compensacion_reclamacion_venta_reclamacion_venta_id",
                schema: "facturacion",
                table: "compensacion_reclamacion_venta",
                column: "reclamacion_venta_id");

            migrationBuilder.CreateIndex(
                name: "ix_compensacion_reclamacion_venta_documento",
                schema: "facturacion",
                table: "compensacion_reclamacion_venta",
                column: "documento_id");

            migrationBuilder.CreateIndex(
                name: "IX_linea_reclamacion_venta_reclamacion_venta_id",
                schema: "facturacion",
                table: "linea_reclamacion_venta",
                column: "reclamacion_venta_id");

            migrationBuilder.CreateIndex(
                name: "ix_linea_reclamacion_venta_albaran",
                schema: "facturacion",
                table: "linea_reclamacion_venta",
                column: "albaran_id",
                filter: "albaran_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_linea_reclamacion_venta_factura",
                schema: "facturacion",
                table: "linea_reclamacion_venta",
                column: "factura_id",
                filter: "factura_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_reclamacion_venta_empresa_cliente",
                schema: "facturacion",
                table: "reclamacion_venta",
                columns: new[] { "empresa_id", "cliente_id" });

            migrationBuilder.CreateIndex(
                name: "ix_reclamacion_venta_empresa_fecha",
                schema: "facturacion",
                table: "reclamacion_venta",
                columns: new[] { "empresa_id", "fecha" });

            migrationBuilder.CreateIndex(
                name: "ux_reclamacion_venta_numero",
                schema: "facturacion",
                table: "reclamacion_venta",
                columns: new[] { "empresa_id", "serie", "ejercicio", "numero" },
                unique: true);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("facturacion", "reclamacion_venta"));
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("facturacion", "adjunto_reclamacion_venta"));

            // Los motivos que puso el programa: cómo se le suele compensar al cliente en cada uno.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["facturacion.motivo_incidencia"], """
                UPDATE facturacion.motivo_incidencia m SET compensacion = suya.compensacion, es_falta = suya.es_falta
                FROM (VALUES ('DEFECTO', 'Devolucion', false), ('ROTURA', 'Reposicion', false), ('CADUCADO', 'Reposicion', false), ('ERROR', 'Devolucion', false),
                             ('FALTA', 'Reposicion', true), ('RETRASO', 'Nada', false), ('PRECIO', 'Abono', false)) suya(codigo, compensacion, es_falta)
                WHERE m.codigo = suya.codigo AND m.para_reclamaciones;
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "adjunto_reclamacion_venta",
                schema: "facturacion");

            migrationBuilder.DropTable(
                name: "apunte_reclamacion_venta",
                schema: "facturacion");

            migrationBuilder.DropTable(
                name: "compensacion_reclamacion_venta",
                schema: "facturacion");

            migrationBuilder.DropTable(
                name: "linea_reclamacion_venta",
                schema: "facturacion");

            migrationBuilder.DropTable(
                name: "reclamacion_venta",
                schema: "facturacion");

            migrationBuilder.DropColumn(
                name: "compensacion",
                schema: "facturacion",
                table: "motivo_incidencia");

            migrationBuilder.DropColumn(
                name: "es_falta",
                schema: "facturacion",
                table: "motivo_incidencia");

            migrationBuilder.DropColumn(
                name: "es_falta",
                schema: "facturacion",
                table: "devolucion_venta");

            migrationBuilder.DropColumn(
                name: "reclamacion_id",
                schema: "facturacion",
                table: "devolucion_venta");

            migrationBuilder.DropColumn(
                name: "reclamacion_numero",
                schema: "facturacion",
                table: "devolucion_venta");
        }
    }
}
