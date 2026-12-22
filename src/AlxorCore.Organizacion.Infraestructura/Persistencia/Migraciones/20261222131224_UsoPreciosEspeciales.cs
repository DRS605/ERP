using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class UsoPreciosEspeciales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Los precios especiales de un cliente se quitan al eliminarlo y los de un tipo de cliente cuentan como uso del
            // tipo. Las funciones se crean de nuevo con el texto actual.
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
