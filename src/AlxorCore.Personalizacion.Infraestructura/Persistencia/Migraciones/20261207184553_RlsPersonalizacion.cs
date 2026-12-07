using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Personalizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RlsPersonalizacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("personalizacion", "campo_personalizado"));
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("personalizacion", "valor_campo_personalizado"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Desactivar("personalizacion", "campo_personalizado"));
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Desactivar("personalizacion", "valor_campo_personalizado"));
        }
    }
}
