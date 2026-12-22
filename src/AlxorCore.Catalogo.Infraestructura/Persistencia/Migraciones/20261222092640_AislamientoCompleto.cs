using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Catalogo.Infraestructura.Persistencia.Migraciones
{
    /// <summary>RLS en las tablas del módulo que solo separaba la aplicación (ver <see cref="RlsSql"/>).</summary>
    public partial class AislamientoCompleto : Migration
    {
        private static readonly string[] DeEmpresa = { "tipo_impositivo" };
        private static readonly string[] DeGrupo = { "precio_tarifa", "tarifa" };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var tabla in DeEmpresa)
            {
                migrationBuilder.Sql(RlsSql.Activar("catalogo", tabla));
            }

            foreach (var tabla in DeGrupo)
            {
                migrationBuilder.Sql(RlsSql.ActivarPorGrupo("catalogo", tabla));
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var tabla in DeGrupo.Concat(DeEmpresa))
            {
                migrationBuilder.Sql(RlsSql.DesactivarDelTodo("catalogo", tabla));
            }
        }
    }
}
