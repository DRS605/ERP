using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class UbicacionDefectoFamilia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Hasta ahora nada impedía dos reglas iguales: se queda una de cada. Se quita la RLS mientras, por si quien migra no es superusuario.
            migrationBuilder.Sql("""
                ALTER TABLE inventario.ubicacion_defecto NO FORCE ROW LEVEL SECURITY;
                DELETE FROM inventario.ubicacion_defecto a USING inventario.ubicacion_defecto b
                WHERE a.empresa_id = b.empresa_id AND a.producto_id = b.producto_id AND a.almacen_id = b.almacen_id
                  AND a.proveedor_id IS NOT DISTINCT FROM b.proveedor_id AND a.id > b.id;
                ALTER TABLE inventario.ubicacion_defecto FORCE ROW LEVEL SECURITY;
                """);

            migrationBuilder.DropIndex(
                name: "ix_ubidef_clave",
                schema: "inventario",
                table: "ubicacion_defecto");

            migrationBuilder.AlterColumn<Guid>(
                name: "producto_id",
                schema: "inventario",
                table: "ubicacion_defecto",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "familia_id",
                schema: "inventario",
                table: "ubicacion_defecto",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ux_ubidef_clave",
                schema: "inventario",
                table: "ubicacion_defecto",
                columns: new[] { "empresa_id", "producto_id", "familia_id", "almacen_id", "proveedor_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.AddCheckConstraint(
                name: "ck_ubidef_de_quien",
                schema: "inventario",
                table: "ubicacion_defecto",
                sql: "(producto_id IS NULL) <> (familia_id IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Las de familia no caben en la tabla de antes.
            migrationBuilder.Sql("""
                ALTER TABLE inventario.ubicacion_defecto NO FORCE ROW LEVEL SECURITY;
                DELETE FROM inventario.ubicacion_defecto WHERE producto_id IS NULL;
                ALTER TABLE inventario.ubicacion_defecto FORCE ROW LEVEL SECURITY;
                """);

            migrationBuilder.DropIndex(
                name: "ux_ubidef_clave",
                schema: "inventario",
                table: "ubicacion_defecto");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ubidef_de_quien",
                schema: "inventario",
                table: "ubicacion_defecto");

            migrationBuilder.DropColumn(
                name: "familia_id",
                schema: "inventario",
                table: "ubicacion_defecto");

            migrationBuilder.AlterColumn<Guid>(
                name: "producto_id",
                schema: "inventario",
                table: "ubicacion_defecto",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_ubidef_clave",
                schema: "inventario",
                table: "ubicacion_defecto",
                columns: new[] { "empresa_id", "producto_id", "almacen_id", "proveedor_id" });
        }
    }
}
