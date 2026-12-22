using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CaracteristicasCompletas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_caracteristica_grupo_nombre",
                schema: "catalogo",
                table: "caracteristica");

            migrationBuilder.AddColumn<string>(
                name: "caracteristicas",
                schema: "catalogo",
                table: "familia",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<bool>(
                name: "admite_valores_nuevos",
                schema: "catalogo",
                table: "caracteristica",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "decimales",
                schema: "catalogo",
                table: "caracteristica",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "maximo",
                schema: "catalogo",
                table: "caracteristica",
                type: "numeric(20,6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "minimo",
                schema: "catalogo",
                table: "caracteristica",
                type: "numeric(20,6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "catalogo",
                table: "caracteristica",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tipo",
                schema: "catalogo",
                table: "caracteristica",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Lista");

            migrationBuilder.AddColumn<string>(
                name: "unidad",
                schema: "catalogo",
                table: "caracteristica",
                type: "character varying(15)",
                maxLength: 15,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "caracteristica_id",
                schema: "catalogo",
                table: "atributo_variante",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "orden",
                schema: "catalogo",
                table: "atributo_variante",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "caracteristica_articulo",
                schema: "catalogo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    producto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    caracteristica_id = table.Column<Guid>(type: "uuid", nullable: false),
                    desde = table.Column<DateOnly>(type: "date", nullable: false),
                    valor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    numero = table.Column<decimal>(type: "numeric(20,6)", nullable: true),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_caracteristica_articulo", x => x.id);
                    table.ForeignKey(
                        name: "FK_caracteristica_articulo_caracteristica_caracteristica_id",
                        column: x => x.caracteristica_id,
                        principalSchema: "catalogo",
                        principalTable: "caracteristica",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_caracteristica_articulo_producto_producto_id",
                        column: x => x.producto_id,
                        principalSchema: "catalogo",
                        principalTable: "producto",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_atributo_variante_caracteristica_id",
                schema: "catalogo",
                table: "atributo_variante",
                column: "caracteristica_id");

            migrationBuilder.CreateIndex(
                name: "ix_caracteristica_articulo_valor",
                schema: "catalogo",
                table: "caracteristica_articulo",
                columns: new[] { "caracteristica_id", "valor" });

            migrationBuilder.CreateIndex(
                name: "ux_caracteristica_articulo_desde",
                schema: "catalogo",
                table: "caracteristica_articulo",
                columns: new[] { "producto_id", "caracteristica_id", "desde" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_atributo_variante_caracteristica_caracteristica_id",
                schema: "catalogo",
                table: "atributo_variante",
                column: "caracteristica_id",
                principalSchema: "catalogo",
                principalTable: "caracteristica",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ActivarPorGrupo("catalogo", "caracteristica_articulo"));

            // Datos anteriores. Características: las que se llaman igual en un grupo (sin distinguir mayúsculas) se distinguen con
            // «(2)», «(3)»… en las más recientes, y el nombre pasa a ser único. Variantes: sus atributos, que eran texto libre, se
            // enlazan con la característica que se llama igual; si no la hay, se da de alta, abierta a valores nuevos. Los valores
            // que tenían y no estaban en la lista se añaden a ella, y todos quedan escritos como en la lista. El orden de los
            // atributos es el que tienen en el nombre de la variante («Camiseta M / Rojo»).
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["catalogo.caracteristica", "catalogo.producto"],
                """
                UPDATE catalogo.caracteristica SET nombre = btrim(nombre) WHERE nombre <> btrim(nombre);

                DECLARE
                  d record;
                  k int;
                  candidato text;
                BEGIN
                  FOR d IN
                    SELECT id, grupo_id, nombre
                      FROM (SELECT id, grupo_id, nombre,
                                   row_number() OVER (PARTITION BY grupo_id, lower(nombre) ORDER BY creado_en, id) AS rn
                              FROM catalogo.caracteristica) x
                     WHERE rn > 1
                  LOOP
                    k := 2;
                    LOOP
                      candidato := left(d.nombre, 54) || ' (' || k || ')';
                      EXIT WHEN NOT EXISTS (SELECT 1 FROM catalogo.caracteristica
                                             WHERE grupo_id = d.grupo_id AND lower(nombre) = lower(candidato));
                      k := k + 1;
                    END LOOP;
                    UPDATE catalogo.caracteristica SET nombre = candidato WHERE id = d.id;
                  END LOOP;
                END;

                WITH sitio AS (
                  SELECT a.id, row_number() OVER (PARTITION BY a.producto_id
                           ORDER BY array_position(string_to_array(substr(v.nombre, length(p.nombre) + 2), ' / '), a.valor::text) NULLS LAST, a.nombre, a.id) - 1 AS n
                    FROM catalogo.atributo_variante a
                    JOIN catalogo.producto v ON v.id = a.producto_id
                    LEFT JOIN catalogo.producto p ON p.id = v.producto_padre_id)
                UPDATE catalogo.atributo_variante a SET orden = s.n FROM sitio s WHERE s.id = a.id AND s.n <> 0;

                INSERT INTO catalogo.caracteristica (id, grupo_id, nombre, tipo, valores, admite_valores_nuevos, decimales, activa, creado_en, actualizado_en)
                SELECT gen_random_uuid(), p.grupo_id, min(btrim(a.nombre)), 'Lista', '{}', true, 0, true, now(), now()
                  FROM catalogo.atributo_variante a
                  JOIN catalogo.producto p ON p.id = a.producto_id
                 WHERE NOT EXISTS (SELECT 1 FROM catalogo.caracteristica c WHERE c.grupo_id = p.grupo_id AND lower(c.nombre) = lower(btrim(a.nombre)))
                 GROUP BY p.grupo_id, lower(btrim(a.nombre));

                UPDATE catalogo.atributo_variante a SET caracteristica_id = c.id, nombre = c.nombre
                  FROM catalogo.producto p, catalogo.caracteristica c
                 WHERE p.id = a.producto_id AND c.grupo_id = p.grupo_id AND lower(c.nombre) = lower(btrim(a.nombre));

                UPDATE catalogo.caracteristica c SET valores = c.valores || n.nuevos
                  FROM (SELECT x.caracteristica_id, array_agg(x.valor ORDER BY x.valor) AS nuevos
                          FROM (SELECT DISTINCT ON (a.caracteristica_id, lower(btrim(a.valor))) a.caracteristica_id, btrim(a.valor) AS valor
                                  FROM catalogo.atributo_variante a
                                  JOIN catalogo.caracteristica k ON k.id = a.caracteristica_id
                                 WHERE NOT EXISTS (SELECT 1 FROM unnest(k.valores) v WHERE lower(v) = lower(btrim(a.valor)))
                                 ORDER BY a.caracteristica_id, lower(btrim(a.valor)), a.valor DESC) x
                         GROUP BY x.caracteristica_id) n
                 WHERE n.caracteristica_id = c.id;

                UPDATE catalogo.atributo_variante a SET valor = v.valor
                  FROM catalogo.caracteristica c CROSS JOIN LATERAL unnest(c.valores) AS v(valor)
                 WHERE c.id = a.caracteristica_id AND lower(v.valor) = lower(btrim(a.valor)) AND a.valor <> v.valor;
                """));

            migrationBuilder.Sql("CREATE UNIQUE INDEX ux_caracteristica_grupo_nombre ON catalogo.caracteristica (grupo_id, lower(nombre));");

            // La tabla de características solo la separaba por grupos la aplicación: también lo hace la base de datos, como el resto del catálogo.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ActivarPorGrupo("catalogo", "caracteristica"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP POLICY IF EXISTS pol_grupo_caracteristica ON catalogo.caracteristica; ALTER TABLE catalogo.caracteristica NO FORCE ROW LEVEL SECURITY; ALTER TABLE catalogo.caracteristica DISABLE ROW LEVEL SECURITY;");
            migrationBuilder.Sql("DROP INDEX catalogo.ux_caracteristica_grupo_nombre;");

            migrationBuilder.DropForeignKey(
                name: "FK_atributo_variante_caracteristica_caracteristica_id",
                schema: "catalogo",
                table: "atributo_variante");

            migrationBuilder.DropTable(
                name: "caracteristica_articulo",
                schema: "catalogo");

            migrationBuilder.DropIndex(
                name: "IX_atributo_variante_caracteristica_id",
                schema: "catalogo",
                table: "atributo_variante");

            migrationBuilder.DropColumn(
                name: "caracteristicas",
                schema: "catalogo",
                table: "familia");

            migrationBuilder.DropColumn(
                name: "admite_valores_nuevos",
                schema: "catalogo",
                table: "caracteristica");

            migrationBuilder.DropColumn(
                name: "decimales",
                schema: "catalogo",
                table: "caracteristica");

            migrationBuilder.DropColumn(
                name: "maximo",
                schema: "catalogo",
                table: "caracteristica");

            migrationBuilder.DropColumn(
                name: "minimo",
                schema: "catalogo",
                table: "caracteristica");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "catalogo",
                table: "caracteristica");

            migrationBuilder.DropColumn(
                name: "tipo",
                schema: "catalogo",
                table: "caracteristica");

            migrationBuilder.DropColumn(
                name: "unidad",
                schema: "catalogo",
                table: "caracteristica");

            migrationBuilder.DropColumn(
                name: "caracteristica_id",
                schema: "catalogo",
                table: "atributo_variante");

            migrationBuilder.DropColumn(
                name: "orden",
                schema: "catalogo",
                table: "atributo_variante");

            migrationBuilder.CreateIndex(
                name: "ix_caracteristica_grupo_nombre",
                schema: "catalogo",
                table: "caracteristica",
                columns: new[] { "grupo_id", "nombre" });
        }
    }
}
