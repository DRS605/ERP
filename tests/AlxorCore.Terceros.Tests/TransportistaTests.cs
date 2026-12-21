using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

public class TransportistaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    private static DatosFichaTransportista Datos(
        string? nombre = "Transportes Benicarló SL",
        string? nif = null,
        TipoTransportista tipo = TipoTransportista.Carretera,
        string? telefono = null,
        string? email = null,
        string? autorizacion = null,
        Guid? proveedor = null,
        string? observaciones = null,
        Direccion? direccion = null) =>
        new(nombre, nif, tipo, telefono, email, direccion ?? Direccion.Vacia, autorizacion, proveedor, observaciones);

    private static Transportista Nuevo(TipoTransportista tipo = TipoTransportista.Carretera) => Transportista.Crear(Grupo, Datos(tipo: tipo), Reloj).Valor;

    private static DatosVehiculo Vehiculo(string? matricula, TipoVehiculo tipo = TipoVehiculo.Rigido, int? tara = null, int? mma = null, Guid? id = null,
        bool refrigerado = false, bool activo = true, string? marca = null) =>
        new(id, matricula, tipo, marca, tara, mma, refrigerado, activo);

    private static DatosConductor Conductor(string? nombre, string? documento = null, Guid? id = null, string? permiso = null, bool activo = true) =>
        new(id, nombre, documento, null, permiso, activo);

    [Fact]
    public void Crear_recorta_normaliza_y_queda_activo_por_carretera()
    {
        var r = Transportista.Crear(Grupo, Datos("  SEUR  ", nif: " b-1234.5678 ", telefono: " 900 100 200 ", email: " trafico@seur.es ", autorizacion: " mdp-12345 ", observaciones: "  Recoge antes de las 12  "), Reloj);

        r.EsCorrecto.Should().BeTrue();
        var t = r.Valor;
        t.Nombre.Should().Be("SEUR");
        t.NifFiscal.Should().Be("B12345678");
        t.Telefono.Should().Be("900 100 200");
        t.Email.Should().Be("trafico@seur.es");
        t.Autorizacion.Should().Be("MDP-12345");
        t.Observaciones.Should().Be("Recoge antes de las 12");
        t.Tipo.Should().Be(TipoTransportista.Carretera);
        t.Activo.Should().BeTrue();
        t.FechaBaja.Should().BeNull();
        t.Codigo.Should().BeNull();
        t.Vehiculos.Should().BeEmpty();
        t.Conductores.Should().BeEmpty();
    }

    [Fact]
    public void Crear_deja_los_opcionales_nulos_si_llegan_vacios()
    {
        var t = Transportista.Crear(Grupo, Datos("MRW", nif: "  ", telefono: " ", email: " ", autorizacion: " ", observaciones: " "), Reloj).Valor;

        t.NifFiscal.Should().BeNull();
        t.Telefono.Should().BeNull();
        t.Email.Should().BeNull();
        t.Autorizacion.Should().BeNull();
        t.Observaciones.Should().BeNull();
        t.Direccion.Should().Be(Direccion.Vacia);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData(null)]
    public void Crear_exige_nombre(string? nombre)
    {
        Transportista.Crear(Grupo, Datos(nombre), Reloj).Error.Codigo.Should().Be("transportista.nombre_vacio");
    }

    [Fact]
    public void Rechaza_textos_demasiado_largos_y_email_sin_arroba()
    {
        Transportista.Crear(Grupo, Datos(new string('a', 151)), Reloj).Error.Codigo.Should().Be("transportista.nombre_largo");
        Transportista.Crear(Grupo, Datos(nif: new string('1', 26)), Reloj).Error.Codigo.Should().Be("transportista.nif_largo");
        Transportista.Crear(Grupo, Datos(telefono: new string('9', 31)), Reloj).Error.Codigo.Should().Be("transportista.telefono_largo");
        Transportista.Crear(Grupo, Datos(email: "trafico.seur.es"), Reloj).Error.Codigo.Should().Be("transportista.email_invalido");
        Transportista.Crear(Grupo, Datos(autorizacion: new string('A', 31)), Reloj).Error.Codigo.Should().Be("transportista.autorizacion_larga");
        Transportista.Crear(Grupo, Datos(observaciones: new string('x', 2001)), Reloj).Error.Codigo.Should().Be("transportista.observaciones_largas");
        Transportista.Crear(Grupo, Datos(tipo: (TipoTransportista)9), Reloj).Error.Codigo.Should().Be("transportista.tipo_invalido");
    }

    [Fact]
    public void Con_medios_propios_no_admite_ficha_de_acreedor()
    {
        var acreedor = Guid.NewGuid();

        Transportista.Crear(Grupo, Datos(tipo: TipoTransportista.Propio, proveedor: acreedor), Reloj).Error.Codigo.Should().Be("transportista.acreedor_propio");
        Transportista.Crear(Grupo, Datos(tipo: TipoTransportista.Agencia, proveedor: acreedor), Reloj).Valor.ProveedorId.Should().Be(acreedor);
        Transportista.Crear(Grupo, Datos(tipo: TipoTransportista.Propio, proveedor: Guid.Empty), Reloj).Valor.ProveedorId.Should().BeNull();
    }

    [Fact]
    public void Actualizar_invalido_no_cambia_nada()
    {
        var t = Transportista.Crear(Grupo, Datos("MRW", telefono: "600123123"), Reloj).Valor;

        var r = t.Actualizar(Datos("MRW Express", telefono: "700", email: "mal"), Reloj);

        r.EsFallo.Should().BeTrue();
        t.Nombre.Should().Be("MRW");
        t.Telefono.Should().Be("600123123");
    }

    [Fact]
    public void Actualizar_fija_clase_domicilio_y_acreedor()
    {
        var t = Nuevo();
        var acreedor = Guid.NewGuid();
        var domicilio = Direccion.Crear("Polígono El Collet, 4", "12580", "Benicarló", "Castellón");

        t.Actualizar(Datos("TBA", tipo: TipoTransportista.Agencia, proveedor: acreedor, direccion: domicilio), Reloj).EsCorrecto.Should().BeTrue();

        t.Tipo.Should().Be(TipoTransportista.Agencia);
        t.ProveedorId.Should().Be(acreedor);
        t.Direccion.Poblacion.Should().Be("Benicarló");
    }

    [Theory]
    [InlineData(" seur ", "SEUR")]
    [InlineData("  ", null)]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "ABCDEFGHIJKLMNOPQRST")]
    public void El_codigo_va_en_mayusculas_y_recortado(string codigo, string? esperado)
    {
        var t = Nuevo();

        t.EstablecerCodigo(codigo);

        t.Codigo.Should().Be(esperado);
    }

    [Fact]
    public void Baja_y_reactivacion_guardan_la_fecha()
    {
        var t = Nuevo();

        t.Desactivar(Reloj);
        t.Activo.Should().BeFalse();
        t.FechaBaja.Should().Be(Reloj.AhoraUtc);

        t.Reactivar(Reloj);
        t.Activo.Should().BeTrue();
        t.FechaBaja.Should().BeNull();
    }

    [Fact]
    public void Vehiculos_normalizan_matricula_y_calculan_carga_util()
    {
        var t = Nuevo();

        var r = t.EstablecerVehiculos([
            Vehiculo(" 1234-bcd ", TipoVehiculo.Tractora, marca: "  Volvo FH 500 "),
            Vehiculo("r 5678 bbb", TipoVehiculo.Semirremolque, tara: 7_500, mma: 34_000, refrigerado: true),
        ], Reloj);

        r.EsCorrecto.Should().BeTrue();
        t.Vehiculos.Should().HaveCount(2);
        t.Vehiculos[0].Matricula.Should().Be("1234BCD");
        t.Vehiculos[0].MarcaModelo.Should().Be("Volvo FH 500");
        t.Vehiculos[0].CargaUtilKg.Should().BeNull();
        t.Vehiculos[1].Matricula.Should().Be("R5678BBB");
        t.Vehiculos[1].CargaUtilKg.Should().Be(26_500);
        t.Vehiculos[1].Refrigerado.Should().BeTrue();
    }

    [Fact]
    public void La_descripcion_del_vehiculo_dice_su_clase_modelo_y_frigorifico_una_sola_vez()
    {
        var t = Nuevo();
        t.EstablecerVehiculos([
            Vehiculo("4521KBD", TipoVehiculo.Tractora, marca: "Volvo FH 500"),
            Vehiculo("R1837BCF", TipoVehiculo.Semirremolque, refrigerado: true, marca: "Schmitz SKO"),
            Vehiculo("R1838BCF", TipoVehiculo.Semirremolque, refrigerado: true, marca: "Lamberet SR2 Frigorífico"),
            Vehiculo("7310JHL", TipoVehiculo.Rigido),
        ], Reloj).EsCorrecto.Should().BeTrue();

        t.Vehiculos.Select(TiposVehiculo.Describir).Should().Equal(
            "Cabeza tractora · Volvo FH 500",
            "Semirremolque · Schmitz SKO · frigorífico",
            "Semirremolque · Lamberet SR2 Frigorífico",
            "Camión rígido");
    }

    [Theory]
    [InlineData(null, "transportista.vehiculo_sin_matricula")]
    [InlineData(" - ", "transportista.vehiculo_sin_matricula")]
    [InlineData("AB1", "transportista.matricula_invalida")]
    [InlineData("ABCDEF", "transportista.matricula_invalida")]
    [InlineData("1234567890ABC", "transportista.matricula_invalida")]
    public void Vehiculo_con_matricula_mala_se_rechaza(string? matricula, string codigo)
    {
        Nuevo().EstablecerVehiculos([Vehiculo(matricula)], Reloj).Error.Codigo.Should().Be(codigo);
    }

    [Fact]
    public void Vehiculos_rechazan_repetidos_pesos_y_clases_incoherentes()
    {
        var t = Nuevo();

        t.EstablecerVehiculos([Vehiculo("1234BCD"), Vehiculo("1234 bcd")], Reloj).Error.Codigo.Should().Be("transportista.matricula_repetida");
        t.EstablecerVehiculos([Vehiculo("1234BCD", tara: -1)], Reloj).Error.Codigo.Should().Be("transportista.vehiculo_peso_invalido");
        t.EstablecerVehiculos([Vehiculo("1234BCD", mma: 100_001)], Reloj).Error.Codigo.Should().Be("transportista.vehiculo_peso_invalido");
        t.EstablecerVehiculos([Vehiculo("1234BCD", tara: 8_000, mma: 7_000)], Reloj).Error.Codigo.Should().Be("transportista.vehiculo_mma_menor");
        t.EstablecerVehiculos([Vehiculo("1234BCD", (TipoVehiculo)0)], Reloj).Error.Codigo.Should().Be("transportista.vehiculo_tipo_invalido");
        t.EstablecerVehiculos([Vehiculo("1234BCD", marca: new string('m', 81))], Reloj).Error.Codigo.Should().Be("transportista.vehiculo_marca_larga");
        t.EstablecerVehiculos(Enumerable.Range(0, 201).Select(i => Vehiculo($"{i:0000}BCD")).ToList(), Reloj).Error.Codigo.Should().Be("transportista.demasiados_vehiculos");
        t.Vehiculos.Should().BeEmpty();
    }

    [Fact]
    public void Vehiculos_conservan_el_id_de_los_que_ya_estaban_y_quitan_los_que_no_llegan()
    {
        var t = Nuevo();
        t.EstablecerVehiculos([Vehiculo("1234BCD"), Vehiculo("5678BBB")], Reloj);
        var primero = t.Vehiculos[0].Id;

        var r = t.EstablecerVehiculos([Vehiculo("1234BCD", TipoVehiculo.Tractora, id: primero, activo: false), Vehiculo("9999CCC")], Reloj);

        r.EsCorrecto.Should().BeTrue();
        t.Vehiculos.Should().HaveCount(2);
        t.Vehiculos[0].Id.Should().Be(primero);
        t.Vehiculos[0].Tipo.Should().Be(TipoVehiculo.Tractora);
        t.Vehiculos[0].Activo.Should().BeFalse();
        t.Vehiculos.Select(v => v.Matricula).Should().BeEquivalentTo("1234BCD", "9999CCC");

        t.EstablecerVehiculos(null, Reloj).EsCorrecto.Should().BeTrue();
        t.Vehiculos.Should().BeEmpty();
    }

    [Fact]
    public void Conductores_validan_dni_y_nie_y_guardan_otros_documentos_tal_cual()
    {
        var t = Nuevo();

        var r = t.EstablecerConductores([
            Conductor("  Pepe Roca  ", "12345678-z", permiso: " c+e, cap "),
            Conductor("Ion Popescu", "x1234567l"),
            Conductor("Marek Nowak", " ab 123456 "),
            Conductor("Sin papeles"),
        ], Reloj);

        r.EsCorrecto.Should().BeTrue();
        t.Conductores[0].Nombre.Should().Be("Pepe Roca");
        t.Conductores[0].Documento.Should().Be("12345678Z");
        t.Conductores[0].Permiso.Should().Be("C+E, CAP");
        t.Conductores[1].Documento.Should().Be("X1234567L");
        t.Conductores[2].Documento.Should().Be("AB 123456");
        t.Conductores[3].Documento.Should().BeNull();
    }

    [Fact]
    public void Conductores_rechazan_nombre_vacio_letra_mala_y_documento_repetido()
    {
        var t = Nuevo();

        t.EstablecerConductores([Conductor(" ")], Reloj).Error.Codigo.Should().Be("transportista.conductor_sin_nombre");
        t.EstablecerConductores([Conductor("Pepe", "12345678A")], Reloj).Error.Codigo.Should().Be("transportista.conductor_documento_invalido");
        t.EstablecerConductores([Conductor("Pepe", "12345678Z"), Conductor("José", "12345678 z")], Reloj).Error.Codigo.Should().Be("transportista.conductor_repetido");
        t.EstablecerConductores([Conductor(new string('n', 121))], Reloj).Error.Codigo.Should().Be("transportista.conductor_nombre_largo");
        t.EstablecerConductores([Conductor("Pepe", new string('P', 21))], Reloj).Error.Codigo.Should().Be("transportista.conductor_documento_largo");
        t.EstablecerConductores([Conductor("Pepe", permiso: new string('C', 21))], Reloj).Error.Codigo.Should().Be("transportista.conductor_permiso_largo");
        t.Conductores.Should().BeEmpty();
    }

    [Fact]
    public void Conductores_conservan_el_id_al_editar()
    {
        var t = Nuevo();
        t.EstablecerConductores([Conductor("Pepe Roca", "12345678Z")], Reloj);
        var id = t.Conductores[0].Id;

        t.EstablecerConductores([Conductor("José Roca", "12345678Z", id: id, activo: false)], Reloj).EsCorrecto.Should().BeTrue();

        t.Conductores.Should().ContainSingle();
        t.Conductores[0].Id.Should().Be(id);
        t.Conductores[0].Nombre.Should().Be("José Roca");
        t.Conductores[0].Activo.Should().BeFalse();
    }

    [Fact]
    public void Es_rol_de_sujeto_y_toma_su_identidad()
    {
        var t = Nuevo();
        var sujeto = Guid.NewGuid();

        t.VincularSujeto(sujeto);
        t.CambiarIdentidad("  Transportes Benicarló, S.L.  ", " b12345674 ", Reloj);

        t.SujetoId.Should().Be(sujeto);
        t.Nombre.Should().Be("Transportes Benicarló, S.L.");
        t.NifFiscal.Should().Be("B12345674");

        t.VincularSujeto(Guid.Empty);
        t.SujetoId.Should().BeNull();
    }
}
