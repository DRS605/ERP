using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class AvisoHilo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "hilo_id",
                schema: "organizacion",
                table: "aviso",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            // Los avisos existentes pasan a ser la raíz de su propio hilo (hilo_id = id).
            migrationBuilder.Sql("UPDATE organizacion.aviso SET hilo_id = id WHERE hilo_id = '00000000-0000-0000-0000-000000000000';");

            migrationBuilder.CreateIndex(
                name: "ix_aviso_empresa_hilo",
                schema: "organizacion",
                table: "aviso",
                columns: new[] { "empresa_id", "hilo_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_aviso_empresa_hilo",
                schema: "organizacion",
                table: "aviso");

            migrationBuilder.DropColumn(
                name: "hilo_id",
                schema: "organizacion",
                table: "aviso");
        }
    }
}
