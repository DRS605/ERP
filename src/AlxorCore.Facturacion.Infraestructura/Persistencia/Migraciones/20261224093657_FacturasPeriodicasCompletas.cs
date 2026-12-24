using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class FacturasPeriodicasCompletas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "servicio",
                schema: "facturacion",
                table: "linea_recurrente",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "actividad_negocio_id",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "almacen_id",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "almacen_nombre",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cambio_acordado",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "numeric(18,6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cargos",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "centro_coste_id",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "comercial_id",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "comercial_nombre",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "descuento_pronto_pago",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "numeric(5,2)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "dia_del_mes",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "direccion_envio",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "divisa",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "character varying(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "EUR");

            migrationBuilder.AddColumn<bool>(
                name: "emision_automatica",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "emision_avisada",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "enviar_por_correo",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_ultima_cuota",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "forma_pago_id",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "forma_pago_nombre",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "importes",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "incoterm",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "maximo_facturas",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "notas_internas",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observaciones",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "periodo",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Ninguno");

            migrationBuilder.AddColumn<string>(
                name: "portes",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "proxima_revision",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "referencia",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "responsable_id",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "responsable_nombre",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "revision",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Ninguna");

            migrationBuilder.AddColumn<DateOnly>(
                name: "revision_avisada",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "revision_porcentaje",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "numeric(7,4)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "serie",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "sin_facturar",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "sucesos",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<Guid>(
                name: "transportista_id",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "transportista_nombre",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ultima_cuota",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ultimo_fallo",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ultimo_fallo_en",
                schema: "facturacion",
                table: "factura_recurrente",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "factura_recurrente_id",
                schema: "facturacion",
                table: "factura",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "periodo_desde",
                schema: "facturacion",
                table: "factura",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "periodo_hasta",
                schema: "facturacion",
                table: "factura",
                type: "date",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_factura_recurrente",
                schema: "facturacion",
                table: "factura",
                column: "factura_recurrente_id",
                filter: "factura_recurrente_id IS NOT NULL");

            // Las que ya había: el día del mes en el que tocan y el número de la última que ha salido.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["facturacion.factura_recurrente"], """
                UPDATE facturacion.factura_recurrente
                   SET ultima_cuota = facturas_generadas,
                       dia_del_mes = CASE WHEN periodicidad = 'Semanal' THEN NULL ELSE EXTRACT(DAY FROM proxima_emision)::integer END;
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_factura_recurrente",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "servicio",
                schema: "facturacion",
                table: "linea_recurrente");

            migrationBuilder.DropColumn(
                name: "actividad_negocio_id",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "almacen_id",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "almacen_nombre",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "cambio_acordado",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "cargos",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "centro_coste_id",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "comercial_id",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "comercial_nombre",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "descuento_pronto_pago",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "dia_del_mes",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "direccion_envio",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "divisa",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "emision_automatica",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "emision_avisada",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "enviar_por_correo",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "fecha_ultima_cuota",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "forma_pago_id",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "forma_pago_nombre",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "importes",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "incoterm",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "maximo_facturas",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "notas_internas",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "observaciones",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "periodo",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "portes",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "proxima_revision",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "referencia",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "responsable_id",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "responsable_nombre",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "revision",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "revision_avisada",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "revision_porcentaje",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "serie",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "sin_facturar",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "sucesos",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "transportista_id",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "transportista_nombre",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "ultima_cuota",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "ultimo_fallo",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "ultimo_fallo_en",
                schema: "facturacion",
                table: "factura_recurrente");

            migrationBuilder.DropColumn(
                name: "factura_recurrente_id",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "periodo_desde",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "periodo_hasta",
                schema: "facturacion",
                table: "factura");
        }
    }
}
