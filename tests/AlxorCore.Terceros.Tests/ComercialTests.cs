using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

public class ComercialTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    private static DatosFichaComercial Datos(
        string? nombre = "Juan Ruiz",
        string? email = null,
        decimal comision = 5m,
        TipoComercial tipo = TipoComercial.Vendedor,
        Guid? responsable = null,
        Guid? proveedor = null,
        string? nif = null,
        string? observaciones = null,
        DevengoComision devengo = DevengoComision.AlFacturar) =>
        new(nombre, nif, tipo, email, Direccion.Vacia, comision, responsable, proveedor, observaciones, Devengo: devengo);

    private static Comercial Nuevo(decimal comision = 5m) => Comercial.Crear(Grupo, Datos(comision: comision), Reloj).Valor;

    [Fact]
    public void Crear_recorta_nombre_y_email_y_queda_activo_como_vendedor()
    {
        var r = Comercial.Crear(Grupo, Datos(nombre: "  Juan Ruiz  ", email: "  juan@demo.es  ", nif: " b12345678 "), Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Nombre.Should().Be("Juan Ruiz");
        r.Valor.Email.Should().Be("juan@demo.es");
        r.Valor.NifFiscal.Should().Be("B12345678");
        r.Valor.ComisionPorcentaje.Should().Be(5m);
        r.Valor.Tipo.Should().Be(TipoComercial.Vendedor);
        r.Valor.Activo.Should().BeTrue();
        r.Valor.FechaBaja.Should().BeNull();
        r.Valor.Comisiones.Should().BeEmpty();
    }

    [Fact]
    public void Crear_deja_email_nulo_si_esta_vacio()
    {
        Comercial.Crear(Grupo, Datos(email: "   "), Reloj).Valor.Email.Should().BeNull();
    }

    [Theory]
    [InlineData("   ")]
    [InlineData(null)]
    public void Crear_falla_si_el_nombre_esta_vacio(string? nombre)
    {
        Comercial.Crear(Grupo, Datos(nombre: nombre), Reloj).Error.Codigo.Should().Be("comercial.nombre_vacio");
    }

    [Fact]
    public void Crear_falla_si_el_nombre_es_demasiado_largo()
    {
        Comercial.Crear(Grupo, Datos(nombre: new string('x', Comercial.LongitudMaximaNombre + 1)), Reloj).Error.Codigo.Should().Be("comercial.nombre_largo");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Crear_falla_si_la_comision_esta_fuera_de_rango(decimal comision)
    {
        Comercial.Crear(Grupo, Datos(comision: comision), Reloj).Error.Codigo.Should().Be("comercial.comision_invalida");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void Crear_admite_los_limites_de_comision(decimal comision)
    {
        Comercial.Crear(Grupo, Datos(comision: comision), Reloj).EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void Crear_falla_con_un_tipo_que_no_existe()
    {
        Comercial.Crear(Grupo, Datos(tipo: (TipoComercial)9), Reloj).Error.Codigo.Should().Be("comercial.tipo_invalido");
    }

    [Fact]
    public void Un_vendedor_de_la_casa_no_puede_tener_ficha_de_acreedor()
    {
        Comercial.Crear(Grupo, Datos(proveedor: Guid.NewGuid()), Reloj).Error.Codigo.Should().Be("comercial.acreedor_sin_agente");
    }

    [Fact]
    public void Un_agente_puede_enlazar_su_ficha_de_acreedor()
    {
        var acreedor = Guid.NewGuid();

        var c = Comercial.Crear(Grupo, Datos(tipo: TipoComercial.Agente, proveedor: acreedor), Reloj).Valor;

        c.Tipo.Should().Be(TipoComercial.Agente);
        c.ProveedorId.Should().Be(acreedor);
    }

    [Fact]
    public void No_puede_ser_su_propio_responsable()
    {
        var c = Nuevo();

        c.Actualizar(Datos(responsable: c.Id), Reloj).Error.Codigo.Should().Be("comercial.responsable_propio");
        c.ResponsableId.Should().BeNull();
    }

    [Fact]
    public void Observaciones_y_nif_tienen_limite()
    {
        Comercial.Crear(Grupo, Datos(observaciones: new string('o', Comercial.LongitudMaximaObservaciones + 1)), Reloj).Error.Codigo
            .Should().Be("comercial.observaciones_largas");
        Comercial.Crear(Grupo, Datos(nif: new string('1', Comercial.LongitudMaximaNif + 1)), Reloj).Error.Codigo.Should().Be("comercial.nif_largo");
    }

    [Fact]
    public void Actualizar_cambia_los_datos_y_si_falla_no_toca_nada()
    {
        var c = Nuevo();
        var jefe = Guid.NewGuid();

        c.Actualizar(Datos(nombre: "Juan R. Ruiz", email: "nuevo@demo.es", comision: 7.5m, responsable: jefe, observaciones: "Zona norte"), Reloj)
            .EsCorrecto.Should().BeTrue();
        c.Nombre.Should().Be("Juan R. Ruiz");
        c.Email.Should().Be("nuevo@demo.es");
        c.ComisionPorcentaje.Should().Be(7.5m);
        c.ResponsableId.Should().Be(jefe);
        c.Observaciones.Should().Be("Zona norte");

        c.Actualizar(Datos(nombre: "Otro", comision: 200m), Reloj).EsFallo.Should().BeTrue();
        c.Nombre.Should().Be("Juan R. Ruiz");
        c.ComisionPorcentaje.Should().Be(7.5m);
    }

    [Fact]
    public void Codigo_se_recorta_a_su_longitud_maxima()
    {
        var c = Nuevo();

        c.EstablecerCodigo("  " + new string('7', Comercial.LongitudMaximaCodigo + 3) + " ");

        c.Codigo.Should().HaveLength(Comercial.LongitudMaximaCodigo);
    }

    [Fact]
    public void Baja_guarda_la_fecha_y_reactivar_la_borra()
    {
        var c = Nuevo();

        c.Desactivar(Reloj);
        c.Activo.Should().BeFalse();
        c.FechaBaja.Should().Be(Reloj.AhoraUtc);

        c.Reactivar(Reloj);
        c.Activo.Should().BeTrue();
        c.FechaBaja.Should().BeNull();
    }

    [Fact]
    public void Comisiones_particulares_validan_ambito_rango_y_repeticion()
    {
        var c = Nuevo();
        var cliente = Guid.NewGuid();

        c.EstablecerComisiones([new DatosComisionComercial(null, null, 3m)], Reloj).Error.Codigo.Should().Be("comercial.comision_sin_ambito");
        c.EstablecerComisiones([new DatosComisionComercial(cliente, null, 120m)], Reloj).Error.Codigo.Should().Be("comercial.comision_invalida");
        c.EstablecerComisiones([new DatosComisionComercial(cliente, null, 3m), new DatosComisionComercial(cliente, null, 4m)], Reloj).Error.Codigo
            .Should().Be("comercial.comision_repetida");
        c.Comisiones.Should().BeEmpty();
    }

    [Fact]
    public void Comisiones_particulares_se_sustituyen_y_redondean_a_dos_decimales()
    {
        var c = Nuevo();
        var cliente = Guid.NewGuid();
        var familia = Guid.NewGuid();

        c.EstablecerComisiones([new DatosComisionComercial(cliente, null, 3.456m), new DatosComisionComercial(null, familia, 8m)], Reloj).EsCorrecto.Should().BeTrue();
        c.Comisiones.Should().HaveCount(2);
        c.Comisiones[0].Porcentaje.Should().Be(3.46m);

        c.EstablecerComisiones([new DatosComisionComercial(cliente, familia, 1m)], Reloj).EsCorrecto.Should().BeTrue();
        c.Comisiones.Should().ContainSingle().Which.FamiliaId.Should().Be(familia);
    }

    [Fact]
    public void Demasiadas_comisiones_particulares_se_rechazan()
    {
        var lista = Enumerable.Range(0, Comercial.MaximoComisiones + 1).Select(_ => new DatosComisionComercial(Guid.NewGuid(), null, 1m)).ToList();

        Nuevo().EstablecerComisiones(lista, Reloj).Error.Codigo.Should().Be("comercial.demasiadas_comisiones");
    }

    [Fact]
    public void Sin_reglas_aplica_la_comision_general()
    {
        Nuevo(4m).ComisionPara(Guid.NewGuid(), [Guid.NewGuid()]).Should().Be(new ComisionAplicable(4m, OrigenComision.General));
    }

    [Fact]
    public void Gana_la_regla_mas_concreta_cliente_y_familia_luego_cliente_luego_familia()
    {
        var c = Nuevo(4m);
        var cliente = Guid.NewGuid();
        var otroCliente = Guid.NewGuid();
        var familia = Guid.NewGuid();
        var otraFamilia = Guid.NewGuid();
        c.EstablecerComisiones(
        [
            new DatosComisionComercial(null, familia, 6m),
            new DatosComisionComercial(cliente, null, 2m),
            new DatosComisionComercial(cliente, familia, 9m),
        ], Reloj).EsCorrecto.Should().BeTrue();

        c.ComisionPara(cliente, [familia]).Should().Be(new ComisionAplicable(9m, OrigenComision.ClienteYFamilia));
        c.ComisionPara(cliente, [otraFamilia]).Should().Be(new ComisionAplicable(2m, OrigenComision.Cliente));
        c.ComisionPara(cliente, []).Should().Be(new ComisionAplicable(2m, OrigenComision.Cliente));
        c.ComisionPara(otroCliente, [familia]).Should().Be(new ComisionAplicable(6m, OrigenComision.Familia));
        c.ComisionPara(otroCliente, [otraFamilia]).Should().Be(new ComisionAplicable(4m, OrigenComision.General));
        c.ComisionPara(null, [familia]).Should().Be(new ComisionAplicable(6m, OrigenComision.Familia));
    }

    [Fact]
    public void La_comision_del_articulo_sustituye_a_la_general_pero_no_a_lo_pactado_con_el_comercial()
    {
        var c = Nuevo(4m);
        var (cliente, familia) = (Guid.NewGuid(), Guid.NewGuid());
        c.EstablecerComisiones([new DatosComisionComercial(null, familia, 6m), new DatosComisionComercial(cliente, null, 2m)], Reloj).EsCorrecto.Should().BeTrue();

        c.ComisionPara(null, [], 1.5m).Should().Be(new ComisionAplicable(1.5m, OrigenComision.Articulo));
        c.ComisionPara(null, [Guid.NewGuid()], 0m).Should().Be(new ComisionAplicable(0m, OrigenComision.Articulo));
        c.ComisionPara(null, [familia], 1.5m).Origen.Should().Be(OrigenComision.Familia);
        c.ComisionPara(cliente, [], 1.5m).Origen.Should().Be(OrigenComision.Cliente);
    }

    [Fact]
    public void La_regla_de_una_familia_vale_para_sus_subfamilias_y_gana_la_mas_cercana()
    {
        var c = Nuevo(4m);
        var raiz = Guid.NewGuid();
        var intermedia = Guid.NewGuid();
        var hoja = Guid.NewGuid();
        c.EstablecerComisiones([new DatosComisionComercial(null, raiz, 3m), new DatosComisionComercial(null, intermedia, 7m)], Reloj).EsCorrecto.Should().BeTrue();

        c.ComisionPara(null, [hoja, intermedia, raiz]).Porcentaje.Should().Be(7m);
        c.ComisionPara(null, [hoja, Guid.NewGuid(), raiz]).Porcentaje.Should().Be(3m);
    }

    [Fact]
    public void Quitar_las_comisiones_de_un_cliente_deja_las_demas()
    {
        var c = Nuevo();
        var cliente = Guid.NewGuid();
        var familia = Guid.NewGuid();
        c.EstablecerComisiones(
        [
            new DatosComisionComercial(cliente, null, 2m),
            new DatosComisionComercial(cliente, familia, 3m),
            new DatosComisionComercial(null, familia, 4m),
        ], Reloj);

        c.QuitarComisionesDeCliente(cliente, Reloj).Should().BeTrue();
        c.Comisiones.Should().ContainSingle().Which.ClienteId.Should().BeNull();
        c.QuitarComisionesDeCliente(cliente, Reloj).Should().BeFalse();
    }

    [Fact]
    public void Cambiar_identidad_toma_nombre_y_nif_del_sujeto()
    {
        var c = Nuevo();

        c.CambiarIdentidad("  Ruiz Agentes SL ", "b99999999", Reloj);
        c.Nombre.Should().Be("Ruiz Agentes SL");
        c.NifFiscal.Should().Be("B99999999");

        c.CambiarIdentidad("  ", null, Reloj);
        c.Nombre.Should().Be("Ruiz Agentes SL");
    }

    [Fact]
    public void Gana_la_comision_al_facturar_salvo_que_se_diga_al_cobrar()
    {
        Nuevo().Devengo.Should().Be(DevengoComision.AlFacturar);

        var c = Nuevo();
        c.Actualizar(Datos(devengo: DevengoComision.AlCobrar), Reloj).EsCorrecto.Should().BeTrue();
        c.Devengo.Should().Be(DevengoComision.AlCobrar);
    }

    [Fact]
    public void Rechaza_un_devengo_desconocido()
    {
        Comercial.Crear(Grupo, Datos(devengo: (DevengoComision)9), Reloj).Error.Codigo.Should().Be("comercial.devengo_invalido");
    }
}
