using System.Reflection;
using System.Text.Json;
using AlxorCore.Api.Comun;
using AlxorCore.Api.Endpoints;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Organizacion.Aplicacion;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Terceros.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Contrato de la actualización parcial de fichas (<see cref="ActualizacionParcial"/>): la fusión parte
/// del DTO de lectura, así que cada campo que acepta la actualización tiene que estar en ese DTO con el
/// mismo nombre. Si alguien añade un campo a los datos y no a la vista, esta prueba falla antes de que
/// el PUT empiece a borrarlo.
/// </summary>
public sealed class ActualizacionParcialContratoTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public static TheoryData<Type, Type, string[]> Fichas() => new()
    {
        // MotivoCambioLimite acompaña a un cambio de límite concreto y va al historial de riesgo; no es
        // dato de la ficha, así que si el PUT no lo trae debe quedar vacío, no heredar el anterior.
        { typeof(ClienteDto), typeof(DatosCliente), ["MotivoCambioLimite"] },
        { typeof(ProveedorDto), typeof(DatosProveedor), [] },
        { typeof(AgricultorDto), typeof(DatosAgricultor), [] },
        // El stock inicial (con su lote y caducidad) y HeredarDeFamilia solo se usan al crear el artículo; al actualizar se ignoran.
        { typeof(ProductoDto), typeof(DatosProducto), ["StockInicial", "LoteInicial", "CaducidadInicial", "HeredarDeFamilia"] },
        { typeof(FamiliaDto), typeof(EndpointsCatalogo.PeticionFamilia), [] },
        { typeof(CaracteristicaDto), typeof(DatosCaracteristica), [] },
        { typeof(FormaPagoDto), typeof(DatosFormaPago), [] },
        { typeof(TipoIvaDto), typeof(EndpointsTiposIva.PeticionTipoIva), [] },
        { typeof(TipoImpositivoDto), typeof(DatosTipoImpositivo), [] },
    };

    [Theory]
    [MemberData(nameof(Fichas))]
    public void La_vista_de_lectura_expone_todos_los_campos_que_acepta_la_actualizacion(Type vista, Type datos, string[] noSonDeLaFicha)
    {
        var propiedades = vista.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var parametros = datos.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First().GetParameters()
            .Select(p => p.Name!)
            .Where(n => !noSonDeLaFicha.Contains(n));

        parametros.Where(p => !propiedades.Contains(p)).Should().BeEmpty(
            $"{vista.Name} debe exponer todos los campos de {datos.Name}; si no, el PUT parcial los borraría");
    }

    private sealed record Vista(string Nombre, string? Calle, decimal? Limite, bool Activo);

    private sealed record Datos(string Nombre, string? Calle = null, decimal? Limite = null);

    private static JsonElement Json(string texto) => JsonDocument.Parse(texto).RootElement;

    [Fact]
    public void Los_campos_que_no_vienen_conservan_su_valor()
    {
        var r = ActualizacionParcial.Fusionar<Vista, Datos>(new Vista("Ana", "Calle Sol 1", 100m, true), Json("""{"nombre":"Ana María"}"""), Web);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Should().Be(new Datos("Ana María", "Calle Sol 1", 100m));
    }

    [Fact]
    public void Un_null_explicito_vacia_el_campo()
    {
        var r = ActualizacionParcial.Fusionar<Vista, Datos>(new Vista("Ana", "Calle Sol 1", 100m, true), Json("""{"limite":null}"""), Web);

        r.Valor.Should().Be(new Datos("Ana", "Calle Sol 1", null));
    }

    [Fact]
    public void Acepta_los_nombres_con_otra_capitalizacion()
    {
        var r = ActualizacionParcial.Fusionar<Vista, Datos>(new Vista("Ana", "Calle Sol 1", 100m, true), Json("""{"Calle":"Calle Luna 2","LIMITE":5}"""), Web);

        r.Valor.Should().Be(new Datos("Ana", "Calle Luna 2", 5m));
    }

    [Fact]
    public void Rechaza_un_cuerpo_que_no_es_un_objeto()
    {
        var r = ActualizacionParcial.Fusionar<Vista, Datos>(new Vista("Ana", null, null, true), Json("[1,2]"), Web);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("peticion.cuerpo_invalido");
    }

    [Fact]
    public void Rechaza_un_valor_con_el_tipo_equivocado()
    {
        var r = ActualizacionParcial.Fusionar<Vista, Datos>(new Vista("Ana", null, null, true), Json("""{"limite":"mucho"}"""), Web);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("peticion.json_invalido");
    }
}
