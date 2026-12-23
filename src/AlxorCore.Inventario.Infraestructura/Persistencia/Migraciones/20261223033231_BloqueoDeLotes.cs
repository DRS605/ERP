using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class BloqueoDeLotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "operacion_id",
                schema: "inventario",
                table: "movimiento_inventario",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lote_bloqueo",
                schema: "inventario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    lote_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    desde = table.Column<DateOnly>(type: "date", nullable: false),
                    hasta = table.Column<DateOnly>(type: "date", nullable: true),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    levantado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    levantado_por = table.Column<Guid>(type: "uuid", nullable: true),
                    resultado = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lote_bloqueo", x => x.id);
                    table.ForeignKey(
                        name: "FK_lote_bloqueo_lote_lote_id",
                        column: x => x.lote_id,
                        principalSchema: "inventario",
                        principalTable: "lote",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_movimiento_operacion",
                schema: "inventario",
                table: "movimiento_inventario",
                column: "operacion_id",
                filter: "operacion_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_lote_bloqueo_lote",
                schema: "inventario",
                table: "lote_bloqueo",
                column: "lote_id");

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["inventario.lote", "inventario.movimiento_inventario", "inventario.existencia"], """
                -- Los lotes que se movieron antes de que tuvieran ficha: sin ella no se pueden bloquear ni salen en la lista.
                INSERT INTO inventario.lote (id, empresa_id, producto_id, codigo, fecha_alta, creado_en)
                SELECT gen_random_uuid(), x.empresa_id, x.producto_id, x.lote, coalesce(min(x.fecha), current_date), coalesce(min(x.creado_en), now())
                FROM (
                    SELECT empresa_id, producto_id, lote, fecha, creado_en FROM inventario.movimiento_inventario WHERE lote IS NOT NULL
                    UNION ALL
                    SELECT empresa_id, producto_id, lote, NULL, NULL FROM inventario.existencia WHERE lote IS NOT NULL AND cantidad <> 0
                ) x
                WHERE NOT EXISTS (SELECT 1 FROM inventario.lote l WHERE l.empresa_id = x.empresa_id AND l.producto_id = x.producto_id AND l.codigo = x.lote)
                GROUP BY x.empresa_id, x.producto_id, x.lote;

                -- Lo fabricado y clasificado hasta ahora: lo que se hizo el mismo día con la misma orden o partida se hizo junto.
                UPDATE inventario.movimiento_inventario
                SET operacion_id = md5(empresa_id::text || split_part(motivo, ' ', 1) || referencia || fecha::text)::uuid
                WHERE operacion_id IS NULL AND referencia IS NOT NULL AND tipo IN ('Entrada', 'Salida')
                    AND (motivo = 'Montaje' OR motivo = 'Clasificación' OR motivo LIKE 'Clasificación · %');
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "lote_bloqueo",
                schema: "inventario");

            migrationBuilder.DropIndex(
                name: "ix_movimiento_operacion",
                schema: "inventario",
                table: "movimiento_inventario");

            migrationBuilder.DropColumn(
                name: "operacion_id",
                schema: "inventario",
                table: "movimiento_inventario");
        }
    }
}
