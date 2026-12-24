using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <summary>
    /// La función que comprueba si un registro está en uso mira también dentro de las listas (jsonb): el proveedor al que se le paga un cargo que va en el
    /// precio de una línea, o el de una factura periódica.
    /// </summary>
    public partial class UsoEnListas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);
            migrationBuilder.Sql(AlxorCore.Persistencia.ComprobacionUsoSql.FuncionEnUso);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // La función sigue entendiendo las referencias de antes.
        }
    }
}
