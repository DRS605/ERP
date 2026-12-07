using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Analitica.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class RlsAnalitica : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Activar("analitica", "centro_coste"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.Desactivar("analitica", "centro_coste"));
        }
    }
}
