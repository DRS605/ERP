using AlxorCore.Persistencia;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <summary>RLS en las tablas del módulo que solo separaba la aplicación (ver <see cref="RlsSql"/>).</summary>
    public partial class AislamientoCompleto : Migration
    {
        private static readonly string[] DeEmpresa = { "cargo_abono_defecto", "solicitud_factura_pendiente", "vencimiento_factura" };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var tabla in DeEmpresa)
            {
                migrationBuilder.Sql(RlsSql.Activar("facturacion", tabla));
            }

            // El proceso de facturación periódica busca primero qué empresas tienen algo por emitir.
            migrationBuilder.Sql(RlsSql.PermitirLecturaGlobal("facturacion", "factura_recurrente"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsSql.QuitarLecturaGlobal("facturacion", "factura_recurrente"));
            foreach (var tabla in DeEmpresa)
            {
                migrationBuilder.Sql(RlsSql.DesactivarDelTodo("facturacion", tabla));
            }
        }
    }
}
