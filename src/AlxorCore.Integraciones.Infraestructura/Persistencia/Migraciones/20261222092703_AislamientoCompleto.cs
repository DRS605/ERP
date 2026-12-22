using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Integraciones.Infraestructura.Persistencia.Migraciones
{
    /// <summary>RLS en las tablas del módulo que solo separaba la aplicación (ver <see cref="RlsSql"/>).</summary>
    public partial class AislamientoCompleto : Migration
    {
        private static readonly string[] DeEmpresa = { "clave_api" };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var tabla in DeEmpresa)
            {
                migrationBuilder.Sql(RlsSql.Activar("integraciones", tabla));
            }

            // De quién es la clave que llega y qué empresas tienen avisos por enviar se mira antes de saber la empresa.
            migrationBuilder.Sql(RlsSql.PermitirLecturaGlobal("integraciones", "clave_api"));
            migrationBuilder.Sql(RlsSql.PermitirLecturaGlobal("integraciones", "entrega_webhook"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsSql.QuitarLecturaGlobal("integraciones", "entrega_webhook"));
            foreach (var tabla in DeEmpresa)
            {
                migrationBuilder.Sql(RlsSql.DesactivarDelTodo("integraciones", tabla));
            }
        }
    }
}
