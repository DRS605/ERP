using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Organizacion.Infraestructura.Persistencia.Migraciones
{
    /// <summary>RLS en las tablas del módulo que solo separaba la aplicación (ver <see cref="RlsSql"/>).</summary>
    public partial class AislamientoCompleto : Migration
    {
        private static readonly string[] DeEmpresa = { "aviso", "bloqueo_documento", "membresia", "rol_personalizado", "vista_informe" };
        private static readonly string[] DeGrupo = { "parametro_codificacion" };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var tabla in DeEmpresa)
            {
                migrationBuilder.Sql(RlsSql.Activar("organizacion", tabla));
            }

            foreach (var tabla in DeGrupo)
            {
                migrationBuilder.Sql(RlsSql.ActivarPorGrupo("organizacion", tabla));
            }

            // Valores del grupo (sin empresa) y los de la empresa activa.
            migrationBuilder.Sql(RlsSql.ActivarSi("organizacion", "ajuste", "grupo_id = @grupo AND (empresa_id IS NULL OR empresa_id = @empresa)"));

            // Cada empresa solo se modifica a sí misma, pero se ven las del grupo.
            migrationBuilder.Sql(RlsSql.ActivarSi("organizacion", "empresa", "id = @empresa"));
            migrationBuilder.Sql(RlsSql.PermitirLeerAlGrupo("organizacion", "empresa"));

            // Antes de entrar en una empresa, cada usuario ve sus accesos, las empresas a las que puede entrar y su rol en ellas.
            const string MisEmpresas = "(SELECT m.empresa_id FROM organizacion.membresia m WHERE m.usuario_id = @usuario AND m.estado = 'Activa')";
            migrationBuilder.Sql(RlsSql.PermitirAlUsuario("organizacion", "membresia", "usuario_id = @usuario"));
            migrationBuilder.Sql(RlsSql.PermitirAlUsuario("organizacion", "empresa", $"id IN {MisEmpresas}"));
            migrationBuilder.Sql(RlsSql.PermitirAlUsuario("organizacion", "rol_personalizado", $"empresa_id IN {MisEmpresas}"));

            // Un NIF no se puede dar de alta dos veces aunque la otra empresa sea de otro grupo.
            migrationBuilder.Sql(RlsSql.PermitirLecturaGlobal("organizacion", "empresa"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsSql.DesactivarDelTodo("organizacion", "empresa"));
            migrationBuilder.Sql(RlsSql.DesactivarDelTodo("organizacion", "ajuste"));
            foreach (var tabla in DeGrupo.Concat(DeEmpresa.Reverse()))
            {
                migrationBuilder.Sql(RlsSql.DesactivarDelTodo("organizacion", tabla));
            }
        }
    }
}
