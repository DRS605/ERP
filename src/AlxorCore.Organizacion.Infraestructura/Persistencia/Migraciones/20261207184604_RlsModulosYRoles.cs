using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RlsModulosYRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // modulo_empresa solo se consulta con empresa ya seleccionada → lleva RLS como el resto.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("organizacion", "modulo_empresa"));

            // rol_personalizado NO lleva RLS a propósito: se lee al SELECCIONAR empresa (antes de que la
            // variable de sesión esté fijada), igual que empresa y membresia. Su aislamiento lo garantiza
            // el filtro explícito por empresa_id en el repositorio.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Desactivar("organizacion", "modulo_empresa"));
        }
    }
}
