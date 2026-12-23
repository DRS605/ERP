using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class ImpresosSinColorImpuesto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // El azul que la pantalla clásica guardaba con los demás datos de la empresa aunque nadie lo hubiera elegido: sin él, los
            // impresos salen en negro y grises. Un color elegido se queda.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["organizacion.empresa"],
                "UPDATE organizacion.empresa SET color_principal = NULL WHERE upper(color_principal) = '#0EA5B7';"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nada: no se sabe qué empresas lo tenían.
        }
    }
}
