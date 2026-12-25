using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Aprobaciones.Infraestructura.Persistencia.Migraciones
{
    /// <summary>
    /// Las reglas de los pedidos de compra guardadas como «PedidoCompra» no se aplicaban: el pedido pregunta por «Pedido». Pasan a llamarse así; si la empresa ya
    /// tenía las dos, queda la que se aplicaba.
    /// </summary>
    public partial class ReglaDePedidoDeCompra : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["aprobaciones.regla_aprobacion"], """
                DELETE FROM aprobaciones.regla_aprobacion vieja USING aprobaciones.regla_aprobacion buena
                  WHERE lower(vieja.tipo_documento) = 'pedidocompra' AND buena.empresa_id = vieja.empresa_id AND buena.tipo_documento = 'Pedido';
                UPDATE aprobaciones.regla_aprobacion SET tipo_documento = 'Pedido' WHERE lower(tipo_documento) = 'pedidocompra';
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nada que deshacer: «Pedido» es el código que siempre se ha consultado.
        }
    }
}
