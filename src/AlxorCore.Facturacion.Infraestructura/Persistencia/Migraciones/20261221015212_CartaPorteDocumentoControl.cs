using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class CartaPorteDocumentoControl : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "embalaje",
                schema: "facturacion",
                table: "linea_carta_porte",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "orden",
                schema: "facturacion",
                table: "linea_carta_porte",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AlterColumn<string>(
                name: "transportista_nif",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(25)",
                maxLength: 25,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "remitente_nif",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(25)",
                maxLength: 25,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "observaciones",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "destinatario_nif",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(25)",
                maxLength: 25,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "actualizado_en",
                schema: "facturacion",
                table: "carta_porte",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "anulada_en",
                schema: "facturacion",
                table: "carta_porte",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "conductor_documento",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "conductor_nombre",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "destinatario_domicilio",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "estado",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "Emitida");

            migrationBuilder.AddColumn<DateOnly>(
                name: "fecha_entrega",
                schema: "facturacion",
                table: "carta_porte",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "matricula_remolque",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "modalidad",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Carretera");

            migrationBuilder.AddColumn<string>(
                name: "motivo_anulacion",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "portes",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "NoAplica");

            migrationBuilder.AddColumn<string>(
                name: "remitente_domicilio",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "remolque_descripcion",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "requiere_remolque",
                schema: "facturacion",
                table: "carta_porte",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "temperatura",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "transportista_autorizacion",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "transportista_domicilio",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "transportista_id",
                schema: "facturacion",
                table: "carta_porte",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "vehiculo_descripcion",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            // Las cartas que ya existían: actualizadas cuando se crearon y mercancías numeradas en el orden en que se leen.
            migrationBuilder.Sql("UPDATE facturacion.carta_porte SET actualizado_en = creado_en;");
            migrationBuilder.Sql(@"UPDATE facturacion.linea_carta_porte l SET orden = x.n
                FROM (SELECT id, row_number() OVER (PARTITION BY carta_porte_id ORDER BY ctid) AS n FROM facturacion.linea_carta_porte) x
                WHERE l.id = x.id;");

            migrationBuilder.CreateIndex(
                name: "ix_carta_porte_transportista",
                schema: "facturacion",
                table: "carta_porte",
                column: "transportista_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_carta_porte_transportista",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "embalaje",
                schema: "facturacion",
                table: "linea_carta_porte");

            migrationBuilder.DropColumn(
                name: "orden",
                schema: "facturacion",
                table: "linea_carta_porte");

            migrationBuilder.DropColumn(
                name: "actualizado_en",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "anulada_en",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "conductor_documento",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "conductor_nombre",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "destinatario_domicilio",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "estado",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "fecha_entrega",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "matricula_remolque",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "modalidad",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "motivo_anulacion",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "portes",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "remitente_domicilio",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "remolque_descripcion",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "requiere_remolque",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "temperatura",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "transportista_autorizacion",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "transportista_domicilio",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "transportista_id",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "vehiculo_descripcion",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.AlterColumn<string>(
                name: "transportista_nif",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(25)",
                oldMaxLength: 25,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "remitente_nif",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(25)",
                oldMaxLength: 25,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "observaciones",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(1000)",
                oldMaxLength: 1000,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "destinatario_nif",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(25)",
                oldMaxLength: 25,
                oldNullable: true);
        }
    }
}
