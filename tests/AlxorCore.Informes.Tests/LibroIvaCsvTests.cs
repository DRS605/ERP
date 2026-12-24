using AlxorCore.Informes.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

public class LibroIvaCsvTests
{
    [Fact]
    public void Generar_incluye_cabecera_asientos_y_totales()
    {
        var libro = new LibroIvaDto(
            TipoLibroIva.Repercutido,
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 12, 31),
            [
                new AsientoIva(new DateOnly(2026, 1, 15), "FA2026/000001", "Cliente SL", "B12345674", 200m, 42m),
                new AsientoIva(new DateOnly(2026, 2, 2), "FA2026/000002", "Cliente SL", "B12345674", 100m, 21m, FechaOperacion: new DateOnly(2026, 1, 31)),
                new AsientoIva(new DateOnly(2026, 3, 1), "R2026/000001", "Cliente SL", "B12345674", -50m, -10.5m, TipoDocumento: "R1", Rectifica: "FA2026/000001"),
            ],
            300m,
            63m);

        var csv = ExportadorLibroIvaCsv.Generar(libro);

        csv.Should().Contain("Fecha;Fecha de operación;Documento;Tipo;Rectifica a;Tercero;NIF;Base;Cuota IVA");
        csv.Should().Contain("15/01/2026;;FA2026/000001;;;Cliente SL;B12345674;200,00;42,00");
        csv.Should().Contain("02/02/2026;31/01/2026;FA2026/000002;;;Cliente SL;B12345674;100,00;21,00");
        csv.Should().Contain("01/03/2026;;R2026/000001;R1;FA2026/000001;Cliente SL;B12345674;-50,00;-10,50");
        csv.Should().Contain("TOTALES;;;;;;;300,00;63,00");
    }

    [Fact]
    public void Generar_escapa_valores_con_punto_y_coma()
    {
        var libro = new LibroIvaDto(
            TipoLibroIva.Soportado,
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 12, 31),
            [new AsientoIva(new DateOnly(2026, 2, 1), "Compra; urgente", "Proveedor", null, 100m, 21m)],
            100m,
            21m);

        var csv = ExportadorLibroIvaCsv.Generar(libro);

        csv.Should().Contain("\"Compra; urgente\"");
    }
}
