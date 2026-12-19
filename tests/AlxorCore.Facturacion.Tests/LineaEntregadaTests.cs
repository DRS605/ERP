using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>
/// B0-9: lo que un albarán ya sacó del almacén no vuelve a salir al facturar. La línea guarda la parte
/// entregada y solo mueve stock por el resto.
/// </summary>
public class LineaEntregadaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Fecha = new(2026, 3, 10);
    private static readonly ClienteFacturado Cliente =
        new(Guid.NewGuid(), "Cliente SL", "B12345674", "Calle 1", "28001", "Madrid", "Madrid", "ES");

    private static LineaFactura Linea(NuevaLinea datos) =>
        Factura.Emitir(Guid.NewGuid(), new NumeroFactura("FA", 2026, 1), Fecha, Fecha, Cliente, [datos], 0m, Reloj).Valor.Lineas.Single();

    [Fact]
    public void Solo_mueve_stock_la_parte_que_no_se_habia_entregado()
    {
        var linea = Linea(new NuevaLinea("Naranja", 5m, 2m, "IVA4", 4m, ProductoId: Guid.NewGuid(), CantidadEntregada: 3m));

        linea.CantidadEntregada.Should().Be(3m);
        linea.CantidadQueMueveStock.Should().Be(2m);
        linea.Base.Should().Be(10m, "lo entregado se factura igual: solo cambia el stock");
    }

    [Fact]
    public void Lo_entregado_nunca_pasa_de_lo_facturado_ni_es_negativo()
    {
        Linea(new NuevaLinea("Naranja", 5m, 2m, "IVA4", 4m, ProductoId: Guid.NewGuid(), CantidadEntregada: 8m))
            .CantidadQueMueveStock.Should().Be(0m);
        Linea(new NuevaLinea("Naranja", 5m, 2m, "IVA4", 4m, ProductoId: Guid.NewGuid(), CantidadEntregada: -2m))
            .CantidadQueMueveStock.Should().Be(5m);
    }

    [Fact]
    public void Sin_articulo_o_en_un_abono_la_linea_no_mueve_stock()
    {
        Linea(new NuevaLinea("Portes", 1m, 15m, "IVA21", 21m)).CantidadQueMueveStock.Should().Be(0m);

        // Un abono (precio negativo) va dentro de una factura con total positivo.
        var factura = Factura.Emitir(Guid.NewGuid(), new NumeroFactura("FA", 2026, 2), Fecha, Fecha, Cliente,
            [new NuevaLinea("Naranja", 10m, 2m, "IVA4", 4m, ProductoId: Guid.NewGuid()),
             new NuevaLinea("Abono naranja", 2m, -2m, "IVA4", 4m, ProductoId: Guid.NewGuid(), PermiteImporteNegativo: true, CantidadEntregada: 1m)],
            0m, Reloj).Valor;
        var abono = factura.Lineas.Single(l => l.PrecioUnitario < 0m);
        abono.CantidadEntregada.Should().Be(0m);
        abono.CantidadQueMueveStock.Should().Be(0m);
    }
}
