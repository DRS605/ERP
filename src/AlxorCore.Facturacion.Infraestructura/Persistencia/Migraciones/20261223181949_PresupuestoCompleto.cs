using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class PresupuestoCompleto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "almacen_id",
                schema: "facturacion",
                table: "presupuesto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "almacen_nombre",
                schema: "facturacion",
                table: "presupuesto",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "atencion_de",
                schema: "facturacion",
                table: "presupuesto",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "centro_coste_id",
                schema: "facturacion",
                table: "presupuesto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "comercial_id",
                schema: "facturacion",
                table: "presupuesto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "comercial_nombre",
                schema: "facturacion",
                table: "presupuesto",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cuota_recargo",
                schema: "facturacion",
                table: "presupuesto",
                type: "numeric(14,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "direccion_envio",
                schema: "facturacion",
                table: "presupuesto",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "enviado_a",
                schema: "facturacion",
                table: "presupuesto",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "enviado_en",
                schema: "facturacion",
                table: "presupuesto",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "forma_pago_id",
                schema: "facturacion",
                table: "presupuesto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "forma_pago_nombre",
                schema: "facturacion",
                table: "presupuesto",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "impuestos",
                schema: "facturacion",
                table: "presupuesto",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "incoterm",
                schema: "facturacion",
                table: "presupuesto",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "motivo_rechazo",
                schema: "facturacion",
                table: "presupuesto",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "notas_internas",
                schema: "facturacion",
                table: "presupuesto",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "facturacion",
                table: "presupuesto",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "original_id",
                schema: "facturacion",
                table: "presupuesto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "plazo_entrega",
                schema: "facturacion",
                table: "presupuesto",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "portes",
                schema: "facturacion",
                table: "presupuesto",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "rechazado_en",
                schema: "facturacion",
                table: "presupuesto",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "referencia",
                schema: "facturacion",
                table: "presupuesto",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "transportista_id",
                schema: "facturacion",
                table: "presupuesto",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "transportista_nombre",
                schema: "facturacion",
                table: "presupuesto",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "facturacion",
                table: "presupuesto",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<Guid>(
                name: "presupuesto_id",
                schema: "facturacion",
                table: "factura",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_presupuesto_original",
                schema: "facturacion",
                table: "presupuesto",
                column: "original_id",
                filter: "original_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_factura_presupuesto",
                schema: "facturacion",
                table: "factura",
                column: "presupuesto_id",
                filter: "presupuesto_id IS NOT NULL");

            // Las facturas con las que ya se aceptó un presupuesto, para que se vea de dónde vienen aunque se anulen.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["facturacion.factura", "facturacion.presupuesto"], """
                UPDATE facturacion.factura f SET presupuesto_id = p.id FROM facturacion.presupuesto p WHERE p.factura_id = f.id;
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // La versión anterior no conoce estos estados: lo enviado vuelve a ser un borrador, y lo sustituido queda cerrado.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["facturacion.presupuesto"], """
                UPDATE facturacion.presupuesto SET estado = 'Borrador' WHERE estado = 'Enviado';
                UPDATE facturacion.presupuesto SET estado = 'Rechazado' WHERE estado = 'Sustituido';
                """));

            migrationBuilder.DropIndex(
                name: "ix_presupuesto_original",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropIndex(
                name: "ix_factura_presupuesto",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "almacen_id",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "almacen_nombre",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "atencion_de",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "centro_coste_id",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "comercial_id",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "comercial_nombre",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "cuota_recargo",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "direccion_envio",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "enviado_a",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "enviado_en",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "forma_pago_id",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "forma_pago_nombre",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "impuestos",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "incoterm",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "motivo_rechazo",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "notas_internas",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "original_id",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "plazo_entrega",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "portes",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "rechazado_en",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "referencia",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "transportista_id",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "transportista_nombre",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "presupuesto_id",
                schema: "facturacion",
                table: "factura");
        }
    }
}
