using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CodigosMercancia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "factor_suplementario",
                schema: "catalogo",
                table: "producto",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "codigo_mercancia",
                schema: "catalogo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    codigo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    descripcion = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    unidad_suplementaria = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    vigente_hasta = table.Column<DateOnly>(type: "date", nullable: true),
                    observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    busqueda = table.Column<string>(type: "character varying(1020)", maxLength: 1020, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_codigo_mercancia", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_codigo_mercancia_grupo_codigo",
                schema: "catalogo",
                table: "codigo_mercancia",
                columns: new[] { "grupo_id", "codigo" },
                unique: true);

            // El código estaba escrito a mano en cada artículo («2002 90 31», «2002.90.31»): los que son un código de verdad quedan sin
            // espacios ni puntos, y cada uno distinto entra en el maestro. Lo demás se queda como está: la ficha dice que no es válido.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["catalogo.producto", "catalogo.familia"],
                """
                UPDATE catalogo.producto SET codigo_intrastat = nullif(regexp_replace(codigo_intrastat, '[[:space:].]', '', 'g'), '')
                 WHERE codigo_intrastat ~ '[[:space:].]' AND regexp_replace(codigo_intrastat, '[[:space:].]', '', 'g') ~ '^([0-9]{8}|[0-9]{10})?$';

                INSERT INTO catalogo.codigo_mercancia (id, grupo_id, codigo, busqueda, creado_en, actualizado_en)
                SELECT gen_random_uuid(), grupo_id, codigo_intrastat, codigo_intrastat, now(), now()
                  FROM (SELECT grupo_id, codigo_intrastat FROM catalogo.producto UNION SELECT grupo_id, codigo_intrastat FROM catalogo.familia) c
                 WHERE codigo_intrastat ~ '^([0-9]{8}|[0-9]{10})$';
                """));

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ActivarPorGrupo("catalogo", "codigo_mercancia"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "codigo_mercancia",
                schema: "catalogo");

            migrationBuilder.DropColumn(
                name: "factor_suplementario",
                schema: "catalogo",
                table: "producto");
        }
    }
}
