using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Aprobaciones.Infraestructura.Persistencia.Migraciones
{
    /// <summary>
    /// Reglas con varios niveles, aprobadores y centro de coste, firmas en las solicitudes y sustituciones. Cada regla que había queda con un nivel abierto a cualquier
    /// usuario con permiso, y cada solicitud, con su única firma. Las reglas de documentos que no pasan por aprobación («Pago», «Presupuesto») no hacían nada y se quitan.
    /// </summary>
    public partial class AprobacionesPorNiveles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_regla_aprobacion_empresa_tipo",
                schema: "aprobaciones",
                table: "regla_aprobacion");

            migrationBuilder.AddColumn<Guid>(
                name: "centro_coste_id",
                schema: "aprobaciones",
                table: "solicitud_aprobacion",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "incidencia",
                schema: "aprobaciones",
                table: "solicitud_aprobacion",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pasos",
                schema: "aprobaciones",
                table: "solicitud_aprobacion",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "solicitante_nombre",
                schema: "aprobaciones",
                table: "solicitud_aprobacion",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "centro_coste_id",
                schema: "aprobaciones",
                table: "regla_aprobacion",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "niveles",
                schema: "aprobaciones",
                table: "regla_aprobacion",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.CreateTable(
                name: "sustitucion_aprobador",
                schema: "aprobaciones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sustituto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    desde = table.Column<DateOnly>(type: "date", nullable: false),
                    hasta = table.Column<DateOnly>(type: "date", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sustitucion_aprobador", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_solicitud_aprobacion_documento",
                schema: "aprobaciones",
                table: "solicitud_aprobacion",
                columns: new[] { "empresa_id", "documento_id" });

            migrationBuilder.CreateIndex(
                name: "ux_regla_aprobacion_empresa_tipo_centro",
                schema: "aprobaciones",
                table: "regla_aprobacion",
                columns: new[] { "empresa_id", "tipo_documento", "centro_coste_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ix_sustitucion_aprobador_empresa_hasta",
                schema: "aprobaciones",
                table: "sustitucion_aprobador",
                columns: new[] { "empresa_id", "hasta" });

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("aprobaciones", "sustitucion_aprobador"));

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["aprobaciones.regla_aprobacion", "aprobaciones.solicitud_aprobacion"], """
                DELETE FROM aprobaciones.regla_aprobacion WHERE tipo_documento NOT IN ('Factura', 'Gasto', 'Pedido');
                UPDATE aprobaciones.regla_aprobacion SET niveles = jsonb_build_array(jsonb_build_object('desde', umbral_importe, 'aprobadores', '[]'::jsonb, 'nombre', NULL));
                UPDATE aprobaciones.solicitud_aprobacion SET pasos = jsonb_build_array(jsonb_build_object('nivel', 1, 'nombre', NULL, 'aprobadores', '[]'::jsonb, 'firma', NULL));
                  IF to_regclass('identidad.usuario') IS NOT NULL THEN
                    UPDATE aprobaciones.solicitud_aprobacion s SET solicitante_nombre = left(u.nombre, 160) FROM identidad.usuario u WHERE u.id = s.solicitante_usuario_id;
                    UPDATE aprobaciones.solicitud_aprobacion s SET pasos = jsonb_set(s.pasos, '{0,firma}', jsonb_build_object(
                        'usuarioId', s.aprobador_usuario_id, 'nombre', left(u.nombre, 160), 'aprobado', s.estado = 'Aprobada', 'en', coalesce(s.resuelta_en, s.creado_en), 'comentario', s.motivo))
                      FROM identidad.usuario u WHERE u.id = s.aprobador_usuario_id AND s.estado IN ('Aprobada', 'Rechazada');
                  END IF;
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Antes había una sola regla por documento: se queda la general.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["aprobaciones.regla_aprobacion"], "DELETE FROM aprobaciones.regla_aprobacion WHERE centro_coste_id IS NOT NULL;"));

            migrationBuilder.DropTable(
                name: "sustitucion_aprobador",
                schema: "aprobaciones");

            migrationBuilder.DropIndex(
                name: "ix_solicitud_aprobacion_documento",
                schema: "aprobaciones",
                table: "solicitud_aprobacion");

            migrationBuilder.DropIndex(
                name: "ux_regla_aprobacion_empresa_tipo_centro",
                schema: "aprobaciones",
                table: "regla_aprobacion");

            migrationBuilder.DropColumn(
                name: "centro_coste_id",
                schema: "aprobaciones",
                table: "solicitud_aprobacion");

            migrationBuilder.DropColumn(
                name: "incidencia",
                schema: "aprobaciones",
                table: "solicitud_aprobacion");

            migrationBuilder.DropColumn(
                name: "pasos",
                schema: "aprobaciones",
                table: "solicitud_aprobacion");

            migrationBuilder.DropColumn(
                name: "solicitante_nombre",
                schema: "aprobaciones",
                table: "solicitud_aprobacion");

            migrationBuilder.DropColumn(
                name: "centro_coste_id",
                schema: "aprobaciones",
                table: "regla_aprobacion");

            migrationBuilder.DropColumn(
                name: "niveles",
                schema: "aprobaciones",
                table: "regla_aprobacion");

            migrationBuilder.CreateIndex(
                name: "ux_regla_aprobacion_empresa_tipo",
                schema: "aprobaciones",
                table: "regla_aprobacion",
                columns: new[] { "empresa_id", "tipo_documento" },
                unique: true);
        }
    }
}
