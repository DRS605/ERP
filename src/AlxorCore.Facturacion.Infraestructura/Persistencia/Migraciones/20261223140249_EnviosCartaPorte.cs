using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class EnviosCartaPorte : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "envio",
                schema: "facturacion",
                table: "linea_carta_porte",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateTable(
                name: "envio_carta_porte",
                schema: "facturacion",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    orden = table.Column<int>(type: "integer", nullable: false),
                    destinatario_cliente_id = table.Column<Guid>(type: "uuid", nullable: true),
                    destinatario_nombre = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    destinatario_nif = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: true),
                    destinatario_domicilio = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    lugar_origen = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    lugar_destino = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    fecha_entrega = table.Column<DateOnly>(type: "date", nullable: true),
                    portes = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    albaran_id = table.Column<Guid>(type: "uuid", nullable: true),
                    albaran_numero = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    factura_id = table.Column<Guid>(type: "uuid", nullable: true),
                    factura_numero = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    referencia = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    carta_porte_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_envio_carta_porte", x => x.id);
                    table.ForeignKey(
                        name: "FK_envio_carta_porte_carta_porte_carta_porte_id",
                        column: x => x.carta_porte_id,
                        principalSchema: "facturacion",
                        principalTable: "carta_porte",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_envio_carta_porte_albaran",
                schema: "facturacion",
                table: "envio_carta_porte",
                column: "albaran_id");

            migrationBuilder.CreateIndex(
                name: "ix_envio_carta_porte_cliente",
                schema: "facturacion",
                table: "envio_carta_porte",
                column: "destinatario_cliente_id");

            migrationBuilder.CreateIndex(
                name: "ix_envio_carta_porte_factura",
                schema: "facturacion",
                table: "envio_carta_porte",
                column: "factura_id");

            migrationBuilder.CreateIndex(
                name: "ux_envio_carta_porte_orden",
                schema: "facturacion",
                table: "envio_carta_porte",
                columns: new[] { "carta_porte_id", "orden" },
                unique: true);

            // Cada carta tenía un solo destinatario: es su primer envío. Los demás datos (origen, entrega y portes) se quedan en la carta.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["facturacion.carta_porte"], """
                INSERT INTO facturacion.envio_carta_porte (id, carta_porte_id, orden, destinatario_cliente_id, destinatario_nombre, destinatario_nif, destinatario_domicilio, lugar_destino, albaran_id, albaran_numero)
                SELECT gen_random_uuid(), id, 1, destinatario_cliente_id, destinatario_nombre, destinatario_nif, destinatario_domicilio, lugar_destino, albaran_id, albaran_numero
                FROM facturacion.carta_porte;
                """));

            migrationBuilder.AlterColumn<int>(
                name: "envio",
                schema: "facturacion",
                table: "linea_carta_porte",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldDefaultValue: 1);

            migrationBuilder.DropIndex(
                name: "ix_carta_porte_albaran",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "albaran_id",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "albaran_numero",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "destinatario_cliente_id",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "destinatario_domicilio",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "destinatario_nif",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "destinatario_nombre",
                schema: "facturacion",
                table: "carta_porte");

            migrationBuilder.DropColumn(
                name: "lugar_destino",
                schema: "facturacion",
                table: "carta_porte");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "albaran_id",
                schema: "facturacion",
                table: "carta_porte",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "albaran_numero",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "destinatario_cliente_id",
                schema: "facturacion",
                table: "carta_porte",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "destinatario_domicilio",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "destinatario_nif",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(25)",
                maxLength: 25,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "destinatario_nombre",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "lugar_destino",
                schema: "facturacion",
                table: "carta_porte",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "ix_carta_porte_albaran",
                schema: "facturacion",
                table: "carta_porte",
                column: "albaran_id");

            // De una carta con varios envíos solo cabe el primero, con las mercancías de todos.
            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["facturacion.carta_porte"], """
                UPDATE facturacion.carta_porte c
                SET destinatario_cliente_id = e.destinatario_cliente_id, destinatario_nombre = e.destinatario_nombre, destinatario_nif = e.destinatario_nif,
                    destinatario_domicilio = e.destinatario_domicilio, lugar_destino = e.lugar_destino, albaran_id = e.albaran_id, albaran_numero = e.albaran_numero
                FROM facturacion.envio_carta_porte e
                WHERE e.carta_porte_id = c.id AND e.orden = 1;
                """));

            migrationBuilder.DropTable(
                name: "envio_carta_porte",
                schema: "facturacion");

            migrationBuilder.DropColumn(
                name: "envio",
                schema: "facturacion",
                table: "linea_carta_porte");
        }
    }
}
