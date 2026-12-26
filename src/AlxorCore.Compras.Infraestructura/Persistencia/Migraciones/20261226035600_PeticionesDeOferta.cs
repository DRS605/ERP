using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Compras.Infraestructura.Persistencia.Migraciones
{
    /// <summary>Peticiones de oferta a varios proveedores, sus respuestas y las líneas de pedido que se les adjudican.</summary>
    public partial class PeticionesDeOferta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            ArgumentNullException.ThrowIfNull(migrationBuilder);
            migrationBuilder.AddColumn<Guid>(
                name: "linea_peticion_id",
                schema: "compras",
                table: "linea_pedido",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "oferta_id",
                schema: "compras",
                table: "linea_pedido",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "peticion_oferta",
                schema: "compras",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    fecha = table.Column<DateOnly>(type: "date", nullable: false),
                    ejercicio = table.Column<int>(type: "integer", nullable: false),
                    serie = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    numero = table.Column<int>(type: "integer", nullable: false),
                    asunto = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    fecha_limite = table.Column<DateOnly>(type: "date", nullable: true),
                    fecha_necesaria = table.Column<DateOnly>(type: "date", nullable: true),
                    almacen_id = table.Column<Guid>(type: "uuid", nullable: true),
                    almacen_nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    direccion_entrega = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    centro_coste_id = table.Column<Guid>(type: "uuid", nullable: true),
                    comprador_id = table.Column<Guid>(type: "uuid", nullable: true),
                    comprador_nombre = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    notas_internas = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    modificado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_peticion_oferta", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "adjunto_oferta",
                schema: "compras",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    peticion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    oferta_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    tipo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    contenido = table.Column<byte[]>(type: "bytea", nullable: false),
                    tamano = table.Column<int>(type: "integer", nullable: false),
                    usuario = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_adjunto_oferta", x => x.id);
                    table.ForeignKey(
                        name: "FK_adjunto_oferta_peticion_oferta_peticion_id",
                        column: x => x.peticion_id,
                        principalSchema: "compras",
                        principalTable: "peticion_oferta",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "linea_peticion",
                schema: "compras",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    descripcion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    cantidad = table.Column<decimal>(type: "numeric(14,3)", nullable: false),
                    unidad = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    factor_unidad = table.Column<decimal>(type: "numeric(18,6)", nullable: false, defaultValue: 1m),
                    precio_referencia = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    fecha_necesaria = table.Column<DateOnly>(type: "date", nullable: true),
                    especificaciones = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    linea_solicitud_id = table.Column<Guid>(type: "uuid", nullable: true),
                    peticion_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_linea_peticion", x => x.id);
                    table.ForeignKey(
                        name: "FK_linea_peticion_peticion_oferta_peticion_id",
                        column: x => x.peticion_id,
                        principalSchema: "compras",
                        principalTable: "peticion_oferta",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "oferta_proveedor",
                schema: "compras",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    proveedor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    email = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    enviada_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    enviada_por = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    enviada_a = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    fecha = table.Column<DateOnly>(type: "date", nullable: true),
                    referencia = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    valida_hasta = table.Column<DateOnly>(type: "date", nullable: true),
                    plazo_dias = table.Column<int>(type: "integer", nullable: true),
                    divisa = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    cambio = table.Column<decimal>(type: "numeric(24,14)", nullable: false),
                    cambio_pactado = table.Column<bool>(type: "boolean", nullable: false),
                    forma_pago_id = table.Column<Guid>(type: "uuid", nullable: true),
                    forma_pago_nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    incoterm = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    portes = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    motivo_declinada = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    peticion_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_oferta_proveedor", x => x.id);
                    table.ForeignKey(
                        name: "FK_oferta_proveedor_peticion_oferta_peticion_id",
                        column: x => x.peticion_id,
                        principalSchema: "compras",
                        principalTable: "peticion_oferta",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "precio_oferta",
                schema: "compras",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    linea_id = table.Column<Guid>(type: "uuid", nullable: false),
                    precio = table.Column<decimal>(type: "numeric(18,6)", nullable: false),
                    descuento = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    descuento2 = table.Column<decimal>(type: "numeric(5,2)", nullable: false),
                    plazo_dias = table.Column<int>(type: "integer", nullable: true),
                    cantidad_minima = table.Column<decimal>(type: "numeric(14,3)", nullable: true),
                    observaciones = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    oferta_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_precio_oferta", x => x.id);
                    table.ForeignKey(
                        name: "FK_precio_oferta_oferta_proveedor_oferta_id",
                        column: x => x.oferta_id,
                        principalSchema: "compras",
                        principalTable: "oferta_proveedor",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_linea_pedido_peticion",
                schema: "compras",
                table: "linea_pedido",
                column: "linea_peticion_id",
                filter: "linea_peticion_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_adjunto_oferta_peticion",
                schema: "compras",
                table: "adjunto_oferta",
                column: "peticion_id");

            migrationBuilder.CreateIndex(
                name: "IX_linea_peticion_peticion_id",
                schema: "compras",
                table: "linea_peticion",
                column: "peticion_id");

            migrationBuilder.CreateIndex(
                name: "ix_linea_peticion_solicitud",
                schema: "compras",
                table: "linea_peticion",
                column: "linea_solicitud_id",
                filter: "linea_solicitud_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_oferta_proveedor_peticion_id",
                schema: "compras",
                table: "oferta_proveedor",
                column: "peticion_id");

            migrationBuilder.CreateIndex(
                name: "ix_oferta_proveedor_proveedor",
                schema: "compras",
                table: "oferta_proveedor",
                column: "proveedor_id");

            migrationBuilder.CreateIndex(
                name: "ix_peticion_oferta_empresa_estado",
                schema: "compras",
                table: "peticion_oferta",
                columns: new[] { "empresa_id", "estado" });

            migrationBuilder.CreateIndex(
                name: "ux_peticion_oferta_serie_numero",
                schema: "compras",
                table: "peticion_oferta",
                columns: new[] { "empresa_id", "serie", "ejercicio", "numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_precio_oferta_oferta_id",
                schema: "compras",
                table: "precio_oferta",
                column: "oferta_id");

            foreach (var tabla in new[] { "peticion_oferta", "adjunto_oferta" })
            {
                migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("compras", tabla));
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            ArgumentNullException.ThrowIfNull(migrationBuilder);
            migrationBuilder.DropTable(
                name: "adjunto_oferta",
                schema: "compras");

            migrationBuilder.DropTable(
                name: "linea_peticion",
                schema: "compras");

            migrationBuilder.DropTable(
                name: "precio_oferta",
                schema: "compras");

            migrationBuilder.DropTable(
                name: "oferta_proveedor",
                schema: "compras");

            migrationBuilder.DropTable(
                name: "peticion_oferta",
                schema: "compras");

            migrationBuilder.DropIndex(
                name: "ix_linea_pedido_peticion",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.DropColumn(
                name: "linea_peticion_id",
                schema: "compras",
                table: "linea_pedido");

            migrationBuilder.DropColumn(
                name: "oferta_id",
                schema: "compras",
                table: "linea_pedido");
        }
    }
}
