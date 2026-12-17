using System;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones
{
    /// <summary>
    /// Convierte el almacén (y sus ubicaciones) en entidades <b>compartibles por grupo</b>: añade
    /// <c>grupo_id</c> y <c>es_compartido</c>, rellena el grupo desde la empresa propietaria, cambia la
    /// unicidad de código a ámbito de grupo y sustituye la RLS por empresa por la RLS híbrida
    /// (privada → por empresa; compartida → por grupo). Los almacenes existentes quedan privados.
    /// </summary>
    public partial class AlmacenCompartibleGrupo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            ArgumentNullException.ThrowIfNull(migrationBuilder);

            // 1) Quitar los índices únicos antiguos (por empresa).
            migrationBuilder.DropIndex(name: "ux_ubicacion_almacen_codigo", schema: "inventario", table: "ubicacion");
            migrationBuilder.DropIndex(name: "ux_almacen_empresa_codigo", schema: "inventario", table: "almacen");

            // 2) Nuevas columnas (todo privado por defecto; grupo vacío temporal, se rellena a continuación).
            migrationBuilder.AddColumn<bool>(name: "es_compartido", schema: "inventario", table: "ubicacion", type: "boolean", nullable: false, defaultValue: false);
            migrationBuilder.AddColumn<Guid>(name: "grupo_id", schema: "inventario", table: "ubicacion", type: "uuid", nullable: false, defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));
            migrationBuilder.AddColumn<bool>(name: "es_compartido", schema: "inventario", table: "almacen", type: "boolean", nullable: false, defaultValue: false);
            migrationBuilder.AddColumn<Guid>(name: "grupo_id", schema: "inventario", table: "almacen", type: "uuid", nullable: false, defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            // 3) Rellenar grupo_id desde la empresa propietaria (antes de crear el índice único por grupo).
            migrationBuilder.Sql("UPDATE inventario.almacen a SET grupo_id = e.grupo_id FROM organizacion.empresa e WHERE e.id = a.empresa_id;");
            migrationBuilder.Sql("UPDATE inventario.ubicacion u SET grupo_id = e.grupo_id FROM organizacion.empresa e WHERE e.id = u.empresa_id;");

            // 4) Nuevos índices únicos (código único en el grupo; ubicación única dentro del almacén).
            migrationBuilder.CreateIndex(name: "ux_ubicacion_almacen_codigo", schema: "inventario", table: "ubicacion", columns: new[] { "almacen_id", "codigo" }, unique: true);
            migrationBuilder.CreateIndex(name: "ux_almacen_grupo_codigo", schema: "inventario", table: "almacen", columns: new[] { "grupo_id", "codigo" }, unique: true);

            // 5) RLS híbrida: quitar la política por empresa y aplicar la compartible.
            migrationBuilder.Sql("DROP POLICY IF EXISTS \"pol_empresa_almacen\" ON \"inventario\".\"almacen\";");
            migrationBuilder.Sql("DROP POLICY IF EXISTS \"pol_empresa_ubicacion\" ON \"inventario\".\"ubicacion\";");
            migrationBuilder.Sql(RlsSql.ActivarCompartible("inventario", "almacen"));
            migrationBuilder.Sql(RlsSql.ActivarCompartible("inventario", "ubicacion"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            ArgumentNullException.ThrowIfNull(migrationBuilder);

            // Revertir la RLS híbrida a la de por empresa.
            migrationBuilder.Sql("DROP POLICY IF EXISTS \"pol_compartible_almacen\" ON \"inventario\".\"almacen\";");
            migrationBuilder.Sql("DROP POLICY IF EXISTS \"pol_compartible_ubicacion\" ON \"inventario\".\"ubicacion\";");
            migrationBuilder.Sql(RlsSql.Activar("inventario", "almacen"));
            migrationBuilder.Sql(RlsSql.Activar("inventario", "ubicacion"));

            migrationBuilder.DropIndex(name: "ux_ubicacion_almacen_codigo", schema: "inventario", table: "ubicacion");
            migrationBuilder.DropIndex(name: "ux_almacen_grupo_codigo", schema: "inventario", table: "almacen");

            migrationBuilder.DropColumn(name: "es_compartido", schema: "inventario", table: "ubicacion");
            migrationBuilder.DropColumn(name: "grupo_id", schema: "inventario", table: "ubicacion");
            migrationBuilder.DropColumn(name: "es_compartido", schema: "inventario", table: "almacen");
            migrationBuilder.DropColumn(name: "grupo_id", schema: "inventario", table: "almacen");

            migrationBuilder.CreateIndex(name: "ux_ubicacion_almacen_codigo", schema: "inventario", table: "ubicacion", columns: new[] { "empresa_id", "almacen_id", "codigo" }, unique: true);
            migrationBuilder.CreateIndex(name: "ux_almacen_empresa_codigo", schema: "inventario", table: "almacen", columns: new[] { "empresa_id", "codigo" }, unique: true);
        }
    }
}
