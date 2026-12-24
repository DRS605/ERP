using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AlxorCore.Facturacion.Infraestructura.Persistencia.Migraciones
{
    /// <summary>
    /// Los presupuestos guardan su serie, su año y su número por separado, y los pedidos y albaranes de venta llevan la cuenta en cada serie: hasta ahora compartían
    /// una entre todas, y el número saltaba de una a otra.
    /// </summary>
    public partial class NumerosPorSerie : Migration
    {
        // Si hay alguno repetido, de cuando dos personas podían llevarse el mismo número, se quedan como están: no se impide arrancar.
        private static string Unico(string indice, string tabla, string columnas) => AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas([tabla], $"""
              EXECUTE CASE WHEN EXISTS (SELECT 1 FROM {tabla} GROUP BY {columnas} HAVING count(*) > 1) THEN 'CREATE INDEX' ELSE 'CREATE UNIQUE INDEX' END
                || $sql$ {indice} ON {tabla} ({columnas})$sql$;
            """);

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);

            migrationBuilder.DropIndex(
                name: "ux_pedido_venta_empresa_ejercicio_numero",
                schema: "facturacion",
                table: "pedido_venta");

            migrationBuilder.AddColumn<int>(
                name: "ejercicio",
                schema: "facturacion",
                table: "presupuesto",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "numero",
                schema: "facturacion",
                table: "presupuesto",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "serie",
                schema: "facturacion",
                table: "presupuesto",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql(AlxorCore.Persistencia.RlsSql.ConTodasLasEmpresas(["facturacion.presupuesto"], """
                  UPDATE facturacion.presupuesto SET serie = left(upper(substring(numero_completo from '^(.*)\d{4}/\d+( v\d+)?$')), 10),
                    ejercicio = substring(numero_completo from '(\d{4})/\d+( v\d+)?$')::int, numero = substring(numero_completo from '/(\d{1,9})( v\d+)?$')::int
                    WHERE numero_completo ~ '^.*\d{4}/\d{1,9}( v\d+)?$';

                  -- Los que se numeraron de otra manera, detrás de los demás.
                  UPDATE facturacion.presupuesto p SET serie = 'P', ejercicio = extract(year from p.fecha)::int, numero = x.numero
                    FROM (SELECT o.id, row_number() OVER (PARTITION BY o.empresa_id, extract(year from o.fecha) ORDER BY o.creado_en) + coalesce((SELECT max(y.numero) FROM facturacion.presupuesto y
                            WHERE y.empresa_id = o.empresa_id AND y.serie = 'P' AND y.ejercicio = extract(year from o.fecha)), 0) AS numero
                          FROM facturacion.presupuesto o WHERE o.ejercicio = 0) x
                    WHERE x.id = p.id;
                """));

            migrationBuilder.Sql(Unico("ux_presupuesto_empresa_serie_ejercicio_numero", "facturacion.presupuesto", "empresa_id, serie, ejercicio, numero, version"));
            migrationBuilder.Sql(Unico("ux_albaran_venta_empresa_serie_ejercicio_numero", "facturacion.albaran_venta", "empresa_id, (coalesce(serie, '')), (date_part('year', fecha)), numero"));

            migrationBuilder.CreateIndex(
                name: "ux_pedido_venta_empresa_serie_ejercicio_numero",
                schema: "facturacion",
                table: "pedido_venta",
                columns: new[] { "empresa_id", "serie", "ejercicio", "numero" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            System.ArgumentNullException.ThrowIfNull(migrationBuilder);

            migrationBuilder.DropIndex(
                name: "ux_presupuesto_empresa_serie_ejercicio_numero",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropIndex(
                name: "ux_pedido_venta_empresa_serie_ejercicio_numero",
                schema: "facturacion",
                table: "pedido_venta");

            migrationBuilder.Sql("DROP INDEX facturacion.ux_albaran_venta_empresa_serie_ejercicio_numero;");

            migrationBuilder.DropColumn(
                name: "ejercicio",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "numero",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.DropColumn(
                name: "serie",
                schema: "facturacion",
                table: "presupuesto");

            migrationBuilder.CreateIndex(
                name: "ux_pedido_venta_empresa_ejercicio_numero",
                schema: "facturacion",
                table: "pedido_venta",
                columns: new[] { "empresa_id", "ejercicio", "numero" },
                unique: true);
        }
    }
}
