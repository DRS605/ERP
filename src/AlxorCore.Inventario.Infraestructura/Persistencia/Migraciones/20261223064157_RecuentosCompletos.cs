using System;
using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RecuentosCompletos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "alcance",
                schema: "inventario",
                table: "recuento",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "almacen_en_marcha",
                schema: "inventario",
                table: "recuento",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "aplicado_por",
                schema: "inventario",
                table: "recuento",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ciego",
                schema: "inventario",
                table: "recuento",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "creado_por",
                schema: "inventario",
                table: "recuento",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ejercicio",
                schema: "inventario",
                table: "recuento",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "numero",
                schema: "inventario",
                table: "recuento",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "numero_completo",
                schema: "inventario",
                table: "recuento",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "regularizacion_id",
                schema: "inventario",
                table: "recuento",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "sin_contar_a_cero",
                schema: "inventario",
                table: "recuento",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "anadida",
                schema: "inventario",
                table: "linea_recuento",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "caducidad",
                schema: "inventario",
                table: "linea_recuento",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "contado_en",
                schema: "inventario",
                table: "linea_recuento",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "contado_por",
                schema: "inventario",
                table: "linea_recuento",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "conteo_anterior",
                schema: "inventario",
                table: "linea_recuento",
                type: "numeric(14,3)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "coste_unitario",
                schema: "inventario",
                table: "linea_recuento",
                type: "numeric(18,4)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "inventario",
                table: "linea_recuento",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            // Los recuentos que ya había se numeran por año, en el orden en que se abrieron.
            migrationBuilder.Sql(RlsSql.ConTodasLasEmpresas(["inventario.recuento"], """
                UPDATE inventario.recuento r SET ejercicio = n.ejercicio, numero = n.numero, numero_completo = 'REC' || n.ejercicio || '/' || lpad(n.numero::text, 6, '0')
                  FROM (SELECT id, extract(year FROM fecha)::int AS ejercicio, row_number() OVER (PARTITION BY empresa_id, extract(year FROM fecha) ORDER BY creado_en, id)::int AS numero FROM inventario.recuento) n
                 WHERE n.id = r.id;
                """));

            migrationBuilder.CreateIndex(
                name: "ux_recuento_numero",
                schema: "inventario",
                table: "recuento",
                columns: new[] { "empresa_id", "ejercicio", "numero" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_recuento_numero",
                schema: "inventario",
                table: "recuento");

            migrationBuilder.DropColumn(
                name: "alcance",
                schema: "inventario",
                table: "recuento");

            migrationBuilder.DropColumn(
                name: "almacen_en_marcha",
                schema: "inventario",
                table: "recuento");

            migrationBuilder.DropColumn(
                name: "aplicado_por",
                schema: "inventario",
                table: "recuento");

            migrationBuilder.DropColumn(
                name: "ciego",
                schema: "inventario",
                table: "recuento");

            migrationBuilder.DropColumn(
                name: "creado_por",
                schema: "inventario",
                table: "recuento");

            migrationBuilder.DropColumn(
                name: "ejercicio",
                schema: "inventario",
                table: "recuento");

            migrationBuilder.DropColumn(
                name: "numero",
                schema: "inventario",
                table: "recuento");

            migrationBuilder.DropColumn(
                name: "numero_completo",
                schema: "inventario",
                table: "recuento");

            migrationBuilder.DropColumn(
                name: "regularizacion_id",
                schema: "inventario",
                table: "recuento");

            migrationBuilder.DropColumn(
                name: "sin_contar_a_cero",
                schema: "inventario",
                table: "recuento");

            migrationBuilder.DropColumn(
                name: "anadida",
                schema: "inventario",
                table: "linea_recuento");

            migrationBuilder.DropColumn(
                name: "caducidad",
                schema: "inventario",
                table: "linea_recuento");

            migrationBuilder.DropColumn(
                name: "contado_en",
                schema: "inventario",
                table: "linea_recuento");

            migrationBuilder.DropColumn(
                name: "contado_por",
                schema: "inventario",
                table: "linea_recuento");

            migrationBuilder.DropColumn(
                name: "conteo_anterior",
                schema: "inventario",
                table: "linea_recuento");

            migrationBuilder.DropColumn(
                name: "coste_unitario",
                schema: "inventario",
                table: "linea_recuento");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "inventario",
                table: "linea_recuento");
        }
    }
}
