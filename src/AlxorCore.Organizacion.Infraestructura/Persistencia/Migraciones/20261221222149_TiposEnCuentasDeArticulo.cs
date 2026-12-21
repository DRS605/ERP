using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class TiposEnCuentasDeArticulo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Un tipo de cliente/proveedor puede tener su propia cuenta en un artículo o familia: cuenta como uso del tipo
            // y se renombra con él. Las funciones se crean de nuevo con el texto actual.
            migrationBuilder.Sql(AlxorCore.Persistencia.ComprobacionUsoSql.FuncionUsoTipoTercero);
            migrationBuilder.Sql(AlxorCore.Persistencia.ComprobacionUsoSql.FuncionRenombrarTipoTercero);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nada: las funciones se vuelven a crear con el texto que corresponda al volver a migrar.
        }
    }
}
