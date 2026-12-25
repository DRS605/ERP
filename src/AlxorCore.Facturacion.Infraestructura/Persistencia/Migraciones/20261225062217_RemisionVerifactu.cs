using System;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RemisionVerifactu : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // El identificador y el estado que se guardaban en la factura no decían nada de la AEAT: eran siempre los mismos. Ahora cada registro tiene los suyos.
            migrationBuilder.DropColumn(
                name: "estado_envio_aeat",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "id_registro",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.AddColumn<int>(
                name: "codigo_error",
                schema: "facturacion",
                table: "registro_facturacion",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "contestado_en",
                schema: "facturacion",
                table: "registro_facturacion",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "corrige_id",
                schema: "facturacion",
                table: "registro_facturacion",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "descripcion_error",
                schema: "facturacion",
                table: "registro_facturacion",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "entorno",
                schema: "facturacion",
                table: "registro_facturacion",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "envio_id",
                schema: "facturacion",
                table: "registro_facturacion",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "estado",
                schema: "facturacion",
                table: "registro_facturacion",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "NoRemitido");

            migrationBuilder.AddColumn<int>(
                name: "intentos",
                schema: "facturacion",
                table: "registro_facturacion",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "revisado_en",
                schema: "facturacion",
                table: "registro_facturacion",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "revisado_por",
                schema: "facturacion",
                table: "registro_facturacion",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "sin_constar",
                schema: "facturacion",
                table: "registro_facturacion",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "registro_de_pruebas",
                schema: "facturacion",
                table: "factura",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "configuracion_verifactu",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    entorno = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    certificado_cifrado = table.Column<byte[]>(type: "bytea", nullable: true),
                    certificado_titular = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    certificado_nif = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    certificado_emisor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    certificado_desde = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    certificado_hasta = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    certificado_de_sello = table.Column<bool>(type: "boolean", nullable: true),
                    certificado_huella = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    certificado_cargado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    representante_nif = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    representante_nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    fin_remision = table.Column<DateOnly>(type: "date", nullable: true),
                    en_produccion_desde = table.Column<DateOnly>(type: "date", nullable: true),
                    espera = table.Column<int>(type: "integer", nullable: false),
                    proximo_envio = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    incidencia_desde = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    incidencia = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    fallos = table.Column<int>(type: "integer", nullable: false),
                    registros_por_envio = table.Column<int>(type: "integer", nullable: false),
                    responsable_id = table.Column<Guid>(type: "uuid", nullable: true),
                    caducidad_avisada = table.Column<int>(type: "integer", nullable: true),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_configuracion_verifactu", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "envio_verifactu",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    entorno = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    iniciado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    terminado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    registros = table.Column<int>(type: "integer", nullable: false),
                    primer_orden = table.Column<long>(type: "bigint", nullable: false),
                    ultimo_orden = table.Column<long>(type: "bigint", nullable: false),
                    incidencia = table.Column<bool>(type: "boolean", nullable: false),
                    aceptados = table.Column<int>(type: "integer", nullable: false),
                    con_errores = table.Column<int>(type: "integer", nullable: false),
                    rechazados = table.Column<int>(type: "integer", nullable: false),
                    csv = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    presentado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    codigo = table.Column<int>(type: "integer", nullable: true),
                    mensaje = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    respuesta = table.Column<string>(type: "text", nullable: true),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_envio_verifactu", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_registro_facturacion_cola",
                schema: "facturacion",
                table: "registro_facturacion",
                columns: new[] { "empresa_id", "orden", "estado" },
                filter: "estado IN ('Pendiente', 'EnCurso')");

            migrationBuilder.CreateIndex(
                name: "ix_registro_facturacion_envio",
                schema: "facturacion",
                table: "registro_facturacion",
                column: "envio_id",
                filter: "envio_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_registro_facturacion_estado",
                schema: "facturacion",
                table: "registro_facturacion",
                columns: new[] { "empresa_id", "estado" },
                filter: "estado IN ('Rechazado', 'AceptadoConErrores')");

            migrationBuilder.CreateIndex(
                name: "ux_configuracion_verifactu_empresa",
                schema: "facturacion",
                table: "configuracion_verifactu",
                column: "empresa_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_envio_verifactu_empresa_iniciado",
                schema: "facturacion",
                table: "envio_verifactu",
                columns: new[] { "empresa_id", "iniciado_en" });

            migrationBuilder.Sql(RlsSql.Activar("facturacion", "configuracion_verifactu"));
            migrationBuilder.Sql(RlsSql.Activar("facturacion", "envio_verifactu"));

            // El proceso automático mira a la vez qué empresas tienen registros por remitir y certificados que caducan.
            migrationBuilder.Sql(RlsSql.PermitirLecturaGlobal("facturacion", "configuracion_verifactu"));
            migrationBuilder.Sql(RlsSql.PermitirLecturaGlobal("facturacion", "registro_facturacion"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsSql.QuitarLecturaGlobal("facturacion", "registro_facturacion"));

            migrationBuilder.DropTable(
                name: "configuracion_verifactu",
                schema: "facturacion");

            migrationBuilder.DropTable(
                name: "envio_verifactu",
                schema: "facturacion");

            migrationBuilder.DropIndex(
                name: "ix_registro_facturacion_cola",
                schema: "facturacion",
                table: "registro_facturacion");

            migrationBuilder.DropIndex(
                name: "ix_registro_facturacion_envio",
                schema: "facturacion",
                table: "registro_facturacion");

            migrationBuilder.DropIndex(
                name: "ix_registro_facturacion_estado",
                schema: "facturacion",
                table: "registro_facturacion");

            migrationBuilder.DropColumn(
                name: "codigo_error",
                schema: "facturacion",
                table: "registro_facturacion");

            migrationBuilder.DropColumn(
                name: "contestado_en",
                schema: "facturacion",
                table: "registro_facturacion");

            migrationBuilder.DropColumn(
                name: "corrige_id",
                schema: "facturacion",
                table: "registro_facturacion");

            migrationBuilder.DropColumn(
                name: "descripcion_error",
                schema: "facturacion",
                table: "registro_facturacion");

            migrationBuilder.DropColumn(
                name: "entorno",
                schema: "facturacion",
                table: "registro_facturacion");

            migrationBuilder.DropColumn(
                name: "envio_id",
                schema: "facturacion",
                table: "registro_facturacion");

            migrationBuilder.DropColumn(
                name: "estado",
                schema: "facturacion",
                table: "registro_facturacion");

            migrationBuilder.DropColumn(
                name: "intentos",
                schema: "facturacion",
                table: "registro_facturacion");

            migrationBuilder.DropColumn(
                name: "revisado_en",
                schema: "facturacion",
                table: "registro_facturacion");

            migrationBuilder.DropColumn(
                name: "revisado_por",
                schema: "facturacion",
                table: "registro_facturacion");

            migrationBuilder.DropColumn(
                name: "sin_constar",
                schema: "facturacion",
                table: "registro_facturacion");

            migrationBuilder.DropColumn(
                name: "registro_de_pruebas",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.AddColumn<string>(
                name: "estado_envio_aeat",
                schema: "facturacion",
                table: "factura",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "id_registro",
                schema: "facturacion",
                table: "factura",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);
        }
    }
}
