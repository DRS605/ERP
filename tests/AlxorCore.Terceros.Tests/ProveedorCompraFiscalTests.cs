using AlxorCore.Nucleo.Comun;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

/// <summary>Condiciones de compra, notas y datos fiscales de la ficha de proveedor (T5a).</summary>
public class ProveedorCompraFiscalTests
{
    private static Proveedor Nuevo(Direccion? direccion = null, string? nifIva = null) =>
        Proveedor.Crear(Guid.NewGuid(), "Proveedor SL", "B12345674", null, direccion ?? Direccion.Vacia, 0m, FormaPago.Transferencia, new RelojFijo(), nifIva).Valor;

    private static Direccion En(string pais, string cp = "") => Direccion.Crear("Calle 1", cp, "Ciudad", null, pais);

    [Fact]
    public void Un_proveedor_nuevo_no_tiene_condiciones_y_va_por_el_regimen_general()
    {
        var p = Nuevo();

        p.DescuentoProntoPago.Should().Be(0m);
        p.Portes.Should().Be(CondicionPortes.NoAplica);
        p.Incoterm.Should().BeNull();
        p.TransportistaHabitualId.Should().BeNull();
        p.PlazoEntregaDias.Should().BeNull();
        p.PedidoMinimo.Should().BeNull();
        p.ObservacionesDocumentos.Should().BeNull();
        p.Observaciones.Should().BeNull();
        p.RegimenIva.Should().Be(RegimenIvaProveedor.General);
        p.CodigoIvaDefecto.Should().BeNull();
        p.CriterioCaja.Should().BeFalse();
        p.ExcluirModelo347.Should().BeFalse();
    }

    [Theory]
    [InlineData(null, null, null, null)]
    [InlineData(" eur ", "es", null, null)]
    [InlineData("usd", " DE ", "USD", "de")]
    public void En_que_moneda_se_le_compra_y_en_que_idioma_se_le_escribe(string? divisa, string? idioma, string? suDivisa, string? suIdioma)
    {
        var p = Nuevo();
        p.EstablecerDivisaEIdioma(divisa, idioma).EsCorrecto.Should().BeTrue();
        (p.Divisa, p.Idioma).Should().Be((suDivisa, suIdioma));
    }

    [Theory]
    [InlineData("XXX", null, "proveedor.divisa")]
    [InlineData("JPY", null, "proveedor.divisa")]
    [InlineData(null, "xx", null)]
    public void Ni_una_moneda_desconocida_o_sin_centimos_ni_un_idioma_que_no_hay(string? divisa, string? idioma, string? codigo)
    {
        var p = Nuevo();
        var r = p.EstablecerDivisaEIdioma(divisa, idioma);
        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be(codigo ?? r.Error.Codigo);
        (p.Divisa, p.Idioma).Should().Be((null, null));
    }

    [Fact]
    public void Guarda_las_condiciones_de_compra_normalizadas()
    {
        var p = Nuevo();

        var r = p.EstablecerCondicionesCompra(1.995m, CondicionPortes.Pagados, " dap ", 7, 150.456m, "  Citar el nº de pedido\r\nDescarga en muelle 2  ");

        r.EsCorrecto.Should().BeTrue();
        p.DescuentoProntoPago.Should().Be(2.00m);
        p.Portes.Should().Be(CondicionPortes.Pagados);
        p.Incoterm.Should().Be("DAP");
        p.PlazoEntregaDias.Should().Be(7);
        p.PedidoMinimo.Should().Be(150.46m);
        p.ObservacionesDocumentos.Should().Be("Citar el nº de pedido\nDescarga en muelle 2");
    }

    [Fact]
    public void Un_pedido_minimo_de_cero_es_sin_minimo()
    {
        var p = Nuevo();

        p.EstablecerCondicionesCompra(0m, CondicionPortes.NoAplica, null, null, 0m, null).EsCorrecto.Should().BeTrue();

        p.PedidoMinimo.Should().BeNull();
    }

    [Theory]
    [InlineData(-1, "proveedor.pronto_pago_invalido")]
    [InlineData(100.01, "proveedor.pronto_pago_invalido")]
    public void Rechaza_un_pronto_pago_fuera_de_rango(double pronto, string codigo)
    {
        var r = Nuevo().EstablecerCondicionesCompra((decimal)pronto, CondicionPortes.NoAplica, null, null, null, null);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be(codigo);
    }

    [Fact]
    public void Rechaza_portes_inexistentes_un_incoterm_que_no_es_2020_y_un_plazo_o_minimo_imposibles()
    {
        var p = Nuevo();

        p.EstablecerCondicionesCompra(0m, (CondicionPortes)9, null, null, null, null).Error.Codigo.Should().Be("proveedor.portes_invalidos");
        p.EstablecerCondicionesCompra(0m, CondicionPortes.NoAplica, "FOX", null, null, null).Error.Codigo.Should().Be("proveedor.incoterm_invalido");
        p.EstablecerCondicionesCompra(0m, CondicionPortes.NoAplica, null, -1, null, null).Error.Codigo.Should().Be("proveedor.plazo_entrega_invalido");
        p.EstablecerCondicionesCompra(0m, CondicionPortes.NoAplica, null, 366, null, null).Error.Codigo.Should().Be("proveedor.plazo_entrega_invalido");
        p.EstablecerCondicionesCompra(0m, CondicionPortes.NoAplica, null, null, -5m, null).Error.Codigo.Should().Be("proveedor.pedido_minimo_invalido");
        p.EstablecerCondicionesCompra(0m, CondicionPortes.NoAplica, null, null, null, new string('x', Proveedor.LongitudMaximaObservacionesDocumentos + 1))
            .Error.Codigo.Should().Be("proveedor.observaciones_documentos_largas");
    }

    [Fact]
    public void Un_fallo_no_cambia_lo_que_habia()
    {
        var p = Nuevo();
        p.EstablecerCondicionesCompra(3m, CondicionPortes.Debidos, "EXW", 5, 100m, "Uno").EsCorrecto.Should().BeTrue();

        p.EstablecerCondicionesCompra(1m, CondicionPortes.Pagados, "FOX", 9, 50m, "Dos").EsFallo.Should().BeTrue();

        p.DescuentoProntoPago.Should().Be(3m);
        p.Incoterm.Should().Be("EXW");
        p.PlazoEntregaDias.Should().Be(5);
        p.ObservacionesDocumentos.Should().Be("Uno");
    }

    [Fact]
    public void Las_notas_internas_se_limpian_y_tienen_limite()
    {
        var p = Nuevo();

        p.EstablecerObservaciones("  Llamar antes de las 10  ").EsCorrecto.Should().BeTrue();
        p.Observaciones.Should().Be("Llamar antes de las 10");
        p.EstablecerObservaciones("   ").EsCorrecto.Should().BeTrue();
        p.Observaciones.Should().BeNull();
        p.EstablecerObservaciones(new string('x', Proveedor.LongitudMaximaObservaciones + 1)).Error.Codigo.Should().Be("proveedor.observaciones_largas");
    }

    [Fact]
    public void El_transportista_vacio_es_ninguno()
    {
        var p = Nuevo();
        var t = Guid.NewGuid();

        p.EstablecerTransportistaHabitual(t);
        p.TransportistaHabitualId.Should().Be(t);
        p.EstablecerTransportistaHabitual(Guid.Empty);
        p.TransportistaHabitualId.Should().BeNull();
    }

    [Fact]
    public void Guarda_el_regimen_el_iva_por_defecto_y_las_marcas()
    {
        var p = Nuevo(En("ES", "46001"));

        var r = p.EstablecerFiscal(RegimenIvaProveedor.General, " iva10 ", criterioCaja: true, excluirModelo347: true);

        r.EsCorrecto.Should().BeTrue();
        p.RegimenIva.Should().Be(RegimenIvaProveedor.General);
        p.CodigoIvaDefecto.Should().Be("IVA10");
        p.CriterioCaja.Should().BeTrue();
        p.ExcluirModelo347.Should().BeTrue();
    }

    [Fact]
    public void El_intracomunitario_pide_nif_iva_y_otro_pais_de_la_ue()
    {
        Nuevo(En("DE"), "DE123456789").EstablecerFiscal(RegimenIvaProveedor.Intracomunitario, null, false, false).EsCorrecto.Should().BeTrue();
        Nuevo(new Direccion("", "", "", "", ""), "FR12345678901").EstablecerFiscal(RegimenIvaProveedor.Intracomunitario, null, false, false).EsCorrecto.Should().BeTrue();

        Nuevo(En("DE")).EstablecerFiscal(RegimenIvaProveedor.Intracomunitario, null, false, false).Error.Codigo.Should().Be("proveedor.regimen_intracomunitario");
        Nuevo(En("ES"), "ESB12345674").EstablecerFiscal(RegimenIvaProveedor.Intracomunitario, null, false, false).Error.Codigo.Should().Be("proveedor.regimen_intracomunitario");
        Nuevo(En("US"), "DE123456789").EstablecerFiscal(RegimenIvaProveedor.Intracomunitario, null, false, false).Error.Codigo.Should().Be("proveedor.regimen_intracomunitario");
    }

    [Theory]
    [InlineData("US", "", true)]
    [InlineData("CN", "", true)]
    [InlineData("ES", "35001", true)]
    [InlineData("ES", "51001", true)]
    [InlineData("ES", "46001", false)]
    [InlineData("FR", "", false)]
    public void La_importacion_es_para_proveedores_fuera_del_territorio_iva(string pais, string cp, bool valido)
    {
        var r = Nuevo(En(pais, cp)).EstablecerFiscal(RegimenIvaProveedor.Importacion, null, false, false);

        r.EsCorrecto.Should().Be(valido);
        if (!valido)
        {
            r.Error.Codigo.Should().Be("proveedor.regimen_importacion");
        }
    }

    [Fact]
    public void El_reagp_y_el_criterio_de_caja_son_para_proveedores_espanoles()
    {
        Nuevo(En("ES", "44600")).EstablecerFiscal(RegimenIvaProveedor.Agricultura, "REAGP12", false, false).EsCorrecto.Should().BeTrue();
        Nuevo(En("ES", "38001")).EstablecerFiscal(RegimenIvaProveedor.Agricultura, null, false, false).Error.Codigo.Should().Be("proveedor.regimen_agricultura");
        Nuevo(En("PT")).EstablecerFiscal(RegimenIvaProveedor.Agricultura, null, false, false).Error.Codigo.Should().Be("proveedor.regimen_agricultura");

        Nuevo(En("PT")).EstablecerFiscal(RegimenIvaProveedor.General, null, criterioCaja: true, false).Error.Codigo.Should().Be("proveedor.criterio_caja");
        Nuevo(En("ES")).EstablecerFiscal(RegimenIvaProveedor.InversionSujetoPasivo, null, criterioCaja: true, false).Error.Codigo.Should().Be("proveedor.criterio_caja");
    }

    [Fact]
    public void El_exento_y_la_inversion_del_sujeto_pasivo_no_piden_nada_mas()
    {
        Nuevo().EstablecerFiscal(RegimenIvaProveedor.Exento, "IVA0", false, false).EsCorrecto.Should().BeTrue();
        Nuevo().EstablecerFiscal(RegimenIvaProveedor.InversionSujetoPasivo, null, false, false).EsCorrecto.Should().BeTrue();
    }

    [Theory]
    [InlineData("IVA 21%")]
    [InlineData("UN-CODIGO-DEMASIADO-LARGO")]
    public void Rechaza_un_iva_por_defecto_que_no_es_un_codigo(string codigo)
    {
        Nuevo().EstablecerFiscal(RegimenIvaProveedor.General, codigo, false, false).Error.Codigo.Should().Be("proveedor.iva_defecto_invalido");
    }

    [Fact]
    public void Rechaza_un_regimen_inexistente_sin_tocar_lo_que_habia()
    {
        var p = Nuevo();
        p.EstablecerFiscal(RegimenIvaProveedor.Exento, "IVA0", false, true).EsCorrecto.Should().BeTrue();

        var r = p.EstablecerFiscal((RegimenIvaProveedor)42, "IVA21", false, false);

        r.Error.Codigo.Should().Be("proveedor.regimen_iva_invalido");
        p.RegimenIva.Should().Be(RegimenIvaProveedor.Exento);
        p.CodigoIvaDefecto.Should().Be("IVA0");
        p.ExcluirModelo347.Should().BeTrue();
    }

    [Theory]
    [InlineData("ES", "35001", true)]
    [InlineData("ES", "38204", true)]
    [InlineData("ES", "52001", true)]
    [InlineData("ES", "28001", false)]
    [InlineData("", "", false)]
    [InlineData("CH", "", true)]
    [InlineData("gr", "", false)]
    public void Fuera_del_territorio_iva(string pais, string cp, bool fuera)
    {
        PaisesUe.FueraDelTerritorioIva(pais, cp).Should().Be(fuera);
    }
}
