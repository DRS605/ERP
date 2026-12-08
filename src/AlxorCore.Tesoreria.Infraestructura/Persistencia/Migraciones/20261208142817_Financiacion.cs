using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Tesoreria.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class Financiacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "financiacion",
                schema: "tesoreria",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    descripcion = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    entidad = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    capital = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    tipo_interes_anual = table.Column<decimal>(type: "numeric(7,4)", nullable: false),
                    numero_cuotas = table.Column<int>(type: "integer", nullable: false),
                    periodicidad_meses = table.Column<int>(type: "integer", nullable: false),
                    fecha_primera_cuota = table.Column<DateOnly>(type: "date", nullable: false),
                    valor_residual = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    cuotas_pagadas = table.Column<int>(type: "integer", nullable: false),
                    estado = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    creado_en = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    empresa_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_financiacion", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_financiacion_empresa_estado",
                schema: "tesoreria",
                table: "financiacion",
                columns: new[] { "empresa_id", "estado" });

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("tesoreria", "financiacion"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Desactivar("tesoreria", "financiacion"));
            migrationBuilder.DropTable(
                name: "financiacion",
                schema: "tesoreria");
        }
    }
}
