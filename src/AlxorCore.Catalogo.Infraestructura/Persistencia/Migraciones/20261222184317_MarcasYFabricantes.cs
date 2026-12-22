using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class MarcasYFabricantes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "fabricante_id",
                schema: "catalogo",
                table: "producto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "marca_id",
                schema: "catalogo",
                table: "producto",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "fabricante",
                schema: "catalogo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    clave = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    sinonimos = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    nif = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: true),
                    direccion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    codigo_postal = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    poblacion = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    provincia = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    pais = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    telefono = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    web = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    responsable_nombre = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    responsable_direccion = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    responsable_email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    activo = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fabricante", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "marca",
                schema: "catalogo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    clave = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    sinonimos = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    fabricante_id = table.Column<Guid>(type: "uuid", nullable: true),
                    propia = table.Column<bool>(type: "boolean", nullable: false),
                    web = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    observaciones = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    activa = table.Column<bool>(type: "boolean", nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actualizado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grupo_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_marca", x => x.id);
                    table.ForeignKey(
                        name: "FK_marca_fabricante_fabricante_id",
                        column: x => x.fabricante_id,
                        principalSchema: "catalogo",
                        principalTable: "fabricante",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_producto_fabricante_id",
                schema: "catalogo",
                table: "producto",
                column: "fabricante_id");

            migrationBuilder.CreateIndex(
                name: "IX_producto_marca_id",
                schema: "catalogo",
                table: "producto",
                column: "marca_id");

            migrationBuilder.CreateIndex(
                name: "ux_fabricante_grupo_clave",
                schema: "catalogo",
                table: "fabricante",
                columns: new[] { "grupo_id", "clave" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_marca_fabricante_id",
                schema: "catalogo",
                table: "marca",
                column: "fabricante_id");

            migrationBuilder.CreateIndex(
                name: "ux_marca_grupo_clave",
                schema: "catalogo",
                table: "marca",
                columns: new[] { "grupo_id", "clave" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_producto_fabricante_fabricante_id",
                schema: "catalogo",
                table: "producto",
                column: "fabricante_id",
                principalSchema: "catalogo",
                principalTable: "fabricante",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_producto_marca_marca_id",
                schema: "catalogo",
                table: "producto",
                column: "marca_id",
                principalSchema: "catalogo",
                principalTable: "marca",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // La marca y el fabricante estaban escritos en cada artículo: cada nombre distinto pasa a ser uno del maestro, sin mirar
            // mayúsculas, tildes ni espacios (gana la forma más usada). Si todos los artículos de una marca con fabricante llevan el mismo, es el suyo.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(
                ["catalogo.producto"],
                """
                CREATE TEMP TABLE tmp_nombre ON COMMIT DROP AS
                SELECT id, grupo_id, nombre, upper(translate(nombre, 'áàäâãåéèëêíìïîóòöôõúùüûñçÁÀÄÂÃÅÉÈËÊÍÌÏÎÓÒÖÔÕÚÙÜÛÑÇ', 'aaaaaaeeeeiiiiooooouuuuncAAAAAAEEEEIIIIOOOOOUUUUNC')) AS clave
                  FROM (SELECT id, grupo_id, btrim(regexp_replace(fabricante, '[[:space:]]+', ' ', 'g')) AS nombre FROM catalogo.producto WHERE fabricante IS NOT NULL) p
                 WHERE nombre <> '';

                INSERT INTO catalogo.fabricante (id, grupo_id, nombre, clave, activo, creado_en, actualizado_en)
                SELECT gen_random_uuid(), grupo_id, nombre, clave, true, now(), now()
                  FROM (SELECT grupo_id, clave, nombre, row_number() OVER (PARTITION BY grupo_id, clave ORDER BY count(*) DESC, nombre COLLATE "C" DESC) AS puesto
                          FROM tmp_nombre GROUP BY grupo_id, clave, nombre) n
                 WHERE puesto = 1;

                UPDATE catalogo.producto p SET fabricante_id = m.id, fabricante = m.nombre
                  FROM tmp_nombre t JOIN catalogo.fabricante m ON m.grupo_id = t.grupo_id AND m.clave = t.clave
                 WHERE p.id = t.id;
                UPDATE catalogo.producto SET fabricante = NULL WHERE fabricante_id IS NULL AND fabricante IS NOT NULL;
                DROP TABLE tmp_nombre;

                CREATE TEMP TABLE tmp_nombre ON COMMIT DROP AS
                SELECT id, grupo_id, nombre, upper(translate(nombre, 'áàäâãåéèëêíìïîóòöôõúùüûñçÁÀÄÂÃÅÉÈËÊÍÌÏÎÓÒÖÔÕÚÙÜÛÑÇ', 'aaaaaaeeeeiiiiooooouuuuncAAAAAAEEEEIIIIOOOOOUUUUNC')) AS clave
                  FROM (SELECT id, grupo_id, btrim(regexp_replace(marca, '[[:space:]]+', ' ', 'g')) AS nombre FROM catalogo.producto WHERE marca IS NOT NULL) p
                 WHERE nombre <> '';

                INSERT INTO catalogo.marca (id, grupo_id, nombre, clave, propia, activa, creado_en, actualizado_en)
                SELECT gen_random_uuid(), grupo_id, nombre, clave, false, true, now(), now()
                  FROM (SELECT grupo_id, clave, nombre, row_number() OVER (PARTITION BY grupo_id, clave ORDER BY count(*) DESC, nombre COLLATE "C" DESC) AS puesto
                          FROM tmp_nombre GROUP BY grupo_id, clave, nombre) n
                 WHERE puesto = 1;

                UPDATE catalogo.producto p SET marca_id = m.id, marca = m.nombre
                  FROM tmp_nombre t JOIN catalogo.marca m ON m.grupo_id = t.grupo_id AND m.clave = t.clave
                 WHERE p.id = t.id;
                UPDATE catalogo.producto SET marca = NULL WHERE marca_id IS NULL AND marca IS NOT NULL;
                DROP TABLE tmp_nombre;

                UPDATE catalogo.marca m SET fabricante_id = u.fabricante_id
                  FROM (SELECT marca_id, (array_agg(fabricante_id))[1] AS fabricante_id FROM catalogo.producto
                         WHERE marca_id IS NOT NULL AND fabricante_id IS NOT NULL GROUP BY marca_id HAVING count(DISTINCT fabricante_id) = 1) u
                 WHERE u.marca_id = m.id;
                """));

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ActivarPorGrupo("catalogo", "fabricante"));
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ActivarPorGrupo("catalogo", "marca"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_producto_fabricante_fabricante_id",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropForeignKey(
                name: "FK_producto_marca_marca_id",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropTable(
                name: "marca",
                schema: "catalogo");

            migrationBuilder.DropTable(
                name: "fabricante",
                schema: "catalogo");

            migrationBuilder.DropIndex(
                name: "IX_producto_fabricante_id",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropIndex(
                name: "IX_producto_marca_id",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "fabricante_id",
                schema: "catalogo",
                table: "producto");

            migrationBuilder.DropColumn(
                name: "marca_id",
                schema: "catalogo",
                table: "producto");
        }
    }
}
