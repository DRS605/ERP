using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Integraciones.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class IndiceEntregaWebhookEmpresa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_entrega_webhook_empresa_estado",
                schema: "integraciones",
                table: "entrega_webhook",
                columns: new[] { "empresa_id", "estado", "proximo_intento" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_entrega_webhook_empresa_estado",
                schema: "integraciones",
                table: "entrega_webhook");
        }
    }
}
