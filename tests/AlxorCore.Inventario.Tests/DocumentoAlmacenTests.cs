using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Inventario.Tests;

/// <summary>AL3: entradas, salidas, regularizaciones y consumos con documento, y sus motivos.</summary>
public class DocumentoAlmacenTests
{
    private sealed class RelojFijo : IReloj
    {
        public DateTimeOffset AhoraUtc { get; set; } = new(2027, 3, 10, 9, 0, 0, TimeSpan.Zero);
    }

    private static readonly DateOnly Hoy = new(2027, 3, 10);
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Almacen = Guid.NewGuid();
    private static readonly Guid Ana = Guid.NewGuid();

    private readonly RelojFijo _reloj = new();

    private static CabeceraDocumentoAlmacen Cabecera(DateOnly? fecha = null, string? persona = null) => new(Almacen, fecha ?? Hoy, Guid.NewGuid(), " Merma ", ProveedorId: Guid.NewGuid(),
        Referencia: "  ", Persona: persona, CentroCosteId: Guid.NewGuid(), ProyectoId: Guid.NewGuid());

    private static DatosLineaAlmacen Linea(decimal cantidad = 2m, string? lote = null, Guid? producto = null, decimal? coste = null) =>
        new(producto ?? Guid.NewGuid(), "Tomate", "TOM", "kg", cantidad, Lote: lote, CosteUnitario: coste);

    private DocumentoAlmacen Nuevo(TipoDocumentoAlmacen tipo = TipoDocumentoAlmacen.Salida, params DatosLineaAlmacen[] lineas) =>
        DocumentoAlmacen.Crear(Empresa, tipo, Cabecera(), lineas.Length == 0 ? [Linea()] : lineas, Ana, _reloj).Valor;

    [Fact]
    public void Un_borrador_no_tiene_numero_y_solo_guarda_lo_que_es_de_su_tipo()
    {
        var salida = Nuevo();

        (salida.Estado, salida.NumeroCompleto, salida.Motivo, salida.Referencia).Should().Be((EstadoDocumentoAlmacen.Borrador, null, "Merma", null));
        (salida.ProveedorId, salida.CentroCosteId, salida.ProyectoId).Should().Be(((Guid?)null, (Guid?)null, (Guid?)null));
        Nuevo(TipoDocumentoAlmacen.Entrada).ProveedorId.Should().NotBeNull();
        var consumo = Nuevo(TipoDocumentoAlmacen.Consumo);
        (consumo.CentroCosteId, consumo.ProyectoId).Should().NotBe(((Guid?)null, (Guid?)null));
    }

    [Theory]
    [InlineData(TipoDocumentoAlmacen.Entrada, "ENT2027/000007", 7.5)]
    [InlineData(TipoDocumentoAlmacen.Salida, "SAL2027/000007", -7.5)]
    [InlineData(TipoDocumentoAlmacen.Consumo, "CON2027/000007", -7.5)]
    public void Al_registrarlo_toma_numero_y_se_queda_con_lo_que_se_ha_movido(TipoDocumentoAlmacen tipo, string numero, decimal importe)
    {
        var documento = Nuevo(tipo, Linea(3m));

        documento.Registrar(7, [new LineaMovida(Linea(1m, "A", coste: 2.5m)), new LineaMovida(Linea(2m, "B", coste: 2.5m))], Ana, _reloj).EsCorrecto.Should().BeTrue();

        (documento.Estado, documento.NumeroCompleto, documento.Importe, documento.RegistradoPor).Should().Be((EstadoDocumentoAlmacen.Registrado, numero, importe, Ana));
        documento.Lineas.Select(l => (l.Orden, l.Lote, l.Cantidad)).Should().Equal((1, "A", 1m), (2, "B", 2m));
        documento.Editar(Cabecera(), [Linea()], _reloj).Error.Mensaje.Should().Be("El documento ya está registrado y no se puede cambiar: anúlalo y haz otro.");
        documento.Registrar(8, [new LineaMovida(Linea())], Ana, _reloj).Error.Codigo.Should().Be("documento_almacen.no_es_borrador");
    }

    [Fact]
    public void Una_regularizacion_vale_la_diferencia_con_lo_que_habia()
    {
        var documento = Nuevo(TipoDocumentoAlmacen.Regularizacion, Linea(8m), Linea(0m));

        documento.Registrar(1, [new LineaMovida(Linea(8m, coste: 2m), Habia: 10m), new LineaMovida(Linea(5m, coste: 3m), Habia: 4m)], Ana, _reloj);

        documento.Lineas.Select(l => l.Variacion(documento.Tipo)).Should().Equal(-2m, 1m);
        documento.Importe.Should().Be(-1m);
    }

    [Fact]
    public void Se_anula_una_vez_con_su_motivo()
    {
        var documento = Nuevo();
        documento.Anular("Me he equivocado", Ana, _reloj).Error.Codigo.Should().Be("documento_almacen.es_borrador");
        documento.Registrar(1, [new LineaMovida(Linea())], Ana, _reloj);

        documento.Anular("  ", Ana, _reloj).Error.Codigo.Should().Be("documento_almacen.motivo_anulacion");
        documento.Anular(" Era otro almacén ", Ana, _reloj).EsCorrecto.Should().BeTrue();
        (documento.Estado, documento.MotivoAnulacion, documento.AnuladoPor).Should().Be((EstadoDocumentoAlmacen.Anulado, "Era otro almacén", Ana));
        documento.Anular("Otra vez", Ana, _reloj).Error.Codigo.Should().Be("documento_almacen.ya_anulado");
    }

    [Fact]
    public void Dice_en_que_linea_esta_lo_que_no_vale()
    {
        string Mal(TipoDocumentoAlmacen tipo, params DatosLineaAlmacen[] lineas) => DocumentoAlmacen.Crear(Empresa, tipo, Cabecera(), lineas, Ana, _reloj).Error.Mensaje;

        Mal(TipoDocumentoAlmacen.Salida, Linea(), Linea(0m)).Should().Be("Línea 2, «Tomate»: la cantidad debe ser mayor que cero.");
        Mal(TipoDocumentoAlmacen.Regularizacion, Linea(-1m)).Should().Be("Línea 1, «Tomate»: lo que hay no puede ser negativo.");
        Mal(TipoDocumentoAlmacen.Entrada, Linea(coste: -1m)).Should().Be("Línea 1, «Tomate»: el coste no puede ser negativo.");
        Mal(TipoDocumentoAlmacen.Entrada, Linea(lote: new string('x', 81))).Should().Contain("el lote no puede pasar de 80");
        var tomate = Guid.NewGuid();
        Mal(TipoDocumentoAlmacen.Regularizacion, Linea(1m, "A", tomate), Linea(2m, " A ", tomate)).Should().Be("«Tomate» está dos veces en el mismo sitio y lote.");
        DocumentoAlmacen.Crear(Empresa, TipoDocumentoAlmacen.Salida, Cabecera(Hoy.AddDays(1)), [Linea()], Ana, _reloj).Error.Codigo.Should().Be("documento_almacen.fecha_futura");
        DocumentoAlmacen.Crear(Empresa, TipoDocumentoAlmacen.Salida, Cabecera(persona: new string('x', 121)), [Linea()], Ana, _reloj).Error.Codigo.Should().Be("documento_almacen.persona_larga");
        DocumentoAlmacen.Crear(Empresa, TipoDocumentoAlmacen.Salida, Cabecera(), [.. Enumerable.Range(0, 501).Select(_ => Linea())], Ana, _reloj).Error.Codigo
            .Should().Be("documento_almacen.demasiadas_lineas");
    }

    [Fact]
    public void Un_motivo_dice_en_que_documentos_se_usa()
    {
        MotivoAlmacen.Habituales.Select(m => m.Codigo).Should().OnlyHaveUniqueItems();
        MotivoAlmacen.Habituales.Should().OnlyContain(m => MotivoAlmacen.Crear(Empresa, m).EsCorrecto);
        Enum.GetValues<TipoDocumentoAlmacen>().Should().OnlyContain(t => MotivoAlmacen.Habituales.Any(m => MotivoAlmacen.Crear(Empresa, m).Valor.Vale(t)));

        var datos = new DatosMotivoAlmacen(" helada ", " Helada ", ClaseMotivoAlmacen.Merma, false, true, false, false);
        var motivo = MotivoAlmacen.Crear(Empresa, datos).Valor;
        (motivo.Codigo, motivo.Nombre, motivo.Activo).Should().Be(("HELADA", "Helada", true));
        (motivo.Vale(TipoDocumentoAlmacen.Salida), motivo.Vale(TipoDocumentoAlmacen.Entrada)).Should().Be((true, false));

        motivo.Actualizar(datos with { ParaSalidas = false }, true).Error.Codigo.Should().Be("motivo_almacen.sin_uso");
        motivo.Actualizar(datos with { Codigo = "DEMASIADO LARGO" }, true).Error.Codigo.Should().Be("motivo_almacen.codigo_no_valido");
        motivo.Actualizar(datos with { Nombre = " " }, true).Error.Codigo.Should().Be("motivo_almacen.nombre_no_valido");
        motivo.Actualizar(datos, false).EsCorrecto.Should().BeTrue();
        motivo.Activo.Should().BeFalse();
    }

    [Fact]
    public void Lo_que_deshace_un_movimiento_lleva_su_documento_y_su_coste_al_reves()
    {
        var origen = new DocumentoOrigen(OrigenesMovimiento.DocumentoAlmacen, Guid.NewGuid());
        var movimiento = MovimientoInventario.Registrar(Empresa, Guid.NewGuid(), Almacen, null, TipoMovimientoInventario.Salida, -4m, Hoy.AddDays(-3), "Merma", "SAL2027/000001", _reloj, "A", origen: origen);
        movimiento.Valorar(1.5m);
        movimiento.HechoPor(Ana);

        var vuelta = movimiento.Anular(_reloj);

        (vuelta.Cantidad, vuelta.CosteUnitario, vuelta.CosteEstimado, vuelta.Lote, vuelta.Fecha, vuelta.AnulaMovimientoId).Should().Be((4m, 1.5m, true, "A", Hoy, movimiento.Id));
        (vuelta.OrigenTipo, vuelta.OrigenId, vuelta.Referencia, vuelta.Motivo).Should().Be((origen.Tipo, origen.Id, "SAL2027/000001", "Anulación: Merma"));
    }
}
