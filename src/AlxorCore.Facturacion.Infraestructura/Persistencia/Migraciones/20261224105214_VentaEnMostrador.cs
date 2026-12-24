using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class VentaEnMostrador : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "mostrador",
                schema: "facturacion",
                table: "factura",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "precios_con_iva",
                schema: "facturacion",
                table: "factura",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "ticket_aparcado",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nombre = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    cliente_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cliente_nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    con_factura = table.Column<bool>(type: "boolean", nullable: false),
                    lineas = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    total = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    aparcado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    aparcado_por_id = table.Column<Guid>(type: "uuid", nullable: true),
                    aparcado_por_nombre = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ticket_aparcado", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ticket_aparcado_empresa",
                schema: "facturacion",
                table: "ticket_aparcado",
                columns: new[] { "empresa_id", "aparcado_en" });

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("facturacion", "ticket_aparcado"));

            // Los tickets, y las rectificativas de un ticket, ya se calculaban a partir del precio con IVA.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["facturacion.factura"], """
                UPDATE facturacion.factura SET precios_con_iva = true WHERE tipo_factura = 'Simplificada' OR tipo_rectificativa = 'R5';
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ticket_aparcado",
                schema: "facturacion");

            migrationBuilder.DropColumn(
                name: "mostrador",
                schema: "facturacion",
                table: "factura");

            migrationBuilder.DropColumn(
                name: "precios_con_iva",
                schema: "facturacion",
                table: "factura");
        }
    }
}
