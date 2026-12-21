using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

public class AgricultorTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    private static Agricultor Crear(string nombre = "Finca El Olivar", decimal irpf = 2m) =>
        Agricultor.Crear(Grupo, nombre, "12345678Z", "socio@demo.es", Direccion.Vacia, irpf, Reloj).Valor;

    [Fact]
    public void Crear_recorta_nombre_y_queda_activo()
    {
        var r = Agricultor.Crear(Grupo, "  Finca El Olivar  ", " 12345678Z ", "  socio@demo.es ", Direccion.Vacia, 2m, Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Nombre.Should().Be("Finca El Olivar");
        r.Valor.NifFiscal.Should().Be("12345678Z");
        r.Valor.Email.Should().Be("socio@demo.es");
        r.Valor.PorcentajeIrpfDefecto.Should().Be(2m);
        r.Valor.Activo.Should().BeTrue();
        r.Valor.EsSocio.Should().BeFalse();
    }

    [Fact]
    public void Crear_falla_si_el_nombre_esta_vacio()
    {
        Agricultor.Crear(Grupo, "   ", null, null, Direccion.Vacia, 0m, Reloj).EsFallo.Should().BeTrue();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(61)]
    public void Crear_falla_si_el_irpf_esta_fuera_de_rango(decimal irpf)
    {
        Agricultor.Crear(Grupo, "Finca", null, null, Direccion.Vacia, irpf, Reloj).EsFallo.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(60)]
    public void Crear_admite_los_limites_de_irpf(decimal irpf)
    {
        Agricultor.Crear(Grupo, "Finca", null, null, Direccion.Vacia, irpf, Reloj).EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void EstablecerSocio_fija_numero_cuando_es_socio()
    {
        var a = Crear();

        a.EstablecerSocio(true, "  S-0007 ");

        a.EsSocio.Should().BeTrue();
        a.NumeroSocio.Should().Be("S-0007");
    }

    [Fact]
    public void EstablecerSocio_limpia_numero_cuando_no_es_socio()
    {
        var a = Crear();
        a.EstablecerSocio(true, "S-0007");

        a.EstablecerSocio(false, "S-0007");

        a.EsSocio.Should().BeFalse();
        a.NumeroSocio.Should().BeNull();
    }

    [Fact]
    public void EstablecerCodigo_normaliza_a_digitos_sin_ceros()
    {
        var a = Crear();

        a.EstablecerCodigo("0042");

        a.Codigo.Should().Be("42");
    }

    [Fact]
    public void EstablecerFechaAlta_y_actividad_se_guardan()
    {
        var a = Crear();
        var actividad = Guid.NewGuid();
        var fecha = new DateOnly(2024, 3, 1);

        a.EstablecerFechaAlta(fecha);
        a.EstablecerActividad(actividad);
        a.EstablecerActividad(Guid.Empty);

        a.FechaAlta.Should().Be(fecha);
        a.ActividadNegocioId.Should().BeNull();
    }

    [Fact]
    public void Actualizar_cambia_datos()
    {
        var a = Crear();

        var r = a.Actualizar("Finca Nueva", "87654321X", "nuevo@demo.es", Direccion.Vacia, 1m, Reloj);

        r.EsCorrecto.Should().BeTrue();
        a.Nombre.Should().Be("Finca Nueva");
        a.NifFiscal.Should().Be("87654321X");
        a.PorcentajeIrpfDefecto.Should().Be(1m);
    }

    [Fact]
    public void Actualizar_falla_si_el_irpf_es_invalido()
    {
        var a = Crear();

        a.Actualizar("Finca", null, null, Direccion.Vacia, 150m, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Desactivar_marca_inactivo_con_fecha_y_reactivar_la_quita()
    {
        var a = Crear();

        a.Desactivar(Reloj);

        a.Activo.Should().BeFalse();
        a.FechaBaja.Should().Be(Reloj.AhoraUtc);

        a.Reactivar(Reloj);

        a.Activo.Should().BeTrue();
        a.FechaBaja.Should().BeNull();
    }

    [Fact]
    public void Un_agricultor_nuevo_esta_en_el_reagp_con_la_compensacion_agricola()
    {
        var a = Crear();

        a.Regimen.Should().Be(RegimenAgricultor.Reagp);
        a.CodigoImpuesto.Should().Be("REAGP12");
        a.RegimenDeCompra.Should().Be(RegimenIvaProveedor.Agricultura);
    }

    [Fact]
    public void Con_retencion_y_sin_clave_se_declara_como_agricola_o_ganadera()
    {
        var a = Crear(irpf: 2m);

        a.EstablecerFiscal(RegimenAgricultor.Reagp, null, null, null).EsCorrecto.Should().BeTrue();

        a.ClaveRetencion.Should().Be("H01");
    }

    [Fact]
    public void Sin_retencion_no_lleva_clave()
    {
        var a = Crear(irpf: 0m);

        a.EstablecerFiscal(RegimenAgricultor.Reagp, null, null, null).EsCorrecto.Should().BeTrue();

        a.ClaveRetencion.Should().BeNull();
    }

    [Theory]
    [InlineData("h02", "H02")]
    [InlineData("H03", "H03")]
    [InlineData("H04", "H04")]
    public void Admite_las_claves_agrarias(string clave, string esperada)
    {
        var a = Crear();

        a.EstablecerFiscal(RegimenAgricultor.Reagp, "REAGP105", clave, null).EsCorrecto.Should().BeTrue();

        a.ClaveRetencion.Should().Be(esperada);
        a.CodigoImpuesto.Should().Be("REAGP105");
    }

    [Theory]
    [InlineData("G01")]
    [InlineData("ARR")]
    [InlineData("X99")]
    public void Rechaza_una_clave_que_no_es_agraria(string clave)
    {
        var r = Crear().EstablecerFiscal(RegimenAgricultor.Reagp, null, clave, null);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("agricultor.clave_retencion");
    }

    [Theory]
    [InlineData("B12345674")]
    [InlineData("F46000001")]
    [InlineData("V12345678")]
    [InlineData("ESA12345674")]
    public void Una_sociedad_cooperativa_o_sat_no_puede_estar_en_el_reagp(string nif)
    {
        var a = Agricultor.Crear(Grupo, "Agraria SL", nif, null, Direccion.Vacia, 0m, Reloj).Valor;

        var r = a.EstablecerFiscal(RegimenAgricultor.Reagp, null, null, null);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("agricultor.reagp_excluido");
        a.EstablecerFiscal(RegimenAgricultor.General, null, null, null).EsCorrecto.Should().BeTrue();
        a.CodigoImpuesto.Should().Be("IVA4");
        a.RegimenDeCompra.Should().Be(RegimenIvaProveedor.General);
    }

    [Theory]
    [InlineData("ES", "35001")]
    [InlineData("ES", "51001")]
    [InlineData("PT", "1000-001")]
    public void El_reagp_es_de_la_peninsula_y_baleares(string pais, string cp)
    {
        var a = Agricultor.Crear(Grupo, "Finca", "12345678Z", null, Direccion.Crear("Camino", cp, "Pueblo", "Provincia", pais), 0m, Reloj).Valor;

        var r = a.EstablecerFiscal(RegimenAgricultor.Reagp, null, null, null);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("agricultor.reagp_territorio");
    }

    [Fact]
    public void Un_agricultor_de_baleares_puede_estar_en_el_reagp()
    {
        var a = Agricultor.Crear(Grupo, "Finca", "12345678Z", null, Direccion.Crear("Camino", "07001", "Palma", "Illes Balears", "ES"), 0m, Reloj).Valor;

        a.EstablecerFiscal(RegimenAgricultor.Reagp, null, null, null).EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void Al_cambiar_de_regimen_sin_impuesto_se_propone_el_del_nuevo_y_sin_cambiarlo_se_conserva()
    {
        var a = Crear();
        a.EstablecerFiscal(RegimenAgricultor.Reagp, "REAGP105", null, null);

        a.EstablecerFiscal(RegimenAgricultor.Reagp, null, null, null);
        a.CodigoImpuesto.Should().Be("REAGP105");

        a.EstablecerFiscal(RegimenAgricultor.General, " iva 10 ", null, new DateOnly(2026, 1, 1));
        a.CodigoImpuesto.Should().Be("IVA10");
        a.AutofacturacionDesde.Should().Be(new DateOnly(2026, 1, 1));

        a.EstablecerFiscal(RegimenAgricultor.Reagp, null, null, null);
        a.CodigoImpuesto.Should().Be("REAGP12");
    }

    [Fact]
    public void Rechaza_un_impuesto_mal_escrito_y_un_regimen_desconocido()
    {
        var a = Crear();

        a.EstablecerFiscal(RegimenAgricultor.Reagp, "REAGP 12%", null, null).Error.Codigo.Should().Be("agricultor.impuesto_invalido");
        a.EstablecerFiscal((RegimenAgricultor)9, null, null, null).Error.Codigo.Should().Be("agricultor.regimen_invalido");
    }

    [Fact]
    public void La_baja_como_socio_no_puede_ser_anterior_al_alta()
    {
        var a = Crear();
        a.EstablecerFechaAlta(new DateOnly(2020, 5, 1));

        a.EstablecerBajaSocio(new DateOnly(2019, 1, 1)).Error.Codigo.Should().Be("agricultor.baja_socio_anterior");
        a.EstablecerBajaSocio(new DateOnly(2025, 12, 31)).EsCorrecto.Should().BeTrue();
        a.FechaBajaSocio.Should().Be(new DateOnly(2025, 12, 31));
    }

    [Fact]
    public void Las_notas_se_recortan_y_tienen_limite()
    {
        var a = Crear();

        a.EstablecerObservaciones("  Entrega en el almacén de Carlet.  ").EsCorrecto.Should().BeTrue();
        a.Observaciones.Should().Be("Entrega en el almacén de Carlet.");
        a.EstablecerObservaciones(new string('x', Agricultor.LongitudMaximaObservaciones + 1)).Error.Codigo.Should().Be("agricultor.observaciones_largas");
        a.EstablecerObservaciones("   ").EsCorrecto.Should().BeTrue();
        a.Observaciones.Should().BeNull();
    }

    [Fact]
    public void Vincular_proveedor_vacio_lo_suelta()
    {
        var a = Crear();
        var proveedor = Guid.NewGuid();

        a.VincularProveedor(proveedor);
        a.ProveedorId.Should().Be(proveedor);

        a.VincularProveedor(Guid.Empty);
        a.ProveedorId.Should().BeNull();
    }

    [Theory]
    [InlineData("H04", 1)]
    [InlineData("H01", 2)]
    [InlineData("H02", 1)]
    [InlineData("H03", 2)]
    [InlineData(null, 0)]
    public void Propone_el_porcentaje_de_cada_clave_agraria(string? clave, decimal porcentaje)
    {
        FiscalAgricultor.PorcentajePropuesto(clave).Should().Be(porcentaje);
    }

    [Theory]
    [InlineData("12345678Z", false)]
    [InlineData("X1234567L", false)]
    [InlineData("E12345678", false)]
    [InlineData("J12345678", false)]
    [InlineData("A12345674", true)]
    [InlineData("D12345678", true)]
    [InlineData(null, false)]
    public void Sabe_que_nif_quedan_fuera_del_reagp(string? nif, bool excluido)
    {
        FiscalAgricultor.ExcluidoDelReagp(nif).Should().Be(excluido);
    }
}

public class ProveedorDeAgricultorTests
{
    private static readonly IReloj Reloj = new RelojFijo();

    [Fact]
    public void Lleva_la_parte_fiscal_del_agricultor_y_quita_el_criterio_de_caja_fuera_del_general()
    {
        var p = Proveedor.Crear(Guid.NewGuid(), "Joaquín Pérez", "11111111H", null, Direccion.Vacia, 0m, FormaPago.NoIndicada, Reloj).Valor;
        p.EstablecerFiscal(RegimenIvaProveedor.General, "IVA10", criterioCaja: true, excluirModelo347: true);

        p.AplicarFiscalDeAgricultor(RegimenIvaProveedor.Agricultura, "REAGP12", 2m, "H01", Reloj).EsCorrecto.Should().BeTrue();

        p.RegimenIva.Should().Be(RegimenIvaProveedor.Agricultura);
        p.CodigoIvaDefecto.Should().Be("REAGP12");
        p.PorcentajeIrpfDefecto.Should().Be(2m);
        p.ClaveRetencion.Should().Be("H01");
        p.CriterioCaja.Should().BeFalse();
        p.ExcluirModelo347.Should().BeTrue();
    }

    [Fact]
    public void Rechaza_un_irpf_fuera_de_rango()
    {
        var p = Proveedor.Crear(Guid.NewGuid(), "Joaquín Pérez", "11111111H", null, Direccion.Vacia, 0m, FormaPago.NoIndicada, Reloj).Valor;

        p.AplicarFiscalDeAgricultor(RegimenIvaProveedor.Agricultura, "REAGP12", 70m, "H01", Reloj).Error.Codigo.Should().Be("proveedor.irpf_invalido");
    }

    [Fact]
    public void Toma_el_domicilio_del_agricultor_si_no_tiene_ninguno()
    {
        var p = Proveedor.Crear(Guid.NewGuid(), "Joaquín Pérez", "11111111H", null, Direccion.Vacia, 0m, FormaPago.NoIndicada, Reloj).Valor;
        var domicilio = Direccion.Crear("Camí de la Mar, 4", "46470", "Catarroja", "Valencia");

        p.CompletarDomicilioDeAgricultor(domicilio, Reloj).Should().BeTrue();

        p.Direccion.Should().Be(domicilio);
    }

    [Fact]
    public void No_pisa_el_domicilio_que_ya_tiene_ni_lo_vacia()
    {
        var propio = Direccion.Crear("Av. del Puerto, 1", "46021", "Valencia", "Valencia");
        var conDomicilio = Proveedor.Crear(Guid.NewGuid(), "Joaquín Pérez", "11111111H", null, propio, 0m, FormaPago.NoIndicada, Reloj).Valor;
        var sinDomicilio = Proveedor.Crear(Guid.NewGuid(), "Joaquín Pérez", "11111111H", null, Direccion.Vacia, 0m, FormaPago.NoIndicada, Reloj).Valor;

        conDomicilio.CompletarDomicilioDeAgricultor(Direccion.Crear("Camí de la Mar, 4", "46470", "Catarroja", "Valencia"), Reloj).Should().BeFalse();
        sinDomicilio.CompletarDomicilioDeAgricultor(Direccion.Crear("", "46470", "", "Valencia"), Reloj).Should().BeFalse();

        conDomicilio.Direccion.Should().Be(propio);
        sinDomicilio.Direccion.Should().Be(Direccion.Vacia);
    }
}
