using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Recepcion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class BuzonDeFacturas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "divisa",
                schema: "recepcion",
                table: "factura_recibida",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "formato",
                schema: "recepcion",
                table: "factura_recibida",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "huella",
                schema: "recepcion",
                table: "factura_recibida",
                type: "character varying(80)",
                maxLength: 80,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "leida",
                schema: "recepcion",
                table: "factura_recibida",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "numero_registro",
                schema: "recepcion",
                table: "factura_recibida",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "recibida_por",
                schema: "recepcion",
                table: "factura_recibida",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "resuelta_en",
                schema: "recepcion",
                table: "factura_recibida",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "resuelta_por",
                schema: "recepcion",
                table: "factura_recibida",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "tamano",
                schema: "recepcion",
                table: "factura_recibida",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "texto",
                schema: "recepcion",
                table: "factura_recibida",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "total",
                schema: "recepcion",
                table: "factura_recibida",
                type: "numeric(14,2)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "archivo_recibido",
                schema: "recepcion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    tipo = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    contenido = table.Column<byte[]>(type: "bytea", nullable: false),
                    tamano = table.Column<int>(type: "integer", nullable: false),
                    factura_recibida_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_archivo_recibido", x => x.id);
                    table.ForeignKey(
                        name: "FK_archivo_recibido_factura_recibida_factura_recibida_id",
                        column: x => x.factura_recibida_id,
                        principalSchema: "recepcion",
                        principalTable: "factura_recibida",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "buzon_correo",
                schema: "recepcion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    servidor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    puerto = table.Column<int>(type: "integer", nullable: false),
                    seguridad = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    usuario = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    clave_cifrada = table.Column<byte[]>(type: "bytea", nullable: false),
                    carpeta = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    carpeta_procesados = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    intervalo_minutos = table.Column<int>(type: "integer", nullable: false),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    responsable_id = table.Column<Guid>(type: "uuid", nullable: true),
                    validez = table.Column<long>(type: "bigint", nullable: true),
                    ultimo_correo = table.Column<long>(type: "bigint", nullable: true),
                    revisado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ultimo_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    fallos_seguidos = table.Column<int>(type: "integer", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_buzon_correo", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_factura_recibida_gasto",
                schema: "recepcion",
                table: "factura_recibida",
                column: "gasto_id");

            migrationBuilder.CreateIndex(
                name: "ix_factura_recibida_huella",
                schema: "recepcion",
                table: "factura_recibida",
                columns: new[] { "empresa_id", "huella" });

            migrationBuilder.CreateIndex(
                name: "IX_archivo_recibido_factura_recibida_id",
                schema: "recepcion",
                table: "archivo_recibido",
                column: "factura_recibida_id");

            migrationBuilder.CreateIndex(
                name: "ux_buzon_correo_empresa",
                schema: "recepcion",
                table: "buzon_correo",
                column: "empresa_id",
                unique: true);

            // El servicio que revisa los buzones tiene que saber de qué empresas son antes de entrar en cada una.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("recepcion", "buzon_correo"));
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.PermitirLecturaGlobal("recepcion", "buzon_correo"));

            // Lo recibido hasta ahora: su huella, para reconocerlo si vuelve a llegar, y el número con el que se registró su factura.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["recepcion.factura_recibida", "gastos.gasto"], """
                  UPDATE recepcion.factura_recibida SET huella = encode(sha256(contenido), 'hex'), tamano = octet_length(contenido);
                  UPDATE recepcion.factura_recibida SET divisa = 'EUR' WHERE base_imponible IS NOT NULL;
                  IF to_regclass('gastos.gasto') IS NOT NULL THEN
                    UPDATE recepcion.factura_recibida r SET numero_registro = g.serie || g.ejercicio || '/' || lpad(g.numero::text, 5, '0'), total = g.total_divisa, divisa = g.divisa
                    FROM gastos.gasto g WHERE g.id = r.gasto_id AND g.empresa_id = r.empresa_id;
                  END IF;
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "archivo_recibido",
                schema: "recepcion");

            migrationBuilder.DropTable(
                name: "buzon_correo",
                schema: "recepcion");

            migrationBuilder.DropIndex(
                name: "ix_factura_recibida_gasto",
                schema: "recepcion",
                table: "factura_recibida");

            migrationBuilder.DropIndex(
                name: "ix_factura_recibida_huella",
                schema: "recepcion",
                table: "factura_recibida");

            migrationBuilder.DropColumn(
                name: "divisa",
                schema: "recepcion",
                table: "factura_recibida");

            migrationBuilder.DropColumn(
                name: "formato",
                schema: "recepcion",
                table: "factura_recibida");

            migrationBuilder.DropColumn(
                name: "huella",
                schema: "recepcion",
                table: "factura_recibida");

            migrationBuilder.DropColumn(
                name: "leida",
                schema: "recepcion",
                table: "factura_recibida");

            migrationBuilder.DropColumn(
                name: "numero_registro",
                schema: "recepcion",
                table: "factura_recibida");

            migrationBuilder.DropColumn(
                name: "recibida_por",
                schema: "recepcion",
                table: "factura_recibida");

            migrationBuilder.DropColumn(
                name: "resuelta_en",
                schema: "recepcion",
                table: "factura_recibida");

            migrationBuilder.DropColumn(
                name: "resuelta_por",
                schema: "recepcion",
                table: "factura_recibida");

            migrationBuilder.DropColumn(
                name: "tamano",
                schema: "recepcion",
                table: "factura_recibida");

            migrationBuilder.DropColumn(
                name: "texto",
                schema: "recepcion",
                table: "factura_recibida");

            migrationBuilder.DropColumn(
                name: "total",
                schema: "recepcion",
                table: "factura_recibida");
        }
    }
}
