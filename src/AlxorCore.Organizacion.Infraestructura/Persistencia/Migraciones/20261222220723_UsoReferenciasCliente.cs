using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class UsoReferenciasCliente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Las referencias que un cliente da a los artículos se quitan al eliminarlo y las de un tipo de cliente cuentan como uso
            // del tipo.
            migrationBuilder.Sql(AlxorCore.Persistencia.ComprobacionUsoSql.FuncionSoltarTercero);
            migrationBuilder.Sql(AlxorCore.Persistencia.ComprobacionUsoSql.FuncionUsoTipoTercero);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nada: las funciones se vuelven a crear con el texto que corresponda al volver a migrar.
        }
    }
}
