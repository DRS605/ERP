using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Terceros.Infraestructura.Persistencia.Migraciones
{
    /// <summary>RLS en las tablas del módulo que solo separaba la aplicación (ver <see cref="RlsSql"/>).</summary>
    public partial class AislamientoCompleto : Migration
    {
        private static readonly string[] DeEmpresa = { "bloqueo_tercero" };
        private static readonly string[] DeGrupo =
        {
            "agricultor", "categoria_tercero", "comercial", "contacto_sujeto", "cuenta_bancaria_sujeto", "direccion_sujeto",
            "email_sujeto", "entidad_bancaria", "sujeto", "transportista", "zona_reparto",
        };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var tabla in DeEmpresa)
            {
                migrationBuilder.Sql(RlsSql.Activar("terceros", tabla));
            }

            foreach (var tabla in DeGrupo)
            {
                migrationBuilder.Sql(RlsSql.ActivarPorGrupo("terceros", tabla));
            }

            // Las condiciones son de cada empresa, pero al quitar el tercero o una cuenta se tocan las de todo su grupo.
            migrationBuilder.Sql(RlsSql.ActivarPorEmpresasDelGrupo("terceros", "condiciones_tercero_empresa"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsSql.DesactivarDelTodo("terceros", "condiciones_tercero_empresa"));
            foreach (var tabla in DeGrupo.Concat(DeEmpresa))
            {
                migrationBuilder.Sql(RlsSql.DesactivarDelTodo("terceros", tabla));
            }
        }
    }
}
