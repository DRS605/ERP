using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Gastos.Tests;

/// <summary>
/// IVA que se propone en un gasto cuando no se indica: el de la ficha del proveedor con régimen general, el
/// de la clase de su régimen en los demás (INTRA, NOSUJETO, IVA0, ISP, REAGP…), salvo que su IVA por defecto
/// ya sea de esa clase.
/// </summary>
public class IvaDeCompraTests
{
    private static readonly Guid Empresa = Guid.NewGuid();

    private static readonly Dictionary<string, IvaResuelto> Catalogo = new(StringComparer.OrdinalIgnoreCase)
    {
        ["IVA21"] = new("IVA21", 21m, 0m, ClaseIva.Ordinario, 21m, null),
        ["IVA10"] = new("IVA10", 10m, 0m, ClaseIva.Ordinario, 10m, null),
        ["IVA0"] = new("IVA0", 0m, 0m, ClaseIva.Exento, 0m, null),
        ["NOSUJETO"] = new("NOSUJETO", 0m, 0m, ClaseIva.NoSujeto, 0m, null),
        ["ISP"] = new("ISP", 0m, 0m, ClaseIva.InversionSujetoPasivo, 0m, null),
        ["INTRA"] = new("INTRA", 0m, 0m, ClaseIva.Intracomunitario, 0m, null),
        ["REAGP12"] = new("REAGP12", 12m, 0m, ClaseIva.AgriculturaCompensacion, 12m, null),
        ["REAGP105"] = new("REAGP105", 10.5m, 0m, ClaseIva.AgriculturaCompensacion, 10.5m, null),
    };

    private sealed class FakeIva(params ClaseIva[] sinTipo) : IIvaPorClase, IResolverIvaEmpresa
    {
        private static readonly Dictionary<ClaseIva, string> Estandar = new()
        {
            [ClaseIva.Exento] = "IVA0", [ClaseIva.NoSujeto] = "NOSUJETO", [ClaseIva.InversionSujetoPasivo] = "ISP",
            [ClaseIva.Intracomunitario] = "INTRA", [ClaseIva.AgriculturaCompensacion] = "REAGP12",
        };

        public Task<IvaResuelto?> PorClaseAsync(Guid empresaId, ClaseIva clase, CancellationToken ct = default) =>
            Task.FromResult(sinTipo.Contains(clase) || !Estandar.TryGetValue(clase, out var codigo) ? null : Catalogo[codigo]);

        public Task<IvaResuelto?> ResolverAsync(Guid empresaId, string codigo, CancellationToken ct = default) =>
            Task.FromResult(Catalogo.GetValueOrDefault(codigo));
    }

    private static ProveedorDto Proveedor(RegimenIvaProveedor regimen, string? ivaDefecto = null) =>
        new(Guid.NewGuid(), "Proveedor de prueba", "1", "B12345674", null, "", "", "", "", "ES", 0m, true, FormaPago.Transferencia, null, null, null, null, null,
            RegimenIva: regimen, CodigoIvaDefecto: ivaDefecto);

    private static async Task<string?> Proponer(ProveedorDto proveedor, FakeIva? iva = null)
    {
        iva ??= new FakeIva();
        var r = await IvaDeCompra.ProponerAsync(Empresa, proveedor, iva, iva);
        r.EsCorrecto.Should().BeTrue(r.Error.Mensaje);
        return r.Valor;
    }

    [Fact]
    public async Task Regimen_general_sin_iva_por_defecto_deja_el_general_de_la_empresa() =>
        (await Proponer(Proveedor(RegimenIvaProveedor.General))).Should().BeNull();

    [Fact]
    public async Task Regimen_general_propone_el_iva_por_defecto_de_la_ficha() =>
        (await Proponer(Proveedor(RegimenIvaProveedor.General, "IVA10"))).Should().Be("IVA10");

    [Theory]
    [InlineData(RegimenIvaProveedor.Intracomunitario, "INTRA")]
    [InlineData(RegimenIvaProveedor.Importacion, "NOSUJETO")]
    [InlineData(RegimenIvaProveedor.Exento, "IVA0")]
    [InlineData(RegimenIvaProveedor.InversionSujetoPasivo, "ISP")]
    [InlineData(RegimenIvaProveedor.Agricultura, "REAGP12")]
    public async Task Otro_regimen_propone_el_tipo_de_su_clase(RegimenIvaProveedor regimen, string esperado) =>
        (await Proponer(Proveedor(regimen))).Should().Be(esperado);

    [Fact]
    public async Task El_iva_por_defecto_de_la_misma_clase_que_el_regimen_manda() =>
        (await Proponer(Proveedor(RegimenIvaProveedor.Agricultura, "REAGP105"))).Should().Be("REAGP105");

    [Fact]
    public async Task Un_iva_por_defecto_de_otra_clase_no_contradice_el_regimen() =>
        (await Proponer(Proveedor(RegimenIvaProveedor.Intracomunitario, "IVA21"))).Should().Be("INTRA");

    [Fact]
    public async Task Sin_tipo_activo_de_la_clase_del_regimen_falla_con_mensaje_claro()
    {
        var iva = new FakeIva(ClaseIva.Intracomunitario);
        var r = await IvaDeCompra.ProponerAsync(Empresa, Proveedor(RegimenIvaProveedor.Intracomunitario), iva, iva);

        r.EsCorrecto.Should().BeFalse();
        r.Error.Codigo.Should().Be("gasto.regimen_iva_sin_tipo");
        r.Error.Mensaje.Should().Contain("adquisición intracomunitaria").And.Contain("Tipos de IVA");
    }

    [Theory]
    [InlineData(RegimenIvaProveedor.General, null)]
    [InlineData(RegimenIvaProveedor.Intracomunitario, ClaseIva.Intracomunitario)]
    [InlineData(RegimenIvaProveedor.Importacion, ClaseIva.NoSujeto)]
    [InlineData(RegimenIvaProveedor.Exento, ClaseIva.Exento)]
    [InlineData(RegimenIvaProveedor.InversionSujetoPasivo, ClaseIva.InversionSujetoPasivo)]
    [InlineData(RegimenIvaProveedor.Agricultura, ClaseIva.AgriculturaCompensacion)]
    public void Cada_regimen_tiene_su_clase_de_iva(RegimenIvaProveedor regimen, ClaseIva? clase) =>
        IvaDeCompra.Clase(regimen).Should().Be(clase);
}
