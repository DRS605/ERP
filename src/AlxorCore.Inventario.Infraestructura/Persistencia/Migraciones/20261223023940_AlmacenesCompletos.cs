using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class AlmacenesCompletos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "activa",
                schema: "inventario",
                table: "ubicacion",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "altura",
                schema: "inventario",
                table: "ubicacion",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "bloqueada",
                schema: "inventario",
                table: "ubicacion",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "bloqueada_desde",
                schema: "inventario",
                table: "ubicacion",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "capacidad_pales",
                schema: "inventario",
                table: "ubicacion",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "carga_maxima_kg",
                schema: "inventario",
                table: "ubicacion",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "estanteria",
                schema: "inventario",
                table: "ubicacion",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "hueco",
                schema: "inventario",
                table: "ubicacion",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "motivo_bloqueo",
                schema: "inventario",
                table: "ubicacion",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "inventario",
                table: "ubicacion",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "orden_picking",
                schema: "inventario",
                table: "ubicacion",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pasillo",
                schema: "inventario",
                table: "ubicacion",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tipo",
                schema: "inventario",
                table: "ubicacion",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Almacenaje");

            migrationBuilder.AddColumn<decimal>(
                name: "volumen_m3",
                schema: "inventario",
                table: "ubicacion",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "zona",
                schema: "inventario",
                table: "ubicacion",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "bloqueado",
                schema: "inventario",
                table: "almacen",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "bloqueado_desde",
                schema: "inventario",
                table: "almacen",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "centro_coste_id",
                schema: "inventario",
                table: "almacen",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "cliente_id",
                schema: "inventario",
                table: "almacen",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "direccion_calle",
                schema: "inventario",
                table: "almacen",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "direccion_cp",
                schema: "inventario",
                table: "almacen",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "direccion_pais",
                schema: "inventario",
                table: "almacen",
                type: "character varying(2)",
                maxLength: 2,
                nullable: false,
                defaultValue: "ES");

            migrationBuilder.AddColumn<string>(
                name: "direccion_poblacion",
                schema: "inventario",
                table: "almacen",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "direccion_provincia",
                schema: "inventario",
                table: "almacen",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "email",
                schema: "inventario",
                table: "almacen",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "horario",
                schema: "inventario",
                table: "almacen",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "matricula",
                schema: "inventario",
                table: "almacen",
                type: "character varying(15)",
                maxLength: 15,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "motivo_bloqueo",
                schema: "inventario",
                table: "almacen",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "inventario",
                table: "almacen",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "proveedor_id",
                schema: "inventario",
                table: "almacen",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "responsable",
                schema: "inventario",
                table: "almacen",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "sirve_ventas",
                schema: "inventario",
                table: "almacen",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "telefono",
                schema: "inventario",
                table: "almacen",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tipo",
                schema: "inventario",
                table: "almacen",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Propio");

            migrationBuilder.AddColumn<Guid>(
                name: "ubicacion_entrada_id",
                schema: "inventario",
                table: "almacen",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "almacen_principal",
                schema: "inventario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    almacen_id = table.Column<Guid>(type: "uuid", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_almacen_principal", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_almacen_principal_empresa",
                schema: "inventario",
                table: "almacen_principal",
                column: "empresa_id",
                unique: true);

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("inventario", "almacen_principal"));
            migrationBuilder.Sql(AlxorCore.Persistencia.ComprobacionUsoSql.FuncionStockEnAlmacen);
            migrationBuilder.Sql(AlxorCore.Persistencia.ComprobacionUsoSql.FuncionCodigoDeAlmacen);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "almacen_principal",
                schema: "inventario");

            migrationBuilder.DropColumn(
                name: "activa",
                schema: "inventario",
                table: "ubicacion");

            migrationBuilder.DropColumn(
                name: "altura",
                schema: "inventario",
                table: "ubicacion");

            migrationBuilder.DropColumn(
                name: "bloqueada",
                schema: "inventario",
                table: "ubicacion");

            migrationBuilder.DropColumn(
                name: "bloqueada_desde",
                schema: "inventario",
                table: "ubicacion");

            migrationBuilder.DropColumn(
                name: "capacidad_pales",
                schema: "inventario",
                table: "ubicacion");

            migrationBuilder.DropColumn(
                name: "carga_maxima_kg",
                schema: "inventario",
                table: "ubicacion");

            migrationBuilder.DropColumn(
                name: "estanteria",
                schema: "inventario",
                table: "ubicacion");

            migrationBuilder.DropColumn(
                name: "hueco",
                schema: "inventario",
                table: "ubicacion");

            migrationBuilder.DropColumn(
                name: "motivo_bloqueo",
                schema: "inventario",
                table: "ubicacion");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "inventario",
                table: "ubicacion");

            migrationBuilder.DropColumn(
                name: "orden_picking",
                schema: "inventario",
                table: "ubicacion");

            migrationBuilder.DropColumn(
                name: "pasillo",
                schema: "inventario",
                table: "ubicacion");

            migrationBuilder.DropColumn(
                name: "tipo",
                schema: "inventario",
                table: "ubicacion");

            migrationBuilder.DropColumn(
                name: "volumen_m3",
                schema: "inventario",
                table: "ubicacion");

            migrationBuilder.DropColumn(
                name: "zona",
                schema: "inventario",
                table: "ubicacion");

            migrationBuilder.DropColumn(
                name: "bloqueado",
                schema: "inventario",
                table: "almacen");

            migrationBuilder.DropColumn(
                name: "bloqueado_desde",
                schema: "inventario",
                table: "almacen");

            migrationBuilder.DropColumn(
                name: "centro_coste_id",
                schema: "inventario",
                table: "almacen");

            migrationBuilder.DropColumn(
                name: "cliente_id",
                schema: "inventario",
                table: "almacen");

            migrationBuilder.DropColumn(
                name: "direccion_calle",
                schema: "inventario",
                table: "almacen");

            migrationBuilder.DropColumn(
                name: "direccion_cp",
                schema: "inventario",
                table: "almacen");

            migrationBuilder.DropColumn(
                name: "direccion_pais",
                schema: "inventario",
                table: "almacen");

            migrationBuilder.DropColumn(
                name: "direccion_poblacion",
                schema: "inventario",
                table: "almacen");

            migrationBuilder.DropColumn(
                name: "direccion_provincia",
                schema: "inventario",
                table: "almacen");

            migrationBuilder.DropColumn(
                name: "email",
                schema: "inventario",
                table: "almacen");

            migrationBuilder.DropColumn(
                name: "horario",
                schema: "inventario",
                table: "almacen");

            migrationBuilder.DropColumn(
                name: "matricula",
                schema: "inventario",
                table: "almacen");

            migrationBuilder.DropColumn(
                name: "motivo_bloqueo",
                schema: "inventario",
                table: "almacen");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "inventario",
                table: "almacen");

            migrationBuilder.DropColumn(
                name: "proveedor_id",
                schema: "inventario",
                table: "almacen");

            migrationBuilder.DropColumn(
                name: "responsable",
                schema: "inventario",
                table: "almacen");

            migrationBuilder.DropColumn(
                name: "sirve_ventas",
                schema: "inventario",
                table: "almacen");

            migrationBuilder.DropColumn(
                name: "telefono",
                schema: "inventario",
                table: "almacen");

            migrationBuilder.DropColumn(
                name: "tipo",
                schema: "inventario",
                table: "almacen");

            migrationBuilder.DropColumn(
                name: "ubicacion_entrada_id",
                schema: "inventario",
                table: "almacen");
        }
    }
}
