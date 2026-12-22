using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Inventario.Infraestructura.Persistencia.Migraciones
{
    /// <summary>RLS en las tablas del módulo que solo separaba la aplicación (ver <see cref="RlsSql"/>).</summary>
    public partial class AislamientoCompleto : Migration
    {
        private static readonly string[] DeEmpresa = { "clasificacion", "finca", "lote", "partida", "recuento" };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var tabla in DeEmpresa)
            {
                migrationBuilder.Sql(RlsSql.Activar("inventario", tabla));
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var tabla in DeEmpresa)
            {
                migrationBuilder.Sql(RlsSql.DesactivarDelTodo("inventario", tabla));
            }
        }
    }
}
